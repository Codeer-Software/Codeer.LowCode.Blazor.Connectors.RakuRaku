using Codeer.LowCode.Blazor.SystemSettings;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽販売 (Url と API トークン 1 つ) への接続。要求数の制御を持つので、アプリの中で使い回す
    /// (<see cref="FromDataSources"/> は同じ設定に同じ接続を返す。要求数の制御は Url と API トークンが同じ接続の全部で共有する)。
    /// </summary>
    public sealed class HanbaiConnection
    {
        static readonly ConcurrentDictionary<string, Lazy<HanbaiConnection>> _shared = new();

        readonly HanbaiClient _client;

        public HanbaiConnectionSettings Settings { get; }

        /// <summary>CSV エクスポートの 1 回で頼むレコード数 (楽楽販売の上限は 200)。ページをまたぐ道を少ない行で確かめるテスト用に変えられる。</summary>
        internal int PageSize { get; set; } = HanbaiApi.MaxExportLimit;

        //テストで待ち時間を無くすための差し替え口 (やり直しの待ち)
        internal Func<TimeSpan, Task> Delay
        {
            get => _client.Delay;
            set => _client.Delay = value;
        }

        internal HanbaiRateLimiter Limiter => _client.Limiter;

        /// <summary>送信 (CSV の取込もこの接続の要求数の制御を共有する)。</summary>
        internal HanbaiClient Client => _client;

        public HanbaiConnection(HanbaiConnectionSettings settings)
            : this(settings, null, null)
        {
        }

        /// <param name="handler">HTTP の送信を差し替えるとき (テスト)。null なら既定。</param>
        /// <param name="limiter">要求数の制御を差し替えるとき (テスト)。null なら Url と API トークンで共有するもの。</param>
        internal HanbaiConnection(HanbaiConnectionSettings settings, HttpMessageHandler? handler, HanbaiRateLimiter? limiter)
        {
            settings.Validate();
            Settings = settings;
            _client = new HanbaiClient(settings.GetBaseUri(), settings.ApiToken, settings.TimeoutSeconds,
                limiter ?? HanbaiRateLimiter.For(settings.GetRateLimitKey(), settings.RequestsPerMinute), handler);
        }

        /// <summary>データソースの中から楽楽販売用 (ConnectionString が Provider=RakuRakuHanbai) のものを接続にする。同じ設定には同じ接続を返す。</summary>
        public static List<HanbaiConnection> FromDataSources(IEnumerable<DataSource> dataSources)
        {
            var list = new List<HanbaiConnection>();
            foreach (var dataSource in dataSources)
            {
                var settings = HanbaiConnectionSettings.FromDataSource(dataSource);
                if (settings == null) continue;
                list.Add(_shared.GetOrAdd(settings.GetIdentityKey(), _ => new Lazy<HanbaiConnection>(() => new HanbaiConnection(settings))).Value);
            }
            return list;
        }

        internal HanbaiTableSetting GetTableSetting(string table)
            => Settings.Tables.TryGetValue(table, out var setting) ? setting
                : throw new RakuRakuException($"RakuRaku Hanbai data source '{Settings.Name}': table '{table}' is not in Tables of the connection string.", RakuRakuErrorKind.NotFound);

        /// <summary>
        /// レコード参照 API で 1 件を読む表か。接続文字列で UseRecordViewApi=true を書いたときだけ
        /// (参照 API と CSV エクスポートで同じレコードの値の文字が同じかを実物で確かめていないので、既定では一覧と同じ CSV エクスポートで読む)。
        /// そのうえで、絞込みの無い表で、キーのほかの全部の列 (明細の列も) に項目 ID があること。
        /// </summary>
        internal bool CanReadByView(HanbaiTableDefinition definition)
            => Settings.UseRecordViewApi && GetTableSetting(definition.Name).SearchId == null &&
               definition.Columns.All(e => e.Name == definition.KeyColumn || !string.IsNullOrEmpty(e.ItemId)) &&
               (definition.Detail?.Columns.All(e => !string.IsNullOrEmpty(e.ItemId)) ?? true);

        // ---------------------------------------------------------------- 読み出し

        RakuRakuException TooManyRows(string table)
            => new($"The table '{table}' has more than {Settings.MaxRows.ToString(CultureInfo.InvariantCulture)} records (MaxRows of the RakuRaku Hanbai data source). " +
                "RakuRaku Hanbai cannot narrow the records by the condition of the query, so the connector reads all the records of the table. " +
                "Narrow the records by a saved search of RakuRaku Hanbai (SearchId in Tables), or raise MaxRows.", RakuRakuErrorKind.InvalidRequest);

        static RakuRakuException PagesDoNotConnect(string table)
            => new($"The pages of the CSV export of table '{table}' did not connect (the records may have been added or removed while reading, " +
                "or the offset of RakuRaku Hanbai may count differently from what the connector assumes). Try again.", RakuRakuErrorKind.Unknown);

        /// <summary>
        /// 表の全部のレコードを CSV エクスポートでページごとに読む (列名 → .NET の値。明細の列は行の JSON 配列の文字)。並びは楽楽販売が返した順。
        /// 2 ページ目からは、前のページの最後のレコードを重ねて読む (offset = 読んだ件数 - 1)。重ねたレコードが前のページの最後のレコードと同じキーでなければ
        /// (明細のある表は、明細の列の値も同じでなければ)、
        /// 読んでいる間に表が変わったか offset の数え方の仮定が違うので、全体をエラーにする (レコードを落としたり重ねたりしない)。
        /// 「頼んだ数より少ない = 最後」では打ち切らず、新しいレコードが 1 つも来ない (1 ページ目は 0 件・2 ページ目からは重ねた 1 件だけ) まで読む。
        /// 件数 (limit・offset・MaxRows) は親のレコードで数える (マニュアル: 取得件数は親レコードの件数で、明細行は数えない)。
        /// 明細のある表 (メタ情報の Details) は、同じキーの続く行を 1 件の親と明細の行にまとめる (<see cref="GroupRecords"/>)。
        /// MaxRows を超えたらエラー。見出しがメタ情報と違う・行の値の数が見出しと違う・キーが空・キーが重なる (明細の宣言の無い表に明細行の混ざった CSV) も全体をエラーにする。
        /// </summary>
        internal async Task<List<Dictionary<string, object?>>> ReadAllRowsAsync(HanbaiTableDefinition definition)
        {
            var table = GetTableSetting(definition.Name);
            var rows = new List<Dictionary<string, object?>>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            string? lastKey = null;
            //重ねる 1 件のほかに 1 件以上読めるように 2 以上
            var pageSize = Math.Max(2, PageSize);
            while (true)
            {
                var overlap = rows.Count == 0 ? 0 : 1;
                //MaxRows を超えたことが分かる数 (MaxRows + 1) より多くは頼まない
                var limit = Math.Min(pageSize, Settings.MaxRows + 1 - rows.Count + overlap);
                var page = await ExportAsync(table, limit, HanbaiApi.OffsetOf(rows.Count));
                if (page.Headers.Count == 0 && page.Rows.Count == 0)
                {
                    if (overlap == 0) break;
                    throw PagesDoNotConnect(definition.Name);
                }
                var index = HeaderIndex(definition, page.Headers);
                var records = GroupRecords(definition, index, page.Headers.Count, page.Rows);
                if (overlap == 1 && (records.Count == 0 || records[0].Key != lastKey)) throw PagesDoNotConnect(definition.Name);
                //明細のある表は、重ねた親の明細も前のページの最後のレコードと同じであること。
                //limit・offset が親でなく CSV の行で数えられていると、ページの切れ目が最後の親の明細の途中に来て、その親の明細が欠けたまま残るため
                if (overlap == 1 && definition.Detail is { } detail && !Equals(records[0].Values[detail.Name], rows[^1][detail.Name])) throw PagesDoNotConnect(definition.Name);
                foreach (var (key, values) in records.Skip(overlap))
                {
                    lastKey = key;
                    if (!keys.Add(key))
                        throw new RakuRakuException($"RakuRaku Hanbai returned the key '{key}' more than once (table '{definition.Name}'). " +
                            (definition.Detail == null
                                ? "A list setting with detail rows cannot be used unless Details is written in the metadata file, and the pages of the CSV export must not overlap."
                                : "The rows of a record must be next to each other, and the pages of the CSV export must not overlap."), RakuRakuErrorKind.Unknown);
                    rows.Add(values);
                }
                if (Settings.MaxRows < rows.Count) throw TooManyRows(definition.Name);
                if (records.Count <= overlap) break;
            }
            return rows;
        }

        /// <summary>
        /// CSV の行をレコードにする (キーの文字と値)。明細の宣言の無い表は 1 行 1 件。
        /// 明細のある表は、同じキーの続く行を 1 件にまとめる (仮定 D1: 明細のある一覧画面設定の CSV は、親の列と明細 1 行の列を 1 行に並べ、明細の行の数だけ親の行を続ける。
        /// 2 行目からの親の列は同じ値か空 (キーも空なら前のレコードの続き))。2 行目からの親の列が 1 行目と違う値ならエラー。
        /// 明細の行があるかは明細のキーの列で決める (空なら明細の行なし。そのとき明細のほかの列に値があればエラー)。
        /// </summary>
        static List<(string Key, Dictionary<string, object?> Values)> GroupRecords(HanbaiTableDefinition definition, Dictionary<string, int> index, int headerCount, List<string[]> records)
        {
            var result = new List<(string Key, Dictionary<string, object?> Values)>();
            var detail = definition.Detail;
            string[]? first = null;
            List<JsonObject>? detailRows = null;
            void Close()
            {
                if (detail != null && result.Count != 0) result[^1].Values[detail.Name] = HanbaiDetails.ToColumnValue(detailRows!);
            }
            foreach (var record in records)
            {
                if (record.Length != headerCount)
                    throw new RakuRakuException($"A row of the CSV export of table '{definition.Name}' has {record.Length.ToString(CultureInfo.InvariantCulture)} values " +
                        $"but the header has {headerCount.ToString(CultureInfo.InvariantCulture)}.", RakuRakuErrorKind.Unknown);
                var keyText = record[index[definition.Key.Header]];
                var continues = detail != null && first != null &&
                    (keyText == first[index[definition.Key.Header]] || definition.Columns.All(e => record[index[e.Header]].Length == 0));
                if (!continues)
                {
                    Close();
                    var values = new Dictionary<string, object?>(StringComparer.Ordinal);
                    foreach (var column in definition.Columns) values[column.Name] = HanbaiValues.ParseText(definition.Name, column, record[index[column.Header]]);
                    var key = values[definition.KeyColumn]
                        ?? throw new RakuRakuException($"RakuRaku Hanbai returned a record without the key (table '{definition.Name}', column '{definition.KeyColumn}').", RakuRakuErrorKind.Unknown);
                    result.Add((HanbaiValues.KeyText(key), values));
                    first = record;
                    detailRows = new();
                }
                else
                {
                    foreach (var column in definition.Columns)
                    {
                        var text = record[index[column.Header]];
                        if (text.Length != 0 && text != first![index[column.Header]])
                            throw new RakuRakuException($"The rows of a record in the CSV export of table '{definition.Name}' have different values in the column '{column.Name}' of the record.", RakuRakuErrorKind.Unknown);
                    }
                }
                if (detail != null) AddDetailRow(definition, index, record, detailRows!);
            }
            Close();
            return result;
        }

        //CSV の 1 行の明細の列 → 明細の行 (明細のキーが空なら行なし)。
        //空かは読んだ値が null かで決める (数値の列は空白だけのセルも null になるので、セルの文字の長さでは決めない)
        static void AddDetailRow(HanbaiTableDefinition definition, Dictionary<string, int> index, string[] record, List<JsonObject> rows)
        {
            var detail = definition.Detail!;
            var row = new JsonObject();
            foreach (var column in detail.Columns) row[column.Name] = HanbaiDetails.ToNode(HanbaiValues.ParseText(definition.Name, column, record[index[column.Header]]));
            if (row[detail.KeyColumn] == null)
            {
                if (row.Any(e => e.Value != null))
                    throw new RakuRakuException($"A row of the details '{detail.Name}' in the CSV export of table '{definition.Name}' has no key ('{detail.KeyColumn}').", RakuRakuErrorKind.Unknown);
                return;
            }
            var key = row[detail.KeyColumn]!.ToJsonString();
            if (rows.Any(e => e[detail.KeyColumn]!.ToJsonString() == key))
                throw new RakuRakuException($"A record of table '{definition.Name}' has two rows of the details '{detail.Name}' with the same key ('{detail.KeyColumn}').", RakuRakuErrorKind.Unknown);
            rows.Add(row);
        }

        async Task<HanbaiCsvPage> ExportAsync(HanbaiTableSetting table, int limit, int? offset)
        {
            var response = await _client.PostAsync(HanbaiApi.CsvExportPath, HanbaiApi.CsvExportRequest(table, limit, offset), true);
            return HanbaiApi.ReadCsv(response);
        }

        /// <summary>表の CSV エクスポートの見出し (メタ情報の更新用。1 件だけ頼む)。見出しが重なれば RakuRakuException。</summary>
        internal async Task<List<string>> ReadHeadersAsync(string table)
        {
            var page = await ExportAsync(GetTableSetting(table), 1, null);
            if (page.Headers.Count == 0)
                throw new RakuRakuException($"RakuRaku Hanbai returned no CSV header for table '{table}'.", RakuRakuErrorKind.Unknown);
            var duplicated = page.Headers.GroupBy(e => e, StringComparer.Ordinal).FirstOrDefault(e => 1 < e.Count());
            if (duplicated != null)
                throw new RakuRakuException($"The CSV export of table '{table}' has the header '{duplicated.Key}' more than once. Make the headers of the list setting unique.", RakuRakuErrorKind.NotSupported);
            return page.Headers;
        }

        //見出し → 列の位置。見出しの集まりがメタ情報の列の見出しの集まりと同じでなければエラー
        static Dictionary<string, int> HeaderIndex(HanbaiTableDefinition definition, List<string> headers)
        {
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < headers.Count; i++)
            {
                if (!index.TryAdd(headers[i], i))
                    throw new RakuRakuException($"The CSV export of table '{definition.Name}' has the header '{headers[i]}' more than once.", RakuRakuErrorKind.NotSupported);
            }
            var missing = definition.CsvColumns.Select(e => e.Header).Where(e => !index.ContainsKey(e)).ToList();
            var extra = headers.Where(e => definition.CsvColumns.All(c => c.Header != e)).ToList();
            if (missing.Count != 0 || extra.Count != 0)
                throw new RakuRakuException($"The CSV headers of table '{definition.Name}' differ from the metadata file" +
                    (missing.Count == 0 ? string.Empty : $" (not in the CSV: {string.Join(", ", missing.Select(e => "'" + e + "'"))})") +
                    (extra.Count == 0 ? string.Empty : $" (not in the metadata: {string.Join(", ", extra.Select(e => "'" + e + "'"))})") +
                    ". Update the RakuRaku Hanbai metadata, or fix the list setting of RakuRaku Hanbai.", RakuRakuErrorKind.NotSupported);
            return index;
        }

        /// <summary>レコード参照 API で読んだ結果。Usable が false なら、CSV と同じ値になるか分からないので使わない (CSV で読み直す)。</summary>
        internal readonly record struct ViewResult(bool Usable, Dictionary<string, object?>? Row);

        /// <summary>
        /// レコード参照 API (responseType = 0) で 1 件読む (<see cref="CanReadByView"/> の表だけ)。無ければ Row が null。
        /// キーの列の値はレコードの ID。ほかの列は項目 ID のキーの値。応答に無い項目・文字でない値 (複数選択の配列・URL のオブジェクトなど) があれば Usable = false。
        /// </summary>
        internal async Task<ViewResult> ReadRecordAsync(HanbaiTableDefinition definition, string id)
        {
            var table = GetTableSetting(definition.Name);
            JsonElement record;
            try
            {
                var response = await _client.PostAsync(HanbaiApi.ViewPath, HanbaiApi.ViewRequest(table, id), true);
                record = HanbaiApi.ReadViewRecord(HanbaiApi.ReadJson(response, true));
            }
            catch (RakuRakuException e) when (e.StatusCode == HttpStatusCode.NotFound)
            {
                //仮定: 指定したレコードが無いときは 404 (マニュアル: 指定したデータが存在しない場合のエラー)
                return new ViewResult(true, null);
            }
            var values = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var column in definition.Columns)
            {
                if (column.Name == definition.KeyColumn)
                {
                    var returned = HanbaiApi.GetString(record, HanbaiApi.RecordIdName);
                    if (returned != null && returned != id)
                        throw new RakuRakuException($"RakuRaku Hanbai returned another record for the record view (table '{definition.Name}').", RakuRakuErrorKind.Unknown);
                    values[column.Name] = HanbaiValues.ParseText(definition.Name, column, id);
                    continue;
                }
                if (!record.TryGetProperty(column.ItemId!, out var element) || !HanbaiValues.TryGetViewText(element, out var text)) return new ViewResult(false, null);
                values[column.Name] = HanbaiValues.ParseText(definition.Name, column, text);
            }
            if (definition.Detail is { } detail)
            {
                //明細は details の配列 (仮定: 項目 ID・detailKey・line をキーにした行のオブジェクト)。無い・形が違えば CSV で読み直す
                if (!record.TryGetProperty(HanbaiApi.DetailsName, out var details) || details.ValueKind != JsonValueKind.Array) return new ViewResult(false, null);
                var rows = new List<JsonObject>();
                foreach (var item in details.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) return new ViewResult(false, null);
                    var row = new JsonObject();
                    foreach (var column in detail.Columns)
                    {
                        if (!item.TryGetProperty(column.ItemId!, out var element) || !HanbaiValues.TryGetViewText(element, out var text)) return new ViewResult(false, null);
                        row[column.Name] = HanbaiDetails.ToNode(HanbaiValues.ParseText(definition.Name, column, text));
                    }
                    if (row[detail.KeyColumn] == null) return new ViewResult(false, null);
                    rows.Add(row);
                }
                values[detail.Name] = HanbaiDetails.ToColumnValue(rows);
            }
            return new ViewResult(true, values);
        }

        // ---------------------------------------------------------------- 書き込み

        /// <summary>レコードを登録する (送り直さない)。登録したレコードの ID を返す。</summary>
        internal async Task<string> RegistAsync(HanbaiTableDefinition definition, JsonObject values)
        {
            var table = GetTableSetting(definition.Name);
            var response = await _client.PostAsync(HanbaiApi.RegistPath, HanbaiApi.RegistRequest(table, values, definition.KeyMode), false);
            return HanbaiApi.ReadRegisteredId(HanbaiApi.ReadJson(response, false), definition.Name);
        }

        /// <summary>レコードを更新する (送り直さない)。レコードが無い (404) なら false。明細を送るときは updateDetailKeyId を渡す。</summary>
        internal async Task<bool> UpdateAsync(HanbaiTableDefinition definition, string id, JsonObject values, string? updateDetailKeyId = null)
        {
            var table = GetTableSetting(definition.Name);
            try
            {
                var response = await _client.PostAsync(HanbaiApi.UpdatePath, HanbaiApi.UpdateRequest(table, id, values, updateDetailKeyId), false);
                HanbaiApi.ReadJson(response, false);
                return true;
            }
            catch (RakuRakuException e) when (e.StatusCode == HttpStatusCode.NotFound)
            {
                return false;
            }
        }

        /// <summary>
        /// レコードを削除する (送り直さない)。レコードが無い (404) なら false (仮定: 無いレコードの削除は、参照・更新と同じく 404)。
        /// 「無かった」とするのは、本文が楽楽販売の共通の形のエラーとして読めた (エラーコードがある) 404 だけ。
        /// 本文が API の形でない 404 (Url のパスの誤り・API が無効) は、消せたかどうかを黙って捨てないよう NotFound の例外のまま投げる。
        /// </summary>
        internal async Task<bool> DeleteAsync(HanbaiTableDefinition definition, string id)
        {
            var table = GetTableSetting(definition.Name);
            try
            {
                var response = await _client.PostAsync(HanbaiApi.DeletePath, HanbaiApi.DeleteRequest(table, id), false);
                HanbaiApi.ReadJson(response, false);
                return true;
            }
            catch (RakuRakuException e) when (e.StatusCode == HttpStatusCode.NotFound && !string.IsNullOrEmpty(e.ErrorCode))
            {
                return false;
            }
        }
    }
}
