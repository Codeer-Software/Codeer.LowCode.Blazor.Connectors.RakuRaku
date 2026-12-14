namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽電子保存の登録 (<see cref="DenshiHozonOperations.RegisterReportAsync"/>・<see cref="DenshiHozonOperations.RegisterPreReportAsync"/>) の結果。受け付けまで
    /// (保存できたかは <see cref="DenshiHozonOperations.GetStatusAsync"/>。メンテナンス中も受け付けて、処理は保留される)。
    /// Unknown なら登録し直す前に楽楽電子保存の画面 (帳票管理・外部取込) で確かめる。
    /// </summary>
    public sealed class DenshiHozonRegisterResult : RakuRakuOperationResult
    {
        /// <summary>楽楽電子保存が付けた ID (file_id。Succeeded のとき。状態の照会に渡す。照会できるのは 3 日間)。</summary>
        public string? FileId { get; init; }
    }

    /// <summary>楽楽電子保存の登録の処理状況 (status)。</summary>
    public enum DenshiHozonFileStatus
    {
        /// <summary>処理中 (processing)。メンテナンス中は処理が保留されてこのまま。後でもう一度照会する。</summary>
        Processing,
        /// <summary>登録が終わった (processed)。帳票登録ならタイムスタンプを付けて帳票として、外部取込なら外部取込のファイルとして保存した。</summary>
        Processed,
        /// <summary>タイムスタンプを付けられず、外部取込に保存した (timestamp_failed)。ファイルは外部取込にあるので、登録し直さずに画面で確かめる。</summary>
        TimestampFailed,
        /// <summary>登録項目に誤りがあり、保存できなかった (metadata_failed)。項目を直して登録し直す。</summary>
        MetadataFailed,
        /// <summary>そのほかのエラー (system_error)。画面で確かめる。</summary>
        SystemError,
        /// <summary>
        /// 照会の期限 (3 日) が切れたか、その ID が無い (HTTP 400 の expired_or_not_found)。登録されていないとは限らないので、画面で確かめる。
        /// </summary>
        ExpiredOrNotFound,
    }

    /// <summary>楽楽電子保存の登録の状態の照会 (<see cref="DenshiHozonOperations.GetStatusAsync"/>) の結果。</summary>
    public sealed class DenshiHozonStatusResult : RakuRakuOperationResult
    {
        /// <summary>処理状況 (Succeeded のとき)。</summary>
        public DenshiHozonFileStatus? FileStatus { get; init; }

        /// <summary>処理が終わった (処理中でない。照会の期限切れ・該当なしも含む)。</summary>
        public bool IsFinished => FileStatus is not (null or DenshiHozonFileStatus.Processing);
    }
}
