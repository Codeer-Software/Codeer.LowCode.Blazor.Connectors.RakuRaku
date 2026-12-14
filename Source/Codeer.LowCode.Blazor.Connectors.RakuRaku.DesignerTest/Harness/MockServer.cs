using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using RakuRaku.Mock;
using System.Net;
using System.Net.Sockets;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.DesignerTest.Harness
{
    /// <summary>
    /// 楽楽販売のモックを Kestrel で 127.0.0.1 (http) に立てる。デザイナは別プロセスなので実ポートで待ち受ける。
    /// データ (<see cref="Mock"/>) はこのプロセスの中にあり、テストが直接変える (一覧画面設定の見出しを足す・消す)。
    /// 受けた API の要求の数は <see cref="RequestCount"/>。止めてから同じポートで立て直せる (設定の Url を変えずに済む)。
    /// </summary>
    public sealed class MockServer : IAsyncDisposable
    {
        WebApplication? _app;

        public int Port { get; }
        /// <summary>コネクターの Url (楽楽販売のアカウントの URL に当たるもの)。</summary>
        public string Url => $"http://127.0.0.1:{Port}{MockRakuRakuHanbai.BasePath}/";
        public MockRakuRakuHanbai Mock { get; } = MockRakuRakuHanbai.CreateDefault();

        public int RequestCount
        {
            get
            {
                lock (Mock.Sync) return Mock.Requests.Count;
            }
        }

        MockServer(int port) => Port = port;

        public static async Task<MockServer> StartAsync()
        {
            var server = new MockServer(GetFreePort());
            await server.RestartAsync();
            return server;
        }

        /// <summary>止めてから、同じポートで立て直す (データはそのまま)。</summary>
        public async Task RestartAsync()
        {
            await StopAsync();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseUrls($"http://127.0.0.1:{Port}");
            builder.Logging.ClearProviders();
            var app = builder.Build();
            app.MapMockRakuRakuHanbai(Mock);
            await app.StartAsync();
            _app = app;
        }

        public async Task StopAsync()
        {
            if (_app != null)
            {
                await _app.StopAsync();
                await _app.DisposeAsync();
                _app = null;
            }
        }

        public async ValueTask DisposeAsync() => await StopAsync();

        static int GetFreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                return ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            finally
            {
                listener.Stop();
            }
        }
    }
}
