using Codeer.LowCode.Blazor.Aggregation;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using Codeer.LowCode.Blazor.Repository.Data;
using Codeer.LowCode.Blazor.Repository.Match;
using RakuRaku.Mock;
using System.Globalization;
using static Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness.TestUtil;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>
    /// 結合 (受注 → 顧客の LinkField = 顧客ID を顧客の ID に結ぶ)・一覧 (顧客の受注) をまたぐ条件 (exists)・集計。
    /// 楽楽販売に結合・集計の API は無いので、相手の表を別に読んでメモリで突き合わせ・行を読んでメモリで集計する。期待値はモックの中身から SQL の意味で計算する。
    /// </summary>
    [SetUICulture("en-US")]
    [NonParallelizable]
    [TestFixture(false)]
    [TestFixture(true)]
    public class MockJoinAggregateTest
    {
        readonly bool _useView;
        MockHarness _h = null!;

        /// <param name="useView">接続文字列の UseRecordViewApi。</param>
        public MockJoinAggregateTest(bool useView) => _useView = useView;

        [SetUp]
        public async Task SetUp() => _h = await MockHarness.StartAsync(useRecordViewApi: _useView);

        [TearDown]
        public async Task TearDown() => await _h.DisposeAsync();

        static decimal? N(MockRecord? r, string item) => r?.Get(item) is { } v ? decimal.Parse(v, CultureInfo.InvariantCulture) : null;

        MockRecord? CustomerOf(MockRecord order) => N(order, "1103") is { } id ? _h.Customers.Records.FirstOrDefault(e => e.Id == id) : null;

        IEnumerable<MockRecord> OrdersOf(MockRecord customer) => _h.Orders.Records.Where(e => N(e, "1103") == customer.Id);

        static List<string> Desc(IEnumerable<MockRecord> records) => records.Select(e => e.Id).OrderByDescending(e => e).Select(e => e.ToString(CultureInfo.InvariantCulture)).ToList();

        // ---------------------------------------------------------------- 結合

        [Test]
        public async Task リンク先の列を読む()
        {
            var list = await _h.IO.GetListAsync(new SearchCondition("Order") { LimitCount = null }, 0);
            foreach (var order in _h.Orders.Records)
            {
                var data = list.Items.Single(e => Id(e) == order.Id.ToString(CultureInfo.InvariantCulture));
                var customer = CustomerOf(order);
                Assert.That(Text(data, "Customer.Name"), Is.EqualTo(customer?.Get("1002")), order.Id.ToString(CultureInfo.InvariantCulture));
                Assert.That(Number(data, "Customer.Credit"), Is.EqualTo(N(customer, "1005")));
            }
            //顧客の表は 1 回だけ読む (12 件のページと、重ねた 1 行で終わりを確かめるページ)
            Assert.That(_h.Exports.Select(MockHarness.Body).Where(e => e["dbSchemaId"]!.GetValue<string>() == MockRakuRakuHanbai.CustomerDb)
                .Select(e => e.ContainsKey("offset") ? e["offset"]!.GetValue<string>() : null), Is.EqualTo(new[] { null, "11" }));
        }

        [Test]
        public async Task リンク先の列での条件と否定()
        {
            Assert.That(await _h.IdsAsync("Order", Match("Customer.Region.Value", MatchComparison.Equal, "東京")),
                Is.EqualTo(Desc(_h.Orders.Records.Where(e => CustomerOf(e)?.Get("1004") == "東京"))));
            //否定は、リンク先が無い行 (顧客 999) を拾わない
            Assert.That(await _h.IdsAsync("Order", Not(Match("Customer.Region.Value", MatchComparison.Equal, "東京"))),
                Is.EqualTo(Desc(_h.Orders.Records.Where(e => CustomerOf(e) is { } c && c.Get("1004") != "東京"))));
        }

        [Test]
        public async Task リンク先の列で並べる([Values(false, true)] bool descending)
        {
            var ids = await _h.IdsAsync("Order", null, new SortCondition { Variable = "Customer.Credit.Value", IsDescending = descending });
            var keyed = _h.Orders.Records.Select(e => (e.Id, Credit: N(CustomerOf(e), "1005"))).ToList();
            var ordered = descending
                ? keyed.OrderBy(e => e.Credit == null ? 0 : 1).ThenByDescending(e => e.Credit).ThenBy(e => e.Id)
                : keyed.OrderBy(e => e.Credit == null ? 1 : 0).ThenBy(e => e.Credit).ThenBy(e => e.Id);
            Assert.That(ids, Is.EqualTo(ordered.Select(e => e.Id.ToString(CultureInfo.InvariantCulture))));
        }

        // ---------------------------------------------------------------- 一覧をまたぐ条件

        [Test]
        public async Task 一覧の行があるかとないか()
        {
            Assert.That(await _h.IdsAsync("Customer", new FieldValueMatchCondition { SearchTargetVariable = "Orders", Comparison = MatchComparison.Exists }),
                Is.EqualTo(Desc(_h.Customers.Records.Where(e => OrdersOf(e).Any()))));
            Assert.That(await _h.IdsAsync("Customer", new FieldValueMatchCondition { SearchTargetVariable = "Orders", Comparison = MatchComparison.NotExists }),
                Is.EqualTo(Desc(_h.Customers.Records.Where(e => !OrdersOf(e).Any()))));
        }

        [Test]
        public async Task 一覧の行の項目での条件()
        {
            Assert.That(await _h.IdsAsync("Customer", Match("Orders.Amount.Value", MatchComparison.GreaterThanOrEqual, 1000000m)),
                Is.EqualTo(Desc(_h.Customers.Records.Where(e => OrdersOf(e).Any(o => N(o, "1104") >= 1000000m)))));
            Assert.That(await _h.IdsAsync("Customer", Not(Match("Orders.Status.Value", MatchComparison.Equal, "完了"))),
                Is.EqualTo(Desc(_h.Customers.Records.Where(e => !OrdersOf(e).Any(o => o.Get("1107") == "完了")))));
        }

        // ---------------------------------------------------------------- 集計

        async Task<AggregateResult> AggregateAsync(AggregateCondition condition) => (await _h.IO.AggregateAsync([condition])).Single();

        static decimal? Sum(IEnumerable<decimal?> values) => values.Any(e => e != null) ? values.Where(e => e != null).Sum() : null;

        [Test]
        public async Task 軸ごとの件数と合計を集計後の条件と並びと上限で()
        {
            var condition = new AggregateCondition("Order") { LimitCount = 3, Condition = Match("Status.Value", MatchComparison.NotEqual, "取消") };
            condition.Groups.Add(new ValueGroup { Variable = "Status.Value" });
            condition.Measures.Add(new AggregateMeasure { Function = AggregateFunction.Count });
            condition.Measures.Add(new AggregateMeasure { Function = AggregateFunction.Sum, Variable = "Amount.Value" });
            condition.Having.Add(new AggregateHaving { MeasureIndex = 0, Comparison = MatchComparison.GreaterThan, Value = 1 });
            condition.SortConditions.Add(new AggregateSort { Target = AggregateSortTarget.Measure, Index = 1, IsDescending = true });

            var result = await AggregateAsync(condition);

            var rows = _h.Orders.Records.Where(e => e.Get("1107") != "取消").ToList();
            var groups = rows.GroupBy(e => e.Get("1107"))
                .Select(g => (g.Key, Count: (decimal?)g.Count(), Sum: Sum(g.Select(e => N(e, "1104")))))
                .Where(e => e.Count > 1).OrderByDescending(e => e.Sum).ToList();
            Assert.That(result.Rows.Select(e => (string?)e.Key(0)), Is.EqualTo(groups.Take(3).Select(e => e.Key)));
            Assert.That(result.Rows.Select(e => e.Number(0)), Is.EqualTo(groups.Take(3).Select(e => e.Count)));
            Assert.That(result.Rows.Select(e => e.Number(1)), Is.EqualTo(groups.Take(3).Select(e => e.Sum)));
            Assert.That(result.TotalCount, Is.EqualTo(rows.Count));
            Assert.That(result.GroupCount, Is.EqualTo(groups.Count));
        }

        [Test]
        public async Task 軸なしの件数と合計と平均と最小と最大と重ならない件数()
        {
            var condition = new AggregateCondition("Customer");
            condition.Measures.Add(new AggregateMeasure { Function = AggregateFunction.Count });
            condition.Measures.Add(new AggregateMeasure { Function = AggregateFunction.Sum, Variable = "Credit.Value" });
            condition.Measures.Add(new AggregateMeasure { Function = AggregateFunction.Avg, Variable = "Credit.Value" });
            condition.Measures.Add(new AggregateMeasure { Function = AggregateFunction.Min, Variable = "Since.Value" });
            condition.Measures.Add(new AggregateMeasure { Function = AggregateFunction.Max, Variable = "Code.Value" });
            condition.Measures.Add(new AggregateMeasure { Function = AggregateFunction.CountDistinct, Variable = "Industry.Value" });

            var row = (await AggregateAsync(condition)).Rows.Single();
            var credits = _h.Customers.Records.Select(e => N(e, "1005")).Where(e => e != null).Select(e => e!.Value).ToList();
            Assert.That(row.Number(0), Is.EqualTo(_h.Customers.Records.Count));
            Assert.That(row.Number(1), Is.EqualTo(credits.Sum()));
            Assert.That(row.Number(2), Is.EqualTo(credits.Sum() / credits.Count));
            Assert.That(KeyText(row.Value(3)), Is.EqualTo(_h.Customers.Records.Select(e => e.Get("1006")).Where(e => e != null).Min(StringComparer.Ordinal)));
            Assert.That(row.Value(4), Is.EqualTo("C012"));
            Assert.That(row.Number(5), Is.EqualTo(_h.Customers.Records.Select(e => e.Get("1003")).Where(e => e != null).Distinct().Count()));
        }

        [Test]
        public async Task リンク先の軸と月の軸()
        {
            var byRegion = new AggregateCondition("Order");
            byRegion.Groups.Add(new ValueGroup { Variable = "Customer.Region.Value" });
            byRegion.Measures.Add(new AggregateMeasure { Function = AggregateFunction.Sum, Variable = "Amount.Value" });
            var regions = (await AggregateAsync(byRegion)).Rows.ToDictionary(e => (string?)e.Key(0) ?? "(空)", e => e.Number(0));
            var expected = _h.Orders.Records.GroupBy(e => CustomerOf(e)?.Get("1004") ?? "(空)").ToDictionary(g => g.Key, g => Sum(g.Select(e => N(e, "1104"))));
            Assert.That(regions, Is.EquivalentTo(expected));

            var month = new AggregateCondition("Order");
            month.Groups.Add(new DateGroup { Variable = "OrderDate.Value", Bucket = DateBucket.Month });
            month.Measures.Add(new AggregateMeasure { Function = AggregateFunction.Count });
            var byMonth = (await AggregateAsync(month)).Rows.ToDictionary(e => KeyText(e.Key(0)) ?? "(空)", e => e.Number(0));
            var expectedMonth = _h.Orders.Records.GroupBy(e => e.Get("1105")!.Substring(0, 7) + "-01")
                .ToDictionary(g => g.Key, g => (decimal?)g.Count());
            Assert.That(byMonth.ToDictionary(e => e.Key.Substring(0, 10), e => e.Value), Is.EquivalentTo(expectedMonth));
        }

        [Test]
        public async Task 行の閲覧条件は集計にも効く()
        {
            var condition = new AggregateCondition("CustomerTokyo");
            condition.Measures.Add(new AggregateMeasure { Function = AggregateFunction.Count });
            Assert.That((await AggregateAsync(condition)).Rows.Single().Number(0), Is.EqualTo(_h.Customers.Records.Count(e => e.Get("1004") == "東京")));
        }
    }
}
