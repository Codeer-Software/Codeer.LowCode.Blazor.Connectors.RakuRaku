using System.Collections.Concurrent;
using System.Globalization;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 要求数の制御。直近 60 秒に送った (送る予定の) 要求の数を上限に抑え、超えるなら空くまで待つ (楽楽販売は 1 アカウントにつき毎分 20 要求が上限)。
    /// 同じ Url と API トークンの接続で 1 つを共有する (<see cref="For"/>)。やり直しの要求も数える。
    /// 楽楽販売の上限は API の種類ごとの枠とアカウントの枠の記述があるので、枠を分けずに全部の要求を合わせて数える。
    /// 待つ時間は並ぶ前に決め (送る時刻を予約する)、ロックを持ったまま待たない。待つ時間が上限を超えるなら、並ばずに断る (要求は送らない)。
    /// 楽楽精算・楽楽請求・楽楽電子保存の操作も同じ仕組みを使う (製品ごとに単位を分ける。断るときの文言の製品名は product)。
    /// 同じ単位で共有するのは予約の記録 (<see cref="SlotWindow"/>) だけで、上限は接続・操作ごとに持つ (その設定の RequestsPerMinute)。
    /// 送るたびに、単位の全部の要求を合わせた数を、送る接続の上限と比べる。上限の違う設定が同じ単位にあれば、上限の小さい接続は合計がその上限に届いている間は送らない
    /// (上限の大きい接続は、合計がその上限に届くまで送る)。設定を変えて作り直した接続は、その時点の設定の上限で数える (前の設定の値は残らない)。
    /// </summary>
    sealed class HanbaiRateLimiter
    {
        internal static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

        static readonly ConcurrentDictionary<string, SlotWindow> _shared = new(StringComparer.Ordinal);

        /// <summary>単位で共有する予約の記録。送った・送る予定の時刻 (昇順)。</summary>
        internal sealed class SlotWindow
        {
            internal readonly object Sync = new();
            internal readonly List<DateTimeOffset> Slots = new();
        }

        readonly SlotWindow _window;
        readonly string _product;

        //テストで時刻と待ち時間を差し替える口
        internal Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;
        internal Func<TimeSpan, Task> Delay { get; set; } = Task.Delay;

        internal HanbaiRateLimiter(int limit, string product = "RakuRaku Hanbai")
            : this(new SlotWindow(), limit, product)
        {
        }

        HanbaiRateLimiter(SlotWindow window, int limit, string product)
        {
            _window = window;
            Limit = limit;
            _product = product;
        }

        /// <summary>この接続・操作の上限 (毎分の要求の数)。</summary>
        internal int Limit { get; }

        /// <summary>同じ単位で共有する予約の記録 (テストで共有を確かめる)。</summary>
        internal SlotWindow Shared => _window;

        /// <summary>予約の写し (テスト用)。</summary>
        internal List<DateTimeOffset> GetReservedSlots()
        {
            lock (_window.Sync) return _window.Slots.ToList();
        }

        /// <summary>同じ単位 (Url と API トークン) で予約の記録を共有する制御。上限は limit (この設定の値)。</summary>
        internal static HanbaiRateLimiter For(string key, int limit, string product = "RakuRaku Hanbai")
            => new(_shared.GetOrAdd(key, _ => new SlotWindow()), limit, product);

        /// <summary>
        /// 送ってよい時刻を予約し、その時刻まで待つ。予約は呼んだ順。
        /// 待つ時間が maxWait を超えるなら、予約せずに RakuRakuException (ServiceUnavailable。要求は送っていない)。
        /// </summary>
        internal async Task WaitAsync(TimeSpan maxWait, CancellationToken cancellationToken = default)
        {
            TimeSpan wait;
            lock (_window.Sync)
            {
                var slots = _window.Slots;
                var now = Now();
                while (slots.Count != 0 && slots[0] + Window <= now) slots.RemoveAt(0);
                var limit = Limit;
                //上限に達していれば、limit 個前の予約から 60 秒後 (予約は昇順なので、これで直近 60 秒の数が上限を超えない)。
                //上限の違う接続が同じ記録を使うので、最後の予約より前には入れない (前に入れると、後ろの予約の直近 60 秒の数が増える)
                var slot = slots.Count < limit ? now : slots[slots.Count - limit] + Window;
                if (slot < now) slot = now;
                if (slots.Count != 0 && slot < slots[^1]) slot = slots[^1];
                wait = slot - now;
                if (maxWait < wait)
                    throw new RakuRakuException(_product + ": the request was not sent because it would have to wait " +
                        $"{Math.Ceiling(wait.TotalSeconds).ToString(CultureInfo.InvariantCulture)} seconds for the limit of requests per minute (RequestsPerMinute), " +
                        "longer than TimeoutSeconds. Try again later.", RakuRakuErrorKind.ServiceUnavailable);
                slots.Add(slot);
            }
            if (TimeSpan.Zero < wait) await Delay(wait).WaitAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
