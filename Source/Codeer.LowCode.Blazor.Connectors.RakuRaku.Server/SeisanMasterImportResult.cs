namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽精算のマスタの CSV 取込の予約 (<see cref="SeisanOperations.ReserveMasterImportAsync"/>) の結果。予約まで
    /// (取り込めたかは <see cref="SeisanOperations.GetMasterImportStatusAsync"/>)。Unknown なら予約し直す前に楽楽精算の画面で取込の状況を確かめる。
    /// </summary>
    public sealed class SeisanMasterImportResult : RakuRakuOperationResult
    {
        /// <summary>楽楽精算が付けた取込の処理 ID (Succeeded のとき。返ったままの文字で、先頭の 0 も保つ。照会に渡す)。</summary>
        public string? ProcessId { get; init; }
    }
}
