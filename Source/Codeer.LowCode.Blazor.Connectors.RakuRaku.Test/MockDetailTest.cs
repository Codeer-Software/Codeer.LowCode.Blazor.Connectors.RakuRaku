using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using Codeer.LowCode.Blazor.DataIO;
using Codeer.LowCode.Blazor.DesignLogic;
using Codeer.LowCode.Blazor.Repository;
using Codeer.LowCode.Blazor.Repository.Data;
using Codeer.LowCode.Blazor.Repository.Design;
using Codeer.LowCode.Blazor.Repository.Match;
using RakuRaku.Mock;
using System.Globalization;
using System.Text.Json.Nodes;
using static Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness.TestUtil;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>
    /// モック + 本物のコネクター + 本体の ModuleDataIO での明細: 受注の明細つきの一覧画面設定 (2102) の表 OrderLines と、
    /// 明細 Lines (ListField の DbColumn + 行モジュール OrderLine の JsonField)。一覧・詳細・行を直す・足す・消す (断る)・親と一緒に作る・ページをまたぐ親・削除。
    /// </summary>
    [SetUICulture("en-US")]
    [NonParallelizable]
    [TestFixture(false)]
    [TestFixture(true)]
    public class MockDetailTest
    {
        readonly bool _useView;
        MockHarness _h = null!;

        /// <param name="useView">接続文字列の UseRecordViewApi (Id での 1 件読みにレコード参照 API を使うか)。</param>
        public MockDetailTest(bool useView) => _useView = useView;

        public const string Tables = MockHarness.Tables + ",OrderLines:102:2102";

        static string Metadata()
        {
            var file = JsonNode.Parse(MockHarness.MetadataJson)!.AsObject();
            file["Tables"]!.AsArray().Add(JsonNode.Parse("""
                {
                  "Name": "OrderLines",
                  "KeyColumn": "Id",
                  "Columns": [
                    { "Name": "Id", "Header": "ID", "Type": "Number", "Nullable": false, "ReadOnly": true },
                    { "Name": "OrderNo", "Header": "受注番号", "ItemId": "1101", "Type": "String" },
                    { "Name": "Title", "Header": "件名", "ItemId": "1102", "Type": "String", "Nullable": false },
                    { "Name": "Amount", "Header": "金額", "ItemId": "1104", "Type": "Number" },
                    { "Name": "Updated", "Header": "更新日時", "ItemId": "updateDate", "Type": "DateTime", "ReadOnly": true }
                  ],
                  "Details": {
                    "Name": "Lines",
                    "KeyColumn": "Key",
                    "Columns": [
                      { "Name": "Key", "Header": "明細キー", "ItemId": "detailKey", "Type": "String" },
                      { "Name": "Product", "Header": "品名", "ItemId": "1201", "Type": "String" },
                      { "Name": "Quantity", "Header": "数量", "ItemId": "1202", "Type": "Number" },
                      { "Name": "UnitPrice", "Header": "単価", "ItemId": "1203", "Type": "Number" },
                      { "Name": "Code", "Header": "明細番号", "ItemId": "1204", "Type": "String" },
                      { "Name": "Delivery", "Header": "納品日", "ItemId": "1205", "Type": "Date" }
                    ]
                  }
                }
                """));
            return file.ToJsonString();
        }

        static void AddModules(DesignData d)
        {
            var modules = (IEditableModuleDesign)d.Modules;
            var order = new ModuleDesign { Name = "OrderWithLines", DataSourceName = DataSourceName, DbTable = "OrderLines", CanCreate = true, CanUpdate = true, CanDelete = true };
            order.Fields.Add(new IdFieldDesign { Name = "Id", DbColumn = "Id" });
            order.Fields.Add(new TextFieldDesign { Name = "OrderNo", DbColumn = "OrderNo" });
            order.Fields.Add(new TextFieldDesign { Name = "Title", DbColumn = "Title" });
            order.Fields.Add(new NumberFieldDesign { Name = "Amount", DbColumn = "Amount" });
            order.Fields.Add(new DateTimeFieldDesign { Name = "Updated", DbColumn = "Updated" });
            order.Fields.Add(new ListFieldDesign
            {
                Name = "Lines",
                DbColumn = "Lines",
                SearchCondition = new SearchCondition("OrderLine") { LimitCount = null },
                CanCreate = true,
                CanUpdate = true,
                CanDelete = true,
            });
            modules.Add(order);

            //明細の行モジュール (ルートの JsonField "Json" とノードに結線したフィールド。明細キー Key は結線せずに行の JSON に残す)
            var line = new ModuleDesign { Name = "OrderLine" };
            var json = new JsonFieldDesign { Name = "Json" };
            json.JsonFieldSettings.JsonNodes.Add(new JsonFieldNodeSettings { Key = "Product", NodeType = JsonNodeType.Text });
            json.JsonFieldSettings.JsonNodes.Add(new JsonFieldNodeSettings { Key = "Quantity", NodeType = JsonNodeType.Number });
            json.JsonFieldSettings.JsonNodes.Add(new JsonFieldNodeSettings { Key = "UnitPrice", NodeType = JsonNodeType.Number });
            json.JsonFieldSettings.JsonNodes.Add(new JsonFieldNodeSettings { Key = "Code", NodeType = JsonNodeType.Text });
            json.JsonFieldSettings.JsonNodes.Add(new JsonFieldNodeSettings { Key = "Delivery", NodeType = JsonNodeType.Date });
            line.Fields.Add(json);
            line.Fields.Add(new TextFieldDesign { Name = "Product", DbColumn = "Product" });
            line.Fields.Add(new NumberFieldDesign { Name = "Quantity", DbColumn = "Quantity" });
            line.Fields.Add(new NumberFieldDesign { Name = "UnitPrice", DbColumn = "UnitPrice" });
            line.Fields.Add(new TextFieldDesign { Name = "Code", DbColumn = "Code" });
            line.Fields.Add(new DateFieldDesign { Name = "Delivery", DbColumn = "Delivery" });
            modules.Add(line);
        }

        static Task<MockHarness> StartAsync(bool useView, int? pageSize = null)
            => MockHarness.StartAsync($"Provider=RakuRakuHanbai;Url={MockHarness.Url};ApiToken={MockRakuRakuHanbai.ApiToken};Tables={Tables}",
                AddModules, pageSize, Metadata(), useView);

        [SetUp]
        public async Task SetUp() => _h = await StartAsync(_useView);

        [TearDown]
        public async Task TearDown() => await _h.DisposeAsync();

        MockRecord Order(long id) => _h.Orders.Records.Single(e => e.Id == id);

        async Task<ModuleData> ReadAsync(long id) => (await _h.GetByIdAsync("OrderWithLines", id.ToString(CultureInfo.InvariantCulture)))!;

        //行が無い明細は列が null で、本体は null の列のフィールドのデータを作らない (行なし = データなし)
        static ListFieldData Lines(ModuleData order) => Field<ListFieldData>(order, "Lines") ?? new ListFieldData();

        static string? Key(ModuleData line) => JsonNode.Parse(Field<JsonFieldData>(line, "Json")!.Value!)!["Key"]?.GetValue<string>();

        async Task<ModuleSubmitResult> SaveLinesAsync(long id, ListFieldData lines)
        {
            var update = new ModuleData { Name = "OrderWithLines" };
            update.Fields["Id"] = new IdFieldData { Value = id.ToString(CultureInfo.InvariantCulture) };
            update.Fields["Lines"] = lines;
            _h.ClearRequests();
            return (await _h.SubmitAsync(new ModuleSubmitData { ModuleName = "OrderWithLines", Id = id.ToString(CultureInfo.InvariantCulture), Update = new() { update } })).Single();
        }

        static ModuleData NewLine(string product, decimal? quantity, decimal? price, string? code = null)
        {
            var line = new ModuleData { Name = "OrderLine" };
            line.Fields["Product"] = new TextFieldData { Value = product };
            line.Fields["Quantity"] = new NumberFieldData { Value = quantity };
            line.Fields["UnitPrice"] = new NumberFieldData { Value = price };
            if (code != null) line.Fields["Code"] = new TextFieldData { Value = code };
            return line;
        }

        static void AssertSucceeded(ModuleSubmitResult result) => Assert.That(result.ExceptionMessage, Is.Null.Or.Empty, result.ExceptionMessage);

        // ---------------------------------------------------------------- 読む

        [Test]
        public async Task 一覧で親ごとに明細を読む()
        {
            var items = (await _h.IO.GetListAsync(new SearchCondition("OrderWithLines") { LimitCount = null }, 0)).Items.OrderBy(e => long.Parse(Id(e), CultureInfo.InvariantCulture)).ToList();
            Assert.That(items.Select(Id), Is.EqualTo(Enumerable.Range(1, 15).Select(e => e.ToString(CultureInfo.InvariantCulture))));
            Assert.That(items.Select(e => Lines(e).Children.Count), Is.EqualTo(new[] { 2, 0, 0, 3, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0 }));
            //親の列は明細の行ごとに繰り返されても 1 件
            Assert.That(items.Select(e => Text(e, "OrderNo")).Take(4), Is.EqualTo(new[] { "J-0001", "J-0002", "J-0003", "J-0004" }));
        }

        [Test]
        public async Task 詳細で明細を読む()
        {
            var order = await ReadAsync(4);
            var lines = Lines(order).Children;
            Assert.That(lines.Select(e => Text(e, "Product")), Is.EqualTo(new[] { "検査用センサー", "取付金具", "配線一式" }));
            Assert.That(lines.Select(e => Number(e, "Quantity")), Is.EqualTo(new decimal?[] { 10m, 20m, 1m }));
            Assert.That(lines.Select(e => Field<DateFieldData>(e, "Delivery")?.Value), Is.EqualTo(new DateOnly?[] { new(2026, 3, 10), new(2026, 3, 10), null }));
            //明細キー (結線していない) は行の JSON に入る (キー項目の受注番号-行番号)
            Assert.That(lines.Select(Key), Is.EqualTo(new[] { "J-0004-1", "J-0004-2", "J-0004-3" }));
            Assert.That(Lines(await ReadAsync(2)).Children, Is.Empty);
            Assert.That(_h.Views, _useView ? Is.Not.Empty : Is.Empty);
        }

        [Test]
        public async Task 明細のある親がページをまたいでも読める()
        {
            await using var h = await StartAsync(_useView, pageSize: 2);
            var items = (await h.IO.GetListAsync(new SearchCondition("OrderWithLines") { LimitCount = null }, 0)).Items.OrderBy(e => long.Parse(Id(e), CultureInfo.InvariantCulture)).ToList();
            Assert.That(items.Select(e => Lines(e).Children.Count), Is.EqualTo(new[] { 2, 0, 0, 3, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0 }));
            //親 2 件ずつ (1 件を重ねる) で読む
            Assert.That(h.Exports.Select(e => MockHarness.Body(e)["offset"]?.GetValue<string>()), Is.EqualTo(new[] { null, "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14" }));
        }

        // ---------------------------------------------------------------- 書く

        [Test]
        public async Task 行を直すと明細キーはそのまま()
        {
            var lines = Lines(await ReadAsync(4));
            Field<NumberFieldData>(lines.Children[1], "Quantity")!.Value = 30;

            AssertSucceeded(await SaveLinesAsync(4, lines));

            var details = Order(4).Details;
            Assert.That(details.Select(e => e.Line), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(details.Select(e => e.Get("1202")), Is.EqualTo(new[] { "10", "30", "1" }));
            //今の行を全部、明細キーで送る
            var body = MockHarness.Body(_h.Requests("apirecord/update").Single());
            Assert.That(body["updateDetailKeyId"]!.GetValue<string>(), Is.EqualTo("detailKey"));
            Assert.That(body["values"]!["details"]!.AsArray().Select(e => e!["detailKey"]!.GetValue<string>()), Is.EqualTo(new[] { "J-0004-1", "J-0004-2", "J-0004-3" }));
            Assert.That(Lines(await ReadAsync(4)).Children.Select(e => Number(e, "Quantity")), Is.EqualTo(new decimal?[] { 10m, 30m, 1m }));
        }

        [Test]
        public async Task 行を足す()
        {
            var lines = Lines(await ReadAsync(1));
            lines.Children.Add(NewLine("キャビネット", 1, 38000, "D-0101"));

            AssertSucceeded(await SaveLinesAsync(1, lines));

            var details = Order(1).Details;
            Assert.That(details.Select(e => e.Get("1201")), Is.EqualTo(new[] { "事務机 (幅 1200)", "袖机", "キャビネット" }));
            Assert.That(details[2].Line, Is.EqualTo(3));
            var reread = Lines(await ReadAsync(1)).Children;
            Assert.That(reread.Select(Key), Is.EqualTo(new[] { "J-0001-1", "J-0001-2", "J-0001-3" }));
            Assert.That(Text(reread[2], "Code"), Is.EqualTo("D-0101"));
        }

        [Test]
        public async Task 明細の無い親に行を足す()
        {
            var lines = Lines(await ReadAsync(2));
            lines.Children.Add(NewLine("椅子 (肘付き)", 6, 7500));
            AssertSucceeded(await SaveLinesAsync(2, lines));
            Assert.That(Order(2).Details.Select(e => e.Get("1202")), Is.EqualTo(new[] { "6" }));
        }

        [Test]
        public async Task 行を消すのは書く前に断る()
        {
            var lines = Lines(await ReadAsync(4));
            lines.Children.RemoveAt(1);

            var result = await SaveLinesAsync(4, lines);
            Assert.That(result.ExceptionMessage, Does.Contain("cannot be removed"));
            Assert.That(Order(4).Details, Has.Count.EqualTo(3));
            Assert.That(_h.Requests("apirecord/update"), Is.Empty);
        }

        [Test]
        public async Task 親と一緒に明細を作る()
        {
            var add = new ModuleData { Name = "OrderWithLines" };
            add.Fields["Id"] = IdFieldData.NewId();
            add.Fields["Title"] = new TextFieldData { Value = "会議室の備品" };
            var lines = new ListFieldData();
            lines.Children.Add(NewLine("会議テーブル", 2, 45000));
            lines.Children.Add(NewLine("ホワイトボード", 1, 18000));
            add.Fields["Lines"] = lines;

            var result = (await _h.SubmitAsync(new ModuleSubmitData { ModuleName = "OrderWithLines", Id = ((IdFieldData)add.Fields["Id"]).Value!, Add = new() { add } })).Single();
            AssertSucceeded(result);

            var record = _h.Orders.Records.Last();
            Assert.That(record.Get("1102"), Is.EqualTo("会議室の備品"));
            Assert.That(record.Details.Select(e => e.Get("1201")), Is.EqualTo(new[] { "会議テーブル", "ホワイトボード" }));
            var regist = MockHarness.Body(_h.Requests("apirecord/regist").Single());
            Assert.That(regist["values"]!["details"]!.AsArray(), Has.Count.EqualTo(2));
            Assert.That(Lines(await ReadAsync(record.Id)).Children.Select(e => Number(e, "UnitPrice")), Is.EqualTo(new decimal?[] { 45000m, 18000m }));
        }

        // ---------------------------------------------------------------- 自動保存 (AutoSubmitField) と同じ送り方
        //自動保存 (本体の軽量の保存) は保存の後にレコードを読み直さない。明細 (ListField の DbColumn) の行は変更の状態が残り、
        //次の自動保存でも明細を全部送り直す (本体の ListField.AcceptChanges)。足した行は楽楽販売が付けた明細キーを持たないまま送り直される

        [Test]
        public async Task 自動保存のように足した行を明細キーなしで送り直すと書く前に断る()
        {
            AssertSucceeded(await SaveLinesAsync(1, await LinesWithNewLineAsync(1, "キャビネット", "D-0101")));
            Assert.That(Order(1).Details, Has.Count.EqualTo(3));

            //画面に残っている明細 (読んだ 2 行 + 明細キーの無い足した行) をそのまま送り直す
            var result = await SaveLinesAsync(1, await LinesWithNewLineAsync(1, "キャビネット", "D-0101"));
            //今の明細の 3 行目 (足した行) が送る明細に無いので、行の削除として書く前に断る。行は二重にならない
            Assert.That(result.ExceptionMessage, Does.Contain("cannot be removed"));
            Assert.That(result.ExceptionMessage, Does.Contain("reload the record"));
            Assert.That(Order(1).Details.Select(e => e.Get("1201")), Is.EqualTo(new[] { "事務机 (幅 1200)", "袖机", "キャビネット" }));
            Assert.That(_h.Requests("apirecord/update"), Is.Empty);
        }

        [Test]
        public async Task 重複不可項目で指す明細は足した行を送り直しても行は増えない()
        {
            await using var h = await MockHarness.StartAsync($"Provider=RakuRakuHanbai;Url={MockHarness.Url};ApiToken={MockRakuRakuHanbai.ApiToken};Tables={Tables}",
                AddModules, null, Metadata().Replace("\"KeyColumn\":\"Key\"", "\"KeyColumn\":\"Code\""), _useView);
            //明細番号で行を指すので、明細番号の無いモックの行 (受注 4 の 3 行目) に値を入れる
            foreach (var row in h.Orders.Records.SelectMany(e => e.Details).Where(e => string.IsNullOrEmpty(e.Get("1204"))))
                row.Values["1204"] = "D-9" + row.Line.ToString("000", CultureInfo.InvariantCulture);
            async Task<ModuleSubmitResult> SaveAsync()
            {
                var lines = Lines((await h.GetByIdAsync("OrderWithLines", "1"))!);
                //2 回目も 1 回目の前に読んだ形 (2 行) + 足した行 (読み直さない)
                lines.Children.RemoveRange(2, lines.Children.Count - 2);
                lines.Children.Add(NewLine("キャビネット", 1, 38000, "D-0101"));
                var update = new ModuleData { Name = "OrderWithLines" };
                update.Fields["Id"] = new IdFieldData { Value = "1" };
                update.Fields["Lines"] = lines;
                return (await h.SubmitAsync(new ModuleSubmitData { ModuleName = "OrderWithLines", Id = "1", Update = new() { update } })).Single();
            }

            AssertSucceeded(await SaveAsync());
            AssertSucceeded(await SaveAsync());
            var details = h.Orders.Records.Single(e => e.Id == 1).Details;
            Assert.That(details.Select(e => e.Get("1204")), Is.EqualTo(new[] { "D-0001", "D-0002", "D-0101" }));
        }

        //1 回目の保存の前に読んだ形 (今の明細の先頭 2 行) に、明細キーの無い新しい行を足したもの (画面に残っている明細)
        async Task<ListFieldData> LinesWithNewLineAsync(long id, string product, string code)
        {
            var lines = Lines(await ReadAsync(id));
            lines.Children.RemoveRange(2, lines.Children.Count - 2);
            lines.Children.Add(NewLine(product, 1, 38000, code));
            return lines;
        }

        [Test]
        public async Task 明細の入力エラーは書いていない()
        {
            //品名は必須
            var lines = Lines(await ReadAsync(1));
            lines.Children.Add(NewLine(string.Empty, 1, 1));
            var result = await SaveLinesAsync(1, lines);
            Assert.That(result.ExceptionMessage, Does.Contain("1201"));
            Assert.That(Order(1).Details, Has.Count.EqualTo(2));
        }

        [Test]
        public async Task 明細のあるレコードを削除する()
        {
            var results = await _h.SubmitAsync(Delete("OrderWithLines", "4"));
            AssertSucceeded(results.Single());
            Assert.That(_h.Orders.Records.Any(e => e.Id == 4), Is.False);
            Assert.That(await _h.GetByIdAsync("OrderWithLines", "4"), Is.Null);
        }

        [Test]
        public async Task 明細の値での検索は本体が断る()
        {
            var search = new SearchCondition("OrderWithLines") { LimitCount = null, Condition = MultiMatchCondition.And(Match("Lines.Product.Value", MatchComparison.Equal, "袖机")) };
            Assert.That(async () => await _h.IO.GetListAsync(search, 0), Throws.Exception);
            await Task.CompletedTask;
        }
    }
}
