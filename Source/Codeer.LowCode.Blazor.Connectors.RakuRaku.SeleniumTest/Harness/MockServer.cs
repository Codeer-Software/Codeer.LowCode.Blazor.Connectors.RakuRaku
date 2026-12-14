using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using RakuRaku.Mock;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest.Harness
{
    /// <summary>
    /// 楽楽販売と楽楽精算のモックを Kestrel で 127.0.0.1 の空きポートに立てる (Web アプリは別プロセスなので実ポートで待ち受ける)。
    /// データはテストのプロセスの中 (<see cref="Mock"/>・<see cref="Seisan"/>) にあり、テストは画面の操作の結果をここで確かめる。
    /// </summary>
    public sealed class MockServer : IAsyncDisposable
    {
        /// <summary>Example の接続文字列の Tables (Docs/Example.md と同じ)。</summary>
        public const string ExampleTables = "Customers:101:2001,Orders:102:2101,OrderLines:102:2102";

        readonly WebApplication _app;

        public MockRakuRakuHanbai Mock { get; }
        public MockRakuRakuSeisan Seisan { get; }
        public string ServiceUrl { get; }

        MockServer(WebApplication app, MockRakuRakuHanbai mock, MockRakuRakuSeisan seisan, string serviceUrl)
        {
            _app = app;
            Mock = mock;
            Seisan = seisan;
            ServiceUrl = serviceUrl;
        }

        /// <summary>モックの既定の架空のデータ (楽楽販売は顧客 12 件・受注 15 件、楽楽精算はプロジェクト 2 件) で起動する。</summary>
        public static async Task<MockServer> StartAsync()
        {
            var mock = MockRakuRakuHanbai.CreateDefault();
            var seisan = MockRakuRakuSeisan.CreateDefault();
            var serviceUrl = $"http://127.0.0.1:{FreePort.Get()}";
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseUrls(serviceUrl);
            builder.Logging.ClearProviders();
            var app = builder.Build();
            app.MapMockRakuRakuHanbai(mock);
            app.MapMockRakuRakuSeisan(seisan);
            await app.StartAsync();
            return new MockServer(app, mock, seisan, serviceUrl);
        }

        /// <summary>Web アプリの楽楽精算の設定 (環境変数の名前 → 値。Example の SeisanProjectController が読む)。</summary>
        public IReadOnlyDictionary<string, string> SeisanSettings => new Dictionary<string, string>
        {
            ["RakuRakuSeisan__Url"] = $"{ServiceUrl}{MockRakuRakuSeisan.BasePath}/",
            ["RakuRakuSeisan__ApiToken"] = MockRakuRakuSeisan.ApiToken,
        };

        /// <summary>楽楽精算のモックが受けた要求のうち、パスにその文字を含むものの数。</summary>
        public int SeisanRequestCount(string pathContains)
        {
            lock (Seisan.Sync) return Seisan.Requests.Count(e => e.Path.Contains(pathContains, StringComparison.Ordinal));
        }

        /// <summary>
        /// Web アプリの楽楽販売のデータソースの接続文字列。要求数の上限は楽楽販売の上限 (毎分 20) にし、
        /// 上限で待つ時間が長くなっても断らないよう TimeoutSeconds を延ばす (テストは連続して画面を開くので、要求が上限に達する)。
        /// </summary>
        public string ConnectionString
            => $"Provider=RakuRakuHanbai;Url={ServiceUrl}{MockRakuRakuHanbai.BasePath}/;ApiToken={MockRakuRakuHanbai.ApiToken};Tables={ExampleTables};RequestsPerMinute=20;TimeoutSeconds=300";

        public MockDatabase Customers => Mock.Databases[MockRakuRakuHanbai.CustomerDb];
        public MockDatabase Orders => Mock.Databases[MockRakuRakuHanbai.OrderDb];

        /// <summary>顧客 (顧客コード) のレコード。無ければ null。</summary>
        public MockRecord? FindCustomer(string code)
        {
            lock (Mock.Sync) return Customers.Records.FirstOrDefault(e => e.Get("1001") == code);
        }

        /// <summary>受注 (受注番号) のレコード。無ければ null。</summary>
        public MockRecord? FindOrder(string orderNo)
        {
            lock (Mock.Sync) return Orders.Records.FirstOrDefault(e => e.Get("1101") == orderNo);
        }

        /// <summary>レコードの項目の値 (正規化した値。数値は桁区切りなし・日付は yyyy-MM-dd)。空は null。</summary>
        public string? Value(MockRecord record, string itemId)
        {
            lock (Mock.Sync) return record.Get(itemId);
        }

        /// <summary>明細の行の項目の値 (行ごと)。</summary>
        public List<string?> DetailValues(MockRecord record, string itemId)
        {
            lock (Mock.Sync) return record.Details.Select(e => e.Get(itemId)).ToList();
        }

        /// <summary>楽楽販売の画面で (別の人が) レコードを直したことにする (値を変え、更新日時を進める)。</summary>
        public void UpdateOutside(MockRecord record, string itemId, string value)
        {
            lock (Mock.Sync)
            {
                record.Values[itemId] = value;
                record.UpdateDate = Mock.Now;
                Mock.Now = Mock.Now.AddSeconds(1);
            }
        }

        /// <summary>モックが受けた要求のうち、パスにその文字を含むものの数。</summary>
        public int RequestCount(string pathContains)
        {
            lock (Mock.Sync) return Mock.Requests.Count(e => e.Path.Contains(pathContains, StringComparison.Ordinal));
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}
