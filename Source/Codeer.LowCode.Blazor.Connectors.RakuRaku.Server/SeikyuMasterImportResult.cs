namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽請求のマスタの取込 (<see cref="SeikyuOperations.ReserveMasterImportAsync"/>) の結果。受け付けまで
    /// (取り込めたかは <see cref="SeikyuOperations.GetMasterImportStatusAsync"/>)。Unknown なら送り直す前に楽楽請求の「マスタインポートログ」で確かめる。
    /// </summary>
    public sealed class SeikyuMasterImportResult : RakuRakuOperationResult
    {
        /// <summary>楽楽請求が付けたマスタの取込の ID (masterImportJobId。Succeeded のとき。照会に渡す)。</summary>
        public long? MasterImportJobId { get; init; }
    }
}
