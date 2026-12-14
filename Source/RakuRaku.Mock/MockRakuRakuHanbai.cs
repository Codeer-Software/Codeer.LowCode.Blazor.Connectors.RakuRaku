// =====================================================================================================
// 楽楽販売の API 連携のモック。
// 実物の楽楽販売で確かめたものではない。公開の「API連携マニュアル」から作った想像の形で、
// マニュアルに書かれていない点 (offset の起点・応答の中の位置・CSV と値の書式・レコードが無いときの応答・
// 明細のある一覧の CSV の形・送らなかった明細の行の扱い・CSV 取込の進み方など) は
// コネクター (HanbaiApi / HanbaiValues / HanbaiDetails / HanbaiCsvImporter) が置いた仮定と同じ形にしてある。実物で違いが分かったら、コネクターとこのモックを一緒に直す。
// データはすべて架空のサンプル。
// =====================================================================================================
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RakuRaku.Mock
{
    /// <summary>項目の種類 (モックが値の検証と表示の書式に使う)。</summary>
    public enum MockItemType
    {
        Text,
        Number,
        Date,
        DateTime,
        Time,
        /// <summary>数値計算 (書けない。値は Calculate で求める)。</summary>
        Calc,
    }

    /// <summary>項目 1 つ。</summary>
    public sealed class MockItem
    {
        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public MockItemType Type { get; init; }
        public bool Required { get; init; }
        /// <summary>数値計算の項目の値 (レコードの値 → 表示前の値)。</summary>
        public Func<MockRecord, decimal?>? Calculate { get; init; }
    }

    /// <summary>明細の行 1 つ。値は <see cref="MockRecord.Values"/> と同じ正規化した文字。行番号はレコードの中で採番し、変えない。</summary>
    public sealed class MockDetailRow
    {
        public int Line { get; init; }
        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

        public string? Get(string itemId) => Values.TryGetValue(itemId, out var value) && value.Length != 0 ? value : null;
    }

    /// <summary>レコード 1 件。値は項目 ID → 正規化した文字 (数値はインバリアント・日付 yyyy-MM-dd・日時 yyyy-MM-dd HH:mm:ss・時間 HH:mm:ss)。</summary>
    public sealed class MockRecord
    {
        public long Id { get; init; }
        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
        public DateTime RegistDate { get; set; }
        public DateTime UpdateDate { get; set; }
        /// <summary>明細の行 (並びのまま)。</summary>
        public List<MockDetailRow> Details { get; } = new();
        public int NextLine { get; set; } = 1;

        public string? Get(string itemId) => Values.TryGetValue(itemId, out var value) && value.Length != 0 ? value : null;
    }

    /// <summary>CSV 取込設定 (楽楽販売の画面で作るもの)。CSV の 1 行目は見出し、2 行目からの列を Columns の項目に入れて登録する。</summary>
    public sealed class MockImportSetting
    {
        public string Id { get; init; } = string.Empty;
        public string SchemaId { get; init; } = string.Empty;
        public List<string> Columns { get; } = new();
    }

    /// <summary>CSV の取込の処理 (予約 1 つ)。</summary>
    public sealed class MockImportProcess
    {
        public string ProcessId { get; init; } = string.Empty;
        public string SchemaId { get; init; } = string.Empty;
        public string ImportId { get; init; } = string.Empty;
        public byte[] Content { get; init; } = Array.Empty<byte>();
        /// <summary>0 取込待ち・1 取込中・2 完了・3 強制終了。</summary>
        public int NowCondition { get; set; }
        public int Progress { get; set; }
        public int SucceedCount { get; set; }
        public int FailureCount { get; set; }
        /// <summary>状況の確認を受けた回数 (1 回目は取込待ち・2 回目に取り込んで完了)。</summary>
        public int Checks { get; set; }
    }

    /// <summary>DB 1 つ。</summary>
    public sealed class MockDatabase
    {
        public string SchemaId { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public List<MockItem> Items { get; } = new();
        /// <summary>レコード一覧画面設定 (ID → 列の並び。項目 ID かシステムの値 "id" / "registDate" / "updateDate")。</summary>
        public Dictionary<string, List<string>> Lists { get; } = new(StringComparer.Ordinal);
        /// <summary>絞込み設定 (ID → 条件)。</summary>
        public Dictionary<string, Func<MockRecord, bool>> Searches { get; } = new(StringComparer.Ordinal);
        public List<MockRecord> Records { get; } = new();
        public long NextId { get; set; } = 1;
        /// <summary>明細の項目 (無ければ明細の無い DB)。</summary>
        public List<MockItem> DetailItems { get; } = new();
        /// <summary>レコードのキー項目 (明細キー = キー項目の値-行番号)。null ならレコード ID。</summary>
        public string? KeyItemId { get; init; }
        /// <summary>明細の重複不可項目 (updateDetailKeyId に指定できる)。</summary>
        public string? DetailUniqueItemId { get; init; }
        /// <summary>明細の行数の上限 (超えれば入力エラー 66)。</summary>
        public int MaxDetailRows { get; set; } = 20;

        public MockItem? FindItem(string id) => Items.FirstOrDefault(e => e.Id == id);
        public MockItem? FindDetailItem(string id) => DetailItems.FirstOrDefault(e => e.Id == id);

        /// <summary>明細キー (レコードのキー項目の値-行番号)。</summary>
        public string DetailKey(MockRecord record, MockDetailRow row)
            => (KeyItemId == null ? record.Id.ToString(CultureInfo.InvariantCulture) : record.Get(KeyItemId) ?? string.Empty) + "-" + row.Line.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>次の要求で起こす障害。</summary>
    public enum MockFaultKind
    {
        /// <summary>指定したステータスと楽楽販売のエラーの本文を返す (Retry-After を付けられる)。</summary>
        Status,
        /// <summary>200 で HTML (保守中の画面など) を返す。</summary>
        Html,
        /// <summary>処理せずに接続を切る。</summary>
        Abort,
        /// <summary>処理した (書いた) 後で接続を切る。</summary>
        AbortAfterProcessing,
        /// <summary>200 で、JSON の status が error の本文を返す。</summary>
        ErrorEnvelope,
    }

    public sealed record MockFault(MockFaultKind Kind, int Status = 500, int? RetryAfterSeconds = null, string? PathContains = null);

    /// <summary>受けた要求の記録。</summary>
    public sealed record MockRequest(string Path, string? Token, string Body, string? ContentType = null);

    /// <summary>
    /// 楽楽販売 (1 アカウント) のモック。データ・障害の注入・要求の記録を持つ。HTTP の口は <see cref="MockRakuRakuHanbaiEndpoints"/>。
    /// </summary>
    public sealed class MockRakuRakuHanbai
    {
        /// <summary>アカウントのパス (コネクターの Url は http://ホスト/mock/)。</summary>
        public const string BasePath = "/mock";

        /// <summary>API トークン (架空)。</summary>
        public const string ApiToken = "mock-api-token-0000000000000000";

        public const string CustomerDb = "101";
        public const string OrderDb = "102";
        public const string CustomerList = "2001";
        public const string OrderList = "2101";
        /// <summary>受注の明細つきの一覧画面設定 (親の列と明細 1 行の列を 1 行に並べる)。</summary>
        public const string OrderDetailList = "2102";
        /// <summary>顧客の CSV 取込設定 (顧客コード・顧客名・業種・地域・与信限度額・取引開始日・取引状況)。</summary>
        public const string CustomerImport = "5001";
        /// <summary>顧客の絞込み: 取引状況が「取引中」。</summary>
        public const string ActiveCustomerSearch = "3001";

        readonly object _sync = new();
        readonly Queue<MockFault> _faults = new();

        public Dictionary<string, MockDatabase> Databases { get; } = new(StringComparer.Ordinal);
        public List<MockRequest> Requests { get; } = new();
        /// <summary>今の時刻 (固定。書き込みのたびに 1 秒進める)。</summary>
        public DateTime Now { get; set; } = new(2026, 4, 1, 9, 0, 0);
        /// <summary>この DB の CSV エクスポートで、各レコードを 2 行ずつ出す (明細行の混ざった一覧画面設定のつもり)。</summary>
        public HashSet<string> DuplicateRowsDatabases { get; } = new(StringComparer.Ordinal);
        /// <summary>CSV の見出しの後ろに足す列 (一覧画面設定が変わったつもり)。</summary>
        public Dictionary<string, List<string>> ExtraHeaders { get; } = new(StringComparer.Ordinal);
        /// <summary>CSV 取込設定 (ID → 設定)。</summary>
        public Dictionary<string, MockImportSetting> ImportSettings { get; } = new(StringComparer.Ordinal);
        /// <summary>アップロードしたファイル (ファイル ID → 中身)。</summary>
        public Dictionary<string, byte[]> UploadedFiles { get; } = new(StringComparer.Ordinal);
        /// <summary>CSV の取込の処理 (処理 ID → 処理)。</summary>
        public Dictionary<string, MockImportProcess> ImportProcesses { get; } = new(StringComparer.Ordinal);
        public long NextFileId { get; set; } = 7001;
        public long NextProcessId { get; set; } = 100685;
        /// <summary>アップロード・取込のファイルの大きさの上限。</summary>
        public int MaxFileBytes { get; set; } = 2 * 1024 * 1024;

        public object Sync => _sync;

        /// <summary>次の要求で障害を起こす (PathContains を指定すれば、その文字を含むパスの要求だけ)。</summary>
        public void FailNext(MockFault fault)
        {
            lock (_sync) _faults.Enqueue(fault);
        }

        internal MockFault? TakeFault(string path)
        {
            lock (_sync)
            {
                if (_faults.Count == 0) return null;
                var fault = _faults.Peek();
                if (fault.PathContains != null && !path.Contains(fault.PathContains, StringComparison.Ordinal)) return null;
                return _faults.Dequeue();
            }
        }

        /// <summary>初期データに戻す (要求の記録・障害の注入も消す)。</summary>
        public void Reset()
        {
            var initial = CreateDefault();
            lock (_sync)
            {
                Databases.Clear();
                foreach (var (key, value) in initial.Databases) Databases[key] = value;
                Now = initial.Now;
                Requests.Clear();
                _faults.Clear();
                DuplicateRowsDatabases.Clear();
                ExtraHeaders.Clear();
                ImportSettings.Clear();
                foreach (var (key, value) in initial.ImportSettings) ImportSettings[key] = value;
                UploadedFiles.Clear();
                ImportProcesses.Clear();
                NextFileId = initial.NextFileId;
                NextProcessId = initial.NextProcessId;
                MaxFileBytes = initial.MaxFileBytes;
            }
        }

        /// <summary>取込の処理を強制終了したことにする (楽楽販売の画面での強制終了のつもり)。</summary>
        public void ForceTerminate(string processId)
        {
            lock (_sync)
            {
                var process = ImportProcesses[processId];
                process.NowCondition = 3;
            }
        }

        /// <summary>既定の架空のサンプル (顧客 12 件・受注 15 件。受注の 3 件に明細)。</summary>
        public static MockRakuRakuHanbai CreateDefault()
        {
            var mock = new MockRakuRakuHanbai();

            var customers = new MockDatabase { SchemaId = CustomerDb, Name = "顧客" };
            customers.Items.AddRange(new[]
            {
                new MockItem { Id = "1001", Name = "顧客コード", Type = MockItemType.Text },
                new MockItem { Id = "1002", Name = "顧客名", Type = MockItemType.Text, Required = true },
                new MockItem { Id = "1003", Name = "業種", Type = MockItemType.Text },
                new MockItem { Id = "1004", Name = "地域", Type = MockItemType.Text },
                new MockItem { Id = "1005", Name = "与信限度額", Type = MockItemType.Number },
                new MockItem { Id = "1006", Name = "取引開始日", Type = MockItemType.Date },
                new MockItem { Id = "1007", Name = "取引状況", Type = MockItemType.Text },
                //論理削除の印 (アプリが削除した日時)
                new MockItem { Id = "1008", Name = "削除日時", Type = MockItemType.DateTime },
            });
            customers.Lists[CustomerList] = new() { "id", "1001", "1002", "1003", "1004", "1005", "1006", "1007", "1008", "registDate", "updateDate" };
            customers.Searches[ActiveCustomerSearch] = r => r.Get("1007") == "取引中";
            var customerData = new (string Code, string Name, string? Industry, string Region, string? Credit, string? Since, string Status)[]
            {
                ("C001", "架空商事株式会社", "卸売", "東京", "5000000", "2019-04-01", "取引中"),
                ("C002", "見本製作所", "製造", "大阪", "3000000", "2020-07-15", "取引中"),
                ("C003", "試験電機株式会社", "製造", "東京", "8000000", "2018-01-10", "取引中"),
                ("C004", "サンプル物産", "卸売", "名古屋", "1500000", "2021-11-01", "休止"),
                ("C005", "例題システムズ", "情報通信", "東京", "2000000", "2022-03-22", "取引中"),
                ("C006", "仮名運輸株式会社", "運輸", "福岡", null, "2017-09-30", "取引中"),
                ("C007", "架空フーズ", "小売", "札幌", "1000000", null, "取引中"),
                ("C008", "見本建設", "建設", "大阪", "12000000", "2016-05-12", "取引中"),
                ("C009", "テスト薬品株式会社", "製造", "仙台", "4000000", "2023-02-01", "解約"),
                ("C010", "例示ホールディングス", null, "東京", "20000000", "2015-12-01", "取引中"),
                ("C011", "仮想デザイン事務所", "サービス", "京都", "500000", "2024-06-03", "取引中"),
                ("C012", "サンプル農園", "農業", "熊本", "800000", "2024-10-10", "休止"),
            };
            foreach (var c in customerData)
            {
                var record = mock.NewRecord(customers);
                record.Values["1001"] = c.Code;
                record.Values["1002"] = c.Name;
                if (c.Industry != null) record.Values["1003"] = c.Industry;
                record.Values["1004"] = c.Region;
                if (c.Credit != null) record.Values["1005"] = c.Credit;
                if (c.Since != null) record.Values["1006"] = c.Since;
                record.Values["1007"] = c.Status;
                //解約した顧客はアプリで論理削除したつもり
                if (c.Status == "解約") record.Values["1008"] = "2026-03-01 10:00:00";
            }
            mock.Databases[customers.SchemaId] = customers;

            var import = new MockImportSetting { Id = CustomerImport, SchemaId = CustomerDb };
            import.Columns.AddRange(new[] { "1001", "1002", "1003", "1004", "1005", "1006", "1007" });
            mock.ImportSettings[import.Id] = import;

            //受注のキー項目は受注番号 (明細キーは "J-0001-1" の形)
            var orders = new MockDatabase { SchemaId = OrderDb, Name = "受注", KeyItemId = "1101", DetailUniqueItemId = "1204" };
            orders.Items.AddRange(new[]
            {
                new MockItem { Id = "1101", Name = "受注番号", Type = MockItemType.Text },
                new MockItem { Id = "1102", Name = "件名", Type = MockItemType.Text, Required = true },
                new MockItem { Id = "1103", Name = "顧客ID", Type = MockItemType.Number },
                new MockItem { Id = "1104", Name = "金額", Type = MockItemType.Number },
                new MockItem { Id = "1105", Name = "受注日", Type = MockItemType.Date },
                new MockItem { Id = "1106", Name = "納期日時", Type = MockItemType.DateTime },
                new MockItem { Id = "1107", Name = "状態", Type = MockItemType.Text },
                new MockItem { Id = "1108", Name = "訪問時刻", Type = MockItemType.Time },
                new MockItem
                {
                    Id = "1109", Name = "税込金額", Type = MockItemType.Calc,
                    Calculate = r => decimal.TryParse(r.Get("1104"), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? decimal.Floor(amount * 1.1m) : null,
                },
            });
            orders.DetailItems.AddRange(new[]
            {
                new MockItem { Id = "1201", Name = "品名", Type = MockItemType.Text, Required = true },
                new MockItem { Id = "1202", Name = "数量", Type = MockItemType.Number },
                new MockItem { Id = "1203", Name = "単価", Type = MockItemType.Number },
                new MockItem { Id = "1204", Name = "明細番号", Type = MockItemType.Text },
                new MockItem { Id = "1205", Name = "納品日", Type = MockItemType.Date },
            });
            orders.Lists[OrderList] = new() { "id", "1101", "1102", "1103", "1104", "1105", "1106", "1107", "1108", "1109", "registDate", "updateDate" };
            orders.Lists[OrderDetailList] = new() { "id", "1101", "1102", "1104", "detailKey", "1201", "1202", "1203", "1204", "1205", "updateDate" };
            var orderData = new (string No, string Title, string? Customer, string? Amount, string Date, string? Due, string Status, string? Visit)[]
            {
                ("J-0001", "事務机の納品", "1", "120000", "2026-01-08", "2026-01-20 10:00:00", "完了", "10:30:00"),
                ("J-0002", "椅子の追加発注", "1", "45000", "2026-01-15", "2026-01-31 15:00:00", "完了", null),
                ("J-0003", "保守契約 (年間)", "2", "360000", "2026-01-20", null, "進行中", "14:00:00"),
                ("J-0004", "検査装置の部品", "3", "980000", "2026-02-02", "2026-03-15 09:00:00", "進行中", "09:15:00"),
                ("J-0005", "試作品の加工", "3", "250000", "2026-02-10", "2026-02-28 17:00:00", "完了", null),
                ("J-0006", "梱包資材", "4", "18000", "2026-02-14", null, "取消", null),
                ("J-0007", "システム導入支援", "5", "1500000", "2026-02-20", "2026-05-31 18:00:00", "進行中", "13:00:00"),
                ("J-0008", "配送の委託 (2 月分)", "6", "64000", "2026-02-27", "2026-03-05 12:00:00", "完了", null),
                ("J-0009", "食品サンプルの試作", "7", null, "2026-03-03", null, "見積中", null),
                ("J-0010", "現場事務所の設営", "8", "2300000", "2026-03-05", "2026-04-10 08:30:00", "進行中", "08:00:00"),
                ("J-0011", "研修資料の作成", "10", "300000", "2026-03-11", "2026-03-31 17:00:00", "完了", "16:45:00"),
                ("J-0012", "ロゴの制作", "11", "150000", "2026-03-18", null, "進行中", null),
                ("J-0013", "旧取引先の残件", "999", "70000", "2026-03-19", null, "完了", null),
                ("J-0014", "椅子の修理", "1", "12000", "2026-03-24", "2026-03-27 11:00:00", "完了", "11:00:00"),
                ("J-0015", "保守契約の延長", "2", "360000", "2026-03-30", null, "見積中", null),
            };
            foreach (var o in orderData)
            {
                var record = mock.NewRecord(orders);
                record.Values["1101"] = o.No;
                record.Values["1102"] = o.Title;
                if (o.Customer != null) record.Values["1103"] = o.Customer;
                if (o.Amount != null) record.Values["1104"] = o.Amount;
                record.Values["1105"] = o.Date;
                if (o.Due != null) record.Values["1106"] = o.Due;
                record.Values["1107"] = o.Status;
                if (o.Visit != null) record.Values["1108"] = o.Visit;
            }
            var detailData = new (int Order, string Name, string? Quantity, string? Price, string? Code, string? Delivery)[]
            {
                (1, "事務机 (幅 1200)", "4", "25000", "D-0001", "2026-01-20"),
                (1, "袖机", "2", "10000", "D-0002", null),
                (4, "検査用センサー", "10", "68000", "D-0003", "2026-03-10"),
                (4, "取付金具", "20", "1500", "D-0004", "2026-03-10"),
                (4, "配線一式", "1", "270000", null, null),
                (7, "導入支援 (人日)", "15", "100000", "D-0005", null),
            };
            foreach (var d in detailData)
            {
                var record = orders.Records[d.Order - 1];
                var row = new MockDetailRow { Line = record.NextLine++ };
                row.Values["1201"] = d.Name;
                if (d.Quantity != null) row.Values["1202"] = d.Quantity;
                if (d.Price != null) row.Values["1203"] = d.Price;
                if (d.Code != null) row.Values["1204"] = d.Code;
                if (d.Delivery != null) row.Values["1205"] = d.Delivery;
                record.Details.Add(row);
            }
            mock.Databases[orders.SchemaId] = orders;
            return mock;
        }

        /// <summary>レコードを足す (ID は採番・登録日時と更新日時は今の時刻で、時刻を 1 秒進める)。</summary>
        public MockRecord NewRecord(MockDatabase db)
        {
            var record = new MockRecord { Id = db.NextId++, RegistDate = Now, UpdateDate = Now };
            Now = Now.AddSeconds(1);
            db.Records.Add(record);
            return record;
        }

        // ---------------------------------------------------------------- 表示の書式

        /// <summary>CSV・レコード参照に出す値 (数値は桁区切り・日付 yyyy/MM/dd・日時 yyyy/MM/dd HH:mm:ss・時間 HH:mm:ss)。空は空の文字。</summary>
        public static string Display(MockDatabase db, MockRecord record, string column)
        {
            switch (column)
            {
                case "id": return record.Id.ToString(CultureInfo.InvariantCulture);
                case "registDate": return record.RegistDate.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);
                case "updateDate": return record.UpdateDate.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);
            }
            var item = db.FindItem(column)!;
            if (item.Type == MockItemType.Calc)
                return item.Calculate?.Invoke(record) is { } calculated ? calculated.ToString("#,0.##", CultureInfo.InvariantCulture) : string.Empty;
            return Format(item, record.Get(column));
        }

        /// <summary>明細の行の値 (書式は <see cref="Display"/> と同じ。"detailKey" は明細キー・"line" は行番号)。</summary>
        public static string DisplayDetail(MockDatabase db, MockRecord record, MockDetailRow row, string column) => column switch
        {
            "detailKey" => db.DetailKey(record, row),
            "line" => row.Line.ToString(CultureInfo.InvariantCulture),
            _ => Format(db.FindDetailItem(column)!, row.Get(column)),
        };

        /// <summary>一覧画面設定の列が明細の列か。</summary>
        public static bool IsDetailColumn(MockDatabase db, string column) => column is "detailKey" or "line" || db.FindDetailItem(column) != null;

        static string Format(MockItem item, string? value)
        {
            if (value == null) return string.Empty;
            return item.Type switch
            {
                MockItemType.Number => decimal.Parse(value, CultureInfo.InvariantCulture).ToString("#,0.##########", CultureInfo.InvariantCulture),
                MockItemType.Date => DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("yyyy/MM/dd", CultureInfo.InvariantCulture),
                MockItemType.DateTime => DateTime.ParseExact(value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture).ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture),
                _ => value,
            };
        }

        public static string Header(MockDatabase db, string column) => column switch
        {
            "id" => "ID",
            "registDate" => "登録日時",
            "updateDate" => "更新日時",
            "detailKey" => "明細キー",
            "line" => "行番号",
            _ => (db.FindItem(column) ?? db.FindDetailItem(column))!.Name,
        };

        // ---------------------------------------------------------------- 書き込みの値

        static readonly string[] DateTimeInputs = { "yyyy-MM-dd HH:mm:ss", "yyyy/MM/dd HH:mm:ss", "yyyyMMdd HHmmss", "yyyy年MM月dd日 HH時mm分ss秒" };
        static readonly string[] DateInputs = { "yyyy-MM-dd", "yyyy/MM/dd", "yyyyMMdd", "yyyy年MM月dd日" };
        static readonly string[] TimeInputs = { "HHmmss", "HH:mm:ss", "HH時mm分ss秒" };

        /// <summary>登録・更新の値を正規化する。読めなければ null (呼び出し側が入力エラーにする)。空の文字は空 (値を消す)。</summary>
        public static string? Normalize(MockItem item, string text)
        {
            if (text.Length == 0) return string.Empty;
            switch (item.Type)
            {
                case MockItemType.Number:
                    return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                        ? number.ToString(CultureInfo.InvariantCulture) : null;
                case MockItemType.Date:
                    return DateOnly.TryParseExact(text, DateInputs, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                        ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
                case MockItemType.DateTime:
                    return DateTime.TryParseExact(text, DateTimeInputs, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTime)
                        ? dateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : null;
                case MockItemType.Time:
                    return TimeOnly.TryParseExact(text, TimeInputs, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
                        ? time.ToString("HH:mm:ss", CultureInfo.InvariantCulture) : null;
                case MockItemType.Calc:
                    return null;
                default:
                    return text;
            }
        }

        // ---------------------------------------------------------------- 応答の本文

        internal static JsonObject Success(string path, JsonObject? extra = null)
        {
            var body = new JsonObject
            {
                ["status"] = "success",
                ["code"] = "200",
                ["url"] = path,
                ["processId"] = Guid.NewGuid().ToString("N"),
                ["version"] = "v1",
            };
            if (extra != null)
            {
                foreach (var (key, value) in extra.ToList())
                {
                    extra.Remove(key);
                    body[key] = value;
                }
            }
            return body;
        }

        internal static JsonObject Error(int status, string path, string code, string msg, IEnumerable<(string Name, string Msg)>? details = null)
        {
            var errors = new JsonObject { ["code"] = code, ["msg"] = msg };
            if (details != null)
            {
                var header = new JsonArray();
                foreach (var (name, detailMsg) in details) header.Add(new JsonObject { ["name"] = name, ["msg"] = detailMsg });
                errors["description"] = new JsonArray { new JsonObject { ["header"] = header } };
            }
            return new JsonObject
            {
                ["status"] = "error",
                ["code"] = status.ToString(CultureInfo.InvariantCulture),
                ["url"] = path,
                ["errors"] = errors,
            };
        }

        /// <summary>CSV の 1 つの値 (RFC 4180。必要なときだけ囲む)。</summary>
        internal static string CsvField(string value)
            => value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";

        internal static void AppendCsvLine(StringBuilder sb, IEnumerable<string> values)
        {
            sb.Append(string.Join(",", values.Select(CsvField)));
            sb.Append("\r\n");
        }

        internal static string? GetText(JsonObject body, string name)
            => body.TryGetPropertyValue(name, out var node) && node is JsonValue value
                ? value.GetValueKind() switch
                {
                    JsonValueKind.String => value.GetValue<string>(),
                    JsonValueKind.Number => value.ToJsonString(),
                    _ => null,
                }
                : null;
    }
}
