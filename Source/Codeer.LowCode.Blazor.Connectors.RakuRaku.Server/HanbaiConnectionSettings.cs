using Codeer.LowCode.Blazor.SystemSettings;
using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 表 1 つ (楽楽販売の DB 1 つ) の結び付け。接続文字列の Tables に "表名:DB スキーマ ID:レコード一覧画面設定 ID[:絞込み ID]" で書く。
    /// サービス側の ID はメタ情報のファイルに入れず、ここで表名に結び付ける (検証と本番で ID が違ってもデザインを変えない)。
    /// </summary>
    public sealed class HanbaiTableSetting
    {
        /// <summary>表名 (モジュールの DbTable に書く別名。英数字と _)。</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>DB スキーマ ID (dbSchemaId)。</summary>
        public string DbSchemaId { get; init; } = string.Empty;

        /// <summary>レコード一覧画面設定 ID (listId)。CSV エクスポートの列はこの設定の列。</summary>
        public string ListId { get; init; } = string.Empty;

        /// <summary>
        /// 絞込み ID (searchId)。あれば CSV エクスポートをこの絞込みで読む (この表に見えるのは絞込みに合うレコードだけ)。
        /// 絞込みのある表では、レコード参照 API (1 件の読み出し) を使わない (絞込みの外のレコードが読めてしまうため)。
        /// </summary>
        public string? SearchId { get; init; }
    }

    /// <summary>
    /// 楽楽販売 (アカウント 1 つ) への接続の設定。データソース (DataSources) の DataSourceType は Connector、ConnectionString に
    /// "Provider=RakuRakuHanbai;Url=https://{ドメイン}/{アカウント}/;ApiToken=...;Tables=Orders:101:2001,Customers:102:2002:3001" の形で書く。
    /// </summary>
    public class HanbaiConnectionSettings
    {
        /// <summary>ConnectionString の Provider の値。これがあるデータソースを楽楽販売として扱う。</summary>
        public const string ProviderName = "RakuRakuHanbai";

        /// <summary>楽楽販売が公表している要求数の上限 (1 アカウントにつき 1 分間)。</summary>
        public const int MaxRequestsPerMinute = 20;

        /// <summary>MaxRows に書ける最大 (全部のレコードをメモリに読むので、これより大きな表は絞込みで分ける)。</summary>
        public const int MaxRowsLimit = 100000;

        static readonly Regex AliasPattern = new("^[A-Za-z0-9_]+$", RegexOptions.CultureInvariant);
        static readonly Regex IdPattern = new("^[0-9]{1,18}$", RegexOptions.CultureInvariant);
        //接続文字列を DbConnectionStringBuilder で読めなかったとき、自分の Provider が書いてあるか (書き方の誤りを黙って「自分のでない」にしない)
        static readonly Regex ProviderPattern = new(@"(^|;)\s*Provider\s*=\s*""?" + ProviderName + @"""?\s*(;|$)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        /// <summary>データソース名 (モジュールの DataSourceName)。</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>楽楽販売の URL (https://{ドメイン}/{アカウント}/)。API のパスはこの後ろに付ける。</summary>
        public string Url { get; set; } = string.Empty;

        /// <summary>API トークン (楽楽販売のユーザーごとに発行したもの。接続文字列ごと秘密として扱う)。</summary>
        public string ApiToken { get; set; } = string.Empty;

        /// <summary>表 (表名 → DB の ID)。ここに無い DB は触らない。</summary>
        public Dictionary<string, HanbaiTableSetting> Tables { get; set; } = new(StringComparer.Ordinal);

        /// <summary>1 つの表から読むレコードの上限。超えたらエラーにする (黙って切り捨てない)。</summary>
        public int MaxRows { get; set; } = 1000;

        /// <summary>
        /// Id での 1 件の読み出し (と更新の前の確かめ) にレコード参照 API を使う (既定は false = 一覧と同じ CSV エクスポートで読む)。
        /// 参照 API と CSV エクスポートで同じレコードの値の文字 (表示の書式の丸め・秒) が同じかを実物で確かめてから使う
        /// (違えば、一覧で読んだ版での更新が競合になったり、同じレコードが読み方で違う値になったりする)。
        /// </summary>
        public bool UseRecordViewApi { get; set; }

        /// <summary>1 回の要求のタイムアウト (秒)。</summary>
        public int TimeoutSeconds { get; set; } = 60;

        /// <summary>1 分間に送る要求の数の上限 (同じ Url と API トークンの接続で共有する)。楽楽販売の公表の上限 (毎分 20) 以下。</summary>
        public int RequestsPerMinute { get; set; } = 15;

        /// <summary>
        /// データソースが楽楽販売用 (ConnectionString が Provider=RakuRakuHanbai) なら設定を読む。違えば null。
        /// 書き方が誤っていれば RakuRakuException (設定の誤りを黙って既定値にしない)。
        /// </summary>
        public static HanbaiConnectionSettings? FromDataSource(DataSource dataSource)
        {
            DbConnectionStringBuilder builder;
            try
            {
                builder = new DbConnectionStringBuilder { ConnectionString = dataSource.ConnectionString };
            }
            catch (ArgumentException e)
            {
                //自分の Provider が書いてあるのに読めない (Tables を ; で区切ったなど) なら誤りとして知らせる
                if (ProviderPattern.IsMatch(dataSource.ConnectionString ?? string.Empty))
                    throw new RakuRakuException($"RakuRaku Hanbai data source '{dataSource.Name}': the connection string cannot be read. Write 'Key=Value' separated by ';' (separate the entries of Tables by ',').", RakuRakuErrorKind.NotSupported, e);
                return null;
            }
            if (!builder.TryGetValue("Provider", out var provider) ||
                !string.Equals(provider?.ToString(), ProviderName, StringComparison.OrdinalIgnoreCase)) return null;

            string Get(string key) => builder.TryGetValue(key, out var v) ? v?.ToString()?.Trim() ?? string.Empty : string.Empty;
            int GetInt(string key, int defaultValue)
            {
                var text = Get(key);
                if (string.IsNullOrWhiteSpace(text)) return defaultValue;
                if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var v) && 0 < v) return v;
                throw new RakuRakuException($"RakuRaku Hanbai data source '{dataSource.Name}': {key} must be a positive integer.");
            }

            bool GetBool(string key)
            {
                var text = Get(key);
                if (string.IsNullOrWhiteSpace(text) || string.Equals(text, "false", StringComparison.OrdinalIgnoreCase)) return false;
                if (string.Equals(text, "true", StringComparison.OrdinalIgnoreCase)) return true;
                throw new RakuRakuException($"RakuRaku Hanbai data source '{dataSource.Name}': {key} must be true or false.");
            }

            var defaults = new HanbaiConnectionSettings();
            var settings = new HanbaiConnectionSettings
            {
                Name = dataSource.Name,
                Url = Get(nameof(Url)),
                ApiToken = Get(nameof(ApiToken)),
                Tables = ParseTables(dataSource.Name, Get(nameof(Tables))),
                MaxRows = GetInt(nameof(MaxRows), defaults.MaxRows),
                TimeoutSeconds = GetInt(nameof(TimeoutSeconds), defaults.TimeoutSeconds),
                RequestsPerMinute = GetInt(nameof(RequestsPerMinute), defaults.RequestsPerMinute),
                UseRecordViewApi = GetBool(nameof(UseRecordViewApi)),
            };
            settings.Validate();
            return settings;
        }

        /// <summary>"表名:DB スキーマ ID:一覧画面設定 ID[:絞込み ID]" を ',' (値を引用符で囲めば ';' も) で区切ったものを読む。表名は英数字と _、ID は数字。重複はエラー。</summary>
        internal static Dictionary<string, HanbaiTableSetting> ParseTables(string dataSourceName, string text)
        {
            var tables = new Dictionary<string, HanbaiTableSetting>(StringComparer.Ordinal);
            foreach (var part in text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var items = part.Split(':').Select(e => e.Trim()).ToArray();
                if (items.Length is not (3 or 4)) throw InvalidTables(dataSourceName, part);
                if (!AliasPattern.IsMatch(items[0]) || items.Skip(1).Any(e => !IdPattern.IsMatch(e))) throw InvalidTables(dataSourceName, part);
                if (tables.ContainsKey(items[0]))
                    throw new RakuRakuException($"RakuRaku Hanbai data source '{dataSourceName}': the table name '{items[0]}' appears more than once in Tables.");
                tables[items[0]] = new HanbaiTableSetting
                {
                    Name = items[0],
                    DbSchemaId = items[1],
                    ListId = items[2],
                    SearchId = items.Length == 4 ? items[3] : null,
                };
            }
            return tables;
        }

        //誤っている部分は、表名と ID に使える文字だけのときに限って文言に出す (区切りの誤りで、ほかの項目の値 = API トークンなどが Tables に紛れ込むことがある)
        static readonly Regex ShowablePartPattern = new("^[A-Za-z0-9_: ]{1,80}$", RegexOptions.CultureInvariant);

        static RakuRakuException InvalidTables(string dataSourceName, string part)
            => new($"RakuRaku Hanbai data source '{dataSourceName}': {(ShowablePartPattern.IsMatch(part) ? $"'{part}'" : "an entry")} in Tables is invalid. " +
                "Write 'TableName:DbSchemaId:ListId' or 'TableName:DbSchemaId:ListId:SearchId' (letters, digits and _ for the name, digits for the ids) separated by commas.");

        //HttpClient のタイムアウトの上限 (int.MaxValue ミリ秒) に収まる秒数
        const int MaxTimeoutSeconds = int.MaxValue / 1000;

        internal void Validate()
        {
            var owner = $"RakuRaku Hanbai data source '{Name}'";
            GetBaseUri();
            if (string.IsNullOrWhiteSpace(ApiToken) || ApiToken.Any(char.IsControl))
                throw new RakuRakuException($"{owner}: {nameof(ApiToken)} is required (the API token of a user of RakuRaku Hanbai).");
            foreach (var (name, table) in Tables)
            {
                if (name != table.Name || !AliasPattern.IsMatch(name) || !IdPattern.IsMatch(table.DbSchemaId) || !IdPattern.IsMatch(table.ListId) ||
                    (table.SearchId != null && !IdPattern.IsMatch(table.SearchId)))
                    throw InvalidTables(Name, $"{name}:{table.DbSchemaId}:{table.ListId}{(table.SearchId == null ? string.Empty : ":" + table.SearchId)}");
            }
            if (MaxRows <= 0 || TimeoutSeconds <= 0 || RequestsPerMinute <= 0)
                throw new RakuRakuException($"{owner}: {nameof(MaxRows)}, {nameof(TimeoutSeconds)} and {nameof(RequestsPerMinute)} must be positive.");
            if (MaxRowsLimit < MaxRows) throw new RakuRakuException($"{owner}: {nameof(MaxRows)} must be {MaxRowsLimit} or less. Narrow the records by a saved search of RakuRaku Hanbai (SearchId in Tables).");
            if (MaxTimeoutSeconds < TimeoutSeconds) throw new RakuRakuException($"{owner}: {nameof(TimeoutSeconds)} must be {MaxTimeoutSeconds} or less.");
            if (MaxRequestsPerMinute < RequestsPerMinute)
                throw new RakuRakuException($"{owner}: {nameof(RequestsPerMinute)} must be {MaxRequestsPerMinute} or less (the limit of requests per minute of RakuRaku Hanbai).");
        }

        /// <summary>
        /// API のパスを付ける元の URL (末尾は /)。https だけ (http はループバックのアドレスだけ。手元のモック用)。
        /// 誤りは RakuRakuException (文言に URL を入れない)。
        /// </summary>
        internal Uri GetBaseUri()
        {
            var owner = $"RakuRaku Hanbai data source '{Name}'";
            if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri))
                throw new RakuRakuException($"{owner}: {nameof(Url)} is required (https://<domain>/<account>/).");
            var isHttps = uri.Scheme == Uri.UriSchemeHttps;
            var isLoopbackHttp = uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
            if (!isHttps && !isLoopbackHttp)
                throw new RakuRakuException($"{owner}: {nameof(Url)} must start with https:// (http is allowed only for a loopback address).");
            if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo))
                throw new RakuRakuException($"{owner}: {nameof(Url)} must be https://<domain>/<account>/ without a query, a fragment or a user name.");
            var path = uri.AbsolutePath.Trim('/');
            if (path.Length == 0)
                throw new RakuRakuException($"{owner}: {nameof(Url)} must include the account (https://<domain>/<account>/).");
            return new Uri(uri.GetLeftPart(UriPartial.Authority) + "/" + path + "/", UriKind.Absolute);
        }

        /// <summary>要求数の上限を共有する単位 (同じ Url と API トークン = 同じアカウントの同じユーザー)。</summary>
        internal string GetRateLimitKey() => GetBaseUri().AbsoluteUri.ToLowerInvariant() + "\n" + ApiToken;

        //同じ接続先・同じトークン・同じ表なら同じ接続を使う。トークンは変えたら別の接続になるように含める
        internal string GetIdentityKey()
            => string.Join("\n", Name, GetBaseUri().AbsoluteUri, ApiToken,
                string.Join(",", Tables.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => $"{e.Key}:{e.Value.DbSchemaId}:{e.Value.ListId}:{e.Value.SearchId}")),
                MaxRows, TimeoutSeconds, RequestsPerMinute, UseRecordViewApi);
    }
}
