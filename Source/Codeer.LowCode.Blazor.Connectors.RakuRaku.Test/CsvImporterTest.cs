using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using RakuRaku.Mock;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>
    /// CSV の取込 (HanbaiCsvImporter): 偽の HTTP で要求の形・送る前の確かめ・失敗と結果不明の分け方・送り直さないこと・要求数の制御の共有、
    /// モックで アップロード → 予約 → 状況の確認 の流れ (取り込めた件数・取り込めなかった件数・強制終了)。
    /// </summary>
    [SetUICulture("en-US")]
    [NonParallelizable]
    public class CsvImporterTest
    {
        static readonly byte[] Csv = Encoding.UTF8.GetBytes("顧客コード,顧客名\r\nC100,架空工業\r\n");

        static string Part(string body, string name)
        {
            //multipart の部分の見出しに name="..." がある
            return body.Contains($"name={name}", StringComparison.Ordinal) || body.Contains($"name=\"{name}\"", StringComparison.Ordinal) ? name : string.Empty;
        }

        // ---------------------------------------------------------------- 偽の HTTP

        [Test]
        public async Task アップロードはmultipartでファイルIDを返す()
        {
            using var h = new FakeHarness();
            h.Http.Success("\"fileId\":7001");
            var result = await new HanbaiCsvImporter(h.Connection).UploadAsync("顧客.csv", Csv);
            Assert.That((result.Status, result.FileId, result.ErrorKind), Is.EqualTo((HanbaiRequestStatus.Succeeded, "7001", (RakuRakuErrorKind?)null)));
            var sent = h.Http.Sent.Single();
            Assert.That(sent.Uri.AbsoluteUri, Is.EqualTo(FakeHarness.Url + "api/fileupload/version/v1"));
            Assert.That(sent.ContentType, Does.StartWith("multipart/form-data"));
            Assert.That(sent.Token, Is.EqualTo(FakeHarness.Token));
            Assert.That(Part(sent.Body, "uploadFile"), Is.EqualTo("uploadFile"));
            Assert.That(sent.Body, Does.Contain("C100,架空工業"));
        }

        [Test]
        public async Task 予約はJSONで処理IDを返す()
        {
            using var h = new FakeHarness();
            h.Http.Success("\"processId\":\"100685\"");
            var result = await new HanbaiCsvImporter(h.Connection).ReserveAsync("Items", "5001", "7001");
            Assert.That((result.Status, result.ProcessId), Is.EqualTo((HanbaiRequestStatus.Succeeded, "100685")));
            var sent = h.Http.Sent.Single();
            Assert.That(sent.Uri.AbsoluteUri, Is.EqualTo(FakeHarness.Url + "api/csvimport/version/v1"));
            Assert.That(sent.Body, Is.EqualTo("{\"dbSchemaId\":\"10\",\"importId\":\"5001\",\"fileId\":\"7001\"}"));
        }

        [Test]
        public async Task データインポートはJSONの部分とファイルの部分で送る()
        {
            using var h = new FakeHarness();
            h.Http.Success("\"processId\":100686");
            var result = await new HanbaiCsvImporter(h.Connection).UploadAndReserveAsync("Items", "5001", "顧客.csv", Csv);
            Assert.That((result.Status, result.ProcessId), Is.EqualTo((HanbaiRequestStatus.Succeeded, "100686")));
            var sent = h.Http.Sent.Single();
            Assert.That(sent.Uri.AbsoluteUri, Is.EqualTo(FakeHarness.Url + "api/csvdataimport/version/v1"));
            Assert.That(sent.ContentType, Does.StartWith("multipart/form-data"));
            Assert.That(Part(sent.Body, "json") + Part(sent.Body, "uploadFile"), Is.EqualTo("jsonuploadFile"));
            Assert.That(sent.Body, Does.Contain("{\"dbSchemaId\":\"10\",\"importId\":\"5001\"}").And.Contain("application/json"));
        }

        [Test]
        public async Task 送る前の確かめで断る()
        {
            using var h = new FakeHarness();
            var importer = new HanbaiCsvImporter(h.Connection);
            var tooLarge = new byte[2_000_001];
            var results = new[]
            {
                (await importer.UploadAsync("顧客.csv", tooLarge)).Status,
                (await importer.UploadAsync("顧客.csv", Array.Empty<byte>())).Status,
                (await importer.UploadAsync("../顧客.csv", Csv)).Status,
                (await importer.UploadAsync("顧客\".csv", Csv)).Status,
                (await importer.UploadAsync("顧客.txt", Csv)).Status,
                (await importer.ReserveAsync("Nothing", "5001", "7001")).Status,
                (await importer.ReserveAsync("Items", "5001 or 1", "7001")).Status,
                (await importer.ReserveAsync("Items", "5001", "")).Status,
                (await importer.UploadAndReserveAsync("Items", "5001", "顧客.csv", tooLarge)).Status,
                (await importer.GetStatusAsync("x")).Status,
            };
            Assert.That(results, Has.All.EqualTo(HanbaiRequestStatus.Failed));
            Assert.That((await importer.UploadAsync("顧客.csv", tooLarge)).Message, Does.Contain("2 MB"));
            Assert.That(h.Http.Sent, Is.Empty);
        }

        [Test]
        public async Task 予約は送り直さず結果不明を分ける()
        {
            using var h = new FakeHarness();
            var importer = new HanbaiCsvImporter(h.Connection);

            h.Http.Error(503);
            var unknown = await importer.ReserveAsync("Items", "5001", "7001");
            Assert.That((unknown.Status, unknown.ErrorKind), Is.EqualTo((HanbaiRequestStatus.Unknown, (RakuRakuErrorKind?)RakuRakuErrorKind.WriteResultUnknown)));
            Assert.That(unknown.Message, Does.Contain("import status").And.Not.Contain("example.com").And.Not.Contain(FakeHarness.Token));

            h.Http.Throw(new HttpRequestException("reset"));
            Assert.That((await importer.UploadAndReserveAsync("Items", "5001", "顧客.csv", Csv)).Status, Is.EqualTo(HanbaiRequestStatus.Unknown));

            //受け付けたが処理 ID が無い
            h.Http.Success();
            Assert.That((await importer.ReserveAsync("Items", "5001", "7001")).Status, Is.EqualTo(HanbaiRequestStatus.Unknown));

            //つながらなかった (送っていない)・入力エラー・429 は失敗
            h.Http.Throw(new HttpRequestException(HttpRequestError.NameResolutionError, "dns"));
            var notSent = await importer.ReserveAsync("Items", "5001", "7001");
            Assert.That((notSent.Status, notSent.ErrorKind), Is.EqualTo((HanbaiRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.ServiceUnavailable)));
            h.Http.Error(400, "100", "取込設定が違います");
            var invalid = await importer.ReserveAsync("Items", "5001", "7001");
            Assert.That((invalid.Status, invalid.ErrorKind), Is.EqualTo((HanbaiRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest)));
            h.Http.Error(429);
            Assert.That((await importer.ReserveAsync("Items", "5001", "7001")).Status, Is.EqualTo(HanbaiRequestStatus.Failed));

            //アップロードも送り直さない
            h.Http.Error(502);
            var upload = await importer.UploadAsync("顧客.csv", Csv);
            Assert.That(upload.Status, Is.EqualTo(HanbaiRequestStatus.Unknown));
            Assert.That(upload.Message, Does.Contain("Upload the file again"));

            Assert.That(h.Http.Sent, Has.Count.EqualTo(7));
            Assert.That(h.RetryDelays, Is.Empty);
        }

        [Test]
        public async Task 状況を読む()
        {
            using var h = new FakeHarness();
            var importer = new HanbaiCsvImporter(h.Connection);
            //読み出しなので 503 はやり直す
            h.Http.Error(503);
            h.Http.Success("\"processStatus\":\"complete\",\"items\":{\"nowCondition\":\"2\",\"progress\":\"100\",\"succeedCount\":\"98\",\"failureCount\":2}");
            var result = await importer.GetStatusAsync("100685");
            Assert.That(result.Status, Is.EqualTo(HanbaiRequestStatus.Succeeded));
            Assert.That((result.ProcessStatus, result.Condition, result.Progress, result.SucceedCount, result.FailureCount),
                Is.EqualTo(("complete", (HanbaiCsvImportCondition?)HanbaiCsvImportCondition.Completed, (int?)100, (int?)98, (int?)2)));
            Assert.That((result.IsFinished, result.IsForciblyTerminated), Is.EqualTo((true, false)));
            Assert.That(h.Http.Sent.Last().Body, Is.EqualTo("{\"processId\":\"100685\"}"));
            Assert.That(h.Http.Sent.Last().Uri.AbsoluteUri, Is.EqualTo(FakeHarness.Url + "api/checkcsvimportprocess/version/v1"));

            h.Http.Success("\"processStatus\":\"complete\",\"items\":{\"nowCondition\":3}");
            Assert.That((await importer.GetStatusAsync("100685")).IsForciblyTerminated, Is.True);

            //知らない状態・数でない件数は想定外の応答
            h.Http.Success("\"items\":{\"nowCondition\":\"9\"}");
            Assert.That((await importer.GetStatusAsync("100685")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Unknown));
            h.Http.Success("\"processStatus\":\"wait\",\"items\":{\"succeedCount\":\"多数\"}");
            Assert.That((await importer.GetStatusAsync("100685")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Unknown));
            h.Http.Error(404);
            Assert.That((await importer.GetStatusAsync("100685")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.NotFound));
        }

        [Test]
        public async Task 状況にnowConditionが無い応答は想定外()
        {
            using var h = new FakeHarness();
            var importer = new HanbaiCsvImporter(h.Connection);
            //processStatus があっても、終わったかを決める nowCondition が無ければ受け入れない (受け入れると IsFinished がずっと false)
            h.Http.Success("\"processStatus\":\"complete\",\"items\":{\"progress\":\"100\",\"succeedCount\":\"98\",\"failureCount\":2}");
            var result = await importer.GetStatusAsync("100685");
            Assert.That((result.Status, result.ErrorKind, result.Condition, result.IsFinished),
                Is.EqualTo((HanbaiRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.Unknown, (HanbaiCsvImportCondition?)null, false)));
            Assert.That(result.Message, Does.Contain("unexpected form"));
        }

        [Test]
        public async Task ファイルの大きさの上限は2000000バイト()
        {
            using var h = new FakeHarness();
            var importer = new HanbaiCsvImporter(h.Connection);
            //上限ちょうどは送る
            h.Http.Success("\"fileId\":7001");
            Assert.That((await importer.UploadAsync("顧客.csv", new byte[2_000_000])).Status, Is.EqualTo(HanbaiRequestStatus.Succeeded));
            //1 バイト超えたら送る前に断る
            var tooLarge = await importer.UploadAsync("顧客.csv", new byte[2_000_001]);
            Assert.That((tooLarge.Status, tooLarge.ErrorKind), Is.EqualTo((HanbaiRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest)));
            Assert.That(tooLarge.Message, Does.Contain("larger than 2 MB"));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task 要求数の制御は同じ接続の読み書きと共有する()
        {
            using var h = new FakeHarness(";TimeoutSeconds=30", requestsPerMinute: 1);
            h.Http.Csv(FakeHarness.Header + "\r\n");
            await h.SelectAsync();
            var result = await new HanbaiCsvImporter(h.Connection).UploadAsync("顧客.csv", Csv);
            Assert.That((result.Status, result.ErrorKind), Is.EqualTo((HanbaiRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.ServiceUnavailable)));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(1));
        }

        // ---------------------------------------------------------------- モック

        static byte[] CustomersCsv() => Encoding.UTF8.GetBytes(
            "顧客コード,顧客名,業種,地域,与信限度額,取引開始日,取引状況\r\n" +
            "C101,架空精機株式会社,製造,東京,3000000,2026/04/01,取引中\r\n" +
            "C102,\"見本商会, 本店\",卸売,大阪,,,取引中\r\n" +
            //顧客名 (必須) が空・与信限度額が数でない行は取り込めない
            "C103,,製造,東京,,,取引中\r\n" +
            "C104,例題倉庫,運輸,福岡,多い,,取引中\r\n");

        [Test]
        public async Task アップロードして予約し状況を確かめる()
        {
            await using var h = await MockHarness.StartAsync();
            var importer = new HanbaiCsvImporter(h.Connection);
            var upload = await importer.UploadAsync("顧客.csv", CustomersCsv());
            Assert.That(upload.Status, Is.EqualTo(HanbaiRequestStatus.Succeeded), upload.Message);
            var reserve = await importer.ReserveAsync("Customers", MockRakuRakuHanbai.CustomerImport, upload.FileId!);
            Assert.That(reserve.Status, Is.EqualTo(HanbaiRequestStatus.Succeeded), reserve.Message);

            var waiting = await importer.GetStatusAsync(reserve.ProcessId!);
            Assert.That((waiting.Condition, waiting.ProcessStatus, waiting.IsFinished), Is.EqualTo(((HanbaiCsvImportCondition?)HanbaiCsvImportCondition.Waiting, "wait", false)));
            var done = await importer.GetStatusAsync(reserve.ProcessId!);
            Assert.That((done.Condition, done.SucceedCount, done.FailureCount, done.Progress),
                Is.EqualTo(((HanbaiCsvImportCondition?)HanbaiCsvImportCondition.Completed, (int?)2, (int?)2, (int?)100)));

            //取り込んだ顧客はコネクターで読める
            Assert.That(h.Customers.Records.Select(e => e.Get("1002")), Does.Contain("架空精機株式会社").And.Contain("見本商会, 本店"));
            Assert.That(await h.IdsAsync("Customer"), Has.Count.EqualTo(14));
        }

        [Test]
        public async Task データインポートで予約し強制終了を知る()
        {
            await using var h = await MockHarness.StartAsync();
            var importer = new HanbaiCsvImporter(h.Connection);
            var reserve = await importer.UploadAndReserveAsync("Customers", MockRakuRakuHanbai.CustomerImport, "顧客.csv", CustomersCsv());
            Assert.That(reserve.Status, Is.EqualTo(HanbaiRequestStatus.Succeeded), reserve.Message);
            h.Mock.ForceTerminate(reserve.ProcessId!);
            var status = await importer.GetStatusAsync(reserve.ProcessId!);
            Assert.That((status.IsFinished, status.IsForciblyTerminated, status.SucceedCount), Is.EqualTo((true, true, (int?)0)));
            Assert.That(h.Customers.Records, Has.Count.EqualTo(12));

            //multipart で送っている
            Assert.That(h.Requests("csvdataimport").Single().ContentType, Does.StartWith("multipart/form-data"));
        }

        [Test]
        public async Task モックで失敗と結果不明を分ける()
        {
            await using var h = await MockHarness.StartAsync();
            var importer = new HanbaiCsvImporter(h.Connection);

            //無い取込設定は入力エラー
            var invalid = await importer.UploadAndReserveAsync("Customers", "9999", "顧客.csv", CustomersCsv());
            Assert.That((invalid.Status, invalid.ErrorKind), Is.EqualTo((HanbaiRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest)));

            //予約した後で切れたら結果不明 (送り直さない)
            h.Mock.FailNext(new MockFault(MockFaultKind.AbortAfterProcessing, PathContains: "csvdataimport"));
            var unknown = await importer.UploadAndReserveAsync("Customers", MockRakuRakuHanbai.CustomerImport, "顧客.csv", CustomersCsv());
            Assert.That(unknown.Status, Is.EqualTo(HanbaiRequestStatus.Unknown));
            Assert.That(h.Mock.ImportProcesses, Has.Count.EqualTo(1));
            Assert.That(h.Requests("csvdataimport"), Has.Count.EqualTo(2));

            //モックの上限を超えるファイルは 413 (コネクターの確かめの 2 MB より小さい上限にして)
            h.Mock.MaxFileBytes = 10;
            var tooLarge = await importer.UploadAsync("顧客.csv", CustomersCsv());
            Assert.That((tooLarge.Status, tooLarge.ErrorKind), Is.EqualTo((HanbaiRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest)));

            //無い処理
            Assert.That((await importer.GetStatusAsync("1")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.NotFound));
        }
    }
}
