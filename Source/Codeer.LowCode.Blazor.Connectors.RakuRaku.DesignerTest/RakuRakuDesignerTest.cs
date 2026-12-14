using Codeer.LowCode.Blazor.Connectors.RakuRaku.DesignerTest.Drivers;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.DesignerTest.Harness;
using RakuRaku.Mock;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.DesignerTest
{
    /// <summary>
    /// デザイナ (Example/LowCodeApp.Designer) を起動して、楽楽販売のデータソースのある Example/Design の写しを利用者と同じ流れで扱う:
    /// 開く (落ちない・楽楽販売に要求しない) → Tools &gt; 楽楽販売のメタ情報を更新 → 表と列がデザイナに出る → 表からモジュールを作る → デザインチェック。
    /// 相手はモック (このプロセスの中で Kestrel に立てる)。
    /// </summary>
    [NonParallelizable]
    public class RakuRakuDesignerTest
    {
        const string DataSource = DesignProject.DataSourceName;
        static readonly string[] UpdateMenu = { "楽楽販売のメタ情報を更新", "Update RakuRaku Hanbai Metadata" };
        static readonly string[] UpdatedMessage = { "楽楽販売のメタ情報を更新しました。", "RakuRaku Hanbai metadata has been updated." };
        static readonly string[] ReportHeader =
        {
            "楽楽販売のメタ情報を更新しました。次の点を確かめて、メタ情報のファイル (ServerFiles) を直してください。",
            "The RakuRaku Hanbai metadata has been updated. Check the following and fix the metadata file (ServerFiles).",
        };
        static readonly string[] ExampleTables = { "Customers", "OrderLines", "Orders" };
        static readonly string[] ExampleModules = { "Customer", "Order", "OrderWithLines", "OrderLine", "OrdersByCustomer" };
        static readonly TimeSpan LaunchLimit = TimeSpan.FromSeconds(120);
        static readonly TimeSpan Timeout = DesignerDriver.DefaultTimeout;

        MockServer _mock = null!;
        DesignProject _project = null!;
        readonly List<DesignerDriver> _designers = new();

        [SetUp]
        public async Task SetUp()
        {
            _mock = await MockServer.StartAsync();
            _project = new DesignProject();
            _project.WriteConnectionString(DesignProject.MockConnectionString(_mock.Url));
        }

        [TearDown]
        public async Task TearDown()
        {
            //このテストが起動したデザイナだけを止める
            foreach (var designer in _designers) designer.Dispose();
            _designers.Clear();
            await _mock.DisposeAsync();
            _project.Dispose();
            Assert.That(File.Exists(_project.SettingsFile), Is.False, "the settings file of the temporary copy is deleted");
        }

        DesignerDriver Launch()
        {
            _project.CleanIdeState();
            var designer = DesignerDriver.Launch(_project.ProjectFile, LaunchLimit);
            _designers.Add(designer);
            return designer;
        }

        /// <summary>メニューで更新して、成功のトーストを待つ。報告 (MessageWindow) が出れば文言を返して閉じる。出なければ null。</summary>
        static string? UpdateMetadata(DesignerDriver designer)
        {
            var previous = designer.CurrentToast;
            designer.ClickExtensionMenu(UpdateMenu);
            var toast = designer.WaitForNewToast(previous, Timeout);
            Assert.That(toast.IsSuccess, Is.True, toast.Message);
            Assert.That(UpdatedMessage, Does.Contain(toast.Message));
            //報告はトーストの後に出す
            Thread.Sleep(1000);
            if (!designer.GetOtherVisibleWindows().Contains("Codeer.LowCode.Blazor.Designer.Views.Windows.MessageWindow")) return null;
            var message = designer.WaitForMessageWindowAndClose(Timeout);
            TestContext.WriteLine("report: " + message);
            Assert.That(ReportHeader, Does.Contain(Lines(message)[0]));
            return message;
        }

        /// <summary>メニューで更新して、エラーの MessageWindow の文言を返す (成功のトーストは出ない)。</summary>
        static string UpdateMetadataExpectingError(DesignerDriver designer, TimeSpan timeout)
        {
            var previous = designer.CurrentToast;
            designer.ClickExtensionMenu(UpdateMenu);
            var message = designer.WaitForMessageWindowAndClose(timeout);
            Assert.That(designer.HasNewToast(previous), Is.False, "no toast (the update did not succeed)");
            return message;
        }

        /// <summary>メインウィンドウとトースト以外のウィンドウが出ていない。MessageWindow が出ていれば、その文言で失敗にする。</summary>
        static void AssertNoOtherWindow(DesignerDriver designer)
        {
            var windows = designer.GetOtherVisibleWindows();
            if (windows.Contains("Codeer.LowCode.Blazor.Designer.Views.Windows.MessageWindow"))
                Assert.Fail("Unexpected MessageWindow: " + designer.WaitForMessageWindowAndClose(Timeout));
            Assert.That(windows, Is.Empty, "no other window");
        }

        static List<string> Lines(string text) => text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries).ToList();

        static DesignerDriver.TableInfo Table(List<DesignerDriver.TableInfo> tables, string name)
            => tables.Single(e => e.Name == name);

        static DesignerDriver.ColumnInfo Column(DesignerDriver.TableInfo table, string name)
            => table.Columns.Single(e => e.Name == name);

        static JsonNode ReadJson(string path) => JsonNode.Parse(File.ReadAllText(path))!;

        static JsonObject FileTable(JsonNode file, string name)
            => file["Tables"]!.AsArray().Single(e => (string?)e!["Name"] == name)!.AsObject();

        static JsonObject FileColumn(JsonObject table, string name)
            => table["Columns"]!.AsArray().Single(e => (string?)e!["Name"] == name)!.AsObject();

        static List<string> FileColumnNames(JsonObject table)
            => table["Columns"]!.AsArray().Select(e => (string)e!["Name"]!).ToList();

        // ---------------------------------------------------------------- 開く

        [Test]
        public void OpenProject_WithMetadataFile_ShowsTablesWithoutRequests()
        {
            var designer = Launch();
            //開いた直後の非同期の処理が落ち着くのを待つ
            Thread.Sleep(2000);

            var tables = designer.GetTables(DataSource);
            Assert.That(tables.Select(e => e.Name), Is.EquivalentTo(ExampleTables));
            Assert.That(_mock.RequestCount, Is.EqualTo(0), "the designer reads the metadata file, not RakuRaku Hanbai");
            Assert.That(designer.GetExtensionMenuHeaders().Intersect(UpdateMenu), Is.Not.Empty);
            AssertNoOtherWindow(designer);

            //列の型はメタ情報の Type から。明細は親の表の文字の列 1 つ (値は行の JSON の配列)
            var customers = Table(tables, "Customers");
            Assert.That(Column(customers, "Id").NetTypeFullName, Is.EqualTo(typeof(decimal).FullName));
            Assert.That(Column(customers, "Credit").NetTypeFullName, Is.EqualTo(typeof(decimal).FullName));
            Assert.That(Column(customers, "Since").NetTypeFullName, Is.EqualTo(typeof(DateOnly).FullName));
            Assert.That(Column(customers, "DeletedAt").NetTypeFullName, Is.EqualTo(typeof(DateTime).FullName));
            Assert.That(Column(Table(tables, "Orders"), "VisitTime").NetTypeFullName, Is.EqualTo(typeof(TimeOnly).FullName));
            Assert.That(Column(Table(tables, "OrderLines"), "Lines").NetTypeFullName, Is.EqualTo(typeof(string).FullName));

            //Example のモジュールにデザインチェックの指摘が無い
            var check = designer.RunDesignCheck();
            foreach (var e in check) TestContext.WriteLine("design check: " + e);
            Assert.That(check.Where(e => ExampleModules.Any(m => e.Contains($" {m}:") || e.Contains($" {m}."))), Is.Empty);
            Assert.That(check.Where(e => e.Contains("楽楽販売") || e.Contains("RakuRaku")), Is.Empty);
        }

        [Test]
        public void OpenProject_WithoutMetadataFile_DesignCheckTellsToUpdate()
        {
            _project.DeleteMetadataFile();
            var designer = Launch();
            Thread.Sleep(2000);

            Assert.That(designer.GetTables(DataSource), Is.Empty);
            Assert.That(_mock.RequestCount, Is.EqualTo(0), "the designer must not call RakuRaku Hanbai when opening a project");
            AssertNoOtherWindow(designer);
            Assert.That(File.Exists(_project.MetadataFile), Is.False);

            //メタ情報が無いことと、直し方 (メニューの更新) がデザインチェックに出る
            var check = designer.RunDesignCheck();
            foreach (var e in check) TestContext.WriteLine("design check: " + e);
            Assert.That(check.Where(e => e.Contains($"'{DataSource}'") && (e.Contains("楽楽販売のメタ情報を更新") || e.Contains("Update RakuRaku Hanbai Metadata"))).ToList(), Has.Count.EqualTo(1));
        }

        [Test]
        public void OpenProject_WithInvalidConnectionString_DoesNotCrash_AndShowsErrors()
        {
            //必須の ApiToken が無い
            _project.WriteConnectionString($"Provider=RakuRakuHanbai;Url={_mock.Url};Tables={DesignProject.ExampleTables}");
            var before = File.ReadAllText(_project.MetadataFile);
            var designer = Launch();
            Thread.Sleep(2000);
            Assert.That(designer.HasExited, Is.False, "the designer opens the project");
            AssertNoOtherWindow(designer);

            //誤りはデザインチェックに出る (接続は作らずに飛ばす)
            var check = designer.RunDesignCheck();
            foreach (var e in check) TestContext.WriteLine("design check: " + e);
            Assert.That(check.Where(e => e.Contains("ApiToken is required")).ToList(), Has.Count.EqualTo(1));

            var message = UpdateMetadataExpectingError(designer, Timeout);
            TestContext.WriteLine("error message: " + message);
            Assert.That(message, Does.Contain("ApiToken"));
            Assert.That(designer.HasExited, Is.False);
            Assert.That(File.ReadAllText(_project.MetadataFile), Is.EqualTo(before));
            Assert.That(_mock.RequestCount, Is.EqualTo(0));
            AssertNoOtherWindow(designer);
        }

        [Test]
        public void OpenProject_WithUnreadableConnectionString_DoesNotCrash()
        {
            //Url が https でない (http はループバックだけ)
            _project.WriteConnectionString(DesignProject.MockConnectionString("http://example.com/account/"));
            var designer = Launch();
            Thread.Sleep(2000);
            Assert.That(designer.HasExited, Is.False, "the designer opens the project");
            AssertNoOtherWindow(designer);
            Assert.That(designer.GetTables(DataSource), Is.Empty, "the data source with an invalid connection string is skipped");

            var check = designer.RunDesignCheck();
            foreach (var e in check) TestContext.WriteLine("design check: " + e);
            Assert.That(check.Where(e => e.Contains("Url must start with https://")).ToList(), Has.Count.EqualTo(1));
            Assert.That(_mock.RequestCount, Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- 更新

        [Test]
        public void UpdateMetadata_AgainstMock_KeepsExampleFile()
        {
            var designer = Launch();
            var report = UpdateMetadata(designer);
            //Example/Design のファイルはモックの見出しに合わせて書いたもの。足す列も無くなった見出しも無い
            Assert.That(report, Is.Null, "no report");
            Assert.That(_mock.RequestCount, Is.EqualTo(3), "one CSV export per table (for the headers)");
            Assert.That(JsonNode.DeepEquals(ReadJson(_project.MetadataFile), ReadJson(DesignProject.ExampleMetadataFile)), Is.True,
                "the updated file equals Example/Design/ServerFiles/rakurakuhanbai.RakuRaku.metadata.json");
            //接続の情報は入らない
            var text = File.ReadAllText(_project.MetadataFile);
            Assert.That(text, Does.Not.Contain(MockRakuRakuHanbai.ApiToken).And.Not.Contain("127.0.0.1").And.Not.Contain("2001"));
            Assert.That(designer.GetTables(DataSource).Select(e => e.Name), Is.EquivalentTo(ExampleTables));
            AssertNoOtherWindow(designer);
        }

        [Test]
        public void UpdateMetadata_WithoutFile_CreatesFileFromHeaders_AndReportsWhatToFix()
        {
            _project.DeleteMetadataFile();
            var designer = Launch();
            Thread.Sleep(2000);
            Assert.That(designer.GetTables(DataSource), Is.Empty);

            var report = UpdateMetadata(designer);
            Assert.That(File.Exists(_project.MetadataFile), Is.True);
            Assert.That(report, Is.Not.Null);
            //表ごとに「新しい表」と、型と項目 ID を直す見出し
            foreach (var table in ExampleTables)
            {
                Assert.That(report, Does.Contain($"[{DataSource} / {table}]"));
            }
            Assert.That(Lines(report!).Count(e => e.Contains("新しい表として足しました。") || e.Contains("Added as a new table.")), Is.EqualTo(3));
            Assert.That(report, Does.Contain("'顧客コード'").And.Contain("'明細キー'"));
            AssertNoOtherWindow(designer);

            //見出しがそのまま列名の文字の列になり、見出し ID の列がキー (数値・読み取り専用)
            var file = ReadJson(_project.MetadataFile);
            Assert.That(file["Tables"]!.AsArray().Select(e => (string?)e!["Name"]), Is.EqualTo(ExampleTables), "sorted by name");
            var customers = FileTable(file, "Customers");
            Assert.That((string?)customers["KeyColumn"], Is.EqualTo("ID"));
            Assert.That(FileColumnNames(customers), Is.EqualTo(new[] { "ID", "顧客コード", "顧客名", "業種", "地域", "与信限度額", "取引開始日", "取引状況", "削除日時", "登録日時", "更新日時" }));
            Assert.That((string?)FileColumn(customers, "ID")["Type"], Is.EqualTo("Number"));
            Assert.That((bool?)FileColumn(customers, "ID")["ReadOnly"], Is.True);
            Assert.That((string?)FileColumn(customers, "与信限度額")["Type"], Is.EqualTo("String"));
            Assert.That(FileColumn(customers, "与信限度額")["ItemId"], Is.Null);
            //明細の見出しは親の列として足す (Details へは人が移す)
            Assert.That(FileColumnNames(FileTable(file, "OrderLines")), Does.Contain("明細キー").And.Contain("品名"));
            Assert.That(FileTable(file, "OrderLines")["Details"], Is.Null);

            //デザイナに表と列が出る
            var tables = designer.GetTables(DataSource);
            Assert.That(tables.Select(e => e.Name), Is.EquivalentTo(ExampleTables));
            Assert.That(Column(Table(tables, "Customers"), "ID").NetTypeFullName, Is.EqualTo(typeof(decimal).FullName));
            Assert.That(Column(Table(tables, "Customers"), "与信限度額").NetTypeFullName, Is.EqualTo(typeof(string).FullName));
        }

        [Test]
        public void UpdateMetadata_AfterListSettingChanged_AddsHeaders_AndReportsMissingOnes()
        {
            var designer = Launch();
            Assert.That(UpdateMetadata(designer), Is.Null);

            //楽楽販売で顧客の一覧画面設定を変えた: 見出し「メモ」を足し、「業種」を外した
            lock (_mock.Mock.Sync)
            {
                _mock.Mock.ExtraHeaders[MockRakuRakuHanbai.CustomerDb] = new List<string> { "メモ" };
                _mock.Mock.Databases[MockRakuRakuHanbai.CustomerDb].Lists[MockRakuRakuHanbai.CustomerList].Remove("1003");
            }
            var report = UpdateMetadata(designer);
            Assert.That(report, Is.Not.Null);
            Assert.That(report, Does.Contain($"[{DataSource} / Customers]").And.Contain("'メモ'").And.Contain("'業種'"));
            Assert.That(report, Does.Not.Contain($"[{DataSource} / Orders]"), "unchanged tables are not reported");

            //足した見出しは文字の列 (項目 ID なし)。無くなった見出しの列は人が書いた設定を消さずに残す
            var customers = FileTable(ReadJson(_project.MetadataFile), "Customers");
            Assert.That(FileColumnNames(customers).Last(), Is.EqualTo("メモ"));
            Assert.That((string?)FileColumn(customers, "メモ")["Type"], Is.EqualTo("String"));
            Assert.That(FileColumn(customers, "メモ")["ItemId"], Is.Null);
            Assert.That(FileColumnNames(customers), Does.Contain("Industry"));
            Assert.That((string?)FileColumn(customers, "Credit")["Type"], Is.EqualTo("Number"), "the settings written by a person are kept");

            Assert.That(Column(Table(designer.GetTables(DataSource), "Customers"), "メモ").NetTypeFullName, Is.EqualTo(typeof(string).FullName));
            AssertNoOtherWindow(designer);
        }

        // ---------------------------------------------------------------- エラー

        [Test]
        public void UpdateMetadata_WithWrongApiToken_ShowsErrorAndKeepsFile()
        {
            const string wrongToken = "mock-api-token-wrong-000000000000";
            _project.WriteConnectionString(DesignProject.MockConnectionString(_mock.Url, apiToken: wrongToken));
            var before = File.ReadAllText(_project.MetadataFile);
            var designer = Launch();

            var message = UpdateMetadataExpectingError(designer, Timeout);
            TestContext.WriteLine("error message: " + message);
            Assert.That(message, Is.Not.Empty);
            Assert.That(message, Does.Not.Contain(wrongToken), "the API token is not in the message");
            Assert.That(_mock.RequestCount, Is.GreaterThan(0));

            Assert.That(designer.HasExited, Is.False);
            Assert.That(File.ReadAllText(_project.MetadataFile), Is.EqualTo(before));
            Assert.That(designer.GetTables(DataSource).Select(e => e.Name), Is.EquivalentTo(ExampleTables));
            AssertNoOtherWindow(designer);
        }

        [Test]
        public async Task UpdateMetadata_WhenUnreachable_ShowsErrorAndKeepsFile()
        {
            var designer = Launch();
            var before = File.ReadAllText(_project.MetadataFile);

            await _mock.StopAsync();
            var message = UpdateMetadataExpectingError(designer, TimeSpan.FromSeconds(150));
            TestContext.WriteLine("error message: " + message);
            Assert.That(message, Is.Not.Empty);
            Assert.That(message, Does.Not.Contain(MockRakuRakuHanbai.ApiToken));

            Assert.That(designer.HasExited, Is.False);
            Assert.That(File.ReadAllText(_project.MetadataFile), Is.EqualTo(before));
            Assert.That(designer.GetTables(DataSource).Select(e => e.Name), Is.EquivalentTo(ExampleTables));
            AssertNoOtherWindow(designer);
        }

        [Test]
        public void UpdateMetadata_WithUnknownList_ShowsErrorAndKeepsFile()
        {
            //Tables の 1 つが無い一覧画面設定。ほかの表が読めてもファイルは変えない
            _project.WriteConnectionString(DesignProject.MockConnectionString(_mock.Url, tables: DesignProject.ExampleTables + ",Missing:101:9999"));
            var before = File.ReadAllText(_project.MetadataFile);
            var designer = Launch();

            var message = UpdateMetadataExpectingError(designer, Timeout);
            TestContext.WriteLine("error message: " + message);
            Assert.That(message, Is.Not.Empty);
            Assert.That(designer.HasExited, Is.False);
            Assert.That(File.ReadAllText(_project.MetadataFile), Is.EqualTo(before));
            AssertNoOtherWindow(designer);
        }

        // ---------------------------------------------------------------- モジュール

        [Test]
        public void CreateModuleFromTable_FieldsFollowColumns()
        {
            var designer = Launch();
            designer.SuspendFileWatcher();
            Thread.Sleep(2000);

            designer.CreateModuleFromTable("CustomerCopy", DataSource, "Customers");
            Assert.That(File.Exists(Path.Combine(_project.Directory, "Modules", "CustomerCopy.mod.json")), Is.True);
            using (var module = designer.GetModuleDesign("CustomerCopy"))
            {
                var root = module.RootElement;
                Assert.That(root.GetProperty("DataSourceName").GetString(), Is.EqualTo(DataSource));
                Assert.That(root.GetProperty("DbTable").GetString(), Is.EqualTo("Customers"));
                var fields = Fields(root);
                foreach (var e in fields) TestContext.WriteLine($"field: {e.Key} {e.Value.Name} {e.Value.Type} SaveAsUtc={e.Value.SaveAsUtc}");
                //キーの列 Id はシステムの Id のフィールド
                Assert.That(fields["Id"], Is.EqualTo(new FieldInfo("Id", "IdFieldDesign", false)));
                Assert.That(fields["Code"].Type, Is.EqualTo("TextFieldDesign"));
                Assert.That(fields["Credit"].Type, Is.EqualTo("NumberFieldDesign"));
                Assert.That(fields["Since"].Type, Is.EqualTo("DateFieldDesign"));
                Assert.That(fields["Updated"].Type, Is.EqualTo("DateTimeFieldDesign"));
                Assert.That(fields["Updated"].SaveAsUtc, Is.False, "RakuRaku Hanbai date-times are not UTC instants");
            }
            //明細のある表からも作れる (明細の列は文字のフィールド)
            designer.CreateModuleFromTable("OrderLinesCopy", DataSource, "OrderLines");
            using (var module = designer.GetModuleDesign("OrderLinesCopy"))
            {
                var fields = Fields(module.RootElement);
                foreach (var e in fields) TestContext.WriteLine($"field: {e.Key} {e.Value.Name} {e.Value.Type}");
                Assert.That(fields["Id"].Type, Is.EqualTo("IdFieldDesign"));
                Assert.That(fields.Keys, Does.Contain("Lines"));
            }

            designer.OpenModule("CustomerCopy");
            designer.WaitFor(() => designer.IsModuleEditorOpen("CustomerCopy"), Timeout, "module editor opened");

            var check = designer.RunDesignCheck();
            foreach (var e in check) TestContext.WriteLine("design check: " + e);
            Assert.That(check.Where(e => ExampleModules.Any(m => e.Contains($" {m}:") || e.Contains($" {m}."))), Is.Empty);
            Assert.That(check.Where(e => e.Contains(" CustomerCopy")), Is.Empty);
            Assert.That(_mock.RequestCount, Is.EqualTo(0), "making a module reads the metadata file only");
            AssertNoOtherWindow(designer);
        }

        sealed record FieldInfo(string Name, string Type, bool SaveAsUtc);

        //DbColumn → フィールド
        static Dictionary<string, FieldInfo> Fields(JsonElement module)
        {
            var result = new Dictionary<string, FieldInfo>();
            foreach (var field in module.GetProperty("Fields").EnumerateArray())
            {
                if (!field.TryGetProperty("DbColumn", out var dbColumn) || dbColumn.ValueKind != JsonValueKind.String) continue;
                var type = field.GetProperty("TypeFullName").GetString()!.Split('.').Last();
                var saveAsUtc = field.TryGetProperty("SaveAsUtc", out var utc) && utc.ValueKind == JsonValueKind.True;
                result[dbColumn.GetString()!] = new FieldInfo(field.GetProperty("Name").GetString()!, type, saveAsUtc);
            }
            return result;
        }
    }
}
