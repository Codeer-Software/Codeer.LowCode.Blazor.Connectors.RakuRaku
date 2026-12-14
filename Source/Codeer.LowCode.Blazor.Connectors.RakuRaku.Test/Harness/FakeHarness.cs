using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.DataIO.Connectors;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness
{
    /// <summary>
    /// 偽の HTTP (<see cref="FakeHanbai"/>) を相手にした接続とコネクター。表は Items (DB 10・一覧画面設定 20) と Filtered (DB 10・20・絞込み 30)。
    /// Items の列: Id (ID・キー) / Name (名前・項目 1) / Price (価格・項目 2・数値) / Day (日付・項目 3・日付)。
    /// </summary>
    public sealed class FakeHarness : IDisposable
    {
        public const string Url = "https://example.com/sample-account/";
        public const string Token = "fake-token-0123456789";
        public const string Header = "ID,名前,価格,日付";

        public const string MetadataJson = """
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
                  ]
                },
                {
                  "Name": "Filtered",
                  "KeyColumn": "Id",
                  "Columns": [
                    { "Name": "Id", "Header": "ID", "Type": "Number", "Nullable": false, "ReadOnly": true },
                    { "Name": "Name", "Header": "名前", "ItemId": "1", "Type": "String" },
                    { "Name": "Price", "Header": "価格", "ItemId": "2", "Type": "Number" },
                    { "Name": "Day", "Header": "日付", "ItemId": "3", "Type": "Date" }
                  ]
                }
              ]
            }
            """;

        public FakeHanbai Http { get; } = new();
        public FakeClock Clock { get; } = new();
        public List<TimeSpan> RetryDelays { get; } = new();
        public string ProjectDirectory { get; }
        internal HanbaiConnection Connection { get; }
        public HanbaiConnector Connector { get; }

        public FakeHarness(string extra = "", int requestsPerMinute = HanbaiConnectionSettings.MaxRequestsPerMinute, string metadataJson = MetadataJson)
        {
            ProjectDirectory = TestUtil.CreateTempProject();
            TestUtil.WriteMetadata(ProjectDirectory, metadataJson);
            var settings = TestUtil.Settings($"Provider=RakuRakuHanbai;Url={Url};ApiToken={Token};Tables=Items:10:20,Filtered:10:20:30" + extra);
            Connection = new HanbaiConnection(settings, Http, Clock.CreateLimiter(requestsPerMinute))
            {
                Delay = e =>
                {
                    RetryDelays.Add(e);
                    return Task.CompletedTask;
                },
            };
            Connector = new HanbaiConnector(Connection, HanbaiMetadataFile.FromProject(ProjectDirectory));
        }

        public void Dispose() => TestUtil.DeleteDirectory(ProjectDirectory);

        public static ConnectorSelectQuery SelectAll(string table = "Items", ConnectorCondition? where = null)
            => new()
            {
                Source = new ConnectorRowSource { TableName = table, Where = where },
                Columns = new() { new ConnectorColumnRef { Name = "Id" }, new ConnectorColumnRef { Name = "Name" }, new ConnectorColumnRef { Name = "Price" }, new ConnectorColumnRef { Name = "Day" } },
            };

        public static ConnectorCondition IdEquals(object id) => new ConnectorCompareCondition { Column = new ConnectorColumnRef { Name = "Id" }, Comparison = ConnectorComparison.Equal, Value = id };

        public Task<ConnectorSelectResult> SelectAsync(string table = "Items", ConnectorCondition? where = null) => Connector.SelectAsync(SelectAll(table, where));

        public static ConnectorInsertCommand Insert(params (string Column, object? Value)[] values)
            => new()
            {
                TableName = "Items",
                Values = values.Select(e => new ConnectorColumnValue { ColumnName = e.Column, Value = e.Value }).ToList(),
                KeyColumnNames = new() { "Id" },
            };

        public static ConnectorUpdateCommand Update(object id, params (string Column, object? Value)[] values)
            => new()
            {
                TableName = "Items",
                Key = new() { new ConnectorColumnValue { ColumnName = "Id", Value = id } },
                Values = values.Select(e => new ConnectorColumnValue { ColumnName = e.Column, Value = e.Value }).ToList(),
            };
    }
}
