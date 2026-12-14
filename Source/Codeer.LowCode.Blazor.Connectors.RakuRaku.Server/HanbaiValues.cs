using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 値の変換 (楽楽販売の文字 ⇔ .NET・比較・突き合わせの文字)。
    /// <para>
    /// <b>楽楽販売の値の書式は、公開のマニュアルから決めたもので、実物で確かめたものではない。</b>
    /// 読む (CSV・レコード参照): マニュアルは「項目タイプ設定の表示用書式に従って出力する」としか書いていないので、よくある書式をいくつか受け付け、
    /// どれにも合わない値はエラーにする (別の値にしない)。書く (登録・更新): マニュアルが挙げる書式の 1 つで送る。
    /// 実物で違いが分かったら、<see cref="ParseText"/> と <see cref="FormatForWrite"/> (と <see cref="HanbaiApi"/>) とモックを直す。
    /// </para>
    /// </summary>
    static class HanbaiValues
    {
        static readonly Regex NumberText = new(@"^[+-]?([0-9]+(\.[0-9]*)?|\.[0-9]+)$", RegexOptions.CultureInvariant);
        //桁区切りの付いた数 (1,234,567.89)
        static readonly Regex GroupedNumberText = new(@"^[+-]?[0-9]{1,3}(,[0-9]{3})+(\.[0-9]+)?$", RegexOptions.CultureInvariant);

        /// <summary>読む日付の書式 (仮定: 表示用書式のよくある形)。</summary>
        internal static readonly string[] DateFormats = { "yyyy/MM/dd", "yyyy/M/d", "yyyy-MM-dd", "yyyy-M-d", "yyyyMMdd", "yyyy年M月d日" };

        /// <summary>読む日時の書式 (仮定: 表示用書式のよくある形。秒が無い形も読む)。</summary>
        internal static readonly string[] DateTimeFormats =
        {
            "yyyy/MM/dd HH:mm:ss", "yyyy/M/d H:mm:ss", "yyyy/MM/dd HH:mm", "yyyy/M/d H:mm",
            "yyyy-MM-dd HH:mm:ss", "yyyy-M-d H:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-M-d H:mm",
            "yyyyMMdd HHmmss", "yyyy年M月d日 H時m分s秒", "yyyy年M月d日 H時m分",
        };

        /// <summary>読む時間の書式 (仮定)。</summary>
        internal static readonly string[] TimeFormats = { "HH:mm:ss", "H:mm:ss", "HH:mm", "H:mm", "HHmmss", "H時m分s秒", "H時m分" };

        /// <summary>書く日付の書式 (仮定: マニュアルの日時の書式「2008-10-10 10:10:10」の日付の部分)。</summary>
        internal const string WriteDateFormat = "yyyy-MM-dd";
        /// <summary>書く日時の書式 (マニュアルが挙げる 4 つの書式の 1 つ)。</summary>
        internal const string WriteDateTimeFormat = "yyyy-MM-dd HH:mm:ss";
        /// <summary>書く時間の書式 (マニュアルが挙げる 3 つの書式の 1 つ)。</summary>
        internal const string WriteTimeFormat = "HH:mm:ss";

        /// <summary>数値を decimal にする。decimal に入らない値は RakuRakuException。</summary>
        internal static decimal ToDecimal(object value)
        {
            try
            {
                return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
            }
            catch (Exception e) when (e is OverflowException or FormatException or InvalidCastException)
            {
                throw new RakuRakuException($"The value '{Convert.ToString(value, CultureInfo.InvariantCulture)}' is not a number.", RakuRakuErrorKind.InvalidRequest, e);
            }
        }

        /// <summary>数値の文字 (末尾の 0 を落とす: 1.0 と 1 を同じにする)。指数表記にならない。</summary>
        internal static string FormatNumber(decimal value) => (value / 1.000000000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);

        /// <summary>突き合わせ・Id に使う値の文字 (数値は末尾の 0 を落とす)。</summary>
        internal static string KeyText(object value)
        {
            switch (value)
            {
                case decimal d:
                    return FormatNumber(d);
                case sbyte or byte or short or ushort or int or uint or long or ulong or float or double:
                    return KeyText(ToDecimal(value));
                case DateOnly date:
                    return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                case DateTime dateTime:
                    return dateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);
                case DateTimeOffset offset:
                    return KeyText(offset.DateTime);
                case TimeOnly time:
                    return time.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);
                case TimeSpan span:
                    return KeyText(TimeOnly.FromTimeSpan(span));
                case bool b:
                    return b ? "true" : "false";
                default:
                    return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            }
        }

        static bool IsNumber(object value) => value is sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal;

        /// <summary>
        /// 本体のパラメータの値を列の型の比較用の値にする (数値 = decimal・日付 = その日の 0 時の DateTime・日時 = DateTime (Kind は見ない)・時間 = TimeOnly・文字 = string)。
        /// 列の型で表せない値 (数値の列に数値でない文字など) は false。
        /// </summary>
        internal static bool TryConvert(HanbaiColumnType type, object value, out object converted)
        {
            converted = value;
            switch (type)
            {
                case HanbaiColumnType.Number:
                    if (value is bool flag) { converted = flag ? 1m : 0m; return true; }
                    if (IsNumber(value))
                    {
                        try { converted = ToDecimal(value); return true; }
                        catch (RakuRakuException) { return false; }
                    }
                    if (value is string text && NumberText.IsMatch(text.Trim()) && decimal.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                    {
                        converted = number;
                        return true;
                    }
                    return false;
                case HanbaiColumnType.Date:
                    //暦の日 (時刻があれば、その日の 0 時からの時刻として比べる)
                    switch (value)
                    {
                        case DateOnly date: converted = date.ToDateTime(TimeOnly.MinValue); return true;
                        case DateTime dateTime: converted = DateTime.SpecifyKind(dateTime, DateTimeKind.Unspecified); return true;
                        case DateTimeOffset offset: converted = offset.DateTime; return true;
                        case string s when DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d): converted = d.ToDateTime(TimeOnly.MinValue); return true;
                    }
                    return false;
                case HanbaiColumnType.DateTime:
                    //時差を持たない時刻 (IsUtcInstant = false の列の約束: 受け取る値の Kind を見ない)
                    switch (value)
                    {
                        case DateTime dateTime: converted = DateTime.SpecifyKind(dateTime, DateTimeKind.Unspecified); return true;
                        case DateOnly date: converted = date.ToDateTime(TimeOnly.MinValue); return true;
                        case DateTimeOffset offset: converted = offset.DateTime; return true;
                        case string s when DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed): converted = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified); return true;
                    }
                    return false;
                case HanbaiColumnType.Time:
                    switch (value)
                    {
                        case TimeOnly time: converted = time; return true;
                        case TimeSpan span when TimeSpan.Zero <= span && span < TimeSpan.FromDays(1): converted = TimeOnly.FromTimeSpan(span); return true;
                        case DateTime dateTime: converted = TimeOnly.FromDateTime(dateTime); return true;
                        case string s when TimeOnly.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t): converted = t; return true;
                    }
                    return false;
                default:
                    converted = value switch
                    {
                        bool b => b ? "true" : "false",
                        _ when IsNumber(value) => FormatNumber(ToDecimal(value)),
                        DateOnly or DateTime or DateTimeOffset or TimeOnly or TimeSpan => KeyText(value),
                        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
                    };
                    return true;
            }
        }

        /// <summary>結合の相手の列の型の値にする (<see cref="TryConvert"/>)。文字にして比べる結合 (asText) では、文字を数にしたときに形が変わる値 ("01" → 1) は結ばない。</summary>
        internal static bool TryConvertJoinKey(HanbaiColumnType type, object value, bool asText, out object converted)
        {
            if (!TryConvert(type, value, out converted)) return false;
            return !asText || type != HanbaiColumnType.Number || value is not string text || FormatNumber((decimal)converted) == text;
        }

        /// <summary>読んだ値 (<see cref="ParseText"/> の結果) を比較用の値にする (日付は DateTime)。</summary>
        internal static object? ToComparable(object? value) => value is DateOnly date ? date.ToDateTime(TimeOnly.MinValue) : value;

        /// <summary>比較用の値どうしの比較 (数値は数値・日時は日時・文字は序数)。</summary>
        internal static int Compare(object a, object b)
        {
            a = ToComparable(a)!;
            b = ToComparable(b)!;
            if (a is decimal da && b is decimal db) return da.CompareTo(db);
            if (a is string sa && b is string sb) return string.CompareOrdinal(sa, sb);
            if (a.GetType() == b.GetType() && a is IComparable comparable) return comparable.CompareTo(b);
            return string.CompareOrdinal(KeyText(a), KeyText(b));
        }

        // ---------------------------------------------------------------- 読む

        /// <summary>
        /// 楽楽販売の文字 (CSV の 1 つの値・レコード参照の値) → 列の型の .NET の値。空の文字は null (仮定: CSV では空と長さ 0 の文字を区別できない)。
        /// 数値は桁区切りの付いた形も読む。日付・日時・時間は <see cref="DateFormats"/> などの書式。読めない値は RakuRakuException (別の値にしない)。
        /// </summary>
        internal static object? ParseText(string table, HanbaiColumnDefinition column, string? text)
        {
            if (text == null || text.Length == 0) return null;
            var trimmed = text.Trim();
            switch (column.Type)
            {
                case HanbaiColumnType.String:
                    return text;
                case HanbaiColumnType.Number:
                    if (trimmed.Length == 0) return null;
                    {
                        var plain = GroupedNumberText.IsMatch(trimmed) ? trimmed.Replace(",", string.Empty) : trimmed;
                        if (NumberText.IsMatch(plain) && decimal.TryParse(plain, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return number;
                    }
                    break;
                case HanbaiColumnType.Date:
                    if (trimmed.Length == 0) return null;
                    if (DateOnly.TryParseExact(trimmed, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
                    break;
                case HanbaiColumnType.DateTime:
                    if (trimmed.Length == 0) return null;
                    if (DateTime.TryParseExact(trimmed, DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTime)) return DateTime.SpecifyKind(dateTime, DateTimeKind.Unspecified);
                    break;
                case HanbaiColumnType.Time:
                    if (trimmed.Length == 0) return null;
                    if (TimeOnly.TryParseExact(trimmed, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return time;
                    break;
            }
            //セルの値はレコードの中身なので文言に入れない
            throw new RakuRakuException($"RakuRaku Hanbai returned a value that cannot be read as {column.Type} (table '{table}', column '{column.Name}'). " +
                "Check the type of the column in the metadata file (or the display format of the item in RakuRaku Hanbai).", RakuRakuErrorKind.Unknown);
        }

        /// <summary>
        /// レコード参照の JSON の値 → 文字。文字と数はそのまま、null は null。
        /// それ以外 (配列 = 複数選択・オブジェクト = URL 項目など) は CSV と同じ文字になるか分からないので false (呼び出し側は CSV の読み出しに切り替える)。
        /// </summary>
        internal static bool TryGetViewText(JsonElement element, out string? text)
        {
            text = null;
            switch (element.ValueKind)
            {
                case JsonValueKind.Null:
                    return true;
                case JsonValueKind.String:
                    text = element.GetString();
                    return true;
                case JsonValueKind.Number:
                    text = element.GetRawText();
                    return true;
                default:
                    return false;
            }
        }

        // ---------------------------------------------------------------- 書く

        /// <summary>
        /// 書く値 → 登録・更新の values に入れる文字。null は空の文字 (仮定: 空の文字で値を消せる)。
        /// 数値は桁区切りなし・日付は yyyy-MM-dd・日時は yyyy-MM-dd HH:mm:ss・時間は HH:mm:ss。列の型で表せない値は RakuRakuException。
        /// </summary>
        internal static string FormatForWrite(HanbaiTableDefinition definition, HanbaiColumnDefinition column, object? value)
        {
            if (value == null) return string.Empty;
            if (!TryConvert(column.Type, value, out var converted))
                throw new RakuRakuException($"The value '{Convert.ToString(value, CultureInfo.InvariantCulture)}' cannot be written to column '{column.Name}' of RakuRaku Hanbai table '{definition.Name}' ({column.Type}).", RakuRakuErrorKind.InvalidRequest);
            return column.Type switch
            {
                HanbaiColumnType.Number => FormatNumber((decimal)converted),
                HanbaiColumnType.Date => ((DateTime)converted).ToString(WriteDateFormat, CultureInfo.InvariantCulture),
                HanbaiColumnType.DateTime => ((DateTime)converted).ToString(WriteDateTimeFormat, CultureInfo.InvariantCulture),
                HanbaiColumnType.Time => ((TimeOnly)converted).ToString(WriteTimeFormat, CultureInfo.InvariantCulture),
                _ => (string)converted,
            };
        }
    }
}
