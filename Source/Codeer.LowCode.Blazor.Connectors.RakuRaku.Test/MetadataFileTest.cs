using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using Codeer.LowCode.Blazor.DesignLogic;
using RakuRaku.Mock;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>メタ情報のファイル: 更新 (CSV の見出しから)・人が書いた設定を保つ・無くなった見出しを知らせる・壊れたファイル・配られたデザインからの読み出し。</summary>
    [SetUICulture("en-US")]
    [NonParallelizable]
    public class MetadataFileTest
    {
        MockHarness _h = null!;
        string _project = string.Empty;

        [SetUp]
        public async Task SetUp()
        {
            _h = await MockHarness.StartAsync();
            _project = TestUtil.CreateTempProject();
        }

        [TearDown]
        public async Task TearDown()
        {
            await _h.DisposeAsync();
            TestUtil.DeleteDirectory(_project);
        }

        static JsonObject Table(JsonObject file, string name) => file["Tables"]!.AsArray().Single(e => e!["Name"]!.GetValue<string>() == name)!.AsObject();

        static List<string> Headers(JsonObject table) => table["Columns"]!.AsArray().Select(e => e!["Header"]!.GetValue<string>()).ToList();

        [Test]
        public async Task 新しいファイルは見出しを文字の列にしてIDをキーにする()
        {
            var result = await HanbaiMetadataFile.UpdateAsync(_h.Connection, _project);
            Assert.That(result.FileName, Is.EqualTo("rakurakuhanbai.RR.metadata.json"));
            Assert.That(result.Tables.Select(e => e.Name), Is.EqualTo(new[] { "ActiveCustomers", "Customers", "Orders" }));
            Assert.That(result.Tables.All(e => e.IsNewTable && !e.KeyColumnMissing && e.MissingHeaders.Count == 0), Is.True);

            //1 件だけ頼む
            Assert.That(_h.Exports.Select(e => MockHarness.Body(e)["limit"]!.GetValue<string>()), Has.All.EqualTo("1"));

            var text = TestUtil.ReadMetadata(_project)!;
            //接続文字列・トークン・レコードの中身は入れない
            Assert.That(text, Does.Not.Contain(MockRakuRakuHanbai.ApiToken).And.Not.Contain("localhost").And.Not.Contain("架空商事"));
            var file = JsonNode.Parse(text)!.AsObject();
            var customers = Table(file, "Customers");
            Assert.That(customers["KeyColumn"]!.GetValue<string>(), Is.EqualTo("ID"));
            Assert.That(Headers(customers), Is.EqualTo(new[] { "ID", "顧客コード", "顧客名", "業種", "地域", "与信限度額", "取引開始日", "取引状況", "削除日時", "登録日時", "更新日時" }));
            var name = customers["Columns"]!.AsArray()[2]!;
            Assert.That(name["Type"]!.GetValue<string>(), Is.EqualTo("String"));
            Assert.That(name["Name"]!.GetValue<string>(), Is.EqualTo("顧客名"));

            //そのまま使える (全部文字の列)
            var connector = new HanbaiConnector(_h.Connection, HanbaiMetadataFile.FromProject(_project));
            var definition = await connector.GetTableDefinitionAsync("Customers");
            Assert.That(definition!.Columns.Select(e => e.NetTypeFullName).Distinct(), Is.EquivalentTo(new[] { typeof(decimal).FullName, typeof(string).FullName }));
        }

        [Test]
        public async Task 人が書いた設定を保ち新しい見出しを足し無くなった見出しを知らせる()
        {
            //Orders の "旧項目" は CSV に無い
            var json = MockHarness.MetadataJson.Replace(
                "{ \"Name\": \"OrderNo\", \"Header\": \"受注番号\", \"ItemId\": \"1101\", \"Type\": \"String\" },",
                "{ \"Name\": \"OrderNo\", \"Header\": \"受注番号\", \"ItemId\": \"1101\", \"Type\": \"String\" },\n{ \"Name\": \"Old\", \"Header\": \"旧項目\", \"Type\": \"String\" },");
            TestUtil.WriteMetadata(_project, json);
            _h.Mock.ExtraHeaders[MockRakuRakuHanbai.CustomerDb] = new() { "備考", "Name" };

            var result = await HanbaiMetadataFile.UpdateAsync(_h.Connection, _project);
            var customers = result.Tables.Single(e => e.Name == "Customers");
            Assert.That(customers.IsNewTable, Is.False);
            Assert.That(customers.AddedHeaders, Is.EqualTo(new[] { "備考", "Name" }));
            Assert.That(result.Tables.Single(e => e.Name == "Orders").MissingHeaders, Is.EqualTo(new[] { "旧項目" }));

            var file = JsonNode.Parse(TestUtil.ReadMetadata(_project)!)!.AsObject();
            var table = Table(file, "Customers");
            var columns = table["Columns"]!.AsArray();
            //人が書いた型・項目 ID・キーを保つ
            Assert.That(table["KeyColumn"]!.GetValue<string>(), Is.EqualTo("Id"));
            var credit = columns.Single(e => e!["Name"]!.GetValue<string>() == "Credit")!;
            Assert.That((credit["Type"]!.GetValue<string>(), credit["ItemId"]!.GetValue<string>()), Is.EqualTo(("Number", "1005")));
            //既にある列名と重なる見出しは _2 を付ける
            Assert.That(columns.Select(e => e!["Name"]!.GetValue<string>()), Does.Contain("備考").And.Contain("Name_2"));
            //無くなった見出しの列は消さない
            Assert.That(Headers(Table(file, "Orders")), Does.Contain("旧項目"));
        }

        [Test]
        public void 壊れたファイルは上書きしない()
        {
            TestUtil.WriteMetadata(_project, "{ \"Tables\": [ { \"Name\": ");
            Assert.ThrowsAsync<RakuRakuException>(() => HanbaiMetadataFile.UpdateAsync(_h.Connection, _project));
            Assert.That(TestUtil.ReadMetadata(_project), Is.EqualTo("{ \"Tables\": [ { \"Name\": "));
        }

        [Test]
        public void 読めない見出しがあればファイルを変えない()
        {
            TestUtil.WriteMetadata(_project, MockHarness.MetadataJson);
            _h.Mock.FailNext(new MockFault(MockFaultKind.Status, 401));
            Assert.ThrowsAsync<RakuRakuException>(() => HanbaiMetadataFile.UpdateAsync(_h.Connection, _project));
            Assert.That(TestUtil.ReadMetadata(_project), Is.EqualTo(MockHarness.MetadataJson));
        }

        [Test]
        public async Task メタ情報の誤りはエラー()
        {
            async Task<RakuRakuException> FailsAsync(string json)
            {
                TestUtil.WriteMetadata(_project, json);
                var connector = new HanbaiConnector(_h.Connection, HanbaiMetadataFile.FromProject(_project));
                var e = Assert.ThrowsAsync<RakuRakuException>(() => connector.GetTableDefinitionAsync("Customers"))!;
                await Task.CompletedTask;
                return e;
            }
            await FailsAsync("not json");
            await FailsAsync(MockHarness.MetadataJson.Replace("\"KeyColumn\": \"Id\",", "\"KeyColumn\": \"Nothing\","));
            await FailsAsync(MockHarness.MetadataJson.Replace("\"Type\": \"Date\"", "\"Type\": \"Boolean\""));
            await FailsAsync(MockHarness.MetadataJson.Replace("\"Header\": \"業種\"", "\"Header\": \"地域\""));
            //キーの列は Number か String
            Assert.That((await FailsAsync(MockHarness.MetadataJson.Replace("\"KeyColumn\": \"Id\",", "\"KeyColumn\": \"Since\","))).Message, Does.Contain("Number or String"));
            //キーの決まっていない表 (更新で足したばかり) は、その表を使うときだけエラー
            var e = await FailsAsync(MockHarness.MetadataJson.Replace("\"KeyColumn\": \"Id\",", "\"KeyColumn\": \"\","));
            Assert.That(e.Message, Does.Contain("KeyColumn"));
            //ファイルに無い表
            TestUtil.WriteMetadata(_project, "{ \"Tables\": [] }");
            var connector = new HanbaiConnector(_h.Connection, HanbaiMetadataFile.FromProject(_project));
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => connector.GetTableDefinitionAsync("Customers"))!.Kind, Is.EqualTo(RakuRakuErrorKind.NotFound));
            Assert.That(await connector.GetTableDefinitionsAsync(), Is.Empty);
            //接続文字列の Tables に無い表
            TestUtil.WriteMetadata(_project, MockHarness.MetadataJson);
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => connector.GetTableDefinitionAsync("Nothing"))!.Message, Does.Contain("Tables"));
            Assert.That((await connector.GetTableDefinitionsAsync()).Select(e => e.Name), Is.EquivalentTo(new[] { "Customers", "ActiveCustomers", "Orders" }));
        }

        [Test]
        public async Task 列の定義()
        {
            TestUtil.WriteMetadata(_project, MockHarness.MetadataJson);
            var connector = new HanbaiConnector(_h.Connection, HanbaiMetadataFile.FromProject(_project));
            var orders = (await connector.GetTableDefinitionAsync("Orders"))!;
            Assert.That(orders.Name, Is.EqualTo("Orders"));
            Assert.That(orders.Columns.Select(e => (e.Name, e.NetTypeFullName)), Is.SupersetOf(new[]
            {
                ("Id", typeof(decimal).FullName), ("Title", typeof(string).FullName), ("OrderDate", typeof(DateOnly).FullName),
                ("DueAt", typeof(DateTime).FullName), ("VisitTime", typeof(TimeOnly).FullName),
            }));
            Assert.That(orders.Columns.All(e => !e.IsUtcInstant), Is.True);
            Assert.That(orders.Columns.Single(e => e.Name == "Title").IsNullable, Is.False);
        }

        [Test]
        public async Task 配られたデザインから読み差し替わると読み直す()
        {
            var deploy = TestUtil.CreateTempProject();
            try
            {
                TestUtil.WriteMetadata(_project, MockHarness.MetadataJson);
                File.WriteAllBytes(Path.Combine(deploy, "App.zip"), DesignDataFileManager.CreateZipAsync(_project).ToArray());
                var connector = new HanbaiConnector(_h.Connection, HanbaiMetadataFile.FromDeployedDesign(deploy));
                Assert.That((await connector.GetTableDefinitionAsync("Customers"))!.Columns.Any(e => e.Name == "Credit"), Is.True);

                TestUtil.WriteMetadata(_project, MockHarness.MetadataJson.Replace("\"Name\": \"Credit\"", "\"Name\": \"CreditLimit\""));
                File.WriteAllBytes(Path.Combine(deploy, "App.zip"), DesignDataFileManager.CreateZipAsync(_project).ToArray());
                File.SetLastWriteTimeUtc(Path.Combine(deploy, "App.zip"), DateTime.UtcNow.AddMinutes(1));
                Assert.That((await connector.GetTableDefinitionAsync("Customers"))!.Columns.Any(e => e.Name == "CreditLimit"), Is.True);
            }
            finally
            {
                TestUtil.DeleteDirectory(deploy);
            }
        }
    }
}
