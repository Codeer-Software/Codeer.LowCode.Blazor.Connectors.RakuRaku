using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.SystemSettings;
using static Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness.TestUtil;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>接続文字列の読み方。</summary>
    [SetUICulture("en-US")]
    public class SettingsTest
    {
        const string Token = "secret-token-for-test";

        static HanbaiConnectionSettings? Read(string connectionString) => HanbaiConnectionSettings.FromDataSource(new DataSource { Name = "RR", DataSourceType = DataSourceType.Connector, ConnectionString = connectionString });

        static RakuRakuException Fails(string connectionString)
        {
            var e = Assert.Throws<RakuRakuException>(() => Read(connectionString))!;
            Assert.That(e.Message, Does.Not.Contain(Token));
            Assert.That(e.Message, Does.Not.Contain("example.com"));
            return e;
        }

        [Test]
        public void 例の接続文字列を読む()
        {
            var s = Read($"Provider=RakuRakuHanbai;Url=https://example.com/sample;ApiToken={Token};Tables=Orders:101:2001,Customers:102:2002:3001;MaxRows=500;TimeoutSeconds=30;RequestsPerMinute=10")!;
            Assert.That(s.Name, Is.EqualTo("RR"));
            Assert.That(s.ApiToken, Is.EqualTo(Token));
            Assert.That(s.MaxRows, Is.EqualTo(500));
            Assert.That(s.TimeoutSeconds, Is.EqualTo(30));
            Assert.That(s.RequestsPerMinute, Is.EqualTo(10));
            Assert.That(s.Tables.Keys, Is.EquivalentTo(new[] { "Orders", "Customers" }));
            Assert.That((s.Tables["Orders"].DbSchemaId, s.Tables["Orders"].ListId, s.Tables["Orders"].SearchId), Is.EqualTo(("101", "2001", (string?)null)));
            Assert.That((s.Tables["Customers"].DbSchemaId, s.Tables["Customers"].ListId, s.Tables["Customers"].SearchId), Is.EqualTo(("102", "2002", "3001")));
            //末尾の / を足す
            Assert.That(s.GetBaseUri().AbsoluteUri, Is.EqualTo("https://example.com/sample/"));
        }

        [Test]
        public void 既定値()
        {
            var s = Read($"Provider=RakuRakuHanbai;Url=https://example.com/sample/;ApiToken={Token};Tables=Orders:101:2001")!;
            Assert.That((s.MaxRows, s.TimeoutSeconds, s.RequestsPerMinute, s.UseRecordViewApi), Is.EqualTo((1000, 60, 15, false)));
        }

        [Test]
        public void 引用符で囲めばTablesをセミコロンで区切れる()
        {
            var s = Read($"Provider=RakuRakuHanbai;Url=https://example.com/sample/;ApiToken={Token};Tables=\"Orders:101:2001;Customers:102:2002:3001\"")!;
            Assert.That(s.Tables.Keys, Is.EquivalentTo(new[] { "Orders", "Customers" }));
        }

        [Test]
        public void UseRecordViewApiとMaxRowsの上限()
        {
            const string Base = "Provider=RakuRakuHanbai;Url=https://example.com/sample/;ApiToken=" + Token + ";Tables=A:1:2";
            Assert.That(Read(Base + ";UseRecordViewApi=true")!.UseRecordViewApi, Is.True);
            Assert.That(Read(Base + ";UseRecordViewApi=False")!.UseRecordViewApi, Is.False);
            Assert.That(Read(Base + ";MaxRows=100000")!.MaxRows, Is.EqualTo(100000));
        }

        [Test]
        public void ほかのProviderはnull()
        {
            Assert.That(Read("Provider=Other;Url=https://example.com/"), Is.Null);
            Assert.That(Read("Data Source=app.db"), Is.Null);
            Assert.That(Read(""), Is.Null);
        }

        [Test]
        public void 書き方の誤りはエラー()
        {
            const string Base = "Provider=RakuRakuHanbai;Url=https://example.com/sample/;ApiToken=" + Token;
            Fails("Provider=RakuRakuHanbai;ApiToken=" + Token + ";Tables=A:1:2");
            Fails("Provider=RakuRakuHanbai;Url=https://example.com/sample/;Tables=A:1:2");
            Assert.That(Fails("Provider=RakuRakuHanbai;Url=http://example.com/sample/;ApiToken=" + Token + ";Tables=A:1:2").Message, Does.Contain("https"));
            Assert.That(Fails("Provider=RakuRakuHanbai;Url=https://example.com/;ApiToken=" + Token + ";Tables=A:1:2").Message, Does.Contain("account"));
            Fails("Provider=RakuRakuHanbai;Url=https://example.com/sample/?x=1;ApiToken=" + Token + ";Tables=A:1:2");
            Fails(Base + ";Tables=A:1");
            Fails(Base + ";Tables=A:x:2");
            Fails(Base + ";Tables=A:1:2,A:3:4");
            Fails(Base + ";Tables=A:1:2;RequestsPerMinute=21");
            Fails(Base + ";Tables=A:1:2;RequestsPerMinute=0");
            Fails(Base + ";Tables=A:1:2;MaxRows=-1");
            Fails(Base + ";Tables=A:1:2;TimeoutSeconds=abc");
            Fails(Base + ";Tables=A:1:2;MaxRows=100001");
            Fails(Base + ";Tables=A:1:2;MaxRows=2147483647");
            Fails(Base + ";Tables=A:1:2;UseRecordViewApi=yes");
            //Tables をセミコロンで区切ると、残りが別の項目になって読めない
            Fails(Base + ";Tables=A:1:2;B:3:4");
        }

        [Test]
        public void Tablesの誤りの文言に別の項目の値を出さない()
        {
            var e = Fails($"Provider=RakuRakuHanbai;Url=https://example.com/sample/;Tables=\"A:1:2,{Token}\";ApiToken={Token}");
            Assert.That(e.Message, Does.Contain("Tables"));
        }

        [Test]
        public void ループバックのhttpは使える()
        {
            Assert.That(Read($"Provider=RakuRakuHanbai;Url=http://localhost:5091/mock/;ApiToken={Token};Tables=A:1:2")!.GetBaseUri().AbsoluteUri, Is.EqualTo("http://localhost:5091/mock/"));
            Assert.That(Read($"Provider=RakuRakuHanbai;Url=http://127.0.0.1/mock;ApiToken={Token};Tables=A:1:2"), Is.Not.Null);
        }

        [Test]
        public void 同じ設定には同じ接続を返す()
        {
            var sources = new[]
            {
                new DataSource { Name = "RR1", DataSourceType = DataSourceType.Connector, ConnectionString = $"Provider=RakuRakuHanbai;Url=https://example.com/shared-test/;ApiToken={Token};Tables=A:1:2" },
                new DataSource { Name = "SQL", DataSourceType = DataSourceType.SQLite, ConnectionString = "Data Source=app.db" },
            };
            var first = HanbaiConnection.FromDataSources(sources);
            var second = HanbaiConnection.FromDataSources(sources);
            Assert.That(first, Has.Count.EqualTo(1));
            Assert.That(second.Single(), Is.SameAs(first.Single()));
        }
    }
}
