using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using Codeer.LowCode.Blazor.Repository.Data;
using Codeer.LowCode.Blazor.Repository.Match;
using RakuRaku.Mock;
using System.Globalization;
using static Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness.TestUtil;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>
    /// モック + 本物のコネクター + 本体の ModuleDataIO での読み出し: 一覧・検索条件・並び・ページ・件数・ページ読み・MaxRows・Id での 1 件読み・行の閲覧条件。
    /// 期待値はモックのレコードから SQL の意味 (3 値の論理) で計算する。
    /// </summary>
    [SetUICulture("en-US")]
    [NonParallelizable]
    [TestFixture(false)]
    [TestFixture(true)]
    public class MockReadTest
    {
        readonly bool _useView;
        MockHarness _h = null!;

        /// <param name="useView">接続文字列の UseRecordViewApi (Id での 1 件読みにレコード参照 API を使うか)。</param>
        public MockReadTest(bool useView) => _useView = useView;

        [SetUp]
        public async Task SetUp() => _h = await MockHarness.StartAsync(useRecordViewApi: _useView);

        static List<string?> Offsets(IEnumerable<MockRequest> exports)
            => exports.Select(MockHarness.Body).Select(e => e.ContainsKey("offset") ? e["offset"]!.GetValue<string>() : null).ToList();

        [TearDown]
        public async Task TearDown() => await _h.DisposeAsync();

        static string? S(MockRecord r, string item) => r.Get(item);
        static decimal? N(MockRecord r, string item) => r.Get(item) is { } v ? decimal.Parse(v, CultureInfo.InvariantCulture) : null;
        static DateOnly? D(MockRecord r, string item) => r.Get(item) is { } v ? DateOnly.ParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null;

        //並びの指定が無い一覧は Id の降順
        static List<string> Desc(IEnumerable<MockRecord> records) => records.Select(e => e.Id).OrderByDescending(e => e).Select(e => e.ToString(CultureInfo.InvariantCulture)).ToList();

        List<string> Customers(Func<MockRecord, bool?> evaluate) => Desc(_h.Customers.Records.Where(e => evaluate(e) == true));

        [Test]
        public async Task 一覧は全部のレコードを列の型の値で読む()
        {
            var list = await _h.IO.GetListAsync(new SearchCondition("Customer") { LimitCount = null }, 0);
            Assert.That(list.Items.Select(Id), Is.EqualTo(Desc(_h.Customers.Records)));

            var first = list.Items.Single(e => Id(e) == "1");
            Assert.That(Text(first, "Code"), Is.EqualTo("C001"));
            Assert.That(Text(first, "Name"), Is.EqualTo("架空商事株式会社"));
            //表示の書式 (桁区切り・yyyy/MM/dd) を読んで値にする
            Assert.That(Number(first, "Credit"), Is.EqualTo(5000000m));
            Assert.That(Field<DateFieldData>(first, "Since")!.Value, Is.EqualTo(new DateOnly(2019, 4, 1)));
            var created = Field<DateTimeFieldData>(first, "Created")!.Value!.Value;
            Assert.That(created, Is.EqualTo(_h.Customers.Records[0].RegistDate));
            Assert.That(created.Kind, Is.Not.EqualTo(DateTimeKind.Local));

            //空の値は null
            var noCredit = list.Items.Single(e => Id(e) == "6");
            Assert.That(Number(noCredit, "Credit"), Is.Null);

            //CSV エクスポートで 2 回 (12 件のページと、最後の行を重ねて読んで続きが無いことを確かめる 1 行)
            Assert.That(Offsets(_h.Exports), Is.EqualTo(new[] { null, "11" }));
            var body = MockHarness.Body(_h.Exports[0]);
            Assert.That(body["dbSchemaId"]!.GetValue<string>(), Is.EqualTo("101"));
            Assert.That(body["listId"]!.GetValue<string>(), Is.EqualTo("2001"));
            Assert.That(body["limit"]!.GetValue<string>(), Is.EqualTo("200"));
            Assert.That(body.ContainsKey("offset"), Is.False);
            Assert.That(body.ContainsKey("searchId"), Is.False);
            Assert.That(_h.Exports[0].Token, Is.EqualTo(MockRakuRakuHanbai.ApiToken));
        }

        [Test]
        public async Task 受注の日付と日時と時間と計算の列()
        {
            var list = await _h.IO.GetListAsync(new SearchCondition("Order") { LimitCount = null }, 0);
            var order = list.Items.Single(e => Id(e) == "1");
            Assert.That(Field<DateFieldData>(order, "OrderDate")!.Value, Is.EqualTo(new DateOnly(2026, 1, 8)));
            Assert.That(Field<DateTimeFieldData>(order, "DueAt")!.Value, Is.EqualTo(new DateTime(2026, 1, 20, 10, 0, 0)));
            Assert.That(Field<TimeFieldData>(order, "VisitTime")!.Value, Is.EqualTo(new TimeOnly(10, 30, 0)));
            Assert.That(Number(order, "TaxIncluded"), Is.EqualTo(132000m));
            Assert.That(Number(order, "Amount"), Is.EqualTo(120000m));
            Assert.That(Number(list.Items.Single(e => Id(e) == "9"), "Amount"), Is.Null);
        }

        static readonly MatchComparison[] Comparisons =
        {
            MatchComparison.Equal, MatchComparison.NotEqual, MatchComparison.LessThan, MatchComparison.LessThanOrEqual, MatchComparison.GreaterThan, MatchComparison.GreaterThanOrEqual,
        };

        static bool? Cmp<T>(T? value, MatchComparison comparison, T operand) where T : struct, IComparable<T>
        {
            if (value == null) return null;
            var c = value.Value.CompareTo(operand);
            return comparison switch
            {
                MatchComparison.Equal => c == 0,
                MatchComparison.NotEqual => c != 0,
                MatchComparison.LessThan => c < 0,
                MatchComparison.LessThanOrEqual => c <= 0,
                MatchComparison.GreaterThan => c > 0,
                _ => c >= 0,
            };
        }

        static bool? CmpText(string? value, MatchComparison comparison, string operand)
        {
            if (value == null) return null;
            var c = string.CompareOrdinal(value, operand);
            return comparison switch
            {
                MatchComparison.Equal => c == 0,
                MatchComparison.NotEqual => c != 0,
                MatchComparison.LessThan => c < 0,
                MatchComparison.LessThanOrEqual => c <= 0,
                MatchComparison.GreaterThan => c > 0,
                _ => c >= 0,
            };
        }

        [Test]
        public async Task 数値と日付と文字の比較([ValueSource(nameof(Comparisons))] MatchComparison comparison)
        {
            Assert.That(await _h.IdsAsync("Customer", Match("Credit.Value", comparison, 3000000m)),
                Is.EqualTo(Customers(r => Cmp(N(r, "1005"), comparison, 3000000m))), "数値");
            Assert.That(await _h.IdsAsync("Customer", Match("Since.Value", comparison, new DateOnly(2020, 7, 15))),
                Is.EqualTo(Customers(r => Cmp(D(r, "1006"), comparison, new DateOnly(2020, 7, 15)))), "日付");
            Assert.That(await _h.IdsAsync("Customer", Match("Code.Value", comparison, "C005")),
                Is.EqualTo(Customers(r => CmpText(S(r, "1001"), comparison, "C005"))), "文字");
        }

        [Test]
        public async Task 否定は空の値の行を拾わない()
        {
            //not (与信限度額 >= 3000000) は 与信限度額 < 3000000 と同じ (空の行は入らない)
            Assert.That(await _h.IdsAsync("Customer", Not(Match("Credit.Value", MatchComparison.GreaterThanOrEqual, 3000000m))),
                Is.EqualTo(Customers(r => N(r, "1005") is { } v ? v < 3000000m : null)));
        }

        [Test]
        public async Task 空と空でない()
        {
            Assert.That(await _h.IdsAsync("Customer", Match("Industry.Value", MatchComparison.Equal, null)), Is.EqualTo(Customers(r => S(r, "1003") == null)));
            Assert.That(await _h.IdsAsync("Customer", Match("Industry.Value", MatchComparison.NotEqual, null)), Is.EqualTo(Customers(r => S(r, "1003") != null)));
            Assert.That(await _h.IdsAsync("Customer", Not(Match("Since.Value", MatchComparison.Equal, null))), Is.EqualTo(Customers(r => S(r, "1006") != null)));
        }

        [Test]
        public async Task 部分一致とInとNotIn()
        {
            Assert.That(await _h.IdsAsync("Customer", Match("Name.Value", MatchComparison.Like, "見本")), Is.EqualTo(Customers(r => S(r, "1002")!.Contains("見本"))));
            Assert.That(await _h.IdsAsync("Customer", Not(Match("Name.Value", MatchComparison.Like, "株式会社"))), Is.EqualTo(Customers(r => !S(r, "1002")!.Contains("株式会社"))));
            var regions = new List<string> { "東京", "大阪" };
            Assert.That(await _h.IdsAsync("Customer", Match("Region.Value", MatchComparison.In, regions)), Is.EqualTo(Customers(r => regions.Contains(S(r, "1004")!))));
            Assert.That(await _h.IdsAsync("Customer", Match("Region.Value", MatchComparison.NotIn, regions)), Is.EqualTo(Customers(r => !regions.Contains(S(r, "1004")!))));
        }

        [Test]
        public async Task AndとOrの組み合わせ()
        {
            var condition = MultiMatchCondition.Or(
                MultiMatchCondition.And(Match("Region.Value", MatchComparison.Equal, "東京"), Match("Credit.Value", MatchComparison.GreaterThan, 4000000m)),
                Match("Status.Value", MatchComparison.Equal, "休止"));
            Assert.That(await _h.IdsAsync("Customer", condition),
                Is.EqualTo(Customers(r => (S(r, "1004") == "東京" && N(r, "1005") > 4000000m) || S(r, "1007") == "休止")));
            //条件は楽楽販売に渡せないので、全部読んでメモリで評価する (表を読むのは 1 回)
            Assert.That(Offsets(_h.Exports), Is.EqualTo(new[] { null, "11" }));
        }

        [Test]
        public async Task 並びとページと件数()
        {
            var search = new SearchCondition("Customer") { LimitCount = 5, Condition = Match("Status.Value", MatchComparison.Equal, "取引中") };
            search.SortConditions.Add(new SortCondition { Variable = "Credit.Value", IsDescending = false });
            var expected = _h.Customers.Records.Where(r => S(r, "1007") == "取引中")
                .OrderBy(r => N(r, "1005") == null ? 1 : 0).ThenBy(r => N(r, "1005")).ThenBy(r => r.Id)
                .Select(e => e.Id.ToString(CultureInfo.InvariantCulture)).ToList();

            var page0 = await _h.IO.GetListAsync(search, 0);
            var page1 = await _h.IO.GetListAsync(search, 1);
            Assert.That(page0.Items.Select(Id), Is.EqualTo(expected.Take(5)));
            Assert.That(page1.Items.Select(Id), Is.EqualTo(expected.Skip(5).Take(5)));
            Assert.That(page0.TotalCount, Is.EqualTo(expected.Count));

            //降順では空の値が先
            var desc = new SearchCondition("Customer") { LimitCount = null };
            desc.SortConditions.Add(new SortCondition { Variable = "Credit.Value", IsDescending = true });
            var descIds = (await _h.IO.GetListAsync(desc, 0)).Items.Select(Id).ToList();
            Assert.That(descIds.First(), Is.EqualTo("6"));
        }

        [Test]
        public async Task 二百件を超える表はoffsetでページ読みする()
        {
            //受注を 450 件にする
            lock (_h.Mock.Sync)
            {
                while (_h.Orders.Records.Count < 450)
                {
                    var r = _h.Mock.NewRecord(_h.Orders);
                    r.Values["1102"] = "追加の受注 " + r.Id.ToString(CultureInfo.InvariantCulture);
                    r.Values["1104"] = (r.Id * 100).ToString(CultureInfo.InvariantCulture);
                }
            }
            _h.ClearRequests();
            var list = await _h.IO.GetListAsync(new SearchCondition("Order") { LimitCount = 10 }, 0);
            Assert.That(list.TotalCount, Is.EqualTo(450));
            Assert.That(list.Items.Select(Id), Is.EqualTo(Enumerable.Range(441, 10).Reverse().Select(e => e.ToString(CultureInfo.InvariantCulture))));

            //2 ページ目からは前のページの最後の行を重ねて読む (新しい行は 200・199・51・0 件)。最後は重ねた 1 行だけが返って終わり
            Assert.That(Offsets(_h.Exports), Is.EqualTo(new[] { null, "199", "398", "449" }));
        }

        [Test]
        public async Task MaxRowsを超える表はエラー()
        {
            await using var h = await MockHarness.StartAsync(MockHarness.DefaultConnectionString(";MaxRows=12"), useRecordViewApi: _useView);
            //顧客はちょうど 12 件: 重ねた 1 行の後ろに続きが無いことを確かめて読める
            Assert.That(await h.IdsAsync("Customer"), Has.Count.EqualTo(12));
            Assert.That(h.Exports.Select(e => MockHarness.Body(e)["limit"]!.GetValue<string>()), Is.EqualTo(new[] { "13", "2" }));
            Assert.That(Offsets(h.Exports), Is.EqualTo(new[] { null, "11" }));

            //受注は 15 件
            var e = Assert.ThrowsAsync(Is.InstanceOf<Exception>(), () => h.IdsAsync("Order"));
            var r = FindRakuRakuException(e);
            Assert.That(r, Is.Not.Null);
            Assert.That(r!.Message, Does.Contain("MaxRows"));
        }

        [Test]
        public async Task ページの大きさを変えても同じ結果で上限ちょうどは次の1件を確かめる()
        {
            await using var h = await MockHarness.StartAsync(MockHarness.DefaultConnectionString(";MaxRows=15"), pageSize: 5, useRecordViewApi: _useView);
            Assert.That(await h.IdsAsync("Order"), Is.EqualTo(Desc(h.Orders.Records)));
            //1 ページ目の後は重ねる 1 行を足して頼む (新しい行は 5・4・4・2・0 件)。MaxRows + 1 件より多くは頼まない
            var orders = h.Exports.Select(MockHarness.Body).Where(e => e["dbSchemaId"]!.GetValue<string>() == MockRakuRakuHanbai.OrderDb).ToList();
            Assert.That(orders.Select(e => e["limit"]!.GetValue<string>()), Is.EqualTo(new[] { "5", "5", "5", "4", "2" }));
            Assert.That(orders.Select(e => e.ContainsKey("offset") ? e["offset"]!.GetValue<string>() : null), Is.EqualTo(new[] { null, "4", "8", "12", "14" }));
        }

        [Test]
        public async Task Idでの1件読みはUseRecordViewApiのときだけレコード参照APIを使う()
        {
            _h.ClearRequests();
            var data = await _h.GetByIdAsync("Customer", "3");
            Assert.That(data, Is.Not.Null);
            Assert.That(Text(data!, "Name"), Is.EqualTo("試験電機株式会社"));
            Assert.That(Number(data!, "Credit"), Is.EqualTo(8000000m));
            if (_useView)
            {
                Assert.That(_h.Views, Has.Count.EqualTo(1));
                Assert.That(_h.Exports, Is.Empty);
                var body = MockHarness.Body(_h.Views[0]);
                Assert.That(body["id"]!.GetValue<string>(), Is.EqualTo("3"));
                Assert.That(body["responseType"]!.GetValue<string>(), Is.EqualTo("0"));
            }
            else
            {
                //既定は一覧と同じ CSV エクスポートで読む
                Assert.That(_h.Views, Is.Empty);
                Assert.That(Offsets(_h.Exports), Is.EqualTo(new[] { null, "11" }));
            }

            //無いレコード (404) は無い
            Assert.That(await _h.GetByIdAsync("Customer", "999"), Is.Null);
        }

        [Test]
        public async Task 絞込みのある表のIdでの1件読みは一覧から探す()
        {
            _h.ClearRequests();
            //顧客 4 は休止なので、絞込み (取引中) の表には無い
            Assert.That(await _h.GetByIdAsync("ActiveCustomer", "4"), Is.Null);
            Assert.That(Text((await _h.GetByIdAsync("ActiveCustomer", "3"))!, "Name"), Is.EqualTo("試験電機株式会社"));
            Assert.That(_h.Views, Is.Empty);
            Assert.That(_h.Exports.Select(e => MockHarness.Body(e)["searchId"]!.GetValue<string>()), Has.All.EqualTo("3001"));
            Assert.That(await _h.IdsAsync("ActiveCustomer"), Is.EqualTo(Customers(r => S(r, "1007") == "取引中")));
        }

        [Test]
        public async Task 行の閲覧条件()
        {
            Assert.That(await _h.IdsAsync("CustomerTokyo"), Is.EqualTo(Customers(r => S(r, "1004") == "東京")));
            Assert.That(await _h.IdsAsync("CustomerTokyo", Match("Credit.Value", MatchComparison.GreaterThan, 3000000m)),
                Is.EqualTo(Customers(r => S(r, "1004") == "東京" && N(r, "1005") > 3000000m)));
            //読めない行は Id でも読めない
            Assert.That(await _h.GetByIdAsync("CustomerTokyo", "2"), Is.Null);
            Assert.That(await _h.GetByIdAsync("CustomerTokyo", "1"), Is.Not.Null);
        }

        [Test]
        public async Task 項目IDの無い列があれば1件読みも一覧から()
        {
            var json = MockHarness.MetadataJson.Replace("\"ItemId\": \"1003\", ", string.Empty);
            await using var h = await MockHarness.StartAsync(metadataJson: json, useRecordViewApi: _useView);
            Assert.That(Text((await h.GetByIdAsync("Customer", "2"))!, "Industry"), Is.EqualTo("製造"));
            Assert.That(h.Views, Is.Empty);
            Assert.That(Offsets(h.Exports), Is.EqualTo(new[] { null, "11" }));
        }
    }
}
