using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using RakuRaku.Mock;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>
    /// 楽楽精算・楽楽請求・楽楽電子保存の共通部分: 設定の確かめ・CSV の補助・結末の決め方・要求数の制御・製品の取り違えが無いこと。
    /// </summary>
    [SetUICulture("en-US")]
    [NonParallelizable]
    public class RakuRakuApiCommonTest
    {
        // ---------------------------------------------------------------- 設定

        [Test]
        public void 設定の誤りは作るときに例外にし文言にUrlとトークンを入れない()
        {
            const string secret = "secret-token-value";
            var invalid = new Func<object>[]
            {
                () => new SeisanOperations(new SeisanSettings { Url = "", ApiToken = secret }),
                () => new SeisanOperations(new SeisanSettings { Url = "http://example.com/private-account/", ApiToken = secret }),
                () => new SeisanOperations(new SeisanSettings { Url = "https://example.com/", ApiToken = secret }),
                () => new SeisanOperations(new SeisanSettings { Url = "https://example.com/private-account/api/v1/", ApiToken = secret }),
                () => new SeisanOperations(new SeisanSettings { Url = "https://example.com/private-account/?a=1", ApiToken = secret }),
                () => new SeisanOperations(new SeisanSettings { Url = "https://user@example.com/private-account/", ApiToken = secret }),
                () => new SeisanOperations(new SeisanSettings { Url = "https://example.com/private-account/", ApiToken = "" }),
                () => new SeisanOperations(new SeisanSettings { Url = "https://example.com/private-account/", ApiToken = secret, RequestsPerMinute = 21 }),
                () => new SeisanOperations(new SeisanSettings { Url = "https://example.com/private-account/", ApiToken = secret, TimeoutSeconds = 0 }),
                () => new SeikyuOperations(new SeikyuSettings { Url = "https://example.com/private-account/API/V1", ApiToken = secret }),
                () => new SeikyuOperations(new SeikyuSettings { Url = "https://example.com/private-account/", ApiToken = secret, RequestsPerMinute = 0 }),
                () => new DenshiHozonOperations(new DenshiHozonSettings { Url = "https://example.com/", ApiToken = secret }),
                () => new DenshiHozonOperations(new DenshiHozonSettings { Url = "https://example.com/private-tenant/v1/", ApiToken = secret }),
                () => new DenshiHozonOperations(new DenshiHozonSettings { Url = "https://example.com/v1/", ApiToken = secret }),
                () => new DenshiHozonOperations(new DenshiHozonSettings { Url = "https://example.com/private-tenant/", ApiToken = secret, RequestsPerMinute = 61 }),
            };
            foreach (var create in invalid)
            {
                var e = Assert.Throws<RakuRakuException>(() => create())!;
                Assert.That(e.Message, Does.Not.Contain(secret).And.Not.Contain("example.com").And.Not.Contain("private-"));
            }

            //既定の要求数・ループバックの http・パスが複数段の契約は通る
            Assert.That(new SeisanSettings().RequestsPerMinute, Is.EqualTo(15));
            Assert.That(new SeikyuSettings().RequestsPerMinute, Is.EqualTo(15));
            Assert.That(new DenshiHozonSettings().RequestsPerMinute, Is.EqualTo(45));
            Assert.DoesNotThrow(() => new SeisanOperations(new SeisanSettings { Url = "http://localhost:5000/seisan-mock", ApiToken = secret }));
            Assert.DoesNotThrow(() => new SeikyuOperations(new SeikyuSettings { Url = "https://example.com/a/b", ApiToken = secret, RequestsPerMinute = 20 }));
            Assert.DoesNotThrow(() => new DenshiHozonOperations(new DenshiHozonSettings { Url = "https://api.rakuraku-e-hozon.jp/sampletnt01", ApiToken = secret, RequestsPerMinute = 60 }));
        }

        // ---------------------------------------------------------------- CSV

        [Test]
        public void CSVはMS932とCRLFで必要なときだけ囲む()
        {
            var bytes = RakuRakuCsv.ToMs932(new[]
            {
                new string?[] { "コード", "名前", "備考" },
                new string?[] { "A01", "架空, 商事", "\"引用\"" },
                new string?[] { "A02", null, "改行\nあり" },
                new string?[] { " A03", "", "①～" },
            });
            Assert.That(ApiTestUtil.FromMs932(bytes), Is.EqualTo("コード,名前,備考\r\nA01,\"架空, 商事\",\"\"\"引用\"\"\"\r\nA02,,\"改行\nあり\"\r\n\" A03\",,①～\r\n"));
            Assert.That(RakuRakuCsv.IsMs932(bytes), Is.True);
            Assert.That(RakuRakuCsv.IsMs932(new byte[] { 0x82 }), Is.False);
            Assert.That(RakuRakuCsv.CountRecords(bytes), Is.EqualTo(4));
        }

        [Test]
        public void MS932にできない文字は置き換えずに例外にし値を文言に入れない()
        {
            var e = Assert.Throws<RakuRakuException>(() => RakuRakuCsv.ToMs932(new[] { new[] { "A01", "架空😀商事" } }))!;
            Assert.That(e.Kind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
            Assert.That(e.Message, Does.Contain("row 1").And.Contain("column 2").And.Not.Contain("架空"));
        }

        // ---------------------------------------------------------------- 結末

        [TestCase(false, true, null, null, null, RakuRakuImportOutcome.InProgress)]
        [TestCase(true, true, 5, 0, null, RakuRakuImportOutcome.Succeeded)]
        [TestCase(true, true, 5, 0, 5, RakuRakuImportOutcome.Succeeded)]
        [TestCase(true, true, 5, 0, 6, RakuRakuImportOutcome.NeedsReview)]
        [TestCase(true, true, 3, 2, null, RakuRakuImportOutcome.PartiallySucceeded)]
        [TestCase(true, true, 0, 2, null, RakuRakuImportOutcome.Failed)]
        [TestCase(true, true, 0, 0, null, RakuRakuImportOutcome.NeedsReview)]
        [TestCase(true, true, 0, 0, 0, RakuRakuImportOutcome.Succeeded)]
        [TestCase(true, true, 5, null, null, RakuRakuImportOutcome.NeedsReview)]
        [TestCase(true, false, 0, 3, null, RakuRakuImportOutcome.Failed)]
        [TestCase(true, false, 0, 0, 0, RakuRakuImportOutcome.NeedsReview)]
        [TestCase(true, false, 2, 1, null, RakuRakuImportOutcome.NeedsReview)]
        public void 件数から結末を決める(bool finished, bool normal, int? success, int? failure, int? expected, RakuRakuImportOutcome outcome)
            => Assert.That(RakuRakuApiSupport.DecideOutcome(finished, normal, success, failure, expected), Is.EqualTo(outcome));

        // ---------------------------------------------------------------- 要求数の制御

        [Test]
        public async Task 要求数の上限で待ち待ちきれなければ送らない()
        {
            var h = new ApiFakeHarness();
            for (var i = 0; i < 3; i++) h.Http.Json("{\"status\":\"processing\"}");
            var operations = h.DenshiHozon(requestsPerMinute: 2);
            await operations.GetStatusAsync("1");
            await operations.GetStatusAsync("1");
            Assert.That(h.Clock.Delays, Is.Empty);
            //3 回目は 60 秒待ってから送る
            await operations.GetStatusAsync("1");
            Assert.That(h.Clock.Delays, Is.EqualTo(new[] { TimeSpan.FromSeconds(60) }));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(3));

            //タイムアウトより長く待つなら送らずに失敗 (書き込みも結果不明にしない)
            var seisan = h.Seisan(requestsPerMinute: 1, timeoutSeconds: 10);
            h.Http.Json("{\"status\":\"success\",\"processId\":\"1\"}");
            var csv = RakuRakuCsv.ToMs932(new[] { new[] { "P1" } });
            await seisan.ReserveMasterImportAsync(new SeisanMasterImportRequest { MasterType = SeisanMasterType.Project, FileName = "p.csv", Content = csv });
            var waited = await seisan.ReserveMasterImportAsync(new SeisanMasterImportRequest { MasterType = SeisanMasterType.Project, FileName = "p.csv", Content = csv });
            Assert.That((waited.Status, waited.ErrorKind), Is.EqualTo((RakuRakuRequestStatus.Failed, (RakuRakuErrorKind?)RakuRakuErrorKind.ServiceUnavailable)));
            Assert.That(waited.Message, Does.StartWith("RakuRaku Seisan: the request was not sent"));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(4));
        }

        [Test]
        public async Task 製品ごとにトークンのヘッダーとパスを取り違えない()
        {
            await using var h = await ApiMockHarness.StartAsync();
            //同じアプリの各製品のモックへ、それぞれの操作で送る
            var csv = RakuRakuCsv.ToMs932(new[] { new[] { "コード", "名前" }, new[] { "X1", "架空" } });
            Assert.That((await h.SeisanOperations().ReserveMasterImportAsync(new SeisanMasterImportRequest { MasterType = SeisanMasterType.Project, FileName = "p.csv", Content = csv })).Status,
                Is.EqualTo(RakuRakuRequestStatus.Succeeded));
            Assert.That((await h.SeikyuOperations().ReserveMasterImportAsync(new SeikyuMasterImportRequest { MasterType = SeikyuMasterType.Project, SkipFirstLine = true, FileName = "p.csv", Content = csv })).Status,
                Is.EqualTo(RakuRakuRequestStatus.Succeeded));
            Assert.That((await h.DenshiHozonOperations().RegisterPreReportAsync(new DenshiHozonDocument
            {
                FileName = "a.pdf", Content = new byte[] { 1 }, TransactionDocCategory = DenshiHozonTransactionDocCategory.None, SaveCategory = DenshiHozonSaveCategory.Scanned,
            })).Status, Is.EqualTo(RakuRakuRequestStatus.Succeeded));

            //各モックは自分のトークンだけを受け取り、ほかの製品の要求は届かない
            Assert.That(h.Seisan.Requests.Select(e => (e.Token, e.Path.StartsWith(MockRakuRakuSeisan.BasePath))).Distinct(), Is.EqualTo(new[] { (MockRakuRakuSeisan.ApiToken, true) }));
            Assert.That(h.Seikyu.Requests.Select(e => (e.Token, e.Path.StartsWith(MockRakuRakuSeikyu.BasePath))).Distinct(), Is.EqualTo(new[] { (MockRakuRakuSeikyu.ApiToken, true) }));
            Assert.That(h.DenshiHozon.Requests.Select(e => (e.Token, e.Path.StartsWith(MockRakuRakuDenshiHozon.BasePath))).Distinct(), Is.EqualTo(new[] { (MockRakuRakuDenshiHozon.ApiToken, true) }));

            //別の製品のトークンでは認証エラー
            Assert.That((await h.SeikyuOperations(MockRakuRakuSeisan.ApiToken).GetMasterImportStatusAsync(1)).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Authentication));
            Assert.That((await h.DenshiHozonOperations(MockRakuRakuSeikyu.ApiToken).GetStatusAsync("1")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Authentication));
            Assert.That((await h.SeisanOperations(MockRakuRakuDenshiHozon.ApiToken).GetMasterImportStatusAsync("1")).ErrorKind, Is.EqualTo(RakuRakuErrorKind.Authentication));
        }
    }
}
