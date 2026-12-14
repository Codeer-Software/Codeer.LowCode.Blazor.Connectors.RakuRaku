namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>CSV の取込の要求 (ファイルのアップロード・取込の予約・状況の確認) の結果の種類。</summary>
    public enum HanbaiRequestStatus
    {
        /// <summary>楽楽販売が受け付けた (取込の予約なら予約まで。取り込めたかは <see cref="HanbaiCsvImporter.GetStatusAsync"/> で確かめる)。</summary>
        Succeeded,
        /// <summary>受け付けられていない (送る前の確かめで断った・楽楽販売がエラーを返した・送れなかった)。</summary>
        Failed,
        /// <summary>送ったが結果を受け取れなかった。受け付けられたかどうかは分からない (送り直さない)。</summary>
        Unknown,
    }
}
