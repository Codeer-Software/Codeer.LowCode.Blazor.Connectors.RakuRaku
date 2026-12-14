using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using Codeer.LowCode.Blazor.DataIO.Connectors;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>
    /// 偽の HTTP での明細: CSV の行のまとめ方・ページの重ね方 (親で数える)・レコード参照の details・登録と更新の details の形・送る前に断るもの。
    /// Items に明細 Lines (明細キー Key・品名 Product (項目 11)・数量 Qty (項目 12・数値)・出荷日 Ship (項目 13・日付)) を宣言する。
    /// </summary>
    [SetUICulture("en-US")]
    public class DetailClientTest
    {
        public const string Header = FakeHarness.Header + ",明細キー,品名,数量,出荷日";

        static string Metadata(string keyColumn = "Key", string keyItemId = "detailKey") => """
            {
              "Tables": [
                {
                  "Name": "Items",
                  "KeyColumn": "Id",
                  "Columns": [
                    { "Name": "Id", "Header": "ID", "Type": "Number", "Nullable": false, "ReadOnly": true },
                    { "Name": "Name", "Header": "名前", "ItemId": "1", "Type": "String" },
                    { "Name": "Price", "Header": "価格", "ItemId": "2", "Type": "Number" },
                    { "Name": "Day", "Header": "日付", "ItemId": "3", "Type": "Date" }
                  ],
                  "Details": {
                    "Name": "Lines",
                    "KeyColumn": "@KEY",
                    "Columns": [
                      { "Name": "Key", "Header": "明細キー", "ItemId": "@ITEM", "Type": "String" },
                      { "Name": "Product", "Header": "品名", "ItemId": "11", "Type": "String" },
                      { "Name": "Qty", "Header": "数量", "ItemId": "12", "Type": "Number" },
                      { "Name": "Ship", "Header": "出荷日", "ItemId": "13", "Type": "Date" }
                    ]
                  }
                },
                {
                  "Name": "Filtered",
                  "KeyColumn": "Id",
                  "Columns": [
                    { "Name": "Id", "Header": "ID", "Type": "Number", "Nullable": false, "ReadOnly": true },
                    { "Name": "Name", "Header": "名前", "ItemId": "1", "Type": "String" }
                  ]
                }
              ]
            }
            """.Replace("@KEY", keyColumn).Replace("@ITEM", keyItemId);

        static FakeHarness Create(string extra = "", string? metadata = null) => new(extra, metadataJson: metadata ?? Metadata());

        static string Csv(params string[] rows) => Header + "\r\n" + string.Concat(rows.Select(e => e + "\r\n"));

        static ConnectorSelectQuery SelectWithLines() => new()
        {
            Source = new ConnectorRowSource { TableName = "Items" },
            Columns = new() { new ConnectorColumnRef { Name = "Id" }, new ConnectorColumnRef { Name = "Name" }, new ConnectorColumnRef { Name = "Lines" } },
        };

        static JsonArray? Lines(object?[] row) => row[2] == null ? null : JsonNode.Parse((string)row[2]!)!.AsArray();

        static JsonObject Body(SentRequest request) => JsonNode.Parse(request.Body)!.AsObject();

        // ---------------------------------------------------------------- 読む

        [Test]
        public async Task 同じキーの続く行を親1件と明細の行にする()
        {
            using var h = Create();
            h.Http.Csv(Csv(
                "1,机,1000,2026/04/01,1-1,天板,2,2026/04/10",
                "1,机,1000,2026/04/01,1-2,\"脚,金具\",4,",
                "2,椅子,,,,,,",
                //2 行目からの親の列は空でもよい
                "3,棚,500,,3-1,棚板,1.5,",
                ",,,,3-2,支柱,4,"));
            //前のページの最後の親 (明細の行も全部) を重ねて読み、続きが無いことを確かめる
            h.Http.Csv(Csv("3,棚,500,,3-1,棚板,1.5,", ",,,,3-2,支柱,4,"));
            var result = await h.Connector.SelectAsync(SelectWithLines());
            Assert.That(result.Rows.Select(e => e[0]), Is.EqualTo(new object[] { 1m, 2m, 3m }));
            Assert.That(result.Rows[0][2], Is.EqualTo(
                "[{\"Key\":\"1-1\",\"Product\":\"天板\",\"Qty\":2,\"Ship\":\"2026-04-10\"},{\"Key\":\"1-2\",\"Product\":\"脚,金具\",\"Qty\":4,\"Ship\":null}]"));
            //明細が無ければ null
            Assert.That(result.Rows[1][2], Is.Null);
            Assert.That(Lines(result.Rows[2])!.Select(e => e!["Qty"]!.GetValue<decimal>()), Is.EqualTo(new[] { 1.5m, 4m }));
        }

        [Test]
        public void 明細の行のまとめ方に合わなければエラー()
        {
            using var h = Create();
            //続く行の親の列が違う
            h.Http.Csv(Csv("1,机,1000,,1-1,天板,2,", "1,椅子,1000,,1-2,脚,4,"));
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.SelectAsync(SelectWithLines()))!.Message, Does.Contain("different values"));
            //離れた所に同じキー
            h.Http.Csv(Csv("1,机,,,1-1,天板,2,", "2,椅子,,,,,,", "1,机,,,1-2,脚,4,"));
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.SelectAsync(SelectWithLines()))!.Message, Does.Contain("more than once"));
            //明細のキーが空で明細の値がある
            h.Http.Csv(Csv("1,机,,,,天板,2,"));
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.SelectAsync(SelectWithLines()))!.Message, Does.Contain("no key"));
            //同じ明細キーの行が 2 つ
            h.Http.Csv(Csv("1,机,,,1-1,天板,2,", "1,机,,,1-1,脚,4,"));
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.SelectAsync(SelectWithLines()))!.Message, Does.Contain("same key"));
            //明細の見出しが無い
            h.Http.Csv(FakeHarness.Header + "\r\n1,机,,\r\n");
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.SelectAsync(SelectWithLines()))!.Message, Does.Contain("明細キー"));
        }

        [Test]
        public void 明細の値をエラーの文言に入れない()
        {
            using var h = Create();
            h.Http.Csv(Csv("1,机,,,1-1,天板,秘密の数量,"));
            var e = Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.SelectAsync(SelectWithLines()))!;
            Assert.That(e.Message, Does.Contain("Qty").And.Not.Contain("秘密の数量"));
        }

        [Test]
        public async Task ページは親のレコードで数えて重ねる()
        {
            using var h = Create();
            h.Connection.PageSize = 2;
            //1 件目の親 2 件 (明細 3 行)。2 ページ目は 2 件目の親を重ねて読む
            h.Http.Csv(Csv("1,机,,,1-1,天板,1,", "2,椅子,,,2-1,座面,1,", "2,椅子,,,2-2,脚,4,"));
            h.Http.Csv(Csv("2,椅子,,,2-1,座面,1,", "2,椅子,,,2-2,脚,4,", "3,棚,,,,,,"));
            h.Http.Csv(Csv("3,棚,,,,,,"));
            var result = await h.Connector.SelectAsync(SelectWithLines());
            Assert.That(result.Rows.Select(e => e[0]), Is.EqualTo(new object[] { 1m, 2m, 3m }));
            Assert.That(Lines(result.Rows[1])!.Count, Is.EqualTo(2));
            Assert.That(h.Http.Sent.Select(e => Body(e)["offset"]?.GetValue<string>()), Is.EqualTo(new[] { null, "1", "2" }));
            Assert.That(h.Http.Sent.Select(e => Body(e)["limit"]!.GetValue<string>()), Has.All.EqualTo("2"));
        }

        [Test]
        public void 重ねた親の明細が前のページと違えばページがつながらない()
        {
            using var h = Create();
            h.Connection.PageSize = 2;
            //limit・offset が CSV の行で数えられる環境: 1 ページ目は 2 行 (2 件目の親の明細は 1 行目で切れる)
            h.Http.Csv(Csv("1,机,,,1-1,天板,1,", "2,椅子,,,2-1,座面,1,"));
            //offset 1 (行で数えると 2 行目から): 重ねた親 2 はキーは同じだが明細が 2 行ある
            h.Http.Csv(Csv("2,椅子,,,2-1,座面,1,", "2,椅子,,,2-2,脚,4,"));
            var e = Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.SelectAsync(SelectWithLines()))!;
            Assert.That((e.Kind, e.Message.Contains("did not connect")), Is.EqualTo((RakuRakuErrorKind.Unknown, true)));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(2));
        }

        [Test]
        public async Task 数値の明細キーが空白だけのセルは空として扱う()
        {
            //明細のキーを数量 (数値の列) にする
            using var h = Create(metadata: Metadata("Qty"));
            //明細キーが空白だけでほかの明細の列に値がある → キーの無い明細の行のエラー (NullReferenceException にしない)
            h.Http.Csv(Csv("1,机,,,1-1,天板, ,"));
            var e = Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.SelectAsync(SelectWithLines()))!;
            Assert.That((e.Kind, e.Message.Contains("no key")), Is.EqualTo((RakuRakuErrorKind.Unknown, true)));

            //明細の列がどれも空 (キーは空白だけ) なら明細の行なし
            h.Http.Csv(Csv("1,机,,,,, ,"));
            h.Http.Csv(Csv("1,机,,,,, ,"));
            var result = await h.Connector.SelectAsync(SelectWithLines());
            Assert.That((result.Rows.Single()[0], result.Rows.Single()[2]), Is.EqualTo((1m, (object?)null)));
        }

        [Test]
        public void MaxRowsは親のレコードで数える()
        {
            using var h = Create(";MaxRows=2");
            h.Http.Csv(Csv("1,机,,,1-1,天板,1,", "1,机,,,1-2,脚,1,", "1,机,,,1-3,脚,1,", "2,椅子,,,,,,", "3,棚,,,,,,"));
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.SelectAsync(SelectWithLines()))!.Message, Does.Contain("MaxRows"));
            h.Http.Csv(Csv("1,机,,,1-1,天板,1,", "1,机,,,1-2,脚,1,", "1,机,,,1-3,脚,1,", "2,椅子,,,,,,"));
            h.Http.Csv(Csv("2,椅子,,,,,,"));
            Assert.DoesNotThrowAsync(() => h.Connector.SelectAsync(SelectWithLines()));
        }

        [Test]
        public async Task レコード参照のdetailsを読む()
        {
            using var h = Create(";UseRecordViewApi=true");
            h.Http.Success("\"items\":{\"id\":\"4\",\"1\":\"机\",\"2\":\"1,000\",\"3\":\"\",\"details\":[" +
                "{\"detailKey\":\"4-1\",\"line\":\"1\",\"11\":\"天板\",\"12\":\"2\",\"13\":\"2026/04/10\"}," +
                "{\"detailKey\":\"4-2\",\"line\":\"2\",\"11\":\"脚\",\"12\":4,\"13\":\"\"}]}");
            var query = SelectWithLines();
            query.Source.Where = FakeHarness.IdEquals(4m);
            var result = await h.Connector.SelectAsync(query);
            Assert.That(result.Rows.Single()[2], Is.EqualTo(
                "[{\"Key\":\"4-1\",\"Product\":\"天板\",\"Qty\":2,\"Ship\":\"2026-04-10\"},{\"Key\":\"4-2\",\"Product\":\"脚\",\"Qty\":4,\"Ship\":null}]"));

            //details が無い応答は CSV エクスポートで読み直す
            h.Http.Success("\"items\":{\"id\":\"4\",\"1\":\"机\",\"2\":\"\",\"3\":\"\"}");
            h.Http.Csv(Csv("4,机,,,4-1,天板,2,"));
            h.Http.Csv(Csv("4,机,,,4-1,天板,2,"));
            result = await h.Connector.SelectAsync(query);
            Assert.That(Lines(result.Rows.Single())!.Single()!["Key"]!.GetValue<string>(), Is.EqualTo("4-1"));
            Assert.That(h.Http.Sent.Skip(1).Select(e => e.Uri.AbsolutePath.Split('/')[^3]), Is.EqualTo(new[] { "view", "csvexport", "csvexport" }));
        }

        [Test]
        public void 明細の列は条件と並びと集計に使えない()
        {
            using var h = Create();
            var query = SelectWithLines();
            query.Source.Where = new ConnectorCompareCondition { Column = new ConnectorColumnRef { Name = "Lines" }, Comparison = ConnectorComparison.Equal, Value = "x" };
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.SelectAsync(query))!.Kind, Is.EqualTo(RakuRakuErrorKind.NotSupported));
            query = SelectWithLines();
            query.OrderBy.Add(new ConnectorColumnOrder { Column = new ConnectorColumnRef { Name = "Lines" } });
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.SelectAsync(query))!.Kind, Is.EqualTo(RakuRakuErrorKind.NotSupported));
            Assert.That(h.Http.Sent, Is.Empty);
        }

        // ---------------------------------------------------------------- 登録

        [Test]
        public async Task 登録の明細は書ける列の値のある項目だけ送る()
        {
            using var h = Create();
            h.Http.Success("\"id\":\"9\"");
            await h.Connector.InsertAsync(FakeHarness.Insert(("Name", "机"),
                //明細キー (レコードのコピーで写ったもの) は黙って外す
                ("Lines", "[{\"Key\":\"1-1\",\"Product\":\"天板\",\"Qty\":2,\"Ship\":\"2026-04-10T00:00:00\"},{\"Product\":\"脚\",\"Qty\":\"4\",\"Ship\":null}]")));
            Assert.That(h.Http.Sent.Single().Body, Is.EqualTo(
                "{\"dbSchemaId\":\"10\",\"values\":{\"1\":\"机\",\"details\":[{\"11\":\"天板\",\"12\":\"2\",\"13\":\"2026-04-10\"},{\"11\":\"脚\",\"12\":\"4\"}]}}"));

            //行が無ければ details を送らない
            h.Http.Success("\"id\":\"10\"");
            await h.Connector.InsertAsync(FakeHarness.Insert(("Name", "椅子"), ("Lines", null)));
            Assert.That(Body(h.Http.Sent[1])["values"]!.AsObject().ContainsKey("details"), Is.False);
        }

        [Test]
        public void 登録の明細の形が違えば送らない()
        {
            using var h = Create();
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.InsertAsync(FakeHarness.Insert(("Lines", "{}"))))!.Kind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.InsertAsync(FakeHarness.Insert(("Lines", "[1]"))))!.Kind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));
            var e = Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.InsertAsync(FakeHarness.Insert(("Lines", "[{\"Qty\":\"秘密\"}]"))))!;
            Assert.That(e.Message, Does.Contain("Qty").And.Not.Contain("秘密"));
            Assert.That(h.Http.Sent, Is.Empty);
        }

        // ---------------------------------------------------------------- 更新

        //更新の前の確かめ (CSV エクスポート 2 回: 1 件 + 重ねた 1 件)
        static void Current(FakeHarness h, params string[] rows)
        {
            h.Http.Csv(Csv(rows));
            h.Http.Csv(Csv(rows));
        }

        static readonly string[] TwoLines = { "4,机,,,4-1,天板,2,", "4,机,,,4-2,脚,4," };

        [Test]
        public async Task 更新は今の行を全部送り新しい行を後ろに足す()
        {
            using var h = Create();
            Current(h, TwoLines);
            h.Http.Success("\"id\":\"4\"");
            var result = await h.Connector.UpdateAsync(FakeHarness.Update(4m,
                ("Lines", "[{\"Key\":\"4-1\",\"Product\":\"天板\",\"Qty\":3,\"Ship\":null},{\"Key\":\"4-2\",\"Product\":\"脚\",\"Qty\":4},{\"Product\":\"金具\",\"Qty\":8}]")));
            Assert.That(result.IsUpdated, Is.True);
            //今の行は明細キーと行の JSON にある書ける列 (空は空の文字)。新しい行は値のある書ける列
            Assert.That(h.Http.Sent[2].Body, Is.EqualTo(
                "{\"dbSchemaId\":\"10\",\"id\":\"4\",\"updateDetailKeyId\":\"detailKey\",\"values\":{\"details\":[" +
                "{\"detailKey\":\"4-1\",\"11\":\"天板\",\"12\":\"3\",\"13\":\"\"},{\"detailKey\":\"4-2\",\"11\":\"脚\",\"12\":\"4\"},{\"11\":\"金具\",\"12\":\"8\"}]}}"));
        }

        [Test]
        public async Task 明細を送らない更新はdetailsを付けない()
        {
            using var h = Create();
            Current(h, TwoLines);
            h.Http.Success("\"id\":\"4\"");
            await h.Connector.UpdateAsync(FakeHarness.Update(4m, ("Name", "大きな机")));
            Assert.That(h.Http.Sent[2].Body, Is.EqualTo("{\"dbSchemaId\":\"10\",\"id\":\"4\",\"values\":{\"1\":\"大きな机\"}}"));
        }

        [TestCase("[{\"Key\":\"4-1\",\"Product\":\"天板\"}]", RakuRakuErrorKind.NotSupported, "removed", TestName = "行を消すのは断る")]
        [TestCase("[{\"Key\":\"4-2\"},{\"Key\":\"4-1\"}]", RakuRakuErrorKind.NotSupported, "reordered", TestName = "行の並べ替えは断る")]
        [TestCase("[{\"Key\":\"4-1\"},{\"Product\":\"金具\"},{\"Key\":\"4-2\"}]", RakuRakuErrorKind.NotSupported, "reordered", TestName = "今の行の前に新しい行は断る")]
        [TestCase("[{\"Key\":\"4-1\"},{\"Key\":\"4-1\"},{\"Key\":\"4-2\"}]", RakuRakuErrorKind.InvalidRequest, "same key", TestName = "同じキーの行は断る")]
        [TestCase("[{\"Key\":\"4-1\"},{\"Key\":\"4-2\"},{\"Key\":\"4-9\",\"Product\":\"x\"}]", RakuRakuErrorKind.Conflict, "detail key", TestName = "今の明細に無い明細キーは断る")]
        public void 送る前に断る明細の更新(string lines, RakuRakuErrorKind kind, string message)
        {
            using var h = Create();
            Current(h, TwoLines);
            var e = Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.UpdateAsync(FakeHarness.Update(4m, ("Lines", lines))))!;
            Assert.That(e.Kind, Is.EqualTo(kind));
            Assert.That(e.Message, Does.Contain(message));
            Assert.That(h.Http.Sent.Where(x => x.Uri.AbsolutePath.Contains("update")), Is.Empty);
        }

        [Test]
        public void 今の行が無いのに明細を空にする更新は何も送らない()
        {
            using var h = Create();
            Current(h, "4,机,,,,,,");
            Assert.DoesNotThrowAsync(() => h.Connector.UpdateAsync(FakeHarness.Update(4m, ("Lines", null))));
            Assert.That(h.Http.Sent.Where(x => x.Uri.AbsolutePath.Contains("update")), Is.Empty);
            //今の行があれば空にできない
            Current(h, TwoLines);
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.UpdateAsync(FakeHarness.Update(4m, ("Lines", "[]"))))!.Kind, Is.EqualTo(RakuRakuErrorKind.NotSupported));
        }

        [Test]
        public async Task 重複不可項目で行を指す明細()
        {
            //明細の品名 (項目 11) を重複不可項目として行を指す
            using var u = Create(metadata: Metadata("Product", "detailKey"));
            Current(u, TwoLines);
            u.Http.Success("\"id\":\"4\"");
            await u.Connector.UpdateAsync(FakeHarness.Update(4m, ("Lines", "[{\"Key\":\"4-1\",\"Product\":\"天板\",\"Qty\":5},{\"Key\":\"4-2\",\"Product\":\"脚\"},{\"Product\":\"金具\"}]")));
            //明細キー (読み取り専用) は送らず、品名で指す
            Assert.That(u.Http.Sent[2].Body, Is.EqualTo(
                "{\"dbSchemaId\":\"10\",\"id\":\"4\",\"updateDetailKeyId\":\"11\",\"values\":{\"details\":[" +
                "{\"11\":\"天板\",\"12\":\"5\"},{\"11\":\"脚\"},{\"11\":\"金具\"}]}}"));

            //新しい行に品名が無ければ断る
            Current(u, TwoLines);
            var e = Assert.ThrowsAsync<RakuRakuException>(() => u.Connector.UpdateAsync(FakeHarness.Update(4m, ("Lines", "[{\"Product\":\"天板\"},{\"Product\":\"脚\"},{\"Qty\":1}]"))))!;
            Assert.That(e.Kind, Is.EqualTo(RakuRakuErrorKind.InvalidRequest));

            //今の行の明細キーを変えた (読み取り専用) は断る
            Current(u, TwoLines);
            e = Assert.ThrowsAsync<RakuRakuException>(() => u.Connector.UpdateAsync(FakeHarness.Update(4m, ("Lines", "[{\"Key\":\"9-9\",\"Product\":\"天板\"},{\"Product\":\"脚\"}]"))))!;
            Assert.That(e.Message, Does.Contain("read-only"));
        }

        [Test]
        public void 明細の宣言の誤りはエラー()
        {
            void Fails(string json, string message)
            {
                using var h = new FakeHarness(metadataJson: json);
                var e = Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.GetTableDefinitionAsync("Items"))!;
                Assert.That(e.Message, Does.Contain(message));
            }
            Fails(Metadata("Nothing"), "KeyColumn");
            Fails(Metadata().Replace("\"ItemId\": \"detailKey\", ", string.Empty), "no ItemId");
            Fails(Metadata().Replace("\"Name\": \"Lines\"", "\"Name\": \"Name\""), "also a column");
            Fails(Metadata().Replace("\"Header\": \"品名\"", "\"Header\": \"名前\""), "same header");
            Fails(Metadata("Product", "detailKey").Replace("\"ItemId\": \"11\", \"Type\": \"String\"", "\"ItemId\": \"11\", \"Type\": \"String\", \"ReadOnly\": true"), "ReadOnly");
        }

        [Test]
        public async Task 明細の列は表の定義で文字の列()
        {
            using var h = Create();
            var definition = (await h.Connector.GetTableDefinitionAsync("Items"))!;
            var lines = definition.Columns.Single(e => e.Name == "Lines");
            Assert.That((lines.NetTypeFullName, lines.IsNullable), Is.EqualTo((typeof(string).FullName, true)));
            Assert.That(definition.Columns.Select(e => e.Name), Does.Not.Contain("Product"));
        }
    }
}
