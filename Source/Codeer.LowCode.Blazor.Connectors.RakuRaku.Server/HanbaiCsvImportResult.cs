namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>CSV の取込の予約 (<see cref="HanbaiCsvImporter"/> の ReserveAsync) の結果。予約まで (取り込めたかは <see cref="HanbaiCsvImporter.GetStatusAsync"/>)。</summary>
    public class HanbaiCsvImportResult
    {
        public HanbaiRequestStatus Status { get; init; }

        /// <summary>失敗の種類 (Succeeded のときは null)。</summary>
        public RakuRakuErrorKind? ErrorKind { get; init; }

        /// <summary>失敗の理由 (ログ用。API トークン・ホスト名・ファイルの中身は入らない)。</summary>
        public string Message { get; init; } = string.Empty;

        /// <summary>楽楽販売が付けた取込の処理 ID (Succeeded のとき。状況の確認に渡す)。</summary>
        public string? ProcessId { get; init; }
    }
}
