using Codeer.LowCode.Blazor.DataIO.Connectors;
using Codeer.LowCode.Blazor.DataIO.Db.Definition;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽販売のアカウント 1 つ (データソース 1 つ) を受け持つコネクター。本体が渡す問い合わせを、楽楽販売の CSV エクスポート・登録・更新・削除 (UseRecordViewApi=true のときはレコード参照も) にする。
    /// 楽楽販売は任意の条件を受け付けないので、表 (接続文字列の Tables の DB と一覧画面設定・絞込み) の全部のレコードを読み (MaxRows まで)、
    /// 条件・並び・ページ・件数・結合・集計をメモリで処理する。
    /// 表の定義はメタ情報のファイル (<see cref="HanbaiMetadataFile"/>) から読む (楽楽販売には列の定義を返す API が無い)。
    /// ホストは DbAccessor (Codeer.LowCode.Blazor.DbAccess) の Connectors に渡す:
    /// <c>new DbAccessor(dataSources) { Connectors = HanbaiConnection.FromDataSources(dataSources).Select(e => new HanbaiConnector(e, metadataFile)).ToArray() }</c>。
    /// 楽楽販売への書き込みはトランザクションに入らない (1 件ごとに確定し、ロールバックで戻らない)。
    /// 明細 (メタ情報の Details) は親の表の列 1 つ (行の JSON 配列の文字) として読み書きする (<see cref="HanbaiDetails"/>)。
    /// CSV の取込 (データソースの口ではない) は <see cref="HanbaiCsvImporter"/>。
    /// </summary>
    public class HanbaiConnector : IDataSourceConnector
    {
        readonly HanbaiConnection _connection;
        readonly HanbaiMetadataFile _metadataFile;

        /// <param name="connection">楽楽販売への接続 (<see cref="HanbaiConnection.FromDataSources"/>)。</param>
        /// <param name="metadataFile">
        /// 表の定義の出所。デザイナは <see cref="HanbaiMetadataFile.FromProject"/>、Web アプリは <see cref="HanbaiMetadataFile.FromDeployedDesign"/>。
        /// ファイルにあって接続文字列の Tables にもある表を扱う。
        /// </param>
        public HanbaiConnector(HanbaiConnection connection, HanbaiMetadataFile metadataFile)
        {
            _connection = connection ?? throw new ArgumentNullException(nameof(connection));
            _metadataFile = metadataFile ?? throw new ArgumentNullException(nameof(metadataFile));
        }

        internal HanbaiConnection Connection => _connection;

        public string DataSourceName => _connection.Settings.Name;

        // ---------------------------------------------------------------- 定義

        internal Task<HanbaiTableDefinition> GetDefinitionAsync(string table)
        {
            _connection.GetTableSetting(table);
            var definition = _metadataFile.Load(DataSourceName).FirstOrDefault(e => e.Name == table) ?? throw _metadataFile.TableNotFound(DataSourceName, table);
            if (definition.Columns.All(e => e.Name != definition.KeyColumn))
                throw new RakuRakuException($"KeyColumn of table '{table}' is not set in the RakuRaku Hanbai metadata ({HanbaiMetadataFile.GetFileName(DataSourceName)}). " +
                    "Write the name of the column of the record id in KeyColumn.", RakuRakuErrorKind.NotSupported);
            return Task.FromResult(definition);
        }

        /// <summary>メタ情報のファイルにあって、接続文字列の Tables にもあり、キーの列が決まっている表。</summary>
        public Task<List<DbTableDefinition>> GetTableDefinitionsAsync()
            => Task.FromResult(_metadataFile.Load(DataSourceName)
                .Where(e => _connection.Settings.Tables.ContainsKey(e.Name) && e.Columns.Any(c => c.Name == e.KeyColumn))
                .Select(e => e.ToTableDefinition()).ToList());

        //表が無いときは、どこを直せばよいか (接続文字列の Tables・メタ情報の更新) を入れた例外で伝える
        public async Task<DbTableDefinition?> GetTableDefinitionAsync(string tableName)
            => (await GetDefinitionAsync(tableName)).ToTableDefinition();

        // ---------------------------------------------------------------- 読み出し

        public async Task<ConnectorSelectResult> SelectAsync(ConnectorSelectQuery query)
        {
            var (rows, totalCount) = await QueryExecutor.ReadAsync(new HanbaiReader(_connection), await QueryPlanner.SelectAsync(query, GetDefinitionAsync));
            return new ConnectorSelectResult { Rows = rows, TotalCount = totalCount };
        }

        public async Task<ConnectorAggregateResult> AggregateAsync(ConnectorAggregateQuery query)
            => await QueryExecutor.AggregateAsync(new HanbaiReader(_connection), await QueryPlanner.AggregateAsync(query, GetDefinitionAsync));

        // ---------------------------------------------------------------- 書き込み

        public async Task<ConnectorInsertResult> InsertAsync(ConnectorInsertCommand command)
        {
            var definition = await GetDefinitionAsync(command.TableName);
            if (command.KeyColumnNames.Count != 1 || command.KeyColumnNames[0] != definition.KeyColumn) throw IdNotKey(definition);
            var values = CreateValues(definition, command.Values, true);
            if (definition.Detail is { } detail && command.Values.FirstOrDefault(e => e.ColumnName == detail.Name) is { } detailValue &&
                HanbaiDetails.ForInsert(definition, HanbaiDetails.ParseRows(definition, detailValue.Value)) is { } rows)
                values[HanbaiApi.DetailsName] = rows;
            var id = await _connection.RegistAsync(definition, values);
            //読み出しで返すキーの列の値と同じ型
            var key = HanbaiValues.ParseText(definition.Name, definition.Key, id)
                ?? throw new RakuRakuException($"RakuRaku Hanbai returned an empty id for the record registered in '{definition.Name}'.", RakuRakuErrorKind.WriteResultUnknown);
            return new ConnectorInsertResult { KeyValues = new[] { key } };
        }

        /// <summary>
        /// レコードを書き換える。先に読み、版 (ExpectedVersion)・ほかの条件 (Where。削除済みでないことなど) に合うことを確かめてから書く。
        /// 楽楽販売の更新は版を条件にできないので、確かめてから書くまでの間に入った別の更新は防げない (後から書いた方が残る)。
        /// 明細の列があれば、読んだ今の明細と突き合わせて details を作る (<see cref="HanbaiDetails.ForUpdate"/>。行の削除・並べ替えは送る前にエラー)。
        /// </summary>
        public async Task<ConnectorUpdateResult> UpdateAsync(ConnectorUpdateCommand command)
        {
            var definition = await GetDefinitionAsync(command.TableName);
            var id = GetId(definition, command.Key);
            var values = CreateValues(definition, command.Values, false);

            var reader = new HanbaiReader(_connection);
            var row = await QueryExecutor.ReadRowAsync(reader, definition, id);
            if (row == null) return new ConnectorUpdateResult { IsUpdated = false };
            if (command.ExpectedVersion is { } expectedVersion)
            {
                if (definition.FindColumn(expectedVersion.ColumnName) == null)
                    throw new RakuRakuException($"Table '{definition.Name}' has no column '{expectedVersion.ColumnName}'.", RakuRakuErrorKind.InvalidRequest);
                FilterNode version = expectedVersion.Value == null
                    ? new PredicateNode(expectedVersion.ColumnName, PredicateOperator.IsNull, null)
                    : new PredicateNode(expectedVersion.ColumnName, PredicateOperator.Equal, expectedVersion.Value);
                if (HanbaiFilter.Evaluate(version, definition, row) != true) return new ConnectorUpdateResult { IsUpdated = false };
            }
            if (command.Where != null &&
                !await QueryExecutor.IsMatchAsync(reader, definition, await QueryPlanner.FilterAsync(definition, command.Where, GetDefinitionAsync), row))
                return new ConnectorUpdateResult { IsUpdated = false };

            //明細: 読んだ今の明細と突き合わせる (条件に合わない行では作らない。送る前のエラーは条件の確かめの後)
            string? updateDetailKeyId = null;
            if (definition.Detail is { } detail && command.Values.FirstOrDefault(e => e.ColumnName == detail.Name) is { } detailValue)
            {
                var (rows, keyItemId) = HanbaiDetails.ForUpdate(definition, HanbaiDetails.ParseRows(definition, row.GetValueOrDefault(detail.Name)),
                    HanbaiDetails.ParseRows(definition, detailValue.Value));
                if (rows.Count != 0)
                {
                    values[HanbaiApi.DetailsName] = rows;
                    updateDetailKeyId = keyItemId;
                }
            }

            if (values.Count == 0) return new ConnectorUpdateResult { IsUpdated = true };
            return new ConnectorUpdateResult { IsUpdated = await _connection.UpdateAsync(definition, id, values, updateDetailKeyId) };
        }

        /// <summary>
        /// レコードを消す (物理削除。明細も一緒に消える。論理削除は本体が更新で渡す)。更新と同じく先にキーで読み、この表に見えるレコード
        /// (絞込みのある表は絞込みに合うもの) のときだけ削除の API を送る。無ければ何もしない (本体の約束: キーに合う行が無ければ例外にしない)。
        /// 削除の API が 404 を返したときも、本文が楽楽販売の共通の形のエラー (エラーコードがある) なら何もしない。
        /// 本文が API の形でない 404 (Url のパスの誤り・API が無効) は NotFound の例外。送り直さない (送った後の失敗と 5xx は結果不明)。
        /// 読んでから消すまでの間に入った変更は防げない。消したレコードは戻せない。
        /// </summary>
        public async Task<ConnectorDeleteResult> DeleteAsync(ConnectorDeleteCommand command)
        {
            var definition = await GetDefinitionAsync(command.TableName);
            var id = GetId(definition, command.Key);
            var row = await QueryExecutor.ReadRowAsync(new HanbaiReader(_connection), definition, id);
            if (row != null) await _connection.DeleteAsync(definition, id);
            return new ConnectorDeleteResult();
        }

        static RakuRakuException IdNotKey(HanbaiTableDefinition definition)
            => new($"A record of RakuRaku Hanbai table '{definition.Name}' can only be written by its record id. Bind the Id field to the column '{definition.KeyColumn}'.", RakuRakuErrorKind.NotSupported);

        //レコードの ID (正の整数の文字)
        static string GetId(HanbaiTableDefinition definition, List<ConnectorColumnValue> key)
        {
            if (key.Count != 1 || key[0].ColumnName != definition.KeyColumn) throw IdNotKey(definition);
            var value = key[0].Value;
            if (value != null && HanbaiValues.TryConvert(HanbaiColumnType.Number, value, out var converted) &&
                converted is decimal d && d == decimal.Truncate(d) && 0 < d && d <= long.MaxValue)
                return ((long)d).ToString(System.Globalization.CultureInfo.InvariantCulture);
            throw new RakuRakuException($"The id of the RakuRaku Hanbai record to write is missing or invalid (table '{definition.Name}').", RakuRakuErrorKind.InvalidRequest);
        }

        /// <summary>
        /// 登録・更新の values (項目 ID → 文字)。読み取り専用の列は、作成ではキー以外は値があっても送らず、キーに値があればエラー。更新の対象に入っていればエラー。
        /// 作成では値が null の列は送らない (楽楽販売の既定値になる)。更新で値が null の列は空の文字を送る。項目 ID の無い列は書けない (エラー)。
        /// </summary>
        static JsonObject CreateValues(HanbaiTableDefinition definition, IEnumerable<ConnectorColumnValue> values, bool isInsert)
        {
            var result = new JsonObject();
            foreach (var item in values)
            {
                var name = item.ColumnName;
                //明細の列は呼び出し側が details にする
                if (definition.IsDetailColumn(name)) continue;
                var column = definition.FindColumn(name)
                    ?? throw new RakuRakuException($"Table '{definition.Name}' has no column '{name}'.", RakuRakuErrorKind.InvalidRequest);
                var value = item.Value is DBNull ? null : item.Value;
                if (column.IsReadOnly || name == definition.KeyColumn)
                {
                    //作成では、楽楽販売が自分で決める列 (レコードの ID・登録日時・計算など) の値は送らない
                    //(レコードのコピーは、これらを表示しているフィールドの値も写して作成に乗せる)。キーの指定だけはエラー
                    if (isInsert && (value == null || name != definition.KeyColumn)) continue;
                    throw new RakuRakuException($"Column '{name}' of RakuRaku Hanbai table '{definition.Name}' is read-only and cannot be written.", RakuRakuErrorKind.InvalidRequest);
                }
                if (isInsert && value == null) continue;
                if (string.IsNullOrEmpty(column.ItemId))
                    throw new RakuRakuException($"Column '{name}' of RakuRaku Hanbai table '{definition.Name}' has no ItemId in the metadata file, so it cannot be written.", RakuRakuErrorKind.NotSupported);
                result[column.ItemId] = HanbaiValues.FormatForWrite(definition, column, value);
            }
            return result;
        }
    }
}
