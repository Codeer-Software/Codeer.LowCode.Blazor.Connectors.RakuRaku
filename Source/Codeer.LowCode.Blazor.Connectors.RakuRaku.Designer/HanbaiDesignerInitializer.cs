using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.DataIO.Connectors;
using Codeer.LowCode.Blazor.DesignLogic;
using Codeer.LowCode.Blazor.DesignLogic.Check;
using Codeer.LowCode.Blazor.Designer.Extensibility;
using Codeer.LowCode.Blazor.Designer.Views.Windows;
using Codeer.LowCode.Blazor.SystemSettings;
using System.Globalization;
using System.Text;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Designer
{
    /// <summary>
    /// 楽楽販売のデータソースをデザイナで使うための結線 (AI 用の仕様・メタ情報の更新のメニュー・デザインチェック・デザイナ用のコネクター)。
    /// </summary>
    public static class HanbaiDesignerInitializer
    {
        const string Prefix = "Codeer.LowCode.Blazor.Connectors.RakuRaku.Designer.SpecDocs.";

        static DesignerEnvironment? _environment;

        static bool IsJapanese => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja";

        /// <summary>
        /// 楽楽販売のモジュールを設計するための AI 用の仕様ドキュメントを登録する (ai-refresh が _specs/RakuRakuHanbai.md に書き出す)。
        /// デザイナのアプリの OnStartup で、base.OnStartup(e) より前に呼ぶ。
        /// これを呼ぶと、<see cref="CreateConnectors"/> がプロジェクトのフォルダのメタ情報のファイルを使えるようになる (headless の CLI でも同じ)。
        /// </summary>
        public static void Initialize(DesignerEnvironment designerEnvironment)
        {
            _environment = designerEnvironment;
            var assembly = typeof(HanbaiDesignerInitializer).Assembly;
            foreach (var name in assembly.GetManifestResourceNames()
                         .Where(e => e.StartsWith(Prefix, StringComparison.Ordinal) && e.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                         .OrderBy(e => e, StringComparer.Ordinal))
            {
                SpecDocCatalog.RegisterEmbedded(assembly, name);
            }
        }

        /// <summary>
        /// メニュー Tools &gt; 楽楽販売のメタ情報を更新 とデザインチェックの案内を足す。デザイナのアプリの OnStartup で、base.OnStartup(e) の後に呼ぶ。
        /// </summary>
        public static void Setup(DesignerEnvironment designerEnvironment)
        {
            _environment = designerEnvironment;
            designerEnvironment.AddMainMenu(() => UpdateMetadata(designerEnvironment), "Tools",
                IsJapanese ? "楽楽販売のメタ情報を更新" : "Update RakuRaku Hanbai Metadata");
            designerEnvironment.AddCustomDesignCheckHandler(() => CheckMetadata(designerEnvironment));
        }

        /// <summary>
        /// デザイナ用のコネクター (IDbAccessorFactory の実装で DbAccessor の Connectors に渡す)。楽楽販売のデータソースごとに 1 つ。
        /// 例: <c>new DbAccessor(dataSources) { Connectors = HanbaiDesignerInitializer.CreateConnectors(dataSources) }</c>。
        /// 表の定義はプロジェクトのメタ情報のファイル (サーバー専用ファイル) から読む。プロジェクトを開いていなければ空 (楽楽販売には列の定義を返す API が無い)。
        /// 接続文字列が誤っているデータソースは飛ばす (誤りはデザインチェックとメタ情報の更新で伝える)。
        /// </summary>
        public static IDataSourceConnector[] CreateConnectors(IEnumerable<DataSource> dataSources)
        {
            var directory = GetProjectDirectory();
            if (string.IsNullOrEmpty(directory)) return Array.Empty<IDataSourceConnector>();
            var metadataFile = HanbaiMetadataFile.FromProject(directory);
            return GetValidConnections(dataSources).Select(e => (IDataSourceConnector)new HanbaiConnector(e, metadataFile)).ToArray();
        }

        //データソースの設定を読む。楽楽販売のデータソースでなければ null。接続文字列が誤っていれば null を返し、error に理由 (検証の文言。API トークン・URL は入らない)
        static HanbaiConnectionSettings? ReadSettings(DataSource dataSource, out string? error)
        {
            error = null;
            try
            {
                return HanbaiConnectionSettings.FromDataSource(dataSource);
            }
            catch (RakuRakuException e)
            {
                error = e.Message;
                return null;
            }
        }

        //接続文字列が誤っているデータソースは飛ばす (例外にするとプロジェクトを開いた時点でデザイナが止まる)
        static List<HanbaiConnection> GetValidConnections(IEnumerable<DataSource> dataSources)
        {
            var list = new List<HanbaiConnection>();
            foreach (var dataSource in dataSources)
            {
                if (ReadSettings(dataSource, out _) == null) continue;
                try
                {
                    list.AddRange(HanbaiConnection.FromDataSources([dataSource]));
                }
                catch (RakuRakuException)
                {
                    //ReadSettings で検証済みなので来ないはずだが、デザイナを止めない
                }
            }
            return list;
        }

        //楽楽販売のデータソースを使うモジュールがあれば、メタ情報・接続文字列・モジュールの表の誤りの直し方を伝える
        //(本体のチェックは「テーブルが存在しません」とだけ言うので、何をすればよいかが分からない)
        static List<DesignCheckInfo> CheckMetadata(DesignerEnvironment environment)
        {
            var result = new List<DesignCheckInfo>();
            var directory = GetProjectDirectory();
            if (string.IsNullOrEmpty(directory)) return result;
            var modules = environment.GetDesignData().Modules.ToList();
            var used = modules.Select(e => e.DataSourceName).ToHashSet();
            foreach (var dataSource in environment.GetDesignerSettings().DataSources)
            {
                if (!used.Contains(dataSource.Name)) continue;
                var settings = ReadSettings(dataSource, out var error);
                if (error != null)
                {
                    result.Add(Message(
                        $"楽楽販売のデータソース '{dataSource.Name}' の接続文字列に誤りがあります: {error}",
                        $"The connection string of the RakuRaku Hanbai data source '{dataSource.Name}' is invalid: {error}"));
                    continue;
                }
                //表 (Tables) を 1 つも書いていないデータソースは、メタ情報を更新しても表が出ないので案内しない
                if (settings == null || settings.Tables.Count == 0) continue;

                if (DesignDataFileManager.ReadProjectServerFile(directory, HanbaiMetadataFile.GetFileName(dataSource.Name)) == null)
                {
                    result.Add(Message(
                        $"楽楽販売のデータソース '{dataSource.Name}' のメタ情報がありません。メニューの Tools > 楽楽販売のメタ情報を更新 を実行してください。",
                        $"There is no RakuRaku Hanbai metadata for the data source '{dataSource.Name}'. Run Tools > Update RakuRaku Hanbai Metadata."));
                    continue;
                }

                //モジュールが使う表ごとに、表の定義が作れるか (Tables に無い・メタ情報に無い・キーの列が決まっていない・ファイルの書き方の誤り) を確かめる
                HanbaiConnector connector;
                try
                {
                    connector = new HanbaiConnector(HanbaiConnection.FromDataSources([dataSource]).Single(), HanbaiMetadataFile.FromProject(directory));
                }
                catch (RakuRakuException)
                {
                    continue;
                }
                var tables = modules.Where(e => e.DataSourceName == dataSource.Name && !string.IsNullOrEmpty(e.DbTable))
                    .Select(e => e.DbTable).Distinct(StringComparer.Ordinal).OrderBy(e => e, StringComparer.Ordinal);
                foreach (var table in tables)
                {
                    try
                    {
                        //メタ情報のファイルを読むだけ (楽楽販売には送らない)
                        connector.GetTableDefinitionAsync(table).GetAwaiter().GetResult();
                    }
                    catch (RakuRakuException e)
                    {
                        result.Add(Message(
                            $"楽楽販売のデータソース '{dataSource.Name}' の表 '{table}' を使えません: {e.Message}",
                            $"The table '{table}' of the RakuRaku Hanbai data source '{dataSource.Name}' cannot be used: {e.Message}"));
                    }
                }
            }
            return result;
        }

        static DesignCheckInfo Message(string japanese, string english)
            => new AppSettingsDesignCheckInfo { Message = IsJapanese ? japanese : english };

        static string? GetProjectDirectory()
        {
            if (_environment == null) return null;
            try
            {
                return _environment.CurrentFileDirectory;
            }
            catch (NullReferenceException)
            {
                //プロジェクトを開いていない
                return null;
            }
        }

        static async void UpdateMetadata(DesignerEnvironment environment)
        {
            try
            {
                var directory = GetProjectDirectory();
                if (string.IsNullOrEmpty(directory)) return;

                //接続文字列の誤りはここで例外になり、下の catch で表示する
                var connections = HanbaiConnection.FromDataSources(environment.GetDesignerSettings().DataSources);
                if (connections.Count == 0)
                {
                    environment.ShowToast(IsJapanese ? "楽楽販売のデータソースがありません。" : "There is no RakuRaku Hanbai data source.", false);
                    return;
                }
                var report = new StringBuilder();
                foreach (var connection in connections)
                {
                    var updated = await HanbaiMetadataFile.UpdateAsync(connection, directory);
                    AppendReport(report, connection.Settings.Name, updated);
                }

                environment.RefreshDatabase();
                environment.ShowToast(IsJapanese ? "楽楽販売のメタ情報を更新しました。" : "RakuRaku Hanbai metadata has been updated.", true);
                //足した列・無くなった見出し・キーの列の決まっていない表は、人がファイルを直す所なので更新のあとで見せる (更新は済んでいる)
                if (report.Length != 0)
                {
                    var header = IsJapanese
                        ? "楽楽販売のメタ情報を更新しました。次の点を確かめて、メタ情報のファイル (ServerFiles) を直してください。"
                        : "The RakuRaku Hanbai metadata has been updated. Check the following and fix the metadata file (ServerFiles).";
                    MessageWindow.Show(header + Environment.NewLine + Environment.NewLine + report.ToString().TrimEnd(),
                        IsJapanese ? "楽楽販売のメタ情報" : "RakuRaku Hanbai Metadata");
                }
            }
            catch (Exception e)
            {
                MessageWindow.Show(e.Message, "Error");
            }
        }

        static void AppendReport(StringBuilder report, string dataSourceName, HanbaiMetadataUpdateResult updated)
        {
            static string Join(IEnumerable<string> headers) => string.Join(", ", headers.Select(e => "'" + e + "'"));
            foreach (var table in updated.Tables)
            {
                var lines = new List<string>();
                if (table.IsNewTable) lines.Add(IsJapanese ? "新しい表として足しました。" : "Added as a new table.");
                if (table.AddedHeaders.Count != 0)
                    lines.Add(IsJapanese
                        ? $"文字の列として足した見出し (型と項目 ID を直す): {Join(table.AddedHeaders)}"
                        : $"Headers added as text columns (fix Type and ItemId): {Join(table.AddedHeaders)}");
                if (table.MissingHeaders.Count != 0)
                    lines.Add(IsJapanese
                        ? $"CSV エクスポートに無くなった見出し (ファイルから列を消すか、楽楽販売の一覧画面設定を戻すまで、この表は読めない): {Join(table.MissingHeaders)}"
                        : $"Headers no longer in the CSV export (the table cannot be read until the columns are removed from the file or the list setting is restored): {Join(table.MissingHeaders)}");
                if (table.KeyColumnMissing)
                    lines.Add(IsJapanese
                        ? "キーの列 (KeyColumn) が決まっていません。レコードの ID の列の名前を書くまで、この表は使えません。"
                        : "KeyColumn is not set. The table cannot be used until the name of the column of the record id is written.");
                if (lines.Count == 0) continue;
                report.Append('[').Append(dataSourceName).Append(" / ").Append(table.Name).Append(']').AppendLine();
                foreach (var line in lines) report.Append("- ").AppendLine(line);
                report.AppendLine();
            }
        }
    }
}
