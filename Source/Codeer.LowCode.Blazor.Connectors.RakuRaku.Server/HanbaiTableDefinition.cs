using Codeer.LowCode.Blazor.DataIO.Db.Definition;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>列の型 (メタ情報のファイルに書く名前)。</summary>
    enum HanbaiColumnType
    {
        /// <summary>文字 (テキスト・選択肢など)。.NET では string。</summary>
        String,
        /// <summary>数値。.NET では decimal。CSV の桁区切り (1,234) は読む。</summary>
        Number,
        /// <summary>日付。.NET では DateOnly。</summary>
        Date,
        /// <summary>日時。.NET では DateTime (Kind は Unspecified。楽楽販売の日時は時差を持たない)。</summary>
        DateTime,
        /// <summary>時間。.NET では TimeOnly。</summary>
        Time,
    }

    /// <summary>列 1 つ。</summary>
    class HanbaiColumnDefinition
    {
        /// <summary>列名 (モジュールの DbColumn)。</summary>
        public string Name { get; init; } = string.Empty;
        /// <summary>CSV エクスポートの見出し。</summary>
        public string Header { get; init; } = string.Empty;
        /// <summary>項目 ID (レコード参照 API の JSON のキー・登録 / 更新の values のキー)。無ければ null (その列は書けず、1 件の読み出しにレコード参照 API を使わない)。</summary>
        public string? ItemId { get; init; }
        public HanbaiColumnType Type { get; init; }
        /// <summary>空の値を書ける列。</summary>
        public bool IsNullable { get; init; } = true;
        /// <summary>書き込めない列 (レコードの ID・登録日時・数値計算など)。作成では値があっても送らず、更新の対象にあればエラー。</summary>
        public bool IsReadOnly { get; init; }
    }

    /// <summary>
    /// 明細 (楽楽販売の DB の明細項目)。本体には親の表の列 1 つ (<see cref="Name"/>。値は行の JSON 配列の文字。行が無ければ null) として見せる
    /// (Kintone 版のテーブル・NetSuite 版の明細と同じ形。本体の列モードの一覧 = ListField の DbColumn + 行のモジュールの JsonField)。
    /// 行の JSON のキーは明細の列の列名 (<see cref="HanbaiColumnDefinition.Name"/>)。
    /// </summary>
    class HanbaiDetailDefinition
    {
        /// <summary>親の表での列名 (モジュールの ListField の DbColumn)。</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// 明細の行を指す列 (明細の列の 1 つ)。その列の項目 ID を更新の updateDetailKeyId に送る:
        /// 項目 ID が "detailKey" なら明細キー (「レコードのキー項目の値-行番号」。楽楽販売が付ける)、それ以外は明細の重複不可項目。
        /// </summary>
        public string KeyColumn { get; init; } = string.Empty;

        public List<HanbaiColumnDefinition> Columns { get; } = new();

        public HanbaiColumnDefinition? FindColumn(string name) => Columns.FirstOrDefault(e => e.Name == name);

        public HanbaiColumnDefinition Key => FindColumn(KeyColumn)!;

        /// <summary>行を明細キー (楽楽販売が付ける) で指す。false なら明細の重複不可項目 (利用者が値を入れる) で指す。</summary>
        public bool UsesDetailKey => Key.ItemId == HanbaiApi.DetailKeyItemId;
    }

    /// <summary>
    /// 表 (楽楽販売の DB 1 つ) の定義。メタ情報のファイル (<see cref="HanbaiMetadataFile"/>) から読む。
    /// キーの列はレコードの ID (レコード参照・更新の API の id) を持つ列。
    /// </summary>
    class HanbaiTableDefinition
    {
        /// <summary>表名 (接続文字列の Tables に書いた別名)。</summary>
        public string Name { get; init; } = string.Empty;
        /// <summary>キーの列の名前 (レコードの ID の列)。</summary>
        public string KeyColumn { get; init; } = string.Empty;
        /// <summary>登録のときに送る keyMode (キー項目の採番方法が自動採番のときに要る)。無ければ送らない。</summary>
        public int? KeyMode { get; init; }
        /// <summary>親の列 (明細の列は含まない)。</summary>
        public List<HanbaiColumnDefinition> Columns { get; } = new();

        /// <summary>明細 (無ければ null。楽楽販売の DB の明細は 1 つ)。</summary>
        public HanbaiDetailDefinition? Detail { get; init; }

        /// <summary>親の列 (明細の列は null)。</summary>
        public HanbaiColumnDefinition? FindColumn(string name) => Columns.FirstOrDefault(e => e.Name == name);

        /// <summary>明細の列 (親の表での列名) か。</summary>
        public bool IsDetailColumn(string name) => Detail != null && Detail.Name == name;

        /// <summary>CSV エクスポートの見出しになる全部の列 (親の列と明細の列)。</summary>
        public IEnumerable<HanbaiColumnDefinition> CsvColumns => Detail == null ? Columns : Columns.Concat(Detail.Columns);

        public HanbaiColumnDefinition Key => FindColumn(KeyColumn)!;

        public DbTableDefinition ToTableDefinition()
        {
            var table = new DbTableDefinition { Name = Name };
            foreach (var column in Columns)
            {
                var (netType, rawType) = column.Type switch
                {
                    HanbaiColumnType.Number => (typeof(decimal), "rakuraku_number"),
                    HanbaiColumnType.Date => (typeof(DateOnly), "rakuraku_date"),
                    HanbaiColumnType.DateTime => (typeof(DateTime), "rakuraku_datetime"),
                    HanbaiColumnType.Time => (typeof(TimeOnly), "rakuraku_time"),
                    _ => (typeof(string), "rakuraku_text"),
                };
                table.Columns.Add(new DbColumnDefinition
                {
                    Name = column.Name,
                    NetTypeFullName = netType.FullName!,
                    RawDbTypeName = rawType,
                    IsNullable = column.IsNullable,
                    //楽楽販売の日時は時差を持たない時刻
                    IsUtcInstant = false,
                });
            }
            if (Detail != null)
            {
                //明細は行の JSON 配列の文字の列 (行が無ければ null)
                table.Columns.Add(new DbColumnDefinition
                {
                    Name = Detail.Name,
                    NetTypeFullName = typeof(string).FullName!,
                    RawDbTypeName = "rakuraku_details",
                    IsNullable = true,
                    IsUtcInstant = false,
                });
            }
            return table;
        }
    }
}
