using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using System.Net;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>偽の HTTP での、要求の形・応答の読み方・エラーの分類・やり直し・結果不明。</summary>
    [SetUICulture("en-US")]
    public class ClientTest
    {
        FakeHarness _h = null!;

        [SetUp]
        public void SetUp() => _h = new FakeHarness();

        [TearDown]
        public void TearDown() => _h.Dispose();

        static JsonObject Body(SentRequest request) => JsonNode.Parse(request.Body)!.AsObject();

        static void NoSecret(Exception e)
        {
            for (var x = e; x != null; x = x.InnerException)
            {
                if (x is not RakuRakuException) continue;
                Assert.That(x.Message, Does.Not.Contain(FakeHarness.Token));
                Assert.That(x.Message, Does.Not.Contain("example.com"));
            }
        }

        // ---------------------------------------------------------------- 要求の形

        [Test]
        public async Task CSVエクスポートの要求()
        {
            _h.Http.Csv(FakeHarness.Header + "\r\n1,りんご,\"1,200\",2026/04/01\r\n2,\"み,かん\",,\r\n");
            //前のページの最後の行を重ねて読み、続きが無いことを確かめる
            _h.Http.Csv(FakeHarness.Header + "\r\n2,\"み,かん\",,\r\n");
            var result = await _h.SelectAsync();

            Assert.That(_h.Http.Sent, Has.Count.EqualTo(2));
            Assert.That(Body(_h.Http.Sent[1]).Select(e => (e.Key, e.Value!.GetValue<string>())), Is.EqualTo(new[] { ("dbSchemaId", "10"), ("listId", "20"), ("limit", "200"), ("offset", "1") }));
            var sent = _h.Http.Sent[0];
            Assert.That(sent.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(sent.Uri.AbsoluteUri, Is.EqualTo(FakeHarness.Url + "api/csvexport/version/v1"));
            Assert.That(sent.Token, Is.EqualTo(FakeHarness.Token));
            Assert.That(sent.ContentType, Is.EqualTo("application/json; charset=utf-8"));
            var body = Body(sent);
            Assert.That(body.Select(e => (e.Key, e.Value!.GetValue<string>())), Is.EqualTo(new[] { ("dbSchemaId", "10"), ("listId", "20"), ("limit", "200") }));

            Assert.That(result.Rows.Select(e => e[0]), Is.EqualTo(new object[] { 1m, 2m }));
            Assert.That(result.Rows[0], Is.EqualTo(new object?[] { 1m, "りんご", 1200m, new DateOnly(2026, 4, 1) }));
            Assert.That(result.Rows[1], Is.EqualTo(new object?[] { 2m, "み,かん", null, null }));
        }

        [Test]
        public async Task 絞込みのある表はsearchIdを送る()
        {
            _h.Http.Csv(FakeHarness.Header + "\r\n");
            Assert.That((await _h.SelectAsync("Filtered")).Rows, Is.Empty);
            Assert.That(Body(_h.Http.Sent.Single())["searchId"]!.GetValue<string>(), Is.EqualTo("30"));
        }

        [Test]
        public async Task 空の本文は0行()
        {
            _h.Http.Csv(string.Empty);
            Assert.That((await _h.SelectAsync()).Rows, Is.Empty);
        }

        [Test]
        public async Task レコード参照の要求と応答()
        {
            using var h = new FakeHarness(";UseRecordViewApi=true");
            h.Http.Success("\"items\":{\"id\":\"7\",\"1\":\"ぶどう\",\"2\":\"3,000\",\"3\":\"2026/05/06\",\"registDate\":\"2026/01/01 00:00:00\"}");
            var result = await h.SelectAsync(where: FakeHarness.IdEquals(7m));
            var sent = h.Http.Sent.Single();
            Assert.That(sent.Uri.AbsoluteUri, Is.EqualTo(FakeHarness.Url + "apirecord/view/version/v1"));
            Assert.That(Body(sent).Select(e => (e.Key, e.Value!.GetValue<string>())), Is.EqualTo(new[] { ("dbSchemaId", "10"), ("id", "7"), ("responseType", "0") }));
            Assert.That(result.Rows.Single(), Is.EqualTo(new object?[] { 7m, "ぶどう", 3000m, new DateOnly(2026, 5, 6) }));
        }

        [Test]
        public async Task レコード参照の404は無い()
        {
            using var h = new FakeHarness(";UseRecordViewApi=true");
            h.Http.Error(404, "41", "指定したデータが存在しません。");
            Assert.That((await h.SelectAsync(where: FakeHarness.IdEquals(7m))).Rows, Is.Empty);
        }

        [Test]
        public async Task レコード参照で文字でない値が来たらCSVで読み直す()
        {
            using var h = new FakeHarness(";UseRecordViewApi=true");
            h.Http.Success("\"items\":{\"id\":\"7\",\"1\":[\"a\",\"b\"],\"2\":\"1\",\"3\":\"\"}");
            h.Http.Csv(FakeHarness.Header + "\r\n7,\"a,b\",1,\r\n8,x,2,\r\n");
            h.Http.Csv(FakeHarness.Header + "\r\n8,x,2,\r\n");
            var result = await h.SelectAsync(where: FakeHarness.IdEquals(7m));
            Assert.That(result.Rows.Single(), Is.EqualTo(new object?[] { 7m, "a,b", 1m, null }));
            Assert.That(h.Http.Sent.Select(e => e.Uri.AbsolutePath), Is.EqualTo(new[] { "/sample-account/apirecord/view/version/v1", "/sample-account/api/csvexport/version/v1", "/sample-account/api/csvexport/version/v1" }));
        }

        [Test]
        public async Task レコードのIDにならない値ではレコード参照を使わない()
        {
            using var h = new FakeHarness(";UseRecordViewApi=true");
            h.Http.Csv(FakeHarness.Header + "\r\n1,a,1,\r\n").Csv(FakeHarness.Header + "\r\n1,a,1,\r\n");
            Assert.That((await h.SelectAsync(where: FakeHarness.IdEquals(1.5m))).Rows, Is.Empty);
            Assert.That(h.Http.Sent.Select(e => e.Uri.AbsolutePath), Has.All.EndWith("csvexport/version/v1"));
        }

        [Test]
        public async Task 既定ではIdでの1件読みもCSVエクスポート()
        {
            _h.Http.Csv(FakeHarness.Header + "\r\n7,a,1,\r\n8,b,2,\r\n").Csv(FakeHarness.Header + "\r\n8,b,2,\r\n");
            Assert.That((await _h.SelectAsync(where: FakeHarness.IdEquals(7m))).Rows.Single(), Is.EqualTo(new object?[] { 7m, "a", 1m, null }));
            Assert.That(_h.Http.Sent.Select(e => e.Uri.AbsolutePath), Has.All.EndWith("csvexport/version/v1"));
        }

        // ---------------------------------------------------------------- エラーの分類

        [TestCase(401, RakuRakuErrorKind.Authentication)]
        [TestCase(402, RakuRakuErrorKind.Forbidden)]
        [TestCase(400, RakuRakuErrorKind.InvalidRequest)]
        [TestCase(413, RakuRakuErrorKind.InvalidRequest)]
        [TestCase(404, RakuRakuErrorKind.NotFound)]
        [TestCase(500, RakuRakuErrorKind.ServiceUnavailable)]
        public void 読み出しのエラーの分類(int status, RakuRakuErrorKind kind)
        {
            _h.Http.Error(status, "77", "メッセージ本文");
            var e = Assert.ThrowsAsync<RakuRakuException>(() => _h.SelectAsync())!;
            Assert.That(e.Kind, Is.EqualTo(kind));
            Assert.That(e.StatusCode, Is.EqualTo((HttpStatusCode)status));
            Assert.That(e.ErrorCode, Is.EqualTo("77"));
            Assert.That(e.Message, Does.Contain("メッセージ本文"));
            Assert.That(_h.Http.Sent, Has.Count.EqualTo(1));
            NoSecret(e);
        }

        [Test]
        public void 入力エラーの詳細を文言に入れる()
        {
            _h.Http.Respond(HttpStatusCode.BadRequest,
                "{\"status\":\"error\",\"code\":\"400\",\"errors\":{\"code\":\"100\",\"msg\":\"入力エラー\",\"description\":[{\"header\":[{\"name\":\"105123\",\"msg\":\"必須項目です。\"}]}]}}");
            var e = Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.InsertAsync(FakeHarness.Insert(("Name", "x"))))!;
            Assert.That(e.Kind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
            Assert.That(e.Message, Does.Contain("入力エラー").And.Contain("105123: 必須項目です。"));
        }

        [Test]
        public void 二百でもHTMLやJSONのエラーは成功にしない()
        {
            _h.Http.Respond(HttpStatusCode.OK, "<!DOCTYPE html><html><body>メンテナンス中</body></html>", "text/html");
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => _h.SelectAsync())!.Kind, Is.EqualTo(RakuRakuErrorKind.ServiceUnavailable));

            _h.Http.Respond(HttpStatusCode.OK, "{\"status\":\"error\",\"code\":\"401\",\"errors\":{\"code\":\"10\",\"msg\":\"認証エラー\"}}");
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => _h.SelectAsync())!.Kind, Is.EqualTo(RakuRakuErrorKind.Authentication));

            //BOM 付きの JSON
            _h.Http.Respond(HttpStatusCode.OK, "﻿{\"status\":\"error\",\"code\":\"400\",\"errors\":{\"code\":\"30\",\"msg\":\"一覧画面設定が存在しません\"}}", "text/csv");
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => _h.SelectAsync())!.Message, Does.Contain("一覧画面設定が存在しません"));
        }

        [Test]
        public void リダイレクトには従わない()
        {
            _h.Http.Respond(_ =>
            {
                var r = new HttpResponseMessage(HttpStatusCode.Found);
                r.Headers.Location = new Uri("https://login.example.com/");
                return r;
            });
            var e = Assert.ThrowsAsync<RakuRakuException>(() => _h.SelectAsync())!;
            Assert.That(e.Message, Does.Contain("Redirects are not followed"));
            Assert.That(_h.Http.Sent, Has.Count.EqualTo(1));
        }

        // ---------------------------------------------------------------- やり直し

        [Test]
        public async Task 読み出しの429はRetryAfterを待ってやり直す()
        {
            _h.Http.Error(429).Respond(HttpStatusCode.TooManyRequests, "{}", retryAfterSeconds: 7).Csv(FakeHarness.Header + "\r\n");
            Assert.That((await _h.SelectAsync()).Rows, Is.Empty);
            Assert.That(_h.Http.Sent, Has.Count.EqualTo(3));
            Assert.That(_h.RetryDelays[1], Is.EqualTo(TimeSpan.FromSeconds(7)));
        }

        [TestCase(502)]
        [TestCase(503)]
        [TestCase(504)]
        public async Task 読み出しの一時的なエラーはやり直す(int status)
        {
            _h.Http.Error(status).Csv(FakeHarness.Header + "\r\n");
            Assert.That((await _h.SelectAsync()).Rows, Is.Empty);
            Assert.That(_h.Http.Sent, Has.Count.EqualTo(2));
        }

        [Test]
        public void 読み出しのやり直しは回数を決めている()
        {
            for (var i = 0; i < 4; i++) _h.Http.Error(503);
            var e = Assert.ThrowsAsync<RakuRakuException>(() => _h.SelectAsync())!;
            Assert.That(e.Kind, Is.EqualTo(RakuRakuErrorKind.ServiceUnavailable));
            Assert.That(_h.Http.Sent, Has.Count.EqualTo(4));
        }

        [Test]
        public async Task 読み出しの通信の失敗はやり直す()
        {
            _h.Http.Throw(new HttpRequestException("reset")).Csv(FakeHarness.Header + "\r\n");
            Assert.That((await _h.SelectAsync()).Rows, Is.Empty);
            Assert.That(_h.Http.Sent, Has.Count.EqualTo(2));
        }

        [Test]
        public void RetryAfterが長すぎれば待たずに失敗()
        {
            _h.Http.Respond(HttpStatusCode.TooManyRequests, "{}", retryAfterSeconds: 3600);
            var e = Assert.ThrowsAsync<RakuRakuException>(() => _h.SelectAsync())!;
            Assert.That(e.Kind, Is.EqualTo(RakuRakuErrorKind.ServiceUnavailable));
            Assert.That(_h.RetryDelays, Is.Empty);
        }

        // ---------------------------------------------------------------- 書き込み

        [Test]
        public async Task 登録の要求と応答()
        {
            _h.Http.Success("\"id\":\"15\",\"keyId\":\"K-15\"");
            var result = await _h.Connector.InsertAsync(FakeHarness.Insert(("Name", "なし"), ("Price", 1234.50m), ("Day", new DateOnly(2026, 3, 4)), ("Id", null)));
            Assert.That(result.KeyValues, Is.EqualTo(new object[] { 15m }));
            var sent = _h.Http.Sent.Single();
            Assert.That(sent.Uri.AbsoluteUri, Is.EqualTo(FakeHarness.Url + "apirecord/regist/version/v1"));
            //日本語はエスケープせずに UTF-8 で送る
            Assert.That(sent.Body, Is.EqualTo("{\"dbSchemaId\":\"10\",\"values\":{\"1\":\"なし\",\"2\":\"1234.5\",\"3\":\"2026-03-04\"}}"));
        }

        [Test]
        public async Task 登録のkeyModeはメタ情報から()
        {
            using var h = new FakeHarness(metadataJson: FakeHarness.MetadataJson.Replace("\"KeyColumn\": \"Id\",", "\"KeyColumn\": \"Id\", \"KeyMode\": 0,"));
            h.Http.Success("\"items\":{\"id\":\"3\"}");
            Assert.That((await h.Connector.InsertAsync(FakeHarness.Insert(("Name", "a")))).KeyValues, Is.EqualTo(new object[] { 3m }));
            Assert.That(Body(h.Http.Sent.Single())["keyMode"]!.GetValue<string>(), Is.EqualTo("0"));
        }

        [Test]
        public void 登録の応答にIDが無ければ結果不明()
        {
            _h.Http.Success("\"processId\":\"x\"");
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.InsertAsync(FakeHarness.Insert(("Name", "a"))))!.Kind, Is.EqualTo(RakuRakuErrorKind.WriteResultUnknown));
        }

        [Test]
        public void キーの指定と項目IDの無い列は書けない()
        {
            Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.InsertAsync(FakeHarness.Insert(("Id", 5m), ("Name", "a"))));
            using var h = new FakeHarness(metadataJson: FakeHarness.MetadataJson.Replace("\"ItemId\": \"1\", ", string.Empty));
            var e = Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.InsertAsync(FakeHarness.Insert(("Name", "a"))))!;
            Assert.That(e.Message, Does.Contain("ItemId"));
            Assert.That(_h.Http.Sent, Is.Empty);
            Assert.That(h.Http.Sent, Is.Empty);
        }

        [TestCase(500)]
        [TestCase(503)]
        [TestCase(302)]
        public void 書き込みの5xxと3xxは結果不明で送り直さない(int status)
        {
            _h.Http.Error(status);
            var e = Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.InsertAsync(FakeHarness.Insert(("Name", "a"))))!;
            Assert.That(e.Kind, Is.EqualTo(RakuRakuErrorKind.WriteResultUnknown));
            Assert.That(_h.Http.Sent, Has.Count.EqualTo(1));
            NoSecret(e);
        }

        [Test]
        public void 書き込みの429は書いていないとして送り直さない()
        {
            _h.Http.Error(429);
            var e = Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.InsertAsync(FakeHarness.Insert(("Name", "a"))))!;
            Assert.That(e.Kind, Is.EqualTo(RakuRakuErrorKind.ServiceUnavailable));
            Assert.That(_h.Http.Sent, Has.Count.EqualTo(1));
        }

        [Test]
        public void 書き込みでつながる前の失敗は送っていない()
        {
            _h.Http.Throw(new HttpRequestException(HttpRequestError.ConnectionError, "refused"));
            var e = Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.InsertAsync(FakeHarness.Insert(("Name", "a"))))!;
            Assert.That(e.Kind, Is.EqualTo(RakuRakuErrorKind.ServiceUnavailable));
            Assert.That(e.Message, Does.Contain("nothing was sent"));
            Assert.That(_h.Http.Sent, Has.Count.EqualTo(1));
        }

        [Test]
        public void 書き込みで送った後の失敗は結果不明()
        {
            _h.Http.Throw(new HttpRequestException("reset"));
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.InsertAsync(FakeHarness.Insert(("Name", "a"))))!.Kind, Is.EqualTo(RakuRakuErrorKind.WriteResultUnknown));

            _h.Http.Throw(new TaskCanceledException("timeout"));
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.InsertAsync(FakeHarness.Insert(("Name", "a"))))!.Kind, Is.EqualTo(RakuRakuErrorKind.WriteResultUnknown));

            _h.Http.Respond(HttpStatusCode.OK, "<html>maintenance</html>", "text/html");
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.InsertAsync(FakeHarness.Insert(("Name", "a"))))!.Kind, Is.EqualTo(RakuRakuErrorKind.WriteResultUnknown));
            Assert.That(_h.Http.Sent, Has.Count.EqualTo(3));
        }

        [Test]
        public void 二百で本文がエラーの書き込みは書いていない()
        {
            _h.Http.Respond(HttpStatusCode.OK, "{\"status\":\"error\",\"code\":\"400\",\"errors\":{\"code\":\"100\",\"msg\":\"入力エラー\"}}");
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.InsertAsync(FakeHarness.Insert(("Name", "a"))))!.Kind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
        }

        [Test]
        public async Task 更新の要求()
        {
            using var h = new FakeHarness(";UseRecordViewApi=true");
            h.Http.Success("\"items\":{\"id\":\"4\",\"1\":\"a\",\"2\":\"1\",\"3\":\"\"}");
            h.Http.Success("\"id\":\"4\"");
            var result = await h.Connector.UpdateAsync(FakeHarness.Update(4m, ("Name", "b"), ("Price", null), ("Day", new DateTime(2026, 1, 2, 0, 0, 0))));
            Assert.That(result.IsUpdated, Is.True);
            var update = h.Http.Sent[1];
            Assert.That(update.Uri.AbsoluteUri, Is.EqualTo(FakeHarness.Url + "apirecord/update/version/v1"));
            Assert.That(update.Body, Is.EqualTo("{\"dbSchemaId\":\"10\",\"id\":\"4\",\"values\":{\"1\":\"b\",\"2\":\"\",\"3\":\"2026-01-02\"}}"));
        }

        [Test]
        public async Task 既定では更新の前の確かめもCSVエクスポート()
        {
            _h.Http.Csv(FakeHarness.Header + "\r\n4,a,1,\r\n").Csv(FakeHarness.Header + "\r\n4,a,1,\r\n");
            _h.Http.Success("\"id\":\"4\"");
            Assert.That((await _h.Connector.UpdateAsync(FakeHarness.Update(4m, ("Name", "b")))).IsUpdated, Is.True);
            Assert.That(_h.Http.Sent.Select(e => e.Uri.AbsolutePath.Split('/')[^3]), Is.EqualTo(new[] { "csvexport", "csvexport", "update" }));
        }

        [Test]
        public async Task 更新の対象が無ければ書かない()
        {
            _h.Http.Csv(FakeHarness.Header + "\r\n");
            Assert.That((await _h.Connector.UpdateAsync(FakeHarness.Update(4m, ("Name", "b")))).IsUpdated, Is.False);
            Assert.That(_h.Http.Sent, Has.Count.EqualTo(1));

            using var h = new FakeHarness(";UseRecordViewApi=true");
            h.Http.Error(404);
            Assert.That((await h.Connector.UpdateAsync(FakeHarness.Update(4m, ("Name", "b")))).IsUpdated, Is.False);
            Assert.That(h.Http.Sent, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task 更新の要求が404なら更新していない()
        {
            using var h = new FakeHarness(";UseRecordViewApi=true");
            h.Http.Success("\"items\":{\"id\":\"4\",\"1\":\"a\",\"2\":\"1\",\"3\":\"\"}");
            h.Http.Error(404);
            Assert.That((await h.Connector.UpdateAsync(FakeHarness.Update(4m, ("Name", "b")))).IsUpdated, Is.False);
        }

        // ---------------------------------------------------------------- 削除

        static DataIO.Connectors.ConnectorDeleteCommand DeleteCommand(object id, string table = "Items")
            => new() { TableName = table, Key = new() { new DataIO.Connectors.ConnectorColumnValue { ColumnName = "Id", Value = id } } };

        [Test]
        public async Task 削除の要求は先に読んでからレコードIDで送る()
        {
            using var h = new FakeHarness(";UseRecordViewApi=true");
            h.Http.Success("\"items\":{\"id\":\"4\",\"1\":\"a\",\"2\":\"1\",\"3\":\"\"}");
            h.Http.Success("\"id\":\"4\"");
            await h.Connector.DeleteAsync(DeleteCommand(4m));
            Assert.That(h.Http.Sent.Select(e => e.Uri.AbsolutePath.Split('/')[^3]), Is.EqualTo(new[] { "view", "delete" }));
            var delete = h.Http.Sent[1];
            Assert.That(delete.Uri.AbsoluteUri, Is.EqualTo(FakeHarness.Url + "apirecord/delete/version/v1"));
            Assert.That(delete.Body, Is.EqualTo("{\"dbSchemaId\":\"10\",\"id\":\"4\"}"));
            Assert.That(delete.Token, Is.EqualTo(FakeHarness.Token));
        }

        [Test]
        public async Task 削除の対象が無ければ何もしない()
        {
            //読んで無ければ送らない (本体の約束: 例外にしない)
            _h.Http.Csv(FakeHarness.Header + "\r\n");
            await _h.Connector.DeleteAsync(DeleteCommand(4m));
            Assert.That(_h.Http.Sent.Select(e => e.Uri.AbsolutePath.Split('/')[^3]), Is.EqualTo(new[] { "csvexport" }));

            //絞込みのある表は、絞込みに合わないレコードを消さない
            using var filtered = new FakeHarness(";UseRecordViewApi=true");
            filtered.Http.Csv(FakeHarness.Header + "\r\n1,a,1,\r\n");
            filtered.Http.Csv(FakeHarness.Header + "\r\n1,a,1,\r\n");
            await filtered.Connector.DeleteAsync(DeleteCommand(4m, "Filtered"));
            Assert.That(filtered.Http.Sent.Select(e => e.Uri.AbsolutePath.Split('/')[^3]), Is.EqualTo(new[] { "csvexport", "csvexport" }));
            Assert.That(Body(filtered.Http.Sent[0])["searchId"]!.GetValue<string>(), Is.EqualTo("30"));

            //読んだ後で消えていた (削除の API が 404) も何もしない
            using var h = new FakeHarness(";UseRecordViewApi=true");
            h.Http.Success("\"items\":{\"id\":\"4\",\"1\":\"a\",\"2\":\"1\",\"3\":\"\"}");
            h.Http.Error(404);
            await h.Connector.DeleteAsync(DeleteCommand(4m));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(2));
        }

        [Test]
        public void 削除の要求の404は本文がAPIの形でなければ例外()
        {
            using var h = new FakeHarness(";UseRecordViewApi=true");
            void View() => h.Http.Success("\"items\":{\"id\":\"4\",\"1\":\"a\",\"2\":\"1\",\"3\":\"\"}");

            //本文なしの 404 (Url のパスの誤り・API が無効) は「無かった」にしない
            View();
            h.Http.Respond(_ => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
            var e = Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.DeleteAsync(DeleteCommand(4m)))!;
            Assert.That((e.Kind, e.StatusCode, e.ErrorCode), Is.EqualTo((RakuRakuErrorKind.NotFound, (System.Net.HttpStatusCode?)System.Net.HttpStatusCode.NotFound, (string?)null)));

            //HTML の 404 も同じ
            View();
            h.Http.Respond(System.Net.HttpStatusCode.NotFound, "<html><body>Not Found</body></html>", "text/html");
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.DeleteAsync(DeleteCommand(4m)))!.Kind, Is.EqualTo(RakuRakuErrorKind.NotFound));

            //送り直さない
            Assert.That(h.Http.Sent.Select(x => x.Uri.AbsolutePath.Split('/')[^3]), Is.EqualTo(new[] { "view", "delete", "view", "delete" }));
        }

        [Test]
        public void 削除は送り直さず結果不明を分ける()
        {
            using var h = new FakeHarness(";UseRecordViewApi=true");
            void View() => h.Http.Success("\"items\":{\"id\":\"4\",\"1\":\"a\",\"2\":\"1\",\"3\":\"\"}");

            View();
            h.Http.Error(503);
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.DeleteAsync(DeleteCommand(4m)))!.Kind, Is.EqualTo(RakuRakuErrorKind.WriteResultUnknown));

            View();
            h.Http.Throw(new HttpRequestException("reset"));
            var e = Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.DeleteAsync(DeleteCommand(4m)))!;
            Assert.That(e.Kind, Is.EqualTo(RakuRakuErrorKind.WriteResultUnknown));
            NoSecret(e);

            //200 で成功と言わない応答も結果不明
            View();
            h.Http.Respond(HttpStatusCode.OK, "{}");
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.DeleteAsync(DeleteCommand(4m)))!.Kind, Is.EqualTo(RakuRakuErrorKind.WriteResultUnknown));

            //入力エラー・権限は書いていない
            View();
            h.Http.Error(400);
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.DeleteAsync(DeleteCommand(4m)))!.Kind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
            View();
            h.Http.Error(403);
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.DeleteAsync(DeleteCommand(4m)))!.Kind, Is.EqualTo(RakuRakuErrorKind.Forbidden));

            //削除の要求は 1 回ずつ (やり直していない)
            Assert.That(h.Http.Sent.Count(x => x.Uri.AbsolutePath.Contains("delete")), Is.EqualTo(5));
        }

        [Test]
        public void 削除のキーが数でなければ送らない()
        {
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.DeleteAsync(DeleteCommand("1 or 1=1")))!.Kind, Is.Not.EqualTo(RakuRakuErrorKind.WriteResultUnknown));
            Assert.That(_h.Http.Sent, Is.Empty);
        }
    }
}
