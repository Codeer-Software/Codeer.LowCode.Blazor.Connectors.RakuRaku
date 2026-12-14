namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽精算・楽楽請求・楽楽電子保存の操作の結果の共通部分。失敗は例外にせず、ここで返す
    /// (呼び出し側が cancellationToken で取り消したときだけは OperationCanceledException)。
    /// </summary>
    public abstract class RakuRakuOperationResult
    {
        public RakuRakuRequestStatus Status { get; init; }

        /// <summary>失敗の種類 (Succeeded のときは null)。</summary>
        public RakuRakuErrorKind? ErrorKind { get; init; }

        /// <summary>失敗の理由 (ログ用。API トークン・ホスト名・送った CSV やファイル・応答の中身は入らない)。</summary>
        public string Message { get; init; } = string.Empty;

        /// <summary>
        /// サービスがエラーの応答で返したメッセージ (入力チェックの指摘など。返らなければ空)。
        /// 送った値がそのまま含まれることがあるので <see cref="Message"/> には入れていない。ログに出すか・利用者に見せるかは呼び出し側が決める。
        /// </summary>
        public IReadOnlyList<string> ServiceMessages { get; init; } = Array.Empty<string>();

        /// <summary>Status が Succeeded。</summary>
        public bool IsSucceeded => Status == RakuRakuRequestStatus.Succeeded;
    }
}
