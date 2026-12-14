using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using RakuRaku.Mock;
using System.Net;
using System.Text;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>
    /// 楽楽精算の操作 (SeisanOperations): 偽の HTTP で要求の形・送る前の確かめ・エラーの分け方・メンテナンス中の応答・結果不明・やり直しの有無、
    /// モックで 予約 → 照会 (完了・一部失敗・強制終了)・自動出力のファイルの取得 の流れ。
    /// </summary>
    [SetUICulture("en-US")]
    [NonParallelizable]
    public class SeisanOperationsTest
    {
        const string MaintenancePage = "Status: 503 Maintenance mode\r\n<!DOCTYPE html><html><body>メンテナンス中</body></html>";

        static byte[] ProjectCsv() => RakuRakuCsv.ToMs932(new[]
        {
            new[] { "プロジェクトコード", "プロジェクト名" },
            new[] { "P100", "架空案件, 第1期" },
            new[] { "P101", "見本案件" },
        });

        static SeisanMasterImportRequest Projects(byte[]? content = null, SeisanMasterType master = SeisanMasterType.Project, string fileName = "projects.csv")
            => new() { MasterType = master, FileName = fileName, Content = content ?? ProjectCsv() };

        static string Success(string properties) => "{\"status\":\"success\",\"code\":\"200\"," + properties + ",\"version\":\"v1\"}";

        static string Error(int status, string code, string msg)
            => $"{{\"status\":\"error\",\"code\":\"{status}\",\"errors\":{{\"code\":\"{code}\",\"msg\":\"{msg}\",\"description\":[{{\"name\":\"masterId\",\"msg\":\"必須項目です。\"}}]}}}}";

        // ---------------------------------------------------------------- 偽の HTTP: 予約

        [Test]
        public async Task 予約はmultipartのjsonとuploadFileで送り処理IDを文字のまま返す()
        {
            var h = new ApiFakeHarness();
            h.Http.Json(Success("\"processId\":\"000123\""));
            var result = await h.Seisan().ReserveMasterImportAsync(Projects());
            Assert.That((result.Status, result.ProcessId, result.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Succeeded, "000123", (RakuRakuErrorKind?)null)));

            var sent = h.Http.Sent.Single();
            Assert.That(sent.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(sent.Uri.AbsoluteUri, Is.EqualTo(ApiFakeHarness.SeisanUrl + "api/v1/csvimport"));
            Assert.That(sent.Header("X-RS-apitoken"), Is.EqualTo(ApiFakeHarness.Token));
            Assert.That(sent.Header("X-SK-apitoken") ?? sent.Header("X-WB-apitoken") ?? sent.Header("X-HD-apitoken"), Is.Null);
            Assert.That(sent.ContentType, Does.StartWith("multipart/form-data"));
            var parts = sent.Parts();
            Assert.That(parts.Select(e => e.Name), Is.EqualTo(new[] { "json", "uploadFile" }));
            Assert.That(parts[0].ContentType, Is.EqualTo("application/json; charset=utf-8"));
            Assert.That(parts[0].Text, Is.EqualTo("{\"masterId\":4,\"duplicateKey\":0}"));
            Assert.That((parts[1].ContentType, parts[1].FileName), Is.EqualTo(("application/octet-stream", "projects.csv")));
            //CSV は MS932・CRLF・必要なときだけ囲む
            Assert.That(parts[1].Content, Is.EqualTo(ProjectCsv()));
            Assert.That(ApiTestUtil.FromMs932(parts[1].Content), Is.EqualTo("プロジェクトコード,プロジェクト名\r\nP100,\"架空案件, 第1期\"\r\nP101,見本案件\r\n"));
        }

        [Test]
        public async Task 社員はパスワードのメールの指定を送りカテゴリの作成は指定したときだけ送る()
        {
            var h = new ApiFakeHarness();
            h.Http.Json(Success("\"processId\":\"1\"")).Json(Success("\"processId\":\"2\"")).Json(Success("\"processId\":3"));
            var seisan = h.Seisan();
            await seisan.ReserveMasterImportAsync(new SeisanMasterImportRequest { MasterType = SeisanMasterType.Employee, SendPasswordEmail = true, FileName = "e.csv", Content = ProjectCsv() });
            await seisan.ReserveMasterImportAsync(new SeisanMasterImportRequest
            {
                MasterType = SeisanMasterType.GenericMaster2, OnDuplicate = SeisanDuplicateAction.Update, CreateCategories = true, FileName = "g.csv", Content = ProjectCsv(),
            });
            var approver = await seisan.ReserveMasterImportAsync(new SeisanMasterImportRequest
            {
                MasterType = SeisanMasterType.ApproverSetting, OnDuplicate = SeisanDuplicateAction.Update, FileName = "a.csv", Content = ProjectCsv(),
            });
            Assert.That(approver.ProcessId, Is.EqualTo("3"));
            Assert.That(h.Http.Sent.Select(e => e.Part("json").Text), Is.EqualTo(new[]
            {
                "{\"masterId\":0,\"duplicateKey\":0,\"sendPasswordEmail\":1}",
                "{\"masterId\":82,\"duplicateKey\":1,\"createCategory\":1}",
                "{\"masterId\":18,\"duplicateKey\":1}",
            }));
        }

        [Test]
        public async Task 送る前の確かめで断り何も送らない()
        {
            var h = new ApiFakeHarness();
            var seisan = h.Seisan();
            var tooManyRows = RakuRakuCsv.ToMs932(Enumerable.Range(0, 50_001).Select(e => new[] { "P" + e }));
            var tooLarge = new byte[5_000_001];
            Array.Fill(tooLarge, (byte)'a');
            var requests = new[]
            {
                Projects(tooLarge),
                Projects(tooManyRows),
                Projects(Array.Empty<byte>()),
                Projects(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'a' }),
                Projects(new byte[] { (byte)'a', 0x81 }),
                Projects(fileName: "projects.txt"),
                Projects(fileName: "../projects.csv"),
                Projects(master: (SeisanMasterType)99),
                Projects(master: SeisanMasterType.ApproverSetting),
                new SeisanMasterImportRequest { MasterType = SeisanMasterType.Project, SendPasswordEmail = true, FileName = "p.csv", Content = ProjectCsv() },
                new SeisanMasterImportRequest { MasterType = SeisanMasterType.Department, CreateCategories = true, FileName = "p.csv", Content = ProjectCsv() },
            };
            foreach (var request in requests)
            {
                var result = await seisan.ReserveMasterImportAsync(request);
                Assert.That((result.Status, result.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest)), result.Message);
                Assert.That(result.Message, Does.StartWith("RakuRaku Seisan: "));
            }
            //50,000 行ちょうど (見出しを含む) は通る
            h.Http.Json(Success("\"processId\":\"9\""));
            var limit = await seisan.ReserveMasterImportAsync(Projects(RakuRakuCsv.ToMs932(Enumerable.Range(0, 50_000).Select(e => new[] { "P" + e }))));
            Assert.That(limit.Status, Is.EqualTo(RakuRakuRequestStatus.Succeeded), limit.Message);
            Assert.That(h.Http.Sent, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task メンテナンス中の画面は成功にせず送り直さない()
        {
            var h = new ApiFakeHarness();
            h.Http.Respond(HttpStatusCode.OK, MaintenancePage, "text/html");
            var result = await h.Seisan().ReserveMasterImportAsync(Projects());
            //メンテナンス中は処理されない (資料) ので、結果不明ではなく失敗
            Assert.That((result.Status, result.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.ServiceUnavailable)));
            Assert.That(result.Message, Does.Contain("maintenance"));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task 予約の失敗と結果不明を分ける()
        {
            var h = new ApiFakeHarness();
            var seisan = h.Seisan();

            //入力エラー: メッセージは ServiceMessages に分けて、文言には入れない
            h.Http.Json(Error(400, "100", "架空の入力エラー"), HttpStatusCode.BadRequest);
            var invalid = await seisan.ReserveMasterImportAsync(Projects());
            Assert.That((invalid.Status, invalid.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest)));
            Assert.That(invalid.ServiceMessages, Is.EqualTo(new[] { "架空の入力エラー", "masterId: 必須項目です。" }));
            Assert.That(invalid.Message, Does.Not.Contain("架空").And.Contain("HTTP 400, code 100"));

            //200 でも本文が error なら失敗
            h.Http.Json(Error(401, "1", "認証エラー"));
            Assert.That((await seisan.ReserveMasterImportAsync(Projects())).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Authentication));

            //送った後で切れた・5xx・処理 ID の無い成功・読めない本文は結果不明 (送り直さない)
            h.Http.Throw(new HttpRequestException("closed"));
            h.Http.Respond(HttpStatusCode.ServiceUnavailable, "{}");
            h.Http.Json(Success("\"processId\":\"\""));
            h.Http.Json("<html>?</html>");
            h.Http.Json(Success("\"processId\":\"../1\""));
            for (var i = 0; i < 5; i++)
            {
                var unknown = await seisan.ReserveMasterImportAsync(Projects());
                Assert.That((unknown.Status, unknown.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Unknown, (RakuRakuErrorKind?)RakuRakuErrorKind.WriteResultUnknown)), unknown.Message);
                Assert.That(unknown.Message, Does.Contain("unknown"));
            }

            //つながる前の失敗は送っていない
            h.Http.Throw(new HttpRequestException(HttpRequestError.ConnectionError, "refused"));
            var notSent = await seisan.ReserveMasterImportAsync(Projects());
            Assert.That((notSent.Status, notSent.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.ServiceUnavailable)));

            //混み合い (429) も送り直さない
            h.Http.Respond(HttpStatusCode.TooManyRequests, "{}", retryAfterSeconds: 1);
            Assert.That((await seisan.ReserveMasterImportAsync(Projects())).ErrorKind, Is.EqualTo(RakuRakuErrorKind.ServiceUnavailable));

            Assert.That(h.Http.Sent, Has.Count.EqualTo(9));
            Assert.That(h.RetryDelays, Is.Empty);
            //文言にトークン・ホスト名は入らない
            Assert.That(new[] { invalid.Message, notSent.Message }, Has.None.Contain(ApiFakeHarness.Token).And.None.Contain("example.com"));
        }

        // ---------------------------------------------------------------- 偽の HTTP: 照会

        [Test]
        public async Task 照会はGETで件数を読み結末を決める()
        {
            var h = new ApiFakeHarness();
            var seisan = h.Seisan();
            h.Http.Json(Success("\"processStatus\":\"wait\",\"items\":{}"));
            h.Http.Json(Success("\"processStatus\":\"complete\",\"items\":{\"successCount\":\"10\",\"failureCount\":\"0\"}"));
            h.Http.Json(Success("\"processStatus\":\"complete\",\"items\":{\"successCount\":10,\"failureCount\":1}"));
            h.Http.Json(Success("\"processStatus\":\"complete\",\"items\":{\"successCount\":\"10\",\"failureCount\":\"0\"}"));
            h.Http.Json(Success("\"processStatus\":\"abort\",\"items\":{\"successCount\":\"3\",\"failureCount\":\"0\"}"));
            h.Http.Json(Success("\"processStatus\":\"complete\""));
            h.Http.Json(Success("\"items\":{\"processStatus\":\"error\",\"successCount\":\"0\",\"failureCount\":\"4\"}"));

            var waiting = await seisan.GetMasterImportStatusAsync("000123");
            Assert.That((waiting.State, waiting.Outcome, waiting.IsFinished), Is.EqualTo(((SeisanImportState?)SeisanImportState.Waiting, (RakuRakuImportOutcome?)RakuRakuImportOutcome.InProgress, false)));
            var done = await seisan.GetMasterImportStatusAsync("000123", 10);
            Assert.That((done.State, done.SuccessCount, done.FailureCount, done.Outcome),
                Is.EqualTo(((SeisanImportState?)SeisanImportState.Completed, (int?)10, (int?)0, (RakuRakuImportOutcome?)RakuRakuImportOutcome.Succeeded)));
            Assert.That((await seisan.GetMasterImportStatusAsync("000123")).Outcome, Is.EqualTo(RakuRakuImportOutcome.PartiallySucceeded));
            //件数の合計が送った行の数と違えば言い切らない
            Assert.That((await seisan.GetMasterImportStatusAsync("000123", 12)).Outcome, Is.EqualTo(RakuRakuImportOutcome.NeedsReview));
            //強制終了で取り込めた行がある・完了なのに件数が無い
            Assert.That((await seisan.GetMasterImportStatusAsync("000123")).Outcome, Is.EqualTo(RakuRakuImportOutcome.NeedsReview));
            Assert.That((await seisan.GetMasterImportStatusAsync("000123")).Outcome, Is.EqualTo(RakuRakuImportOutcome.NeedsReview));
            var error = await seisan.GetMasterImportStatusAsync("000123");
            Assert.That((error.State, error.Outcome), Is.EqualTo(((SeisanImportState?)SeisanImportState.Error, (RakuRakuImportOutcome?)RakuRakuImportOutcome.Failed)));

            Assert.That(h.Http.Sent.Select(e => e.Method).Distinct(), Is.EqualTo(new[] { HttpMethod.Get }));
            Assert.That(h.Http.Sent[0].Uri.AbsoluteUri, Is.EqualTo(ApiFakeHarness.SeisanUrl + "api/v1/csvimportprocess/000123"));
            Assert.That(h.Http.Sent[0].Header("X-RS-apitoken"), Is.EqualTo(ApiFakeHarness.Token));
        }

        [Test]
        public async Task 照会の想定外の応答とIDの確かめ()
        {
            var h = new ApiFakeHarness();
            var seisan = h.Seisan();
            foreach (var id in new[] { "", "../1", "1/2", "1?a=b", "..", "1%2F2", "１" })
            {
                var invalid = await seisan.GetMasterImportStatusAsync(id);
                Assert.That(invalid.ErrorKind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest), id);
            }
            Assert.That((await seisan.GetMasterImportStatusAsync("1", -1)).ErrorKind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
            Assert.That(h.Http.Sent, Is.Empty);

            h.Http.Json(Success("\"processStatus\":\"unknown-state\""));
            h.Http.Json(Success("\"processStatus\":\"complete\",\"items\":{\"successCount\":\"-1\",\"failureCount\":\"0\"}"));
            h.Http.Json("{\"code\":\"200\"}");
            foreach (var _ in Enumerable.Range(0, 3))
            {
                var unexpected = await seisan.GetMasterImportStatusAsync("1");
                Assert.That((unexpected.Status, unexpected.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.Unknown)));
            }
            //無い処理は対象データなし (400・コード 200)
            h.Http.Json(Error(400, "200", "対象データが存在しません。"), HttpStatusCode.BadRequest);
            Assert.That((await seisan.GetMasterImportStatusAsync("1")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.NotFound));
        }

        [Test]
        public async Task 照会は混み合いをやり直しメンテナンス中は成功にしない()
        {
            var h = new ApiFakeHarness();
            var seisan = h.Seisan();
            h.Http.Respond(HttpStatusCode.ServiceUnavailable, "{}", retryAfterSeconds: 2);
            h.Http.Throw(new HttpRequestException("reset"));
            h.Http.Json(Success("\"processStatus\":\"active\""));
            var active = await seisan.GetMasterImportStatusAsync("1");
            Assert.That(active.State, Is.EqualTo(SeisanImportState.Active), active.Message);
            Assert.That(h.RetryDelays, Has.Count.EqualTo(2));
            Assert.That(h.RetryDelays[0], Is.EqualTo(TimeSpan.FromSeconds(2)));

            //メンテナンス中の画面 (HTTP 200) はやり直さずに失敗
            h.Http.Respond(HttpStatusCode.OK, MaintenancePage, "text/html");
            var maintenance = await seisan.GetMasterImportStatusAsync("1");
            Assert.That((maintenance.Status, maintenance.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.ServiceUnavailable)));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(4));

            //リダイレクトには従わない
            h.Http.Respond(_ => new HttpResponseMessage(HttpStatusCode.Found) { Content = new StringContent(string.Empty) });
            var redirect = await seisan.GetMasterImportStatusAsync("1");
            Assert.That((redirect.ErrorKind, redirect.Message.Contains("Redirects are not followed")), Is.EqualTo(((RakuRakuErrorKind?)RakuRakuErrorKind.Unknown, true)));
        }

        // ---------------------------------------------------------------- 偽の HTTP: 自動出力のファイル

        [Test]
        public async Task 自動出力のファイルはバイト列のまま返す()
        {
            var h = new ApiFakeHarness();
            var seisan = h.Seisan();
            var file = ApiTestUtil.Ms932("伝票番号,金額\r\n1,1200\r\n");
            h.Http.Bytes(file, "application/octet-stream", "shiwake_date_20260401_020000000.csv");
            var result = await seisan.GetGeneratedFileAsync("301");
            Assert.That((result.Status, result.FileName, result.ContentType), Is.EqualTo((RakuRakuRequestStatus.Succeeded, "shiwake_date_20260401_020000000.csv", "application/octet-stream")));
            Assert.That(result.Content, Is.EqualTo(file));
            var sent = h.Http.Sent.Single();
            Assert.That((sent.Method, sent.Uri.AbsoluteUri), Is.EqualTo((HttpMethod.Get, ApiFakeHarness.SeisanUrl + "api/v1/fileGenerate/301/result")));

            //ZIP もそのまま
            var zip = new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x00, 0xFF };
            h.Http.Bytes(zip, "application/octet-stream", "shiwake.zip");
            Assert.That((await seisan.GetGeneratedFileAsync("301")).Content, Is.EqualTo(zip));

            //出力が無い・メンテナンス中・JSON・HTML はファイルにしない
            h.Http.Json(Error(400, "200", "対象データが存在しません。"), HttpStatusCode.BadRequest);
            Assert.That((await seisan.GetGeneratedFileAsync("302")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.NotFound));
            h.Http.Bytes(Encoding.ASCII.GetBytes(MaintenancePage), "text/html");
            Assert.That((await seisan.GetGeneratedFileAsync("301")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.ServiceUnavailable));
            h.Http.Bytes(Encoding.ASCII.GetBytes("Status: 503 Maintenance mode\n<html></html>"), "application/octet-stream");
            Assert.That((await seisan.GetGeneratedFileAsync("301")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.ServiceUnavailable));
            h.Http.Json(Success("\"note\":\"x\""));
            var json = await seisan.GetGeneratedFileAsync("301");
            Assert.That((json.Status, json.Content), Is.EqualTo((RakuRakuRequestStatus.Failed, (byte[]?)null)));
            h.Http.Respond(HttpStatusCode.OK, "<html></html>", "text/html");
            Assert.That((await seisan.GetGeneratedFileAsync("301")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.ServiceUnavailable));

            Assert.That((await seisan.GetGeneratedFileAsync("30a")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(7));
        }

        [Test]
        public async Task 自動出力のファイルの本文がstatusを持つJSONならContentTypeによらずファイルにしない()
        {
            var h = new ApiFakeHarness();
            var seisan = h.Seisan();
            var error = Encoding.UTF8.GetBytes(Error(400, "200", "対象データが存在しません。"));

            //application/octet-stream でエラーの JSON
            h.Http.Bytes(error, "application/octet-stream", "shiwake.csv");
            var octet = await seisan.GetGeneratedFileAsync("301");
            Assert.That((octet.Status, octet.ErrorKind, octet.Content), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.NotFound, (byte[]?)null)));

            //Content-Type なしでエラーの JSON (先頭の BOM・空白も飛ばして見る)
            h.Http.Respond(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("\r\n " + Error(400, "100", "入力エラー"))).ToArray()),
            });
            var none = await seisan.GetGeneratedFileAsync("301");
            Assert.That((none.Status, none.ErrorKind, none.Content), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest, (byte[]?)null)));

            //status が error でない JSON もファイルでない (想定外の応答)
            h.Http.Bytes(Encoding.UTF8.GetBytes(Success("\"note\":\"x\"")), "application/octet-stream");
            var success = await seisan.GetGeneratedFileAsync("301");
            Assert.That((success.Status, success.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.Unknown)));

            //status を持たない JSON はファイルとしてそのまま返す
            var file = Encoding.UTF8.GetBytes("{\"伝票番号\":1}");
            h.Http.Bytes(file, "application/octet-stream", "shiwake.json");
            var json = await seisan.GetGeneratedFileAsync("301");
            Assert.That(json.Status, Is.EqualTo(RakuRakuRequestStatus.Succeeded));
            Assert.That(json.Content, Is.EqualTo(file));
        }

        // ---------------------------------------------------------------- モック

        [Test]
        public async Task モックで予約し照会で一部失敗を知る()
        {
            await using var h = await ApiMockHarness.StartAsync();
            var seisan = h.SeisanOperations();
            var csv = RakuRakuCsv.ToMs932(new[]
            {
                new[] { "コード", "名前" },
                new[] { "P003", "架空案件C" },
                new[] { "", "コードの無い行" },
                new[] { "P001", "更新しない" },
            });
            var reserve = await seisan.ReserveMasterImportAsync(new SeisanMasterImportRequest { MasterType = SeisanMasterType.Project, FileName = "projects.csv", Content = csv });
            Assert.That(reserve.Status, Is.EqualTo(RakuRakuRequestStatus.Succeeded), reserve.Message);
            Assert.That(reserve.ProcessId, Is.EqualTo("000101"));

            var waiting = await seisan.GetMasterImportStatusAsync(reserve.ProcessId!, 3);
            Assert.That((waiting.State, waiting.Outcome), Is.EqualTo(((SeisanImportState?)SeisanImportState.Waiting, (RakuRakuImportOutcome?)RakuRakuImportOutcome.InProgress)));
            var done = await seisan.GetMasterImportStatusAsync(reserve.ProcessId!, 3);
            Assert.That((done.State, done.SuccessCount, done.FailureCount, done.Outcome),
                Is.EqualTo(((SeisanImportState?)SeisanImportState.Completed, (int?)2, (int?)1, (RakuRakuImportOutcome?)RakuRakuImportOutcome.PartiallySucceeded)));
            //重複は飛ばした (既定)
            Assert.That(h.Seisan.Masters[4]["P001"][1], Is.EqualTo("架空案件A"));
            Assert.That(h.Seisan.Masters[4]["P003"][1], Is.EqualTo("架空案件C"));

            //モックが受け取った要求: トークン・部の名前・CSV のバイト列
            var request = h.Seisan.RequestsTo("csvimport").First();
            Assert.That((request.Method, request.Token), Is.EqualTo(("POST", MockRakuRakuSeisan.ApiToken)));
            Assert.That(h.Seisan.ImportProcesses["000101"].Content, Is.EqualTo(csv));
        }

        [Test]
        public async Task モックで全部取り込めたことと強制終了を知る()
        {
            await using var h = await ApiMockHarness.StartAsync();
            var seisan = h.SeisanOperations();
            var csv = RakuRakuCsv.ToMs932(new[] { new[] { "コード", "名前" }, new[] { "P001", "架空案件A 改" } });
            var update = await seisan.ReserveMasterImportAsync(new SeisanMasterImportRequest
            {
                MasterType = SeisanMasterType.Project, OnDuplicate = SeisanDuplicateAction.Update, FileName = "p.csv", Content = csv,
            });
            await seisan.GetMasterImportStatusAsync(update.ProcessId!);
            var done = await seisan.GetMasterImportStatusAsync(update.ProcessId!, 1);
            Assert.That(done.Outcome, Is.EqualTo(RakuRakuImportOutcome.Succeeded), done.Message);
            Assert.That(h.Seisan.Masters[4]["P001"][1], Is.EqualTo("架空案件A 改"));

            var aborted = await seisan.ReserveMasterImportAsync(new SeisanMasterImportRequest { MasterType = SeisanMasterType.Project, FileName = "p.csv", Content = csv });
            h.Seisan.ForceTerminate(aborted.ProcessId!);
            var status = await seisan.GetMasterImportStatusAsync(aborted.ProcessId!);
            Assert.That((status.State, status.IsFinished, status.Outcome),
                Is.EqualTo(((SeisanImportState?)SeisanImportState.Aborted, true, (RakuRakuImportOutcome?)RakuRakuImportOutcome.NeedsReview)));
        }

        [Test]
        public async Task モックで自動出力のファイルを取る()
        {
            await using var h = await ApiMockHarness.StartAsync();
            var seisan = h.SeisanOperations();
            var file = await seisan.GetGeneratedFileAsync(MockRakuRakuSeisan.JournalFileGenerateId);
            Assert.That(file.Status, Is.EqualTo(RakuRakuRequestStatus.Succeeded), file.Message);
            Assert.That(file.FileName, Is.EqualTo("shiwake_date_20260401_020000000.csv"));
            Assert.That(ApiTestUtil.FromMs932(file.Content!), Does.Contain("架空の出張"));
            Assert.That((await seisan.GetGeneratedFileAsync(MockRakuRakuSeisan.EmptyFileGenerateId)).ErrorKind, Is.EqualTo(RakuRakuErrorKind.NotFound));

            h.Seisan.FailNext(new MockApiFault(MockApiFaultKind.Maintenance));
            Assert.That((await seisan.GetGeneratedFileAsync(MockRakuRakuSeisan.JournalFileGenerateId)).ErrorKind, Is.EqualTo(RakuRakuErrorKind.ServiceUnavailable));
        }

        [Test]
        public async Task モックで失敗と結果不明を分ける()
        {
            await using var h = await ApiMockHarness.StartAsync();
            var seisan = h.SeisanOperations();
            var request = new SeisanMasterImportRequest { MasterType = SeisanMasterType.Project, FileName = "p.csv", Content = ProjectCsv() };

            //メンテナンス中は予約されない
            h.Seisan.FailNext(new MockApiFault(MockApiFaultKind.Maintenance));
            var maintenance = await seisan.ReserveMasterImportAsync(request);
            Assert.That((maintenance.Status, maintenance.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.ServiceUnavailable)));
            Assert.That(h.Seisan.ImportProcesses, Is.Empty);

            //予約した後で切れたら結果不明 (送り直さない)
            h.Seisan.FailNext(new MockApiFault(MockApiFaultKind.AbortAfterProcessing));
            var unknown = await seisan.ReserveMasterImportAsync(request);
            Assert.That(unknown.Status, Is.EqualTo(RakuRakuRequestStatus.Unknown));
            Assert.That(h.Seisan.ImportProcesses, Has.Count.EqualTo(1));
            Assert.That(h.Seisan.RequestsTo("csvimport"), Has.Count.EqualTo(2));

            //モックの上限を超えるファイルは 413
            h.Seisan.MaxFileBytes = 10;
            var tooLarge = await seisan.ReserveMasterImportAsync(request);
            Assert.That((tooLarge.Status, tooLarge.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest)));

            //トークンの誤り
            var wrong = await h.SeisanOperations("wrong-token").GetMasterImportStatusAsync("000101");
            Assert.That(wrong.ErrorKind, Is.EqualTo(RakuRakuErrorKind.Authentication));
            Assert.That(wrong.Message, Does.Not.Contain("wrong-token").And.Not.Contain("localhost"));
        }
    }
}
