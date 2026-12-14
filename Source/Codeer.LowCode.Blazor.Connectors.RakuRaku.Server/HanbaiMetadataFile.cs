using Codeer.LowCode.Blazor.DesignLogic;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>メタ情報の更新で、表 1 つについて分かったこと。</summary>
    public sealed class HanbaiMetadataTableUpdate
    {
        /// <summary>表名。</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>ファイルに無かった表で、新しく足した。</summary>
        public bool IsNewTable { get; init; }

        /// <summary>新しく足した列の見出し (文字の列として足した。型・項目 ID は人が直す)。</summary>
        public List<string> AddedHeaders { get; init; } = new();

        /// <summary>
        /// ファイルにあるのに CSV エクスポートの見出しに無かった列の見出し。ファイルからは消していない (人が書いた設定を残す) ので、
        /// 楽楽販売の一覧画面設定を戻すか、ファイルからその列を消すまで、この表の読み出しはエラーになる。
        /// </summary>
        public List<string> MissingHeaders { get; init; } = new();

        /// <summary>キーの列が決まっていない (新しい表で、見出し "ID" の列が無かった)。ファイルの KeyColumn を人が書くまで、この表は使えない。</summary>
        public bool KeyColumnMissing { get; init; }
    }

    /// <summary>メタ情報の更新の結果。</summary>
    public sealed class HanbaiMetadataUpdateResult
    {
        /// <summary>書いたファイルの名前 (プロジェクトのサーバー専用ファイルの中の名前)。</summary>
        public string FileName { get; init; } = string.Empty;

        /// <summary>接続文字列の Tables の表ごとの結果。</summary>
        public List<HanbaiMetadataTableUpdate> Tables { get; init; } = new();
    }

    /// <summary>
    /// 表の定義 (メタ情報) を保存したファイル (rakurakuhanbai.&lt;データソース名&gt;.metadata.json)。デザインのプロジェクトのサーバー専用ファイルに置き、
    /// デザインと一緒に配られる (App.zip に入る)。デザイナも Web アプリもこのファイルから表の定義を読む (楽楽販売に取りに行かない)。
    /// 表ごとに、キーの列 (レコードの ID の列)・登録の keyMode・列 (列名・CSV の見出し・項目 ID・型・空を許すか・読み取り専用か)・明細 (Details) を持つ。
    /// 明細は親の表の列 1 つ (Details.Name。値は行の JSON 配列) として見せ、明細の列 (Details.Columns) と行を指す列 (Details.KeyColumn) を人が書く
    /// (メタ情報の更新は明細の列を見分けられないので、新しい見出しは親の文字の列として足す。明細の列は Details へ人が移す)。
    /// 楽楽販売には列の定義を列挙する API が無いので、<see cref="UpdateAsync"/> は CSV エクスポートの見出しを取って新しい見出しを文字の列として足すだけで、
    /// 型・項目 ID・キーは人が書く (書いた設定は更新で保つ)。
    /// 接続文字列・API トークン・DB の ID・レコードの中身は入れない (DB の ID は実行時の接続文字列の Tables のものを使う)。
    /// </summary>
    public sealed class HanbaiMetadataFile
    {
        class TableData
        {
            public string Name { get; set; } = string.Empty;
            /// <summary>キーの列 (レコードの ID の列) の名前。</summary>
            public string KeyColumn { get; set; } = string.Empty;
            /// <summary>登録のときに送る keyMode (0: 自動採番を優先・1: 入力したキーの値を優先)。無ければ送らない。</summary>
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public int? KeyMode { get; set; }
            public List<ColumnData> Columns { get; set; } = new();
            /// <summary>明細 (楽楽販売の DB の明細項目)。無ければ書かない。</summary>
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public DetailData? Details { get; set; }
        }

        class DetailData
        {
            /// <summary>親の表での列名 (モジュールの ListField の DbColumn)。</summary>
            public string Name { get; set; } = string.Empty;
            /// <summary>明細の行を指す列 (Columns の 1 つ)。項目 ID が detailKey なら明細キー、それ以外は明細の重複不可項目。</summary>
            public string KeyColumn { get; set; } = string.Empty;
            /// <summary>明細の列 (CSV エクスポートの見出し・項目 ID・型)。</summary>
            public List<ColumnData> Columns { get; set; } = new();
        }

        class ColumnData
        {
            /// <summary>列名 (モジュールの DbColumn)。</summary>
            public string Name { get; set; } = string.Empty;
            /// <summary>CSV エクスポートの見出し。</summary>
            public string Header { get; set; } = string.Empty;
            /// <summary>項目 ID (レコード参照・登録・更新の JSON のキー)。</summary>
            public string? ItemId { get; set; }
            public HanbaiColumnType Type { get; set; }
            public bool Nullable { get; set; } = true;
            public bool ReadOnly { get; set; }
        }

        class FileData
        {
            public List<TableData> Tables { get; set; } = new();
        }

        static readonly JsonSerializerOptions _jsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        };

        /// <summary>新しい表で、キーの列にする見出し (仮定: レコード一覧画面設定に入れたレコードの ID の列の見出し)。</summary>
        internal const string DefaultKeyHeader = "ID";

        static readonly ConcurrentDictionary<string, SemaphoreSlim> _updateLocks = new(StringComparer.OrdinalIgnoreCase);

        //読んだ定義 (場所とデータソースごと)。中身 (プロジェクト) か App.zip の更新日時と大きさ (配られたデザイン) が変わるまで使い回す
        sealed class Entry
        {
            public object Sync { get; } = new();
            public (object Stamp, List<HanbaiTableDefinition> Tables)? Loaded { get; set; }
        }

        static readonly ConcurrentDictionary<string, Entry> _cache = new(StringComparer.OrdinalIgnoreCase);

        readonly string _directory;
        readonly bool _isDeployedDesign;

        HanbaiMetadataFile(string directory, bool isDeployedDesign)
        {
            //空は今のフォルダ (本体が App.zip を探す場所と同じ)
            _directory = string.IsNullOrEmpty(directory) ? Directory.GetCurrentDirectory() : Path.GetFullPath(directory);
            _isDeployedDesign = isDeployedDesign;
        }

        /// <summary>デザインのプロジェクトのファイル (デザイナ用)。</summary>
        /// <param name="projectDirectory">デザインのプロジェクトのフォルダ。</param>
        public static HanbaiMetadataFile FromProject(string projectDirectory) => new(projectDirectory, false);

        /// <summary>配られたデザイン (App.zip) の中のファイル (Web アプリ用)。App.zip が差し替わると次の読み出しから新しい内容になる。</summary>
        /// <param name="designFileDirectory">App.zip のあるフォルダ。</param>
        public static HanbaiMetadataFile FromDeployedDesign(string designFileDirectory) => new(designFileDirectory, true);

        /// <summary>データソースのメタ情報のファイルの名前 (サーバー専用ファイルの中の名前)。</summary>
        public static string GetFileName(string dataSourceName)
            => $"rakurakuhanbai.{string.Concat(dataSourceName.Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.' ? c : '_'))}.metadata.json";

        /// <summary>
        /// 接続の Tables の全部の表の CSV エクスポートの見出しを読み、プロジェクトのサーバー専用ファイルを更新する (次のデプロイでデザインと一緒に配られる)。
        /// 新しい見出しは文字の列として足し、既にある列の人が書いた設定 (型・項目 ID・キー・列名) は保つ。無くなった見出しの列は消さずに結果で知らせる。
        /// Tables に無い表の定義もファイルに残す。読めなければファイルを変えない。書く内容を読み直して確かめてから置き換える。同じファイルの更新は直列にする。
        /// </summary>
        /// <param name="connection">楽楽販売への接続。</param>
        /// <param name="projectDirectory">デザインのプロジェクトのフォルダ。</param>
        public static async Task<HanbaiMetadataUpdateResult> UpdateAsync(HanbaiConnection connection, string projectDirectory)
        {
            var fileName = GetFileName(connection.Settings.Name);
            var updateLock = _updateLocks.GetOrAdd(Path.Combine(Path.GetFullPath(projectDirectory), fileName), _ => new SemaphoreSlim(1, 1));
            await updateLock.WaitAsync();
            try
            {
                //今のファイル (壊れていれば、人が書いた設定を消さないように更新しない)
                var current = DesignDataFileManager.ReadProjectServerFile(projectDirectory, fileName);
                var data = current == null ? new FileData() : Deserialize(current, fileName);
                var results = new List<HanbaiMetadataTableUpdate>();
                foreach (var tableName in connection.Settings.Tables.Keys.OrderBy(e => e, StringComparer.Ordinal))
                {
                    var headers = await connection.ReadHeadersAsync(tableName);
                    results.Add(Merge(data, tableName, headers));
                }
                data.Tables = data.Tables.OrderBy(e => e.Name, StringComparer.Ordinal).ToList();
                var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data, _jsonOptions));
                //書く内容を読み直して、同じ定義になることを確かめてから書く (キーの決まっていない表は確かめから外す)
                var written = Deserialize(bytes, fileName);
                if (written.Tables.Count != data.Tables.Count || written.Tables.Sum(e => e.Columns.Count) != data.Tables.Sum(e => e.Columns.Count) ||
                    written.Tables.Sum(e => e.Details?.Columns.Count ?? 0) != data.Tables.Sum(e => e.Details?.Columns.Count ?? 0))
                    throw new RakuRakuException($"The RakuRaku Hanbai metadata file '{fileName}' could not be written correctly.");
                Validate(written, fileName, skipTablesWithoutKey: true);
                DesignDataFileManager.WriteProjectServerFile(projectDirectory, fileName, bytes);
                return new HanbaiMetadataUpdateResult { FileName = fileName, Tables = results };
            }
            finally
            {
                updateLock.Release();
            }
        }

        static HanbaiMetadataTableUpdate Merge(FileData data, string tableName, List<string> headers)
        {
            var table = data.Tables.FirstOrDefault(e => e.Name == tableName);
            var isNew = table == null;
            if (table == null)
            {
                table = new TableData { Name = tableName };
                data.Tables.Add(table);
            }
            var added = new List<string>();
            //明細の列の見出し (人が Details に書いたもの) は親の列にしない
            var detailColumns = table.Details?.Columns ?? new();
            foreach (var header in headers)
            {
                if (table.Columns.Any(e => e.Header == header) || detailColumns.Any(e => e.Header == header)) continue;
                var isKey = isNew && header == DefaultKeyHeader;
                var column = new ColumnData
                {
                    Name = UniqueName(table, header),
                    Header = header,
                    Type = isKey ? HanbaiColumnType.Number : HanbaiColumnType.String,
                    Nullable = !isKey,
                    ReadOnly = isKey,
                };
                table.Columns.Add(column);
                if (isKey) table.KeyColumn = column.Name;
                added.Add(header);
            }
            var missing = table.Columns.Concat(detailColumns).Where(e => !headers.Contains(e.Header, StringComparer.Ordinal)).Select(e => e.Header).ToList();
            return new HanbaiMetadataTableUpdate
            {
                Name = tableName,
                IsNewTable = isNew,
                AddedHeaders = added,
                MissingHeaders = missing,
                KeyColumnMissing = string.IsNullOrEmpty(table.KeyColumn) || table.Columns.All(e => e.Name != table.KeyColumn),
            };
        }

        //列名は見出しと同じにする。人が付けた列名 (明細の列名を含む) と重なれば _2 などを付ける
        static string UniqueName(TableData table, string header)
        {
            var name = header;
            for (var i = 2; table.Columns.Any(e => e.Name == name) || table.Details?.Name == name; i++) name = header + "_" + i;
            return name;
        }

        /// <summary>このファイルの表の定義。ファイルが無ければ空。書き方の誤りは RakuRakuException (人が書いた設定を黙って捨てない)。</summary>
        internal List<HanbaiTableDefinition> Load(string dataSourceName)
        {
            var fileName = GetFileName(dataSourceName);
            var entry = _cache.GetOrAdd((_isDeployedDesign ? "zip|" : "project|") + _directory + "|" + fileName, _ => new Entry());
            lock (entry.Sync)
            {
                if (_isDeployedDesign)
                {
                    //App.zip の更新日時と大きさで差し替えを知る (読む前に取る)
                    var stamp = ZipStamp();
                    if (entry.Loaded is { } loaded && loaded.Stamp.Equals(stamp)) return loaded.Tables;
                    using var stream = DesignDataFileManager.GetServerFile(_directory, fileName);
                    var tables = stream == null ? new List<HanbaiTableDefinition>() : Parse(stream.ToArray(), fileName);
                    entry.Loaded = (stamp, tables);
                    return tables;
                }
                else
                {
                    //プロジェクトのファイルは中身で比べる (小さいファイルなので読むのは毎回。解釈は変わったときだけ)
                    var bytes = DesignDataFileManager.ReadProjectServerFile(_directory, fileName);
                    var content = bytes == null ? string.Empty : Convert.ToBase64String(bytes);
                    if (entry.Loaded is { } loaded && loaded.Stamp.Equals(content)) return loaded.Tables;
                    var tables = bytes == null ? new List<HanbaiTableDefinition>() : Parse(bytes, fileName);
                    entry.Loaded = (content, tables);
                    return tables;
                }
            }
        }

        //App.zip の名前は本体の配置の決まり (DesignDataFileManager が読む <フォルダ>/App.zip)
        (bool Exists, DateTime LastWriteTimeUtc, long Length) ZipStamp()
        {
            var zip = new FileInfo(Path.Combine(_directory, "App.zip"));
            return zip.Exists ? (true, zip.LastWriteTimeUtc, zip.Length) : (false, default, 0);
        }

        /// <summary>表がファイルに無いときのエラー (どこを直せばよいかを入れる)。</summary>
        internal RakuRakuException TableNotFound(string dataSourceName, string table)
            => new(_isDeployedDesign
                ? $"Table '{table}' is not in the RakuRaku Hanbai metadata ({GetFileName(dataSourceName)}) of the deployed design. Update the RakuRaku Hanbai metadata in the designer and deploy the design again."
                : $"Table '{table}' is not in the RakuRaku Hanbai metadata ({GetFileName(dataSourceName)}) of the design project. Update the RakuRaku Hanbai metadata of the design project.",
                RakuRakuErrorKind.NotFound);

        static FileData Deserialize(byte[] bytes, string fileName)
        {
            try
            {
                var data = JsonSerializer.Deserialize<FileData>(bytes, _jsonOptions) ?? new FileData();
                data.Tables ??= new();
                foreach (var table in data.Tables)
                {
                    if (table == null) throw new RakuRakuException($"The RakuRaku Hanbai metadata file '{fileName}' has an empty table.");
                    table.Columns ??= new();
                    if (table.Columns.Any(e => e == null)) throw new RakuRakuException($"The RakuRaku Hanbai metadata file '{fileName}' has an empty column in table '{table.Name}'.");
                    if (table.Details != null)
                    {
                        table.Details.Columns ??= new();
                        if (table.Details.Columns.Any(e => e == null)) throw new RakuRakuException($"The RakuRaku Hanbai metadata file '{fileName}' has an empty column in the details of table '{table.Name}'.");
                    }
                }
                return data;
            }
            catch (JsonException e)
            {
                throw new RakuRakuException($"The RakuRaku Hanbai metadata file '{fileName}' cannot be read: {e.Message}", RakuRakuErrorKind.NotSupported, e);
            }
        }

        //表名・列名・見出しの重なり・キーの列・項目 ID を確かめる
        static void Validate(FileData data, string fileName, bool skipTablesWithoutKey)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var table in data.Tables)
            {
                var owner = $"The RakuRaku Hanbai metadata file '{fileName}'";
                if (string.IsNullOrEmpty(table.Name) || !names.Add(table.Name)) throw new RakuRakuException($"{owner} has a table without a name or with a duplicated name.");
                if (table.Columns.Any(e => string.IsNullOrEmpty(e.Name) || string.IsNullOrEmpty(e.Header)))
                    throw new RakuRakuException($"{owner}: a column of table '{table.Name}' has no Name or no Header.");
                if (table.Columns.GroupBy(e => e.Name, StringComparer.Ordinal).Any(e => 1 < e.Count()))
                    throw new RakuRakuException($"{owner}: table '{table.Name}' has the same column name more than once.");
                //見出しは明細の列とも重ならない (CSV の 1 行に親と明細の列が並ぶ)
                if (table.Columns.Concat(table.Details?.Columns ?? new()).GroupBy(e => e.Header, StringComparer.Ordinal).Any(e => 1 < e.Count()))
                    throw new RakuRakuException($"{owner}: table '{table.Name}' has the same header more than once.");
                if (table.Columns.Where(e => e.ItemId != null).GroupBy(e => e.ItemId, StringComparer.Ordinal).Any(e => 1 < e.Count()))
                    throw new RakuRakuException($"{owner}: table '{table.Name}' has the same ItemId more than once.");
                if (table.Columns.Any(e => !Enum.IsDefined(e.Type))) throw new RakuRakuException($"{owner}: a column of table '{table.Name}' has an unknown Type.");
                if (table.Details != null) ValidateDetails(table, owner);
                if (string.IsNullOrEmpty(table.KeyColumn) && skipTablesWithoutKey) continue;
                if (table.Columns.All(e => e.Name != table.KeyColumn))
                    throw new RakuRakuException($"{owner}: KeyColumn of table '{table.Name}' is not one of its columns. Write the name of the column of the record id in KeyColumn.");
                if (table.Columns.First(e => e.Name == table.KeyColumn).Type is not (HanbaiColumnType.Number or HanbaiColumnType.String))
                    throw new RakuRakuException($"{owner}: the key column of table '{table.Name}' must be Number or String (the column of the record id).");
                if (table.KeyMode is not (null or 0 or 1)) throw new RakuRakuException($"{owner}: KeyMode of table '{table.Name}' must be 0 or 1.");
            }
        }

        //明細: 名前・列・キーの列 (項目 ID が要る。明細キーか、書ける重複不可項目)
        static void ValidateDetails(TableData table, string owner)
        {
            var details = table.Details!;
            var where = $"{owner}: the details of table '{table.Name}'";
            if (string.IsNullOrEmpty(details.Name)) throw new RakuRakuException($"{where} have no Name (the column name of the details in the parent table).");
            if (table.Columns.Any(e => e.Name == details.Name)) throw new RakuRakuException($"{where}: the Name '{details.Name}' is also a column of the parent table.");
            if (details.Columns.Count == 0) throw new RakuRakuException($"{where} have no columns.");
            if (details.Columns.Any(e => string.IsNullOrEmpty(e.Name) || string.IsNullOrEmpty(e.Header)))
                throw new RakuRakuException($"{where}: a column has no Name or no Header.");
            if (details.Columns.GroupBy(e => e.Name, StringComparer.Ordinal).Any(e => 1 < e.Count()))
                throw new RakuRakuException($"{where} have the same column name more than once.");
            if (details.Columns.Where(e => e.ItemId != null).GroupBy(e => e.ItemId, StringComparer.Ordinal).Any(e => 1 < e.Count()))
                throw new RakuRakuException($"{where} have the same ItemId more than once.");
            if (details.Columns.Any(e => !Enum.IsDefined(e.Type))) throw new RakuRakuException($"{where}: a column has an unknown Type.");
            var key = details.Columns.FirstOrDefault(e => e.Name == details.KeyColumn)
                ?? throw new RakuRakuException($"{where}: KeyColumn is not one of the columns of the details. Write the column of the detail key (ItemId \"{HanbaiApi.DetailKeyItemId}\") or of a unique item of the details.");
            if (string.IsNullOrEmpty(key.ItemId))
                throw new RakuRakuException($"{where}: the key column '{key.Name}' has no ItemId. Write \"{HanbaiApi.DetailKeyItemId}\" (the detail key) or the item id of a unique item of the details.");
            if (key.Type is not (HanbaiColumnType.Number or HanbaiColumnType.String))
                throw new RakuRakuException($"{where}: the key column '{key.Name}' must be Number or String.");
            //重複不可項目で行を指すときは、新しい行にも利用者が値を入れて送る
            if (key.ItemId != HanbaiApi.DetailKeyItemId && key.ReadOnly)
                throw new RakuRakuException($"{where}: the key column '{key.Name}' is a unique item of the details, so it must not be ReadOnly.");
        }

        static HanbaiColumnDefinition ToColumn(ColumnData column) => new()
        {
            Name = column.Name,
            Header = column.Header,
            ItemId = string.IsNullOrEmpty(column.ItemId) ? null : column.ItemId,
            Type = column.Type,
            IsNullable = column.Nullable,
            //明細キー・行番号は楽楽販売が付ける (書けない)
            IsReadOnly = column.ReadOnly || column.ItemId is HanbaiApi.DetailKeyItemId or HanbaiApi.DetailLineItemId,
        };

        static List<HanbaiTableDefinition> Parse(byte[] bytes, string fileName)
        {
            var data = Deserialize(bytes, fileName);
            //キーの決まっていない表 (更新で足したばかりの表) はほかの表を巻き込まない。使うときに HanbaiConnector がエラーにする
            Validate(data, fileName, skipTablesWithoutKey: true);
            var tables = new List<HanbaiTableDefinition>();
            foreach (var table in data.Tables)
            {
                HanbaiDetailDefinition? detail = null;
                if (table.Details != null)
                {
                    detail = new HanbaiDetailDefinition { Name = table.Details.Name, KeyColumn = table.Details.KeyColumn };
                    detail.Columns.AddRange(table.Details.Columns.Select(ToColumn));
                }
                var definition = new HanbaiTableDefinition { Name = table.Name, KeyColumn = table.KeyColumn, KeyMode = table.KeyMode, Detail = detail };
                definition.Columns.AddRange(table.Columns.Select(ToColumn));
                tables.Add(definition);
            }
            return tables;
        }
    }
}
