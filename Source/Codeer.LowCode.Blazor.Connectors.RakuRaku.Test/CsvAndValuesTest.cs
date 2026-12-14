using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using RakuRaku.Mock;
using static Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness.TestUtil;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>CSV の読み方・値の書式・「黙って違う結果にしない」ためのエラー (見出しの不一致・キーの空と重複・読めない値)。</summary>
    [SetUICulture("en-US")]
    [NonParallelizable]
    public class CsvAndValuesTest
    {
        [Test]
        public void CSVの囲みと改行と重ねた引用符()
        {
            var rows = HanbaiApi.ParseCsv("a,b,c\r\n\"1,2\",\"x\"\"y\",\"改\r\n行\"\n,,\n\"\",z,\r\n");
            Assert.That(rows, Has.Count.EqualTo(4));
            Assert.That(rows[1], Is.EqualTo(new[] { "1,2", "x\"y", "改\r\n行" }));
            Assert.That(rows[2], Is.EqualTo(new[] { "", "", "" }));
            Assert.That(rows[3], Is.EqualTo(new[] { "", "z", "" }));
            Assert.Throws<RakuRakuException>(() => HanbaiApi.ParseCsv("a\r\n\"open"));
        }

        static HanbaiColumnDefinition Column(HanbaiColumnType type) => new() { Name = "C", Header = "C", Type = type };

        [Test]
        public void 読む値の書式()
        {
            Assert.That(HanbaiValues.ParseText("T", Column(HanbaiColumnType.Number), "1,234,567.5"), Is.EqualTo(1234567.5m));
            Assert.That(HanbaiValues.ParseText("T", Column(HanbaiColumnType.Number), "-12"), Is.EqualTo(-12m));
            Assert.That(HanbaiValues.ParseText("T", Column(HanbaiColumnType.Date), "2026/04/01"), Is.EqualTo(new DateOnly(2026, 4, 1)));
            Assert.That(HanbaiValues.ParseText("T", Column(HanbaiColumnType.Date), "2026-4-1"), Is.EqualTo(new DateOnly(2026, 4, 1)));
            Assert.That(HanbaiValues.ParseText("T", Column(HanbaiColumnType.Date), "2026年4月1日"), Is.EqualTo(new DateOnly(2026, 4, 1)));
            var dateTime = (DateTime)HanbaiValues.ParseText("T", Column(HanbaiColumnType.DateTime), "2026/04/01 09:08:07")!;
            Assert.That(dateTime, Is.EqualTo(new DateTime(2026, 4, 1, 9, 8, 7)));
            Assert.That(dateTime.Kind, Is.EqualTo(DateTimeKind.Unspecified));
            Assert.That(HanbaiValues.ParseText("T", Column(HanbaiColumnType.DateTime), "2026-04-01 09:08"), Is.EqualTo(new DateTime(2026, 4, 1, 9, 8, 0)));
            Assert.That(HanbaiValues.ParseText("T", Column(HanbaiColumnType.Time), "09:08:07"), Is.EqualTo(new TimeOnly(9, 8, 7)));
            Assert.That(HanbaiValues.ParseText("T", Column(HanbaiColumnType.Time), "9:08"), Is.EqualTo(new TimeOnly(9, 8)));
            Assert.That(HanbaiValues.ParseText("T", Column(HanbaiColumnType.String), " 前後の空白 "), Is.EqualTo(" 前後の空白 "));
            Assert.That(HanbaiValues.ParseText("T", Column(HanbaiColumnType.Number), ""), Is.Null);
            Assert.That(HanbaiValues.ParseText("T", Column(HanbaiColumnType.String), ""), Is.Null);
        }

        [TestCase("Number", "1,2,3")]
        [TestCase("Number", "¥1,000")]
        [TestCase("Number", "12%")]
        [TestCase("Date", "04/01/2026")]
        [TestCase("DateTime", "2026/04/01")]
        [TestCase("Time", "25:00")]
        public void 読めない値はエラー(string type, string text)
        {
            var e = Assert.Throws<RakuRakuException>(() => HanbaiValues.ParseText("T", Column(Enum.Parse<HanbaiColumnType>(type)), text))!;
            Assert.That(e.Message, Does.Contain("'T'").And.Contain("'C'"));
            Assert.That(e.Message, Does.Not.Contain(text));
        }

        [Test]
        public void 書く値の書式()
        {
            var table = new HanbaiTableDefinition { Name = "T" };
            Assert.That(HanbaiValues.FormatForWrite(table, Column(HanbaiColumnType.Number), 1234.500m), Is.EqualTo("1234.5"));
            Assert.That(HanbaiValues.FormatForWrite(table, Column(HanbaiColumnType.Number), 12), Is.EqualTo("12"));
            Assert.That(HanbaiValues.FormatForWrite(table, Column(HanbaiColumnType.Date), new DateOnly(2026, 4, 1)), Is.EqualTo("2026-04-01"));
            Assert.That(HanbaiValues.FormatForWrite(table, Column(HanbaiColumnType.DateTime), new DateTime(2026, 4, 1, 9, 8, 7, DateTimeKind.Utc)), Is.EqualTo("2026-04-01 09:08:07"));
            Assert.That(HanbaiValues.FormatForWrite(table, Column(HanbaiColumnType.Time), new TimeOnly(9, 8, 7)), Is.EqualTo("09:08:07"));
            Assert.That(HanbaiValues.FormatForWrite(table, Column(HanbaiColumnType.String), "abc"), Is.EqualTo("abc"));
            Assert.That(HanbaiValues.FormatForWrite(table, Column(HanbaiColumnType.String), null), Is.EqualTo(string.Empty));
            Assert.Throws<RakuRakuException>(() => HanbaiValues.FormatForWrite(table, Column(HanbaiColumnType.Number), "abc"));
        }

        // ---------------------------------------------------------------- 読み出しのエラー (偽の HTTP)

        [Test]
        public void 見出しがメタ情報と違えばエラー()
        {
            using var h = new FakeHarness();
            h.Http.Csv("ID,名前,価格\r\n1,a,1\r\n");
            var e = Assert.ThrowsAsync<RakuRakuException>(() => h.SelectAsync())!;
            Assert.That(e.Message, Does.Contain("'日付'"));

            h.Http.Csv(FakeHarness.Header + ",備考\r\n1,a,1,,x\r\n");
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.SelectAsync())!.Message, Does.Contain("'備考'"));

            h.Http.Csv("ID,名前,価格,日付,名前\r\n");
            Assert.ThrowsAsync<RakuRakuException>(() => h.SelectAsync());
        }

        [Test]
        public void キーが空か重複すればエラー()
        {
            using var h = new FakeHarness();
            h.Http.Csv(FakeHarness.Header + "\r\n,a,1,\r\n");
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.SelectAsync())!.Message, Does.Contain("without the key"));

            h.Http.Csv(FakeHarness.Header + "\r\n1,a,1,\r\n1,b,2,\r\n");
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.SelectAsync())!.Message, Does.Contain("more than once"));
        }

        static string Csv(params string[] rows) => FakeHarness.Header + "\r\n" + string.Concat(rows.Select(e => e + "\r\n"));

        static List<string?> Offsets(FakeHarness h)
            => h.Http.Sent.Select(e => System.Text.Json.Nodes.JsonNode.Parse(e.Body)!["offset"]?.GetValue<string>()).ToList();

        [Test]
        public async Task 短いページの後にまだ行があれば読み続ける()
        {
            //頼んだ数より少なく返っても最後とは限らない (重ねた 1 行だけが返るまで読む)
            using var h = new FakeHarness();
            h.Connection.PageSize = 3;
            h.Http.Csv(Csv("1,a,1,"));
            h.Http.Csv(Csv("1,a,1,", "2,b,2,", "3,c,3,"));
            h.Http.Csv(Csv("3,c,3,", "4,d,4,"));
            h.Http.Csv(Csv("4,d,4,"));
            var result = await h.SelectAsync();
            Assert.That(result.Rows.Select(e => e[0]), Is.EqualTo(new object[] { 1m, 2m, 3m, 4m }));
            Assert.That(Offsets(h), Is.EqualTo(new[] { null, "0", "2", "3" }));
        }

        [Test]
        public void ページの間で行が減ればエラー()
        {
            //2 を読んだ後で 2 が消えると、重ねて読んだ先頭が 3 になる
            using var h = new FakeHarness();
            h.Connection.PageSize = 2;
            h.Http.Csv(Csv("1,a,1,", "2,b,2,"));
            h.Http.Csv(Csv("3,c,3,", "4,d,4,"));
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.SelectAsync())!.Message, Does.Contain("did not connect"));
        }

        [Test]
        public void ページの間で行が増えればエラー()
        {
            //先頭に行が足されると、重ねて読んだ先頭が 1 になる (offset を 1 から数える場合も同じ形になる)
            using var h = new FakeHarness();
            h.Connection.PageSize = 2;
            h.Http.Csv(Csv("1,a,1,", "2,b,2,"));
            h.Http.Csv(Csv("1,a,1,", "2,b,2,"));
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.SelectAsync())!.Message, Does.Contain("did not connect"));
        }

        [Test]
        public void 重ねて読む行が無ければエラー()
        {
            using var h = new FakeHarness();
            h.Connection.PageSize = 2;
            h.Http.Csv(Csv("1,a,1,", "2,b,2,"));
            h.Http.Csv(Csv());
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.SelectAsync())!.Message, Does.Contain("did not connect"));
        }

        [Test]
        public void 行の値の数が見出しと違えばエラー()
        {
            using var h = new FakeHarness();
            h.Http.Csv(Csv("1,a,1"));
            Assert.That(Assert.ThrowsAsync<RakuRakuException>(() => h.SelectAsync())!.Message, Does.Contain("has 3 values"));
            h.Http.Csv(Csv("1,a,1,,x"));
            Assert.ThrowsAsync<RakuRakuException>(() => h.SelectAsync());
        }

        [Test]
        public void 読めない値のエラーにセルの値を入れない()
        {
            using var h = new FakeHarness();
            h.Http.Csv(Csv("1,a,秘密の値123,"));
            var e = Assert.ThrowsAsync<RakuRakuException>(() => h.SelectAsync())!;
            Assert.That(e.Message, Does.Contain("Items").And.Contain("Price").And.Contain("Number"));
            Assert.That(e.Message, Does.Not.Contain("秘密の値123"));
        }

        [Test]
        public async Task 明細行の混ざった一覧はエラー()
        {
            await using var h = await MockHarness.StartAsync();
            h.Mock.DuplicateRowsDatabases.Add(MockRakuRakuHanbai.OrderDb);
            var e = Assert.ThrowsAsync(Is.InstanceOf<Exception>(), () => h.IdsAsync("Order"));
            Assert.That(FindRakuRakuException(e)!.Message, Does.Contain("detail rows"));
        }

        [Test]
        public async Task 一覧画面設定の列が増えたらメタ情報の更新までエラー()
        {
            await using var h = await MockHarness.StartAsync();
            h.Mock.ExtraHeaders[MockRakuRakuHanbai.CustomerDb] = new() { "備考" };
            var e = Assert.ThrowsAsync(Is.InstanceOf<Exception>(), () => h.IdsAsync("Customer"));
            Assert.That(FindRakuRakuException(e)!.Message, Does.Contain("Update the RakuRaku Hanbai metadata"));
        }
    }
}
