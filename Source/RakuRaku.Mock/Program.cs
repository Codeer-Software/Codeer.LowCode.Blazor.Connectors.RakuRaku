using RakuRaku.Mock;

//楽楽販売の API 連携のモック (実物の楽楽販売で確かめたものではない。MockRakuRakuHanbai.cs の先頭を参照)。
//楽楽精算・楽楽請求・楽楽電子保存の API のモックも同じプロセスで立てる (MockRakuRakuSeisan.cs・MockRakuRakuSeikyu.cs・MockRakuRakuDenshiHozon.cs の先頭を参照)。
//  dotnet run --project Source/RakuRaku.Mock [-- --urls http://localhost:5091]
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
if (string.IsNullOrEmpty(builder.Configuration["urls"])) builder.WebHost.UseUrls("http://localhost:5091");

var mock = MockRakuRakuHanbai.CreateDefault();
var seisan = MockRakuRakuSeisan.CreateDefault();
var seikyu = MockRakuRakuSeikyu.CreateDefault();
var denshiHozon = MockRakuRakuDenshiHozon.CreateDefault();
var app = builder.Build();
app.MapMockRakuRakuHanbai(mock);
app.MapMockRakuRakuSeisan(seisan);
app.MapMockRakuRakuSeikyu(seikyu);
app.MapMockRakuRakuDenshiHozon(denshiHozon);

app.Lifetime.ApplicationStarted.Register(() =>
{
    var url = app.Urls.FirstOrDefault(e => e.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) ?? app.Urls.FirstOrDefault() ?? "http://localhost:5091";
    var uri = new UriBuilder(url);
    if (uri.Host is "0.0.0.0" or "[::]" or "::" or "+" or "*") uri.Host = "localhost";
    var host = uri.Uri.GetLeftPart(UriPartial.Authority);

    Console.WriteLine();
    Console.WriteLine("楽楽販売 (API 連携) のモックを起動しました");
    Console.WriteLine($"  コネクターの Url: {host}{MockRakuRakuHanbai.BasePath}/");
    Console.WriteLine($"  ApiToken: {MockRakuRakuHanbai.ApiToken}");
    Console.WriteLine($"  Tables の例: Customers:{MockRakuRakuHanbai.CustomerDb}:{MockRakuRakuHanbai.CustomerList},Orders:{MockRakuRakuHanbai.OrderDb}:{MockRakuRakuHanbai.OrderList}," +
        $"ActiveCustomers:{MockRakuRakuHanbai.CustomerDb}:{MockRakuRakuHanbai.CustomerList}:{MockRakuRakuHanbai.ActiveCustomerSearch}");
    Console.WriteLine($"  明細つきの表の例: OrderLines:{MockRakuRakuHanbai.OrderDb}:{MockRakuRakuHanbai.OrderDetailList} (メタ情報に Details を書く)");
    Console.WriteLine($"  CSV 取込設定の ID: {MockRakuRakuHanbai.CustomerImport} (顧客。状況の確認の 1 回目は取込待ち・2 回目に取り込んで完了)");
    Console.WriteLine($"  状態の確認・リセット: {host}{MockRakuRakuHanbaiEndpoints.ControlPath}/requests・/reset (POST)");
    Console.WriteLine();
    foreach (var db in mock.Databases.Values)
    {
        Console.WriteLine($"  DB {db.SchemaId} {db.Name}: {db.Records.Count} 件 (一覧画面設定 {string.Join(", ", db.Lists.Keys)})");
    }
    Console.WriteLine();
    Console.WriteLine("楽楽精算・楽楽請求・楽楽電子保存の API のモック (Url と ApiToken を各製品の設定の型に渡す)");
    Console.WriteLine($"  楽楽精算: {host}{MockRakuRakuSeisan.BasePath}/ ・ {MockRakuRakuSeisan.ApiToken} (自動ファイル出力の設定 ID: {MockRakuRakuSeisan.JournalFileGenerateId})");
    Console.WriteLine($"  楽楽請求: {host}{MockRakuRakuSeikyu.BasePath}/ ・ {MockRakuRakuSeikyu.ApiToken}");
    Console.WriteLine($"  楽楽電子保存: {host}{MockRakuRakuDenshiHozon.BasePath}/ ・ {MockRakuRakuDenshiHozon.ApiToken}");
    Console.WriteLine("  取込・登録の状況は 1 回目の照会では処理中、2 回目に終わります。");
    Console.WriteLine();
    Console.WriteLine("データはこのプロセスの中だけにあります。止めると初期データに戻ります。終了は Ctrl+C。");
    Console.WriteLine();
});

app.Run();

/// <summary>テストから WebApplicationFactory などで立てるための宣言。</summary>
public partial class Program { }
