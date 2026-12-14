using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>要求数の制御 (直近 60 秒の要求数を上限に抑える)。時計は偽物 (待つと進む)。</summary>
    [SetUICulture("en-US")]
    public class RateLimiterTest
    {
        static readonly TimeSpan Long = TimeSpan.FromHours(1);

        [Test]
        public async Task 待っている呼び出しがあってもロックを持たずに次の待ち時間を決める()
        {
            //時計は止めたまま、待ちは終わらせない (並行に呼ばれたつもり)
            var now = new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero);
            var waits = new List<(TimeSpan Wait, TaskCompletionSource Done)>();
            var limiter = new HanbaiRateLimiter(2)
            {
                Now = () => now,
                Delay = span =>
                {
                    var done = new TaskCompletionSource();
                    lock (waits) waits.Add((span, done));
                    return done.Task;
                },
            };
            await limiter.WaitAsync(Long);
            await limiter.WaitAsync(Long);
            var third = limiter.WaitAsync(Long);
            var fourth = limiter.WaitAsync(Long);
            var fifth = limiter.WaitAsync(Long);
            //3 つ目と 4 つ目は 60 秒後、5 つ目は 120 秒後の枠。前の待ちが終わっていなくても決まる
            Assert.That(waits.Select(e => e.Wait), Is.EqualTo(new[] { TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(120) }));
            Assert.That(third.IsCompleted || fourth.IsCompleted || fifth.IsCompleted, Is.False);

            //上限を超える待ちになる呼び出しは、並ばずにすぐ断る
            var e = Assert.ThrowsAsync<RakuRakuException>(() => limiter.WaitAsync(TimeSpan.FromSeconds(100)))!;
            Assert.That(e.Kind, Is.EqualTo(RakuRakuErrorKind.ServiceUnavailable));
            Assert.That(e.Message, Does.Contain("not sent"));
            //断った呼び出しは枠を取らない
            var sixth = limiter.WaitAsync(Long);
            Assert.That(waits.Last().Wait, Is.EqualTo(TimeSpan.FromSeconds(120)));

            foreach (var w in waits) w.Done.SetResult();
            await Task.WhenAll(third, fourth, fifth, sixth);
        }

        [Test]
        public async Task 並行の呼び出しでも60秒に上限までしか送らない()
        {
            var clock = new FakeClock();
            var limiter = new HanbaiRateLimiter(5) { Now = () => clock.Now, Delay = _ => Task.CompletedTask };
            await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(() => limiter.WaitAsync(Long))));
            //待つ時間は 0・60・120・… 秒の枠に 5 つずつ
            var reserved = limiter.GetReservedSlots();
            Assert.That(reserved, Has.Count.EqualTo(40));
            Assert.That(reserved.GroupBy(e => e).Select(g => g.Count()), Has.All.EqualTo(5));
            Assert.That(reserved.Max() - reserved.Min(), Is.EqualTo(TimeSpan.FromSeconds(60 * 7)));
        }

        [Test]
        public void 接続はTimeoutSecondsを超える待ちを送らずに断る()
        {
            using var h = new FakeHarness(";TimeoutSeconds=30", requestsPerMinute: 1);
            h.Http.Csv(FakeHarness.Header + "\r\n");
            Assert.DoesNotThrowAsync(() => h.SelectAsync());
            var e = Assert.ThrowsAsync<RakuRakuException>(() => h.Connector.InsertAsync(FakeHarness.Insert(("Name", "a"))))!;
            Assert.That(e.Kind, Is.EqualTo(RakuRakuErrorKind.ServiceUnavailable));
            Assert.That(e.Message, Does.Contain("not sent"));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(1));
        }
        [Test]
        public async Task 上限を超える要求は最初の要求から60秒たつまで待つ()
        {
            var clock = new FakeClock();
            var limiter = clock.CreateLimiter(3);
            var start = clock.Now;
            await limiter.WaitAsync(Long);
            clock.Now += TimeSpan.FromSeconds(10);
            await limiter.WaitAsync(Long);
            await limiter.WaitAsync(Long);
            Assert.That(clock.Delays, Is.Empty);

            await limiter.WaitAsync(Long);
            Assert.That(clock.Delays, Is.EqualTo(new[] { TimeSpan.FromSeconds(50) }));
            Assert.That(clock.Now, Is.EqualTo(start + TimeSpan.FromSeconds(60)));

            //次は 2 番目の要求 (10 秒) から 60 秒
            await limiter.WaitAsync(Long);
            Assert.That(clock.Now, Is.EqualTo(start + TimeSpan.FromSeconds(70)));
        }

        [Test]
        public void 同じ単位では予約の記録を共有し上限は設定ごとに持つ()
        {
            var key = "test-" + Guid.NewGuid().ToString("N");
            var a = HanbaiRateLimiter.For(key, 15);
            var b = HanbaiRateLimiter.For(key, 5);
            var c = HanbaiRateLimiter.For(key, 20);
            Assert.That(b.Shared, Is.SameAs(a.Shared));
            Assert.That(c.Shared, Is.SameAs(a.Shared));
            Assert.That(new[] { a.Limit, b.Limit, c.Limit }, Is.EqualTo(new[] { 15, 5, 20 }));
            Assert.That(HanbaiRateLimiter.For("other-" + key, 20).Shared, Is.Not.SameAs(a.Shared));
        }

        [Test]
        public async Task 上限の小さい接続は合計がその上限に届いている間は送らず大きい接続は送る()
        {
            var key = "test-" + Guid.NewGuid().ToString("N");
            var clock = new FakeClock();
            HanbaiRateLimiter Create(int limit) => With(HanbaiRateLimiter.For(key, limit), clock);
            var low = Create(2);
            await low.WaitAsync(Long);
            await low.WaitAsync(Long);
            Assert.That(clock.Delays, Is.Empty);

            //設定を上げて作り直した接続は、前の設定 (2) に縛られない
            var high = Create(4);
            await high.WaitAsync(Long);
            await high.WaitAsync(Long);
            Assert.That(clock.Delays, Is.Empty);

            //小さい上限の接続は、合計 (4) が自分の上限 (2) を下回るまで待つ: 3 つ目の予約 (0 秒) から 60 秒後
            var start = clock.Now;
            await low.WaitAsync(Long);
            Assert.That(clock.Now, Is.EqualTo(start + TimeSpan.FromSeconds(60)));
        }

        static HanbaiRateLimiter With(HanbaiRateLimiter limiter, FakeClock clock)
        {
            limiter.Now = () => clock.Now;
            limiter.Delay = clock.Delay;
            return limiter;
        }

        [Test]
        public async Task 接続の要求はやり直しも数える()
        {
            using var h = new FakeHarness(requestsPerMinute: 2);
            h.Http.Error(503).Csv(FakeHarness.Header + "\r\n").Csv(FakeHarness.Header + "\r\n");
            await h.SelectAsync();
            Assert.That(h.Clock.Delays, Is.Empty);
            //3 つ目の要求は待つ
            await h.SelectAsync();
            Assert.That(h.Clock.Delays, Has.Count.EqualTo(1));
            Assert.That(h.Http.Sent, Has.Count.EqualTo(3));
        }

        [Test]
        public void 同じUrlとトークンの接続で共有する()
        {
            var s1 = TestUtil.Settings("Provider=RakuRakuHanbai;Url=https://example.com/share-a/;ApiToken=t1;Tables=A:1:2", "X1");
            var s2 = TestUtil.Settings("Provider=RakuRakuHanbai;Url=https://EXAMPLE.com/share-a;ApiToken=t1;Tables=B:3:4;RequestsPerMinute=4", "X2");
            var s3 = TestUtil.Settings("Provider=RakuRakuHanbai;Url=https://example.com/share-a/;ApiToken=t2;Tables=A:1:2", "X3");
            var c1 = new HanbaiConnection(s1);
            var c2 = new HanbaiConnection(s2);
            var c3 = new HanbaiConnection(s3);
            Assert.That(c2.Limiter.Shared, Is.SameAs(c1.Limiter.Shared));
            Assert.That(c1.Limiter.Limit, Is.EqualTo(15));
            Assert.That(c2.Limiter.Limit, Is.EqualTo(4));
            Assert.That(c3.Limiter.Shared, Is.Not.SameAs(c1.Limiter.Shared));
        }
    }
}
