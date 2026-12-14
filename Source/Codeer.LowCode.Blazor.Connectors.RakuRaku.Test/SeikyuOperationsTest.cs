using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using RakuRaku.Mock;
using System.Net;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>
    /// 楽楽請求の操作 (SeikyuOperations): 偽の HTTP で要求の形・送る前の確かめ (汎用マスタは送らない)・エラーの分け方・結果不明・やり直しの有無、
    /// モックで 取込 → 照会 (準備中・取込中・成功・一部失敗・失敗) の流れ。
    /// </summary>
    [SetUICulture("en-US")]
    [NonParallelizable]
    public class SeikyuOperationsTest
    {
        static byte[] PartnerCsv() => RakuRakuCsv.ToMs932(new[]
        {
            new[] { "取引先コード", "取引先名" },
            new[] { "C100", "架空工業" },
            new[] { "C101", "見本商会" },
        });

        static SeikyuMasterImportRequest Partners(byte[]? content = null, SeikyuMasterType master = SeikyuMasterType.BusinessPartner, bool sendPasswordMail = false)
            => new() { MasterType = master, SkipFirstLine = true, SendPasswordMail = sendPasswordMail, FileName = "partners.csv", Content = content ?? PartnerCsv() };

        // ---------------------------------------------------------------- 偽の HTTP

        [Test]
        public async Task 取込はmultipartのdataとfileで送り数のIDを返す()
        {
            var h = new ApiFakeHarness();
            h.Http.Json("{\"masterImportJobId\": 12}").Json("{\"masterImportJobId\": \"13\"}");
            var seikyu = h.Seikyu();
            var result = await seikyu.ReserveMasterImportAsync(Partners());
            Assert.That((result.Status, result.MasterImportJobId), Is.EqualTo((RakuRakuRequestStatus.Succeeded, (long?)12)));
            var employee = await seikyu.ReserveMasterImportAsync(Partners(master: SeikyuMasterType.Employee));
            Assert.That(employee.MasterImportJobId, Is.EqualTo(13));

            var sent = h.Http.Sent[0];
            Assert.That((sent.Method, sent.Uri.AbsoluteUri), Is.EqualTo((HttpMethod.Post, ApiFakeHarness.SeikyuUrl + "api/v1/masters/import")));
            Assert.That(sent.Header("X-SK-apitoken"), Is.EqualTo(ApiFakeHarness.Token));
            Assert.That(sent.Header("X-RS-apitoken") ?? sent.Header("X-WB-apitoken") ?? sent.Header("X-HD-apitoken"), Is.Null);
            var parts = sent.Parts();
            Assert.That(parts.Select(e => e.Name), Is.EqualTo(new[] { "data", "file" }));
            Assert.That((parts[0].ContentType, parts[0].Text), Is.EqualTo(("application/json", "{\"type\":1,\"isSkippedFirstLine\":true}")));
            Assert.That((parts[1].ContentType, parts[1].FileName), Is.EqualTo(("text/csv", "partners.csv")));
            Assert.That(parts[1].Content, Is.EqualTo(PartnerCsv()));
            //社員はパスワードのメールの指定を必ず送る
            Assert.That(h.Http.Sent[1].Part("data").Text, Is.EqualTo("{\"type\":2,\"isSkippedFirstLine\":true,\"isSendPasswordMail\":false}"));
        }

        [Test]
        public async Task 送る前の確かめで断り汎用マスタは送らない()
        {
            var h = new ApiFakeHarness();
            var seikyu = h.Seikyu();
            var generic = await seikyu.ReserveMasterImportAsync(Partners(master: SeikyuMasterType.GenericMaster));
            Assert.That((generic.Status, generic.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.NotSupported)));
            var tooLarge = new byte[10_000_001];
            Array.Fill(tooLarge, (byte)'a');
            foreach (var request in new[]
            {
                Partners(tooLarge),
                Partners(new byte[] { 0x82 }),
                Partners(master: (SeikyuMasterType)10),
                Partners(sendPasswordMail: true),
                new SeikyuMasterImportRequest { MasterType = SeikyuMasterType.Project, SkipFirstLine = false, FileName = "p.xlsx", Content = PartnerCsv() },
            })
            {
                var result = await seikyu.ReserveMasterImportAsync(request);
                Assert.That(result.ErrorKind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest), result.Message);
            }
            Assert.That(h.Http.Sent, Is.Empty);

            //10 MB ちょうどは通る (MS932 として読める中身)
            var limit = new byte[10_000_000];
            Array.Fill(limit, (byte)'a');
            h.Http.Json("{\"masterImportJobId\": 1}");
            Assert.That((await seikyu.ReserveMasterImportAsync(Partners(limit))).Status, Is.EqualTo(RakuRakuRequestStatus.Succeeded));
        }

        [Test]
        public async Task 取込の失敗と結果不明を分ける()
        {
            var h = new ApiFakeHarness();
            var seikyu = h.Seikyu();

            h.Http.Json("{\"errors\":[{\"name\":\"type\",\"msg\":\"架空の入力エラー\"}]}", HttpStatusCode.BadRequest);
            var invalid = await seikyu.ReserveMasterImportAsync(Partners());
            Assert.That((invalid.Status, invalid.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.InvalidRequest)));
            Assert.That(invalid.ServiceMessages, Is.EqualTo(new[] { "type: 架空の入力エラー" }));
            Assert.That(invalid.Message, Does.Not.Contain("架空"));

            h.Http.Json("{\"code\":\"FORBIDDEN_POLICY\"}", HttpStatusCode.Forbidden);
            var forbidden = await seikyu.ReserveMasterImportAsync(Partners());
            Assert.That((forbidden.ErrorKind, forbidden.Message.Contains("code FORBIDDEN_POLICY")), Is.EqualTo(((RakuRakuErrorKind?)RakuRakuErrorKind.Forbidden, true)));
            h.Http.Json("{}", HttpStatusCode.Unauthorized);
            Assert.That((await seikyu.ReserveMasterImportAsync(Partners())).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Authentication));
            h.Http.Json("{}", HttpStatusCode.Conflict);
            Assert.That((await seikyu.ReserveMasterImportAsync(Partners())).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Conflict));

            //503 (メンテナンス中も含む)・送った後の切断・ID の無い成功・読めない本文は結果不明 (送り直さない)
            h.Http.Respond(HttpStatusCode.ServiceUnavailable, "<html></html>", "text/html", retryAfterSeconds: 1);
            h.Http.Throw(new HttpRequestException("closed"));
            h.Http.Json("{\"masterImportJobId\": 0}");
            h.Http.Json("{\"masterImportJobId\": \"abc\"}");
            h.Http.Respond(HttpStatusCode.OK, "<html></html>", "text/html");
            for (var i = 0; i < 5; i++)
            {
                var unknown = await seikyu.ReserveMasterImportAsync(Partners());
                Assert.That((unknown.Status, unknown.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Unknown, (RakuRakuErrorKind?)RakuRakuErrorKind.WriteResultUnknown)), unknown.Message);
            }
            Assert.That(h.Http.Sent, Has.Count.EqualTo(9));
            Assert.That(h.RetryDelays, Is.Empty);
        }

        [Test]
        public async Task 状況の照会は状態と件数を読み結末を決める()
        {
            var h = new ApiFakeHarness();
            var seikyu = h.Seikyu();
            h.Http.Json("{\"type\":1,\"methodType\":2,\"status\":1}");
            h.Http.Json("{\"type\":1,\"methodType\":2,\"status\":2,\"startedAt\":\"2026-04-01T09:00:00\"}");
            h.Http.Json("{\"type\":1,\"methodType\":2,\"status\":3,\"startedAt\":\"2026-04-01T09:00:00\",\"finishedAt\":\"2026-04-01T09:00:05\",\"successCount\":2,\"errorCount\":0}");
            h.Http.Json("{\"status\":3,\"successCount\":2,\"errorCount\":1}");
            h.Http.Json("{\"status\":4,\"successCount\":0,\"errorCount\":3}");
            h.Http.Json("{\"status\":4,\"successCount\":1,\"errorCount\":2}");
            h.Http.Json("{\"status\":3}");

            Assert.That((await seikyu.GetMasterImportStatusAsync(12)).State, Is.EqualTo(SeikyuImportState.Preparing));
            var importing = await seikyu.GetMasterImportStatusAsync(12);
            Assert.That((importing.State, importing.StartedAt, importing.Outcome, importing.IsFinished),
                Is.EqualTo(((SeikyuImportState?)SeikyuImportState.Importing, "2026-04-01T09:00:00", (RakuRakuImportOutcome?)RakuRakuImportOutcome.InProgress, false)));
            var done = await seikyu.GetMasterImportStatusAsync(12, 2);
            Assert.That((done.State, done.SuccessCount, done.ErrorCount, done.FinishedAt, done.Outcome),
                Is.EqualTo(((SeikyuImportState?)SeikyuImportState.Succeeded, (int?)2, (int?)0, "2026-04-01T09:00:05", (RakuRakuImportOutcome?)RakuRakuImportOutcome.Succeeded)));
            Assert.That((await seikyu.GetMasterImportStatusAsync(12)).Outcome, Is.EqualTo(RakuRakuImportOutcome.PartiallySucceeded));
            Assert.That((await seikyu.GetMasterImportStatusAsync(12)).Outcome, Is.EqualTo(RakuRakuImportOutcome.Failed));
            Assert.That((await seikyu.GetMasterImportStatusAsync(12)).Outcome, Is.EqualTo(RakuRakuImportOutcome.NeedsReview));
            Assert.That((await seikyu.GetMasterImportStatusAsync(12)).Outcome, Is.EqualTo(RakuRakuImportOutcome.NeedsReview));

            Assert.That(h.Http.Sent.Select(e => (e.Method, e.Uri.AbsoluteUri)).Distinct(), Is.EqualTo(new[] { (HttpMethod.Get, ApiFakeHarness.SeikyuUrl + "api/v1/masters/import/12") }));

            //知らない状態・件数でない件数・オブジェクトでない本文は想定外 (Unknown)
            h.Http.Json("{\"status\":5}").Json("{\"status\":\"3\",\"successCount\":\"x\"}").Json("[1]");
            for (var i = 0; i < 3; i++) Assert.That((await seikyu.GetMasterImportStatusAsync(12)).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Unknown));
            //ID の確かめ
            Assert.That((await seikyu.GetMasterImportStatusAsync(0)).ErrorKind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(10));
        }

        [Test]
        public async Task 状況の照会はメンテナンス中と混み合いをやり直す()
        {
            var h = new ApiFakeHarness();
            var seikyu = h.Seikyu();
            h.Http.Respond(HttpStatusCode.ServiceUnavailable, "<html></html>", "text/html", retryAfterSeconds: 3);
            h.Http.Respond(HttpStatusCode.TooManyRequests, "{}");
            h.Http.Json("{\"status\":2}");
            Assert.That((await seikyu.GetMasterImportStatusAsync(1)).State, Is.EqualTo(SeikyuImportState.Importing));
            Assert.That(h.RetryDelays, Has.Count.EqualTo(2));
            Assert.That(h.RetryDelays[0], Is.EqualTo(TimeSpan.FromSeconds(3)));

            //4 回とも 503 なら失敗 (ServiceUnavailable)
            for (var i = 0; i < 4; i++) h.Http.Respond(HttpStatusCode.ServiceUnavailable, "{}", retryAfterSeconds: 1);
            var unavailable = await seikyu.GetMasterImportStatusAsync(1);
            Assert.That((unavailable.Status, unavailable.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.ServiceUnavailable)));

            //無い ID は 404
            h.Http.Json("{}", HttpStatusCode.NotFound);
            Assert.That((await seikyu.GetMasterImportStatusAsync(99)).ErrorKind, Is.EqualTo(RakuRakuErrorKind.NotFound));
        }

        // ---------------------------------------------------------------- モック

        [Test]
        public async Task モックで取り込み状況を追う()
        {
            await using var h = await ApiMockHarness.StartAsync();
            var seikyu = h.SeikyuOperations();
            var result = await seikyu.ReserveMasterImportAsync(new SeikyuMasterImportRequest
            {
                MasterType = SeikyuMasterType.Project,
                SkipFirstLine = true,
                FileName = "projects.csv",
                Content = RakuRakuCsv.ToMs932(new[] { new[] { "コード", "名前" }, new[] { "PJ01", "架空案件" }, new[] { "PJ02", "見本案件" } }),
            });
            Assert.That((result.Status, result.MasterImportJobId), Is.EqualTo((RakuRakuRequestStatus.Succeeded, (long?)1)), result.Message);

            var importing = await seikyu.GetMasterImportStatusAsync(1, 2);
            Assert.That((importing.State, importing.Outcome), Is.EqualTo(((SeikyuImportState?)SeikyuImportState.Importing, (RakuRakuImportOutcome?)RakuRakuImportOutcome.InProgress)));
            var done = await seikyu.GetMasterImportStatusAsync(1, 2);
            Assert.That((done.State, done.SuccessCount, done.ErrorCount, done.Outcome),
                Is.EqualTo(((SeikyuImportState?)SeikyuImportState.Succeeded, (int?)2, (int?)0, (RakuRakuImportOutcome?)RakuRakuImportOutcome.Succeeded)));
            Assert.That(h.Seikyu.Masters[4].Keys, Is.EquivalentTo(new[] { "PJ01", "PJ02" }));

            //モックが受け取った要求: トークン・部の Content-Type
            var job = h.Seikyu.Jobs[1];
            Assert.That((job.Type, job.SkipFirstLine, job.FileContentType), Is.EqualTo((4, true, "text/csv")));
            Assert.That(h.Seikyu.RequestsTo("masters/import").Select(e => e.Token).Distinct(), Is.EqualTo(new[] { MockRakuRakuSeikyu.ApiToken }));
        }

        [Test]
        public async Task モックで一部失敗と失敗を知る()
        {
            await using var h = await ApiMockHarness.StartAsync();
            var seikyu = h.SeikyuOperations();
            var partial = await seikyu.ReserveMasterImportAsync(new SeikyuMasterImportRequest
            {
                MasterType = SeikyuMasterType.Employee,
                SkipFirstLine = false,
                FileName = "employees.csv",
                Content = RakuRakuCsv.ToMs932(new[] { new[] { "E001", "架空 太郎" }, new[] { "", "コードの無い行" } }),
            });
            Assert.That(partial.Status, Is.EqualTo(RakuRakuRequestStatus.Succeeded), partial.Message);
            await seikyu.GetMasterImportStatusAsync(partial.MasterImportJobId!.Value);
            var status = await seikyu.GetMasterImportStatusAsync(partial.MasterImportJobId!.Value, 2);
            Assert.That((status.SuccessCount, status.ErrorCount, status.Outcome), Is.EqualTo(((int?)1, (int?)1, (RakuRakuImportOutcome?)RakuRakuImportOutcome.PartiallySucceeded)));
            Assert.That(h.Seikyu.Jobs[partial.MasterImportJobId.Value].SendPasswordMail, Is.False);

            var failed = await seikyu.ReserveMasterImportAsync(Partners());
            h.Seikyu.Fail(failed.MasterImportJobId!.Value);
            var failure = await seikyu.GetMasterImportStatusAsync(failed.MasterImportJobId.Value);
            Assert.That((failure.State, failure.Outcome), Is.EqualTo(((SeikyuImportState?)SeikyuImportState.Failed, (RakuRakuImportOutcome?)RakuRakuImportOutcome.Failed)));

            Assert.That((await seikyu.GetMasterImportStatusAsync(99)).ErrorKind, Is.EqualTo(RakuRakuErrorKind.NotFound));
        }

        [Test]
        public async Task モックでメンテナンス中と結果不明を分ける()
        {
            await using var h = await ApiMockHarness.StartAsync();
            var seikyu = h.SeikyuOperations();

            //取込の 503 は結果不明 (送り直さない)
            h.Seikyu.FailNext(new MockApiFault(MockApiFaultKind.Maintenance));
            var maintenance = await seikyu.ReserveMasterImportAsync(Partners());
            Assert.That(maintenance.Status, Is.EqualTo(RakuRakuRequestStatus.Unknown));
            Assert.That(h.Seikyu.RequestsTo("masters/import"), Has.Count.EqualTo(1));

            //受け付けた後で切れても結果不明
            h.Seikyu.FailNext(new MockApiFault(MockApiFaultKind.AbortAfterProcessing));
            Assert.That((await seikyu.ReserveMasterImportAsync(Partners())).Status, Is.EqualTo(RakuRakuRequestStatus.Unknown));
            Assert.That(h.Seikyu.Jobs, Has.Count.EqualTo(1));

            //照会の 503 はやり直して読む
            h.Seikyu.FailNext(new MockApiFault(MockApiFaultKind.Maintenance, RetryAfterSeconds: 1));
            var status = await seikyu.GetMasterImportStatusAsync(1);
            Assert.That(status.State, Is.EqualTo(SeikyuImportState.Importing), status.Message);
            Assert.That(h.RetryDelays, Is.EqualTo(new[] { TimeSpan.FromSeconds(1) }));

            //トークンの誤り
            var wrong = await h.SeikyuOperations("wrong-token").GetMasterImportStatusAsync(1);
            Assert.That(wrong.ErrorKind, Is.EqualTo(RakuRakuErrorKind.Authentication));
        }
    }
}
