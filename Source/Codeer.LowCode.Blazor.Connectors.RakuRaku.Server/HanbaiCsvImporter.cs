using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽販売の CSV の取込 (データソースの口ではない。サーバーの処理から呼ぶ)。
    /// 取込は楽楽販売の画面で作った「CSV 取込設定」(取込設定 ID = importId) に従って楽楽販売が後で行うので、ここでは予約と状況の確認だけをする:
    /// <list type="bullet">
    /// <item><see cref="UploadAsync"/> (ファイルアップロード API) → ファイル ID → <see cref="ReserveAsync"/> (CSV ファイルインポート API) → 処理 ID</item>
    /// <item><see cref="UploadAndReserveAsync"/> (CSV データインポート API。アップロードと予約を 1 回で) → 処理 ID</item>
    /// <item><see cref="GetStatusAsync"/> (CSV インポート状況確認 API) → 状態・取り込めた件数・取り込めなかった件数</item>
    /// </list>
    /// 失敗は例外にせず結果で返す (送る前の確かめで断ったもの・楽楽販売のエラー・通信の失敗)。アップロードと予約は送り直さない
    /// (送った後に応答を受け取れなければ <see cref="HanbaiRequestStatus.Unknown"/>。予約が通ったかは楽楽販売の画面で確かめてから予約し直す)。状況の確認は読み出しと同じくやり直す。
    /// ファイルは 2 MB まで (送る前に断る)。要求数の制御は同じ接続 (<see cref="HanbaiConnection"/>) の読み書きと共有する。
    /// 表の名前は接続文字列の Tables の名前 (その DB の dbSchemaId に送る)。取り込んだ行・失敗した行の中身は API で返らない (楽楽販売の画面のエラーデータで見る)。
    /// </summary>
    public sealed class HanbaiCsvImporter
    {
        readonly HanbaiConnection _connection;

        public HanbaiCsvImporter(HanbaiConnection connection)
        {
            _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        }

        /// <summary>
        /// ファイルを楽楽販売にアップロードする (ファイルアップロード API)。成功ならファイル ID。
        /// 楽楽販売はアップロードしたファイルを翌日の 0 時に消す。結果が Unknown のときは、もう一度アップロードしてよい (使われないファイルが 1 つ残るだけ)。
        /// </summary>
        /// <param name="fileName">ファイル名 (拡張子 .csv。パスは含めない)。</param>
        /// <param name="content">ファイルの中身 (文字コードは取込設定に合わせて呼び出し側が決める)。</param>
        public async Task<HanbaiFileUploadResult> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
        {
            if (CheckFile(fileName, content) is { } invalid)
                return new HanbaiFileUploadResult { Status = HanbaiRequestStatus.Failed, ErrorKind = RakuRakuErrorKind.InvalidRequest, Message = invalid };
            try
            {
                var response = await _connection.Client.SendAsync(HanbaiApi.FileUploadPath, () =>
                {
                    var body = new MultipartFormDataContent();
                    body.Add(FilePart(content), "uploadFile", fileName);
                    return body;
                }, false, cancellationToken);
                var fileId = HanbaiApi.ReadNumericId(HanbaiApi.ReadJson(response, false), "fileId");
                if (fileId == null)
                    return new HanbaiFileUploadResult
                    {
                        Status = HanbaiRequestStatus.Unknown,
                        ErrorKind = RakuRakuErrorKind.WriteResultUnknown,
                        Message = "RakuRaku Hanbai CSV import: the file was uploaded but no file id was returned. Upload the file again.",
                    };
                return new HanbaiFileUploadResult { Status = HanbaiRequestStatus.Succeeded, FileId = fileId };
            }
            catch (RakuRakuException e)
            {
                return e.Kind == RakuRakuErrorKind.WriteResultUnknown
                    ? new HanbaiFileUploadResult
                    {
                        Status = HanbaiRequestStatus.Unknown,
                        ErrorKind = e.Kind,
                        Message = "RakuRaku Hanbai CSV import: the file was sent but the result was not received. Whether it was uploaded is unknown. Upload the file again.",
                    }
                    : new HanbaiFileUploadResult { Status = HanbaiRequestStatus.Failed, ErrorKind = e.Kind, Message = e.Message };
            }
        }

        /// <summary>
        /// アップロードしたファイルの取込を予約する (CSV ファイルインポート API)。成功なら処理 ID。予約まで (取り込めたかは <see cref="GetStatusAsync"/>)。
        /// </summary>
        /// <param name="tableName">接続文字列の Tables の表の名前 (取込先の DB)。</param>
        /// <param name="importId">楽楽販売の CSV 取込設定の ID (数字)。</param>
        /// <param name="fileId"><see cref="UploadAsync"/> が返したファイル ID。</param>
        public async Task<HanbaiCsvImportResult> ReserveAsync(string tableName, string importId, string fileId, CancellationToken cancellationToken = default)
        {
            if (CheckIds(tableName, importId, out var dbSchemaId) is { } invalid) return Failed(invalid);
            if (!IsNumericId(fileId)) return Failed("FileId must be the file id returned by the upload (digits).");
            return await ReserveCoreAsync(() => _connection.Client.PostAsync(HanbaiApi.CsvImportPath, HanbaiApi.CsvImportRequest(dbSchemaId!, importId, fileId), false, cancellationToken));
        }

        /// <summary>
        /// ファイルを送って取込を予約する (CSV データインポート API。アップロードと予約を 1 回で)。成功なら処理 ID。予約まで (取り込めたかは <see cref="GetStatusAsync"/>)。
        /// </summary>
        /// <param name="tableName">接続文字列の Tables の表の名前 (取込先の DB)。</param>
        /// <param name="importId">楽楽販売の CSV 取込設定の ID (数字)。</param>
        /// <param name="fileName">ファイル名 (拡張子 .csv。パスは含めない)。</param>
        /// <param name="content">CSV の中身 (文字コードは取込設定に合わせて呼び出し側が決める)。</param>
        public async Task<HanbaiCsvImportResult> UploadAndReserveAsync(string tableName, string importId, string fileName, byte[] content, CancellationToken cancellationToken = default)
        {
            if (CheckIds(tableName, importId, out var dbSchemaId) is { } invalid) return Failed(invalid);
            if (CheckFile(fileName, content) is { } invalidFile) return Failed(invalidFile);
            var json = HanbaiClient.ToJsonText(HanbaiApi.CsvDataImportJson(dbSchemaId!, importId));
            return await ReserveCoreAsync(() => _connection.Client.SendAsync(HanbaiApi.CsvDataImportPath, () =>
            {
                var body = new MultipartFormDataContent();
                var jsonPart = new ByteArrayContent(Encoding.UTF8.GetBytes(json));
                jsonPart.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
                body.Add(jsonPart, "json");
                body.Add(FilePart(content), "uploadFile", fileName);
                return body;
            }, false, cancellationToken));
        }

        /// <summary>取込の状況を読む (CSV インポート状況確認 API)。読み出しなので、混み合い・通信の失敗はやり直す。</summary>
        /// <param name="processId">予約が返した処理 ID。</param>
        public async Task<HanbaiCsvImportStatusResult> GetStatusAsync(string processId, CancellationToken cancellationToken = default)
        {
            if (!IsNumericId(processId))
                return new HanbaiCsvImportStatusResult { Status = HanbaiRequestStatus.Failed, ErrorKind = RakuRakuErrorKind.InvalidRequest, Message = "RakuRaku Hanbai CSV import: ProcessId must be the process id returned by the reservation (digits)." };
            try
            {
                var response = await _connection.Client.PostAsync(HanbaiApi.CheckCsvImportPath, HanbaiApi.CheckCsvImportRequest(processId), true, cancellationToken);
                return ReadStatus(HanbaiApi.ReadJson(response, true));
            }
            catch (RakuRakuException e)
            {
                return new HanbaiCsvImportStatusResult { Status = HanbaiRequestStatus.Failed, ErrorKind = e.Kind, Message = e.Message };
            }
        }

        // ---------------------------------------------------------------- 中

        async Task<HanbaiCsvImportResult> ReserveCoreAsync(Func<Task<HanbaiResponse>> send)
        {
            try
            {
                var processId = HanbaiApi.ReadNumericId(HanbaiApi.ReadJson(await send(), false), "processId");
                if (processId == null) return Unknown("the reservation was accepted but no process id was returned.");
                return new HanbaiCsvImportResult { Status = HanbaiRequestStatus.Succeeded, ProcessId = processId };
            }
            catch (RakuRakuException e)
            {
                return e.Kind == RakuRakuErrorKind.WriteResultUnknown
                    ? Unknown("the reservation was sent but the result was not received. Whether it was accepted is unknown.")
                    : new HanbaiCsvImportResult { Status = HanbaiRequestStatus.Failed, ErrorKind = e.Kind, Message = e.Message };
            }
        }

        static HanbaiCsvImportResult Failed(string message)
            => new() { Status = HanbaiRequestStatus.Failed, ErrorKind = RakuRakuErrorKind.InvalidRequest, Message = "RakuRaku Hanbai CSV import: " + message };

        static HanbaiCsvImportResult Unknown(string message)
            => new()
            {
                Status = HanbaiRequestStatus.Unknown,
                ErrorKind = RakuRakuErrorKind.WriteResultUnknown,
                Message = "RakuRaku Hanbai CSV import: " + message + " Check the CSV import status in RakuRaku Hanbai before reserving again.",
            };

        //表の名前 → dbSchemaId と、取込設定の ID
        string? CheckIds(string tableName, string importId, out string? dbSchemaId)
        {
            dbSchemaId = null;
            if (string.IsNullOrEmpty(tableName) || !_connection.Settings.Tables.TryGetValue(tableName, out var table))
                return $"table '{tableName}' is not in Tables of the connection string of data source '{_connection.Settings.Name}'.";
            if (!IsNumericId(importId)) return "ImportId must be the id of a CSV import setting of RakuRaku Hanbai (digits).";
            dbSchemaId = table.DbSchemaId;
            return null;
        }

        //ファイル名 (パス・改行・引用符を含まない .csv) と大きさ (空でなく 2 MB まで)
        static string? CheckFile(string fileName, byte[] content)
        {
            if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName) || fileName.IndexOfAny(new[] { '/', '\\', '"' }) >= 0 || fileName.Any(char.IsControl) ||
                !fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                return "RakuRaku Hanbai CSV import: the file name must be a name ending with .csv (without a folder).";
            if (content == null || content.Length == 0) return "RakuRaku Hanbai CSV import: the file is empty.";
            if (HanbaiApi.MaxImportFileBytes < content.Length)
                return $"RakuRaku Hanbai CSV import: the file is larger than {RakuRakuApiSupport.FormatBytes(HanbaiApi.MaxImportFileBytes)}. Split the file.";
            return null;
        }

        static ByteArrayContent FilePart(byte[] content)
        {
            var part = new ByteArrayContent(content);
            part.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
            return part;
        }

        static bool IsNumericId(string? text) => !string.IsNullOrEmpty(text) && text.Length <= 18 && text.All(char.IsAsciiDigit);

        //状況の応答: processStatus と、nowCondition・progress・succeedCount・failureCount (仮定: 直下か items の中。数は数か数字の文字)。
        //終わったか (IsFinished) は nowCondition で決めるので、nowCondition の無い応答は想定外の応答 (受け入れると終わったことが分からないまま待ち続ける)
        static HanbaiCsvImportStatusResult ReadStatus(JsonElement root)
        {
            HanbaiApi.TryGetItems(root, out var items);
            string? Text(string name) => HanbaiApi.GetString(root, name) ?? (items.ValueKind == JsonValueKind.Object ? HanbaiApi.GetString(items, name) : null);
            int? Number(string name)
            {
                var text = Text(name);
                if (text == null) return null;
                return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : throw Unexpected();
            }
            static RakuRakuException Unexpected() => new("RakuRaku Hanbai CSV import: the response of the import status has an unexpected form.", RakuRakuErrorKind.Unknown);

            var processStatus = Text("processStatus");
            HanbaiCsvImportCondition? condition = Number("nowCondition") switch
            {
                null => null,
                var value when Enum.IsDefined(typeof(HanbaiCsvImportCondition), value.Value) => (HanbaiCsvImportCondition)value.Value,
                _ => throw Unexpected(),
            };
            if (condition == null) throw Unexpected();
            return new HanbaiCsvImportStatusResult
            {
                Status = HanbaiRequestStatus.Succeeded,
                ProcessStatus = processStatus,
                Condition = condition,
                Progress = Number("progress"),
                SucceedCount = Number("succeedCount"),
                FailureCount = Number("failureCount"),
            };
        }
    }
}
