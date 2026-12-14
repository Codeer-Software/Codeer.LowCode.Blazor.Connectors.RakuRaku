namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>ファイルのアップロード (<see cref="HanbaiCsvImporter.UploadAsync"/>) の結果。</summary>
    public class HanbaiFileUploadResult
    {
        public HanbaiRequestStatus Status { get; init; }

        /// <summary>失敗の種類 (Succeeded のときは null)。</summary>
        public RakuRakuErrorKind? ErrorKind { get; init; }

        /// <summary>失敗の理由 (ログ用。API トークン・ホスト名・ファイルの中身は入らない)。</summary>
        public string Message { get; init; } = string.Empty;

        /// <summary>楽楽販売が付けたファイル ID (Succeeded のとき。取込の予約 <see cref="HanbaiCsvImporter.ReserveAsync(string, string, string, CancellationToken)"/> に渡す。楽楽販売はアップロードの翌日の 0 時にファイルを消す)。</summary>
        public string? FileId { get; init; }
    }
}
