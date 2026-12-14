using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using RakuRaku.Mock;
using System.Net;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>
    /// 楽楽電子保存の操作 (DenshiHozonOperations): 偽の HTTP で要求の形・送る前の確かめ (要求の全体 4 MB)・400 の messages (文字・配列)・照会の期限切れ・結果不明、
    /// モックで 登録 → 状態 (処理中・登録済み・タイムスタンプ失敗・項目の誤り・期限切れ)・メンテナンス中の保留・直列に送ること。
    /// </summary>
    [SetUICulture("en-US")]
    [NonParallelizable]
    public class DenshiHozonOperationsTest
    {
        static readonly byte[] Pdf = { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37, 0x0A, 0x25, 0xE2, 0xE3 };

        static DenshiHozonDocument Report(byte[]? content = null, string fileName = "請求書.pdf") => new()
        {
            FileName = fileName,
            Content = content ?? Pdf,
            ReceivedDate = new DateOnly(2026, 3, 1),
            CounterpartyName = "架空商事",
            TransactionDocCategory = DenshiHozonTransactionDocCategory.Received,
            SaveCategory = DenshiHozonSaveCategory.Electronic,
            TransactionDate = new DateOnly(2026, 2, 28),
            Amount = 11000m,
            Currency = "JPY",
            SlipNumber = "DEMO-000031",
        };

        static DenshiHozonDocument PreReport() => new()
        {
            FileName = "scan.png",
            Content = Pdf,
            TransactionDocCategory = DenshiHozonTransactionDocCategory.None,
            SaveCategory = DenshiHozonSaveCategory.Scanned,
        };

        // ---------------------------------------------------------------- 偽の HTTP

        [Test]
        public async Task 帳票登録はmultipartのfileとjsonで送りfile_idを返す()
        {
            var h = new ApiFakeHarness();
            h.Http.Json("{\"file_id\":\"1a2b3c4d-5e6f-4abc-9def-1234567890ab\"}");
            var document = Report();
            var withCustom = new DenshiHozonDocument
            {
                FileName = document.FileName, Content = document.Content, ReceivedDate = document.ReceivedDate, CounterpartyName = document.CounterpartyName,
                TransactionDocCategory = DenshiHozonTransactionDocCategory.Issued, SaveCategory = document.SaveCategory, Amount = -1234.5m, Label = "経理",
                InvoiceRegistrationNumber = "T1234567890123", Memo = "", CustomFields = new[] { new DenshiHozonCustomField { Name = "部門コード", Value = "0001" } },
            };
            h.Http.Json("{\"file_id\":\"2\"}");
            var operations = h.DenshiHozon();
            var result = await operations.RegisterReportAsync(document);
            Assert.That((result.Status, result.FileId), Is.EqualTo((RakuRakuRequestStatus.Succeeded, "1a2b3c4d-5e6f-4abc-9def-1234567890ab")));
            await operations.RegisterReportAsync(withCustom);

            var sent = h.Http.Sent[0];
            Assert.That((sent.Method, sent.Uri.AbsoluteUri), Is.EqualTo((HttpMethod.Post, ApiFakeHarness.DenshiHozonUrl + "v1/files/reports")));
            Assert.That(sent.Header("X-WB-apitoken"), Is.EqualTo(ApiFakeHarness.Token));
            Assert.That(sent.Header("X-RS-apitoken") ?? sent.Header("X-SK-apitoken") ?? sent.Header("X-HD-apitoken"), Is.Null);
            var parts = sent.Parts();
            Assert.That(parts.Select(e => e.Name), Is.EqualTo(new[] { "file", "json" }));
            Assert.That((parts[0].FileName, parts[0].ContentType, parts[0].Content), Is.EqualTo(("請求書.pdf", "application/octet-stream", Pdf)));
            Assert.That(parts[1].ContentType, Is.EqualTo("application/json"));
            Assert.That(parts[1].Text, Is.EqualTo("{\"received_date\":\"2026-03-01\",\"counterparty_name\":\"架空商事\",\"transaction_date\":\"2026-02-28\",\"amount\":\"11000\"," +
                "\"currency\":\"JPY\",\"transaction_doc_category\":\"Received\",\"save_category\":\"electronic\",\"slip_number\":\"DEMO-000031\"}"));
            Assert.That(h.Http.Sent[1].Part("json").Text, Is.EqualTo("{\"received_date\":\"2026-03-01\",\"counterparty_name\":\"架空商事\",\"amount\":\"-1234.5\"," +
                "\"invoice_registration_number\":\"T1234567890123\",\"transaction_doc_category\":\"issued\",\"save_category\":\"electronic\",\"label\":\"経理\"," +
                "\"custom_fields\":[{\"name\":\"部門コード\",\"value\":\"0001\"}]}"));
        }

        [Test]
        public async Task 外部取込は受領日と取引先名が無くても送る()
        {
            var h = new ApiFakeHarness();
            h.Http.Json("{\"file_id\":\"3\"}");
            var result = await h.DenshiHozon().RegisterPreReportAsync(PreReport());
            Assert.That((result.Status, result.FileId), Is.EqualTo((RakuRakuRequestStatus.Succeeded, "3")));
            var sent = h.Http.Sent.Single();
            Assert.That(sent.Uri.AbsoluteUri, Is.EqualTo(ApiFakeHarness.DenshiHozonUrl + "v1/files/pre-reports"));
            Assert.That(sent.Part("json").Text, Is.EqualTo("{\"transaction_doc_category\":\"none\",\"save_category\":\"scanned\"}"));
            //帳票登録では必須
            var report = await h.DenshiHozon().RegisterReportAsync(PreReport());
            Assert.That(report.ErrorKind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
        }

        [Test]
        public async Task 送る前の確かめで断り何も送らない()
        {
            var h = new ApiFakeHarness();
            var operations = h.DenshiHozon();
            DenshiHozonDocument With(Func<DenshiHozonDocument, DenshiHozonDocument> edit) => edit(Report());
            var tooLarge = new byte[4_000_000];
            var documents = new[]
            {
                Report(tooLarge),
                Report(Array.Empty<byte>()),
                Report(fileName: "invoice.exe"),
                Report(fileName: "a/invoice.pdf"),
                Report(fileName: new string('a', 197) + ".pdf"),
                With(e => new DenshiHozonDocument { FileName = e.FileName, Content = e.Content, ReceivedDate = e.ReceivedDate, TransactionDocCategory = e.TransactionDocCategory, SaveCategory = e.SaveCategory }),
                With(e => new DenshiHozonDocument { FileName = e.FileName, Content = e.Content, CounterpartyName = "架空", TransactionDocCategory = e.TransactionDocCategory, SaveCategory = e.SaveCategory }),
                With(e => new DenshiHozonDocument { FileName = e.FileName, Content = e.Content, ReceivedDate = new DateOnly(2019, 12, 31), CounterpartyName = "架空", TransactionDocCategory = e.TransactionDocCategory, SaveCategory = e.SaveCategory }),
                With(e => new DenshiHozonDocument { FileName = e.FileName, Content = e.Content, ReceivedDate = e.ReceivedDate, CounterpartyName = "架空", TransactionDate = new DateOnly(2100, 1, 1), TransactionDocCategory = e.TransactionDocCategory, SaveCategory = e.SaveCategory }),
                With(e => new DenshiHozonDocument { FileName = e.FileName, Content = e.Content, ReceivedDate = e.ReceivedDate, CounterpartyName = "架空", Amount = 1.1234567m, TransactionDocCategory = e.TransactionDocCategory, SaveCategory = e.SaveCategory }),
                With(e => new DenshiHozonDocument { FileName = e.FileName, Content = e.Content, ReceivedDate = e.ReceivedDate, CounterpartyName = "架空", Amount = 12345678901234m, TransactionDocCategory = e.TransactionDocCategory, SaveCategory = e.SaveCategory }),
                With(e => new DenshiHozonDocument { FileName = e.FileName, Content = e.Content, ReceivedDate = e.ReceivedDate, CounterpartyName = "架空", Currency = "XYZ", TransactionDocCategory = e.TransactionDocCategory, SaveCategory = e.SaveCategory }),
                With(e => new DenshiHozonDocument { FileName = e.FileName, Content = e.Content, ReceivedDate = e.ReceivedDate, CounterpartyName = "架空", InvoiceRegistrationNumber = "1234567890123", TransactionDocCategory = e.TransactionDocCategory, SaveCategory = e.SaveCategory }),
                With(e => new DenshiHozonDocument { FileName = e.FileName, Content = e.Content, ReceivedDate = e.ReceivedDate, CounterpartyName = "架空", TransactionDocCategory = (DenshiHozonTransactionDocCategory)9, SaveCategory = e.SaveCategory }),
                With(e => new DenshiHozonDocument
                {
                    FileName = e.FileName, Content = e.Content, ReceivedDate = e.ReceivedDate, CounterpartyName = "架空", TransactionDocCategory = e.TransactionDocCategory, SaveCategory = e.SaveCategory,
                    CustomFields = Enumerable.Range(0, 11).Select(i => new DenshiHozonCustomField { Name = "項目" + i, Value = "v" }).ToArray(),
                }),
            };
            foreach (var document in documents)
            {
                var result = await operations.RegisterReportAsync(document);
                Assert.That((result.Status, result.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest)), result.Message);
            }
            Assert.That(h.Http.Sent, Is.Empty);

            //要求の全体で確かめる: ファイルだけなら 4 MB 未満でも、項目と multipart の見出しを足して超えれば送らない
            var almost = new byte[4_000_000 - 200];
            var large = await operations.RegisterReportAsync(Report(almost));
            Assert.That((large.ErrorKind, large.Message.Contains("4 MB")), Is.EqualTo(((RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest, true)));
            //200 文字のファイル名・負の金額・小数 6 桁・整数 13 桁は通る
            h.Http.Json("{\"file_id\":\"4\"}");
            var ok = await operations.RegisterReportAsync(With(e => new DenshiHozonDocument
            {
                FileName = new string('a', 196) + ".pdf", Content = e.Content, ReceivedDate = e.ReceivedDate, CounterpartyName = "架空", Amount = -1234567890123.123456m,
                TransactionDocCategory = e.TransactionDocCategory, SaveCategory = e.SaveCategory,
            }));
            Assert.That(ok.Status, Is.EqualTo(RakuRakuRequestStatus.Succeeded), ok.Message);
            Assert.That(JsonNode.Parse(h.Http.Sent.Single().Part("json").Text)!["amount"]!.GetValue<string>(), Is.EqualTo("-1234567890123.123456"));
        }

        [Test]
        public async Task 登録の失敗と結果不明を分けmessagesは文字でも配列でも読む()
        {
            var h = new ApiFakeHarness();
            var operations = h.DenshiHozon();
            h.Http.Json("{\"messages\":[\"label does not exist\",\"received date is required\"]}", HttpStatusCode.BadRequest);
            h.Http.Json("{\"messages\":\"counterparty name is required\"}", HttpStatusCode.BadRequest);
            var array = await operations.RegisterReportAsync(Report());
            var text = await operations.RegisterReportAsync(Report());
            Assert.That((array.Status, array.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest)));
            Assert.That(array.ServiceMessages, Is.EqualTo(new[] { "label does not exist", "received date is required" }));
            Assert.That(text.ServiceMessages, Is.EqualTo(new[] { "counterparty name is required" }));
            //メッセージ (送った値が入り得る) は文言に入れない
            Assert.That(array.Message, Does.Not.Contain("label").And.Contain("HTTP 400"));

            //401 (トークンが無い)・403 (トークンが無効) は認証・413 は要求の誤り
            h.Http.Json("{}", HttpStatusCode.Unauthorized).Json("{}", HttpStatusCode.Forbidden).Json("{}", HttpStatusCode.RequestEntityTooLarge);
            Assert.That((await operations.RegisterReportAsync(Report())).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Authentication));
            Assert.That((await operations.RegisterReportAsync(Report())).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Authentication));
            Assert.That((await operations.RegisterReportAsync(Report())).ErrorKind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));

            //送った後の切断・5xx・ID の無い成功・読めない本文は結果不明 (送り直さない)
            h.Http.Throw(new HttpRequestException("closed"));
            h.Http.Respond(HttpStatusCode.BadGateway, "{}");
            h.Http.Json("{\"status\":\"ok\"}");
            h.Http.Json("{\"file_id\":\"a/b\"}");
            h.Http.Respond(HttpStatusCode.OK, "<html></html>", "text/html");
            for (var i = 0; i < 5; i++)
            {
                var unknown = await operations.RegisterReportAsync(Report());
                Assert.That((unknown.Status, unknown.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Unknown, (RakuRakuErrorKind?)RakuRakuErrorKind.WriteResultUnknown)), unknown.Message);
            }
            Assert.That(h.Http.Sent, Has.Count.EqualTo(10));
            Assert.That(h.RetryDelays, Is.Empty);
        }

        [Test]
        public async Task 状態の照会は処理状況と期限切れを読む()
        {
            var h = new ApiFakeHarness();
            var operations = h.DenshiHozon();
            foreach (var status in new[] { "processing", "processed", "timestamp_failed", "metadata_failed", "system_error" })
                h.Http.Json($"{{\"status\":\"{status}\"}}");
            h.Http.Json("{\"status\":\"expired_or_not_found\"}", HttpStatusCode.BadRequest);
            var expected = new[]
            {
                DenshiHozonFileStatus.Processing, DenshiHozonFileStatus.Processed, DenshiHozonFileStatus.TimestampFailed, DenshiHozonFileStatus.MetadataFailed,
                DenshiHozonFileStatus.SystemError, DenshiHozonFileStatus.ExpiredOrNotFound,
            };
            foreach (var status in expected)
            {
                var result = await operations.GetStatusAsync("1a2b3c4d-5e6f-4abc-9def-1234567890ab");
                Assert.That((result.Status, result.FileStatus, result.IsFinished), Is.EqualTo((RakuRakuRequestStatus.Succeeded, (DenshiHozonFileStatus?)status, status != DenshiHozonFileStatus.Processing)));
            }
            Assert.That(h.Http.Sent.Select(e => (e.Method, e.Uri.AbsoluteUri)).Distinct(),
                Is.EqualTo(new[] { (HttpMethod.Get, ApiFakeHarness.DenshiHozonUrl + "v1/files/1a2b3c4d-5e6f-4abc-9def-1234567890ab/status") }));

            //ほかの 400・知らない状態・読めない本文は成功にしない
            h.Http.Json("{\"messages\":\"invalid\"}", HttpStatusCode.BadRequest);
            h.Http.Json("{\"status\":\"done\"}");
            h.Http.Json("[]");
            Assert.That((await operations.GetStatusAsync("1")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
            Assert.That((await operations.GetStatusAsync("1")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Unknown));
            Assert.That((await operations.GetStatusAsync("1")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Unknown));

            //混み合いはやり直す
            h.Http.Respond(HttpStatusCode.BadGateway, "{}").Json("{\"status\":\"processed\"}");
            Assert.That((await operations.GetStatusAsync("1")).FileStatus, Is.EqualTo(DenshiHozonFileStatus.Processed));
            Assert.That(h.RetryDelays, Has.Count.EqualTo(1));

            //ID の確かめ
            Assert.That((await operations.GetStatusAsync("../x")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
            Assert.That((await operations.GetStatusAsync("a?b")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(11));
        }

        // ---------------------------------------------------------------- モック

        [Test]
        public async Task モックで帳票を登録し状態を追う()
        {
            await using var h = await ApiMockHarness.StartAsync();
            var operations = h.DenshiHozonOperations();
            var report = await operations.RegisterReportAsync(Report());
            Assert.That(report.Status, Is.EqualTo(RakuRakuRequestStatus.Succeeded), report.Message + string.Join(" / ", report.ServiceMessages));
            Assert.That((await operations.GetStatusAsync(report.FileId!)).FileStatus, Is.EqualTo(DenshiHozonFileStatus.Processing));
            Assert.That((await operations.GetStatusAsync(report.FileId!)).FileStatus, Is.EqualTo(DenshiHozonFileStatus.Processed));
            var stored = h.DenshiHozon.Files[report.FileId!];
            Assert.That((stored.Kind, stored.FileName, stored.Content), Is.EqualTo(("reports", "請求書.pdf", Pdf)));
            Assert.That(stored.Json["transaction_doc_category"]!.GetValue<string>(), Is.EqualTo("Received"));

            var pre = await operations.RegisterPreReportAsync(PreReport());
            h.DenshiHozon.Files[pre.FileId!].FinalStatus = "timestamp_failed";
            await operations.GetStatusAsync(pre.FileId!);
            Assert.That((await operations.GetStatusAsync(pre.FileId!)).FileStatus, Is.EqualTo(DenshiHozonFileStatus.TimestampFailed));
            Assert.That(h.DenshiHozon.Files[pre.FileId!].Kind, Is.EqualTo("pre-reports"));

            //照会の期限切れ
            h.DenshiHozon.Expire(report.FileId!);
            Assert.That((await operations.GetStatusAsync(report.FileId!)).FileStatus, Is.EqualTo(DenshiHozonFileStatus.ExpiredOrNotFound));
            Assert.That(h.DenshiHozon.Requests.Select(e => e.Token).Distinct(), Is.EqualTo(new[] { MockRakuRakuDenshiHozon.ApiToken }));
        }

        [Test]
        public async Task モックでメンテナンス中は処理中のままになる()
        {
            await using var h = await ApiMockHarness.StartAsync();
            var operations = h.DenshiHozonOperations();
            h.DenshiHozon.Maintenance = true;
            var report = await operations.RegisterReportAsync(Report());
            Assert.That(report.Status, Is.EqualTo(RakuRakuRequestStatus.Succeeded));
            for (var i = 0; i < 3; i++) Assert.That((await operations.GetStatusAsync(report.FileId!)).FileStatus, Is.EqualTo(DenshiHozonFileStatus.Processing));
            h.DenshiHozon.Maintenance = false;
            Assert.That((await operations.GetStatusAsync(report.FileId!)).FileStatus, Is.EqualTo(DenshiHozonFileStatus.Processed));
        }

        [Test]
        public async Task モックで入力の誤りと結果不明を分ける()
        {
            await using var h = await ApiMockHarness.StartAsync();
            var operations = h.DenshiHozonOperations();
            var unknownLabel = new DenshiHozonDocument
            {
                FileName = "請求書.pdf", Content = Pdf, ReceivedDate = new DateOnly(2026, 3, 1), CounterpartyName = "架空商事",
                TransactionDocCategory = DenshiHozonTransactionDocCategory.Issued, SaveCategory = DenshiHozonSaveCategory.Electronic, Label = "無いラベル",
            };
            var invalid = await operations.RegisterReportAsync(unknownLabel);
            Assert.That((invalid.ErrorKind, invalid.ServiceMessages), Is.EqualTo(((RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest, new[] { "label does not exist" })));
            h.DenshiHozon.MessagesAsString = true;
            var futureDate = new DenshiHozonDocument
            {
                FileName = "請求書.pdf", Content = Pdf, ReceivedDate = new DateOnly(2026, 4, 2), CounterpartyName = "架空商事",
                TransactionDocCategory = DenshiHozonTransactionDocCategory.Issued, SaveCategory = DenshiHozonSaveCategory.Electronic,
            };
            Assert.That((await operations.RegisterReportAsync(futureDate)).ServiceMessages, Is.EqualTo(new[] { "received date is out of range" }));
            Assert.That(h.DenshiHozon.Files, Is.Empty);

            //受け付けた後で切れたら結果不明 (送り直さない)
            h.DenshiHozon.FailNext(new MockApiFault(MockApiFaultKind.AbortAfterProcessing));
            var unknown = await operations.RegisterReportAsync(Report());
            Assert.That(unknown.Status, Is.EqualTo(RakuRakuRequestStatus.Unknown));
            Assert.That(h.DenshiHozon.Files, Has.Count.EqualTo(1));
            Assert.That(h.DenshiHozon.RequestsTo("reports"), Has.Count.EqualTo(3));

            //モックの上限を超える要求は 413
            h.DenshiHozon.MaxRequestBytes = 100;
            Assert.That((await operations.RegisterReportAsync(Report())).ErrorKind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));

            //トークンの誤りは 403 (認証)
            var wrong = await h.DenshiHozonOperations("wrong-token").GetStatusAsync("1");
            Assert.That(wrong.ErrorKind, Is.EqualTo(RakuRakuErrorKind.Authentication));
        }

        [Test]
        public async Task 同じテナントへの要求は直列に送る()
        {
            await using var h = await ApiMockHarness.StartAsync();
            var operations = h.DenshiHozonOperations();
            var report = await operations.RegisterReportAsync(Report());
            h.DenshiHozon.ProcessingDelay = TimeSpan.FromMilliseconds(150);
            //別のインスタンスでも同じ Url とトークンなら順番を共有する
            var other = h.DenshiHozonOperations();
            await Task.WhenAll(
                operations.GetStatusAsync(report.FileId!), other.GetStatusAsync(report.FileId!), operations.RegisterPreReportAsync(PreReport()), other.GetStatusAsync(report.FileId!));
            Assert.That(h.DenshiHozon.MaxInFlight, Is.EqualTo(1));
            Assert.That(h.DenshiHozon.Requests, Has.Count.EqualTo(5));

            //楽楽精算は直列にしない (確かめ方が同時の要求を見分けられること)
            h.Seisan.ProcessingDelay = TimeSpan.FromMilliseconds(300);
            var seisan = h.SeisanOperations();
            await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => seisan.GetGeneratedFileAsync(MockRakuRakuSeisan.JournalFileGenerateId)));
            Assert.That(h.Seisan.MaxInFlight, Is.GreaterThan(1));
        }
    }
}
