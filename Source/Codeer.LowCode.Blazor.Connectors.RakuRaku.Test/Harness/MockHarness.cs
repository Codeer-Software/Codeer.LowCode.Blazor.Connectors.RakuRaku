using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.DataIO;
using Codeer.LowCode.Blazor.DesignLogic;
using Codeer.LowCode.Blazor.Repository;
using Codeer.LowCode.Blazor.Repository.Data;
using Codeer.LowCode.Blazor.Repository.Design;
using Codeer.LowCode.Blazor.Repository.Match;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;
using RakuRaku.Mock;
using System.Reflection;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness
{
    /// <summary>
    /// モック (RakuRaku.Mock) をプロセスの中で立て (実ポートは開かない)、本物のコネクターと本体の ModuleDataIO をつなぐ。
    /// データはモックの既定の架空のサンプル (テストごとに作り直す)。データソースは "RR"。メタ情報のファイルは一時フォルダのプロジェクトに書く。
    /// 表: Customers (顧客 DB・一覧画面設定 2001) / Orders (受注 DB・2101) / ActiveCustomers (顧客 DB・絞込み 3001 = 取引中)。
    /// モジュール: Customer / CustomerLocked (更新日時で楽観ロック) / ActiveCustomer / Order (顧客へのリンク Customer = 顧客ID) /
    /// CustomerTokyo (行の閲覧条件 = 地域が東京)。顧客の一覧 Orders (受注の Customer = 顧客の Id)。
    /// 要求数の制御は偽の時計で数える (待たずに時計を進める)。
    /// </summary>
    public sealed class MockHarness : IAsyncDisposable
    {
        public const string Url = "http://localhost/mock/";

        public const string Tables = "Customers:101:2001,Orders:102:2101,ActiveCustomers:101:2001:3001";

        /// <summary>メタ情報 (人が型・項目 ID・キーを書いた後のつもり)。</summary>
        public const string MetadataJson = """
            {
              "Tables": [
                {
                  "Name": "Customers",
                  "KeyColumn": "Id",
                  "Columns": [
                    { "Name": "Id", "Header": "ID", "Type": "Number", "Nullable": false, "ReadOnly": true },
                    { "Name": "Code", "Header": "顧客コード", "ItemId": "1001", "Type": "String", "Nullable": true, "ReadOnly": false },
                    { "Name": "Name", "Header": "顧客名", "ItemId": "1002", "Type": "String", "Nullable": false, "ReadOnly": false },
                    { "Name": "Industry", "Header": "業種", "ItemId": "1003", "Type": "String", "Nullable": true, "ReadOnly": false },
                    { "Name": "Region", "Header": "地域", "ItemId": "1004", "Type": "String", "Nullable": true, "ReadOnly": false },
                    { "Name": "Credit", "Header": "与信限度額", "ItemId": "1005", "Type": "Number", "Nullable": true, "ReadOnly": false },
                    { "Name": "Since", "Header": "取引開始日", "ItemId": "1006", "Type": "Date", "Nullable": true, "ReadOnly": false },
                    { "Name": "Status", "Header": "取引状況", "ItemId": "1007", "Type": "String", "Nullable": true, "ReadOnly": false },
                    { "Name": "DeletedAt", "Header": "削除日時", "ItemId": "1008", "Type": "DateTime", "Nullable": true, "ReadOnly": false },
                    { "Name": "Created", "Header": "登録日時", "ItemId": "registDate", "Type": "DateTime", "Nullable": true, "ReadOnly": true },
                    { "Name": "Updated", "Header": "更新日時", "ItemId": "updateDate", "Type": "DateTime", "Nullable": true, "ReadOnly": true }
                  ]
                },
                {
                  "Name": "ActiveCustomers",
                  "KeyColumn": "Id",
                  "Columns": [
                    { "Name": "Id", "Header": "ID", "Type": "Number", "Nullable": false, "ReadOnly": true },
                    { "Name": "Code", "Header": "顧客コード", "ItemId": "1001", "Type": "String" },
                    { "Name": "Name", "Header": "顧客名", "ItemId": "1002", "Type": "String" },
                    { "Name": "Industry", "Header": "業種", "ItemId": "1003", "Type": "String" },
                    { "Name": "Region", "Header": "地域", "ItemId": "1004", "Type": "String" },
                    { "Name": "Credit", "Header": "与信限度額", "ItemId": "1005", "Type": "Number" },
                    { "Name": "Since", "Header": "取引開始日", "ItemId": "1006", "Type": "Date" },
                    { "Name": "Status", "Header": "取引状況", "ItemId": "1007", "Type": "String" },
                    { "Name": "DeletedAt", "Header": "削除日時", "ItemId": "1008", "Type": "DateTime" },
                    { "Name": "Created", "Header": "登録日時", "ItemId": "registDate", "Type": "DateTime", "ReadOnly": true },
                    { "Name": "Updated", "Header": "更新日時", "ItemId": "updateDate", "Type": "DateTime", "ReadOnly": true }
                  ]
                },
                {
                  "Name": "Orders",
                  "KeyColumn": "Id",
                  "Columns": [
                    { "Name": "Id", "Header": "ID", "Type": "Number", "Nullable": false, "ReadOnly": true },
                    { "Name": "OrderNo", "Header": "受注番号", "ItemId": "1101", "Type": "String" },
                    { "Name": "Title", "Header": "件名", "ItemId": "1102", "Type": "String", "Nullable": false },
                    { "Name": "CustomerId", "Header": "顧客ID", "ItemId": "1103", "Type": "Number" },
                    { "Name": "Amount", "Header": "金額", "ItemId": "1104", "Type": "Number" },
                    { "Name": "OrderDate", "Header": "受注日", "ItemId": "1105", "Type": "Date" },
                    { "Name": "DueAt", "Header": "納期日時", "ItemId": "1106", "Type": "DateTime" },
                    { "Name": "Status", "Header": "状態", "ItemId": "1107", "Type": "String" },
                    { "Name": "VisitTime", "Header": "訪問時刻", "ItemId": "1108", "Type": "Time" },
                    { "Name": "TaxIncluded", "Header": "税込金額", "ItemId": "1109", "Type": "Number", "ReadOnly": true },
                    { "Name": "Created", "Header": "登録日時", "ItemId": "registDate", "Type": "DateTime", "ReadOnly": true },
                    { "Name": "Updated", "Header": "更新日時", "ItemId": "updateDate", "Type": "DateTime", "ReadOnly": true }
                  ]
                }
              ]
            }
            """;

        WebApplication _app = null!;
        public MockRakuRakuHanbai Mock { get; private set; } = null!;
        public HttpMessageHandler Handler { get; private set; } = null!;
        public FakeClock Clock { get; } = new();
        /// <summary>読み出しのやり直しで待とうとした時間 (実際には待たない)。</summary>
        public List<TimeSpan> RetryDelays { get; } = new();
        public string ProjectDirectory { get; private set; } = string.Empty;
        internal HanbaiConnection Connection { get; private set; } = null!;
        public HanbaiConnector Connector { get; private set; } = null!;
        public DesignData Design { get; private set; } = null!;
        public ModuleDataIO IO { get; private set; } = null!;

        MockHarness() { }

        class Auth : IAuthenticationContext
        {
            public Task<string> GetCurrentUserIdAsync() => Task.FromResult("U1");
        }

        /// <param name="connectionString">接続文字列 (既定は 3 つの表)。</param>
        /// <param name="editDesign">モジュールを足す・変えるとき (ModuleDataIO を作る前に呼ぶ)。</param>
        /// <param name="pageSize">CSV エクスポートの 1 回で頼むレコード数 (既定は楽楽販売の上限の 200)。</param>
        /// <param name="useRecordViewApi">接続文字列に UseRecordViewApi=true を足す (Id での 1 件読みにレコード参照 API を使う)。</param>
        public static async Task<MockHarness> StartAsync(string? connectionString = null, Action<DesignData>? editDesign = null, int? pageSize = null,
            string metadataJson = MetadataJson, bool useRecordViewApi = false)
        {
            var h = new MockHarness { Mock = MockRakuRakuHanbai.CreateDefault() };

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            builder.Logging.ClearProviders();
            h._app = builder.Build();
            h._app.MapMockRakuRakuHanbai(h.Mock);
            await h._app.StartAsync();
            h.Handler = new AbortAsHttpRequestExceptionHandler(h._app.GetTestServer().CreateHandler());

            h.ProjectDirectory = TestUtil.CreateTempProject();
            TestUtil.WriteMetadata(h.ProjectDirectory, metadataJson);

            h.Connection = h.CreateConnection((connectionString ?? DefaultConnectionString()) + (useRecordViewApi ? ";UseRecordViewApi=true" : string.Empty));
            if (pageSize != null) h.Connection.PageSize = pageSize.Value;
            h.Connector = new HanbaiConnector(h.Connection, HanbaiMetadataFile.FromProject(h.ProjectDirectory));
            h.Design = CreateDesign();
            editDesign?.Invoke(h.Design);
            AdjustDesign(h.Design);
            h.IO = new ModuleDataIO(h.Design, new Auth(), new TestDbAccessor([]) { Connectors = [h.Connector] }, null!);
            return h;
        }

        public static string DefaultConnectionString(string extra = "")
            => $"Provider=RakuRakuHanbai;Url={Url};ApiToken={MockRakuRakuHanbai.ApiToken};Tables={Tables}" + extra;

        internal HanbaiConnection CreateConnection(string connectionString)
            => new(TestUtil.Settings(connectionString), Handler, Clock.CreateLimiter(HanbaiConnectionSettings.MaxRequestsPerMinute))
            {
                Delay = e =>
                {
                    lock (RetryDelays) RetryDelays.Add(e);
                    return Task.CompletedTask;
                },
            };

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
            TestUtil.DeleteDirectory(ProjectDirectory);
        }

        static ModuleDesign Module(string name, string table)
            => new() { Name = name, DataSourceName = TestUtil.DataSourceName, DbTable = table, CanCreate = true, CanUpdate = true, CanDelete = true };

        static void AddCustomerFields(ModuleDesign module)
        {
            module.Fields.Add(new IdFieldDesign { Name = "Id", DbColumn = "Id" });
            module.Fields.Add(new TextFieldDesign { Name = "Code", DbColumn = "Code" });
            module.Fields.Add(new TextFieldDesign { Name = "Name", DbColumn = "Name" });
            module.Fields.Add(new TextFieldDesign { Name = "Industry", DbColumn = "Industry" });
            module.Fields.Add(new TextFieldDesign { Name = "Region", DbColumn = "Region" });
            module.Fields.Add(new NumberFieldDesign { Name = "Credit", DbColumn = "Credit" });
            module.Fields.Add(new DateFieldDesign { Name = "Since", DbColumn = "Since" });
            module.Fields.Add(new TextFieldDesign { Name = "Status", DbColumn = "Status" });
            module.Fields.Add(new DateTimeFieldDesign { Name = "Created", DbColumn = "Created" });
            module.Fields.Add(new DateTimeFieldDesign { Name = "Updated", DbColumn = "Updated" });
        }

        static DesignData CreateDesign()
        {
            var d = new DesignData();
            var modules = (IEditableModuleDesign)d.Modules;

            var customer = Module("Customer", "Customers");
            AddCustomerFields(customer);
            //顧客の受注の一覧 (受注の Customer = 顧客の Id)
            customer.Fields.Add(new ListFieldDesign
            {
                Name = "Orders",
                SearchCondition = new SearchCondition("Order")
                {
                    Condition = MultiMatchCondition.And(new FieldVariableMatchCondition { SearchTargetVariable = "Customer.Value", Comparison = MatchComparison.Equal, Variable = "Id.Value" }),
                },
            });
            modules.Add(customer);

            var locked = Module("CustomerLocked", "Customers");
            locked.Fields.Add(new IdFieldDesign { Name = "Id", DbColumn = "Id" });
            locked.Fields.Add(new TextFieldDesign { Name = "Name", DbColumn = "Name" });
            locked.Fields.Add(new TextFieldDesign { Name = "Region", DbColumn = "Region" });
            locked.Fields.Add(new OptimisticLockingFieldDesign { Name = SystemFieldNames.OptimisticLocking, DbColumn = "Updated", IncrementVersion = false });
            modules.Add(locked);

            //論理削除 (削除日時)。削除は削除日時を書く更新になる
            var soft = Module("CustomerSoft", "Customers");
            soft.Fields.Add(new IdFieldDesign { Name = "Id", DbColumn = "Id" });
            soft.Fields.Add(new TextFieldDesign { Name = "Name", DbColumn = "Name" });
            soft.Fields.Add(new TextFieldDesign { Name = "Region", DbColumn = "Region" });
            soft.Fields.Add(new DateTimeFieldDesign { Name = SystemFieldNames.DeletedAt, DbColumn = "DeletedAt" });
            modules.Add(soft);

            //空になり得る列 (取引開始日) での楽観ロック。版が空の行の更新を確かめる
            var lockedBySince = Module("CustomerLockedBySince", "Customers");
            lockedBySince.Fields.Add(new IdFieldDesign { Name = "Id", DbColumn = "Id" });
            lockedBySince.Fields.Add(new TextFieldDesign { Name = "Name", DbColumn = "Name" });
            lockedBySince.Fields.Add(new OptimisticLockingFieldDesign { Name = SystemFieldNames.OptimisticLocking, DbColumn = "Since", IncrementVersion = false });
            modules.Add(lockedBySince);

            var active = Module("ActiveCustomer", "ActiveCustomers");
            AddCustomerFields(active);
            modules.Add(active);

            var tokyo = Module("CustomerTokyo", "Customers");
            AddCustomerFields(tokyo);
            tokyo.DataReadCondition = new ModuleMatchCondition { ModuleName = "CustomerTokyo", Condition = MultiMatchCondition.And(TestUtil.Match("Region.Value", MatchComparison.Equal, "東京")) };
            modules.Add(tokyo);

            var order = Module("Order", "Orders");
            order.Fields.Add(new IdFieldDesign { Name = "Id", DbColumn = "Id" });
            order.Fields.Add(new TextFieldDesign { Name = "OrderNo", DbColumn = "OrderNo" });
            order.Fields.Add(new TextFieldDesign { Name = "Title", DbColumn = "Title" });
            order.Fields.Add(new LinkFieldDesign
            {
                Name = "Customer",
                DbColumn = "CustomerId",
                SearchCondition = new SearchCondition("Customer"),
                ValueVariable = "Id.Value",
                DisplayTextVariable = "Name.Value",
            });
            order.Fields.Add(new NumberFieldDesign { Name = "Amount", DbColumn = "Amount" });
            order.Fields.Add(new DateFieldDesign { Name = "OrderDate", DbColumn = "OrderDate" });
            order.Fields.Add(new DateTimeFieldDesign { Name = "DueAt", DbColumn = "DueAt" });
            order.Fields.Add(new TextFieldDesign { Name = "Status", DbColumn = "Status" });
            order.Fields.Add(new TimeFieldDesign { Name = "VisitTime", DbColumn = "VisitTime" });
            order.Fields.Add(new NumberFieldDesign { Name = "TaxIncluded", DbColumn = "TaxIncluded" });
            //リンク越しの項目 (結合先の列)
            order.Fields.Add(new TextFieldDesign { Name = "Customer.Name", DbColumn = "Name" });
            order.Fields.Add(new TextFieldDesign { Name = "Customer.Region", DbColumn = "Region" });
            order.Fields.Add(new NumberFieldDesign { Name = "Customer.Credit", DbColumn = "Credit" });
            modules.Add(order);
            return d;
        }

        //実行時のデザインの読み込み (DesignDataFileManager) と同じ正規化。本体の internal なので、テストだけリフレクションで呼ぶ
        static void AdjustDesign(DesignData d)
        {
            var adjust = typeof(DesignData).Assembly.GetType("Codeer.LowCode.Blazor.DesignLogic.ModuleDesignConsistencyLogic")!
                .GetMethod("Adjust", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, new[] { typeof(DesignData) })!;
            adjust.Invoke(null, new object[] { d });
        }

        // ---------------------------------------------------------------- 確かめる道具

        public MockDatabase Customers => Mock.Databases[MockRakuRakuHanbai.CustomerDb];
        public MockDatabase Orders => Mock.Databases[MockRakuRakuHanbai.OrderDb];

        public List<MockRequest> Requests(string pathContains)
        {
            lock (Mock.Sync) return Mock.Requests.Where(e => e.Path.Contains(pathContains, StringComparison.Ordinal)).ToList();
        }

        public void ClearRequests()
        {
            lock (Mock.Sync) Mock.Requests.Clear();
        }

        public List<MockRequest> Exports => Requests("csvexport");
        public List<MockRequest> Views => Requests("apirecord/view");
        public List<MockRequest> Writes => Requests("apirecord/").Where(e => !e.Path.Contains("view", StringComparison.Ordinal)).ToList();

        public static JsonObject Body(MockRequest request) => JsonNode.Parse(request.Body)!.AsObject();

        public Task<List<ModuleSubmitResult>> SubmitAsync(params ModuleSubmitData[] data) => IO.SubmitWithTransactionAsync(data.ToList());

        /// <summary>Id での 1 件の読み出し (詳細画面と同じ形の条件)。無ければ null。</summary>
        public async Task<ModuleData?> GetByIdAsync(string module, string id)
        {
            var search = new SearchCondition(module) { LimitCount = 1, Condition = MultiMatchCondition.And(TestUtil.Match("Id.Value", MatchComparison.Equal, id)) };
            return (await IO.GetListAsync(search, 0)).Items.SingleOrDefault();
        }

        public async Task<List<string>> IdsAsync(string module, MatchConditionBase? condition = null, params SortCondition[] sorts)
        {
            var search = new SearchCondition(module) { LimitCount = null };
            if (condition != null) search.Condition = condition;
            search.SortConditions.AddRange(sorts);
            return (await IO.GetListAsync(search, 0)).Items.Select(TestUtil.Id).ToList();
        }
    }
}
