using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 明細の値 (親の表の列 1 つ = 行の JSON 配列の文字) と、登録・更新の details の本文の変換。
    /// <para>
    /// 行の JSON: <c>[{"明細の列名": 値, ...}, ...]</c>。数値は JSON の数値、日付は yyyy-MM-dd、日時は yyyy-MM-ddTHH:mm:ss (時差なし)、時間は HH:mm:ss、文字は文字、空は null。
    /// 行が無ければ列の値は null。行を指す列 (<see cref="HanbaiDetailDefinition.KeyColumn"/>) も行の JSON に入る (本体は行のモジュールで結線していないキーも保存まで残す)。
    /// </para>
    /// <para>
    /// 書く (マニュアル 14・15 章): 明細は values の details に行の配列で送る。更新では updateDetailKeyId で行を指す項目 (明細キーか明細の重複不可項目) を決め、
    /// 今の明細と合わない行は末尾に新しい行として足される。明細の行を消す口は無い (レコード削除はレコード単位)。
    /// そのため更新では、送る前に今の明細 (更新の前に読んだもの) と突き合わせ、行を消す・並べ替える・今の明細に無い明細キーの行を送る、はエラーにする (黙って違う結果にしない)。
    /// 今の行は全部 (変えていない行も) 送る (仮定 D3: 送らなかった行を楽楽販売が残すか消すかが資料から決まらないので、どちらでも同じ結果になる要求にする)。
    /// </para>
    /// </summary>
    static class HanbaiDetails
    {
        static readonly JsonSerializerOptions _jsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        // ---------------------------------------------------------------- 読む

        /// <summary>読んだ値 (<see cref="HanbaiValues.ParseText"/> の結果) → 行の JSON の値。</summary>
        internal static JsonNode? ToNode(object? value) => value switch
        {
            null => null,
            decimal d => JsonValue.Create(d / 1.000000000000000000000000000000000m),
            DateOnly date => JsonValue.Create(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            DateTime dateTime => JsonValue.Create(dateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)),
            TimeOnly time => JsonValue.Create(time.ToString("HH:mm:ss", CultureInfo.InvariantCulture)),
            _ => JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture)),
        };

        /// <summary>明細の行 → 列の値 (行が無ければ null)。</summary>
        internal static string? ToColumnValue(List<JsonObject> rows)
            => rows.Count == 0 ? null : new JsonArray(rows.Select(e => (JsonNode)e).ToArray()).ToJsonString(_jsonOptions);

        // ---------------------------------------------------------------- 書く

        /// <summary>列の値 (行の JSON 配列の文字) → 行。null・空の文字は 0 行。形が違えば InvalidRequest。</summary>
        internal static List<JsonObject> ParseRows(HanbaiTableDefinition definition, object? value)
        {
            var detail = definition.Detail!;
            if (value is null or DBNull) return new();
            if (value is not string text)
                throw new RakuRakuException($"The value of the details '{detail.Name}' of RakuRaku Hanbai table '{definition.Name}' must be a JSON array of rows.", RakuRakuErrorKind.InvalidRequest);
            if (string.IsNullOrWhiteSpace(text)) return new();
            JsonNode? node;
            try
            {
                node = JsonNode.Parse(text);
            }
            catch (JsonException e)
            {
                throw new RakuRakuException($"The value of the details '{detail.Name}' of RakuRaku Hanbai table '{definition.Name}' is not a JSON array.", RakuRakuErrorKind.InvalidRequest, e);
            }
            if (node == null) return new();
            if (node is not JsonArray array)
                throw new RakuRakuException($"The value of the details '{detail.Name}' of RakuRaku Hanbai table '{definition.Name}' is not a JSON array.", RakuRakuErrorKind.InvalidRequest);
            var rows = new List<JsonObject>();
            foreach (var element in array)
            {
                if (element is not JsonObject row)
                    throw new RakuRakuException($"A row of the details '{detail.Name}' of RakuRaku Hanbai table '{definition.Name}' is not a JSON object.", RakuRakuErrorKind.InvalidRequest);
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>
        /// 登録の details。行ごとに、書ける列 (読み取り専用・明細キー・行番号でなく、項目 ID のある列) のうち値のあるものを送る。
        /// 読み取り専用の列の値は黙って外す (レコードのコピーは明細キー・計算の値も写すため)。書ける列に項目 ID が無ければエラー。行が無ければ null (details を送らない)。
        /// </summary>
        internal static JsonArray? ForInsert(HanbaiTableDefinition definition, List<JsonObject> rows)
        {
            if (rows.Count == 0) return null;
            var result = new JsonArray();
            foreach (var row in rows) result.Add(NewRow(definition, row));
            return result;
        }

        /// <summary>
        /// 更新の details と updateDetailKeyId。current は更新の前に読んだ今の明細、incoming は書く明細。
        /// 今の行 (キーが今の明細にある行) はキーと、行の JSON にある書ける列の全部 (空は空の文字で消す) を送る。新しい行 (キーが無い・今の明細に無い重複不可項目の値) は登録と同じ。
        /// 送る前にエラーにするもの: 今の行が書く明細に無い (行の削除は楽楽販売の API に無い)・今の行の並びが変わる・新しい行が今の行より前にある (新しい行は末尾に足される)・
        /// 同じキーの行が 2 つ・今の明細に無い明細キー (読んでから明細が変わった)・重複不可項目で指す明細で新しい行のキーが空・今の行の読み取り専用の列の値を変えた。
        /// </summary>
        internal static (JsonArray Rows, string KeyItemId) ForUpdate(HanbaiTableDefinition definition, List<JsonObject> current, List<JsonObject> incoming)
        {
            var detail = definition.Detail!;
            var owner = $"the details '{detail.Name}' of RakuRaku Hanbai table '{definition.Name}'";
            var currentIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < current.Count; i++)
            {
                var key = KeyOf(definition, current[i])
                    ?? throw new RakuRakuException($"A row of {owner} read from RakuRaku Hanbai has no key ('{detail.KeyColumn}').", RakuRakuErrorKind.Unknown);
                if (!currentIndex.TryAdd(key, i))
                    throw new RakuRakuException($"Rows of {owner} read from RakuRaku Hanbai have the same key ('{detail.KeyColumn}').", RakuRakuErrorKind.Unknown);
            }

            var result = new JsonArray();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var lastIndex = -1;
            var hasNewRow = false;
            foreach (var row in incoming)
            {
                var key = KeyOf(definition, row);
                if (key != null && !seen.Add(key))
                    throw new RakuRakuException($"Two rows of {owner} have the same key ('{detail.KeyColumn}').", RakuRakuErrorKind.InvalidRequest);
                if (key != null && currentIndex.TryGetValue(key, out var index))
                {
                    if (hasNewRow || index < lastIndex)
                        throw new RakuRakuException($"The rows of {owner} cannot be reordered, and new rows must be after the existing rows (RakuRaku Hanbai adds new rows at the end).", RakuRakuErrorKind.NotSupported);
                    lastIndex = index;
                    result.Add(ExistingRow(definition, current[index], row, key));
                    continue;
                }
                if (key != null && detail.UsesDetailKey)
                    throw new RakuRakuException($"A row of {owner} has a detail key that is not in the record now (the details may have been changed in RakuRaku Hanbai). Reload the record and try again.", RakuRakuErrorKind.Conflict);
                if (key == null && !detail.UsesDetailKey)
                    throw new RakuRakuException($"A new row of {owner} has no value in the key column '{detail.KeyColumn}' (a unique item of the details).", RakuRakuErrorKind.InvalidRequest);
                hasNewRow = true;
                result.Add(NewRow(definition, row));
            }
            //新しい行と一緒なら、前の保存で足した行を明細キーなしで送り直した (保存の後に読み直さない自動保存など) ことも多いので、読み直しも案内する
            if (currentIndex.Keys.Any(e => !seen.Contains(e)))
                throw new RakuRakuException($"Rows of {owner} cannot be removed (RakuRaku Hanbai has no API to delete a row of the details). Remove the rows in RakuRaku Hanbai." +
                    (hasNewRow && detail.UsesDetailKey ? " If the rows were added by an earlier save that did not reload the record (such as an auto-submit), reload the record and try again." : string.Empty),
                    RakuRakuErrorKind.NotSupported);
            return (result, detail.Key.ItemId!);
        }

        //行を指す値 (明細キーは読んだ文字・重複不可項目は書くときの文字)。無ければ null
        static string? KeyOf(HanbaiTableDefinition definition, JsonObject row)
        {
            var column = definition.Detail!.Key;
            var value = ValueOf(definition, column, row);
            if (value == null) return null;
            var text = HanbaiValues.FormatForWrite(definition, column, value);
            return text.Length == 0 ? null : text;
        }

        //新しい行 (登録と同じ): 書ける列の値のあるもの
        static JsonObject NewRow(HanbaiTableDefinition definition, JsonObject row)
        {
            var item = new JsonObject();
            foreach (var column in definition.Detail!.Columns)
            {
                if (column.IsReadOnly || !row.ContainsKey(column.Name)) continue;
                var value = ValueOf(definition, column, row);
                if (value == null) continue;
                item[ItemIdOf(definition, column)] = HanbaiValues.FormatForWrite(definition, column, value);
            }
            return item;
        }

        //今の行: キーと、行の JSON にある書ける列 (空は空の文字)。読み取り専用の列の値を変えていればエラー
        static JsonObject ExistingRow(HanbaiTableDefinition definition, JsonObject current, JsonObject row, string key)
        {
            var detail = definition.Detail!;
            var item = new JsonObject { [detail.Key.ItemId!] = key };
            foreach (var column in detail.Columns)
            {
                if (column.Name == detail.KeyColumn || !row.ContainsKey(column.Name)) continue;
                var value = ValueOf(definition, column, row);
                if (column.IsReadOnly)
                {
                    var now = ValueOf(definition, column, current);
                    var changed = (value == null) != (now == null) ||
                        (value != null && HanbaiValues.FormatForWrite(definition, column, value) != HanbaiValues.FormatForWrite(definition, column, now));
                    if (changed)
                        throw new RakuRakuException($"Column '{column.Name}' of the details '{detail.Name}' of RakuRaku Hanbai table '{definition.Name}' is read-only and cannot be written.", RakuRakuErrorKind.InvalidRequest);
                    continue;
                }
                item[ItemIdOf(definition, column)] = HanbaiValues.FormatForWrite(definition, column, value);
            }
            return item;
        }

        static string ItemIdOf(HanbaiTableDefinition definition, HanbaiColumnDefinition column)
            => string.IsNullOrEmpty(column.ItemId)
                ? throw new RakuRakuException($"Column '{column.Name}' of the details '{definition.Detail!.Name}' of RakuRaku Hanbai table '{definition.Name}' has no ItemId in the metadata file, so it cannot be written.", RakuRakuErrorKind.NotSupported)
                : column.ItemId;

        /// <summary>
        /// 行の JSON の値 → 列の型の値 (書く値。<see cref="HanbaiValues.FormatForWrite"/> に渡す)。無い・null・空の文字は null。
        /// 日付・日時・時間の文字は、行の JSON の書式のほか、時差つき・日時の形も受け付ける (時差は見ずに書かれた時刻のまま)。
        /// 列の型で表せない値は InvalidRequest (文言に値を入れない)。
        /// </summary>
        static object? ValueOf(HanbaiTableDefinition definition, HanbaiColumnDefinition column, JsonObject row)
        {
            if (!row.TryGetPropertyValue(column.Name, out var node) || node == null) return null;
            if (node is not JsonValue scalar) throw InvalidValue(definition, column);
            object? value;
            switch (scalar.GetValueKind())
            {
                case JsonValueKind.String:
                    var text = scalar.GetValue<string>();
                    if (text.Length == 0) return null;
                    value = column.Type switch
                    {
                        HanbaiColumnType.Date => ParseDate(text),
                        HanbaiColumnType.DateTime => ParseDateTime(text),
                        HanbaiColumnType.Time => ParseTime(text),
                        _ => text,
                    };
                    break;
                case JsonValueKind.Number:
                    value = decimal.TryParse(scalar.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : throw InvalidValue(definition, column);
                    break;
                case JsonValueKind.True:
                    value = true;
                    break;
                case JsonValueKind.False:
                    value = false;
                    break;
                case JsonValueKind.Null:
                    return null;
                default:
                    throw InvalidValue(definition, column);
            }
            if (value == null || !HanbaiValues.TryConvert(column.Type, value, out _)) throw InvalidValue(definition, column);
            return value;
        }

        static object? ParseDate(string text)
        {
            if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
            return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var offset) ? DateOnly.FromDateTime(offset.DateTime) : null;
        }

        static object? ParseDateTime(string text)
            => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var offset) ? DateTime.SpecifyKind(offset.DateTime, DateTimeKind.Unspecified) : null;

        static object? ParseTime(string text)
        {
            if (TimeOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return time;
            return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var offset) ? TimeOnly.FromDateTime(offset.DateTime) : null;
        }

        static RakuRakuException InvalidValue(HanbaiTableDefinition definition, HanbaiColumnDefinition column)
            => new($"A value of column '{column.Name}' of the details '{definition.Detail!.Name}' of RakuRaku Hanbai table '{definition.Name}' cannot be written as {column.Type}.", RakuRakuErrorKind.InvalidRequest);
    }
}
