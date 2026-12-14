using System.Net;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>楽楽シリーズとの連携の失敗の種類。</summary>
    public enum RakuRakuErrorKind
    {
        /// <summary>設定の誤り・このコネクターが扱えない操作。</summary>
        NotSupported,
        /// <summary>認証に失敗した (API トークンが違う・無効。401)。</summary>
        Authentication,
        /// <summary>使えない (API 連携オプションが未契約 (402)・アクセスが拒否された (403)。接続元の IP の許可を確かめる)。</summary>
        Forbidden,
        /// <summary>対象が無い (404。URL の誤り・指定したレコードが無い)。</summary>
        NotFound,
        /// <summary>要求の誤り・楽楽シリーズの入力チェックのエラー (400・413 など)。</summary>
        InvalidRequest,
        /// <summary>ほかの更新と衝突した (読んだときから変わっていた)。</summary>
        Conflict,
        /// <summary>楽楽シリーズ側・通信の障害 (429・5xx・メンテナンス中・つながらない)。</summary>
        ServiceUnavailable,
        /// <summary>書き込みを送ったあと結果を受け取れなかった。楽楽シリーズ側で処理されたかどうかは分からない。</summary>
        WriteResultUnknown,
        /// <summary>上のどれにも当たらない応答 (想定外の形の応答など)。</summary>
        Unknown,
    }

    /// <summary>楽楽シリーズとの連携の失敗。メッセージに API トークン・ホスト名は入らない。</summary>
    public class RakuRakuException : Exception
    {
        public RakuRakuErrorKind Kind { get; }

        /// <summary>HTTP ステータス (応答を受け取っていれば)。</summary>
        public HttpStatusCode? StatusCode { get; }

        /// <summary>楽楽シリーズのエラーコード (応答の errors.code。読めたとき)。</summary>
        public string? ErrorCode { get; }

        //楽楽精算・楽楽請求・楽楽電子保存のエラーの応答のメッセージ (文言に入れず、結果の ServiceMessages に渡す)
        internal IReadOnlyList<string> ServiceMessages { get; init; } = Array.Empty<string>();

        public RakuRakuException(string message, RakuRakuErrorKind kind = RakuRakuErrorKind.NotSupported, Exception? innerException = null)
            : base(message, innerException)
        {
            Kind = kind;
        }

        public RakuRakuException(string message, RakuRakuErrorKind kind, HttpStatusCode? statusCode, string? errorCode, Exception? innerException = null)
            : base(message, innerException)
        {
            Kind = kind;
            StatusCode = statusCode;
            ErrorCode = errorCode;
        }
    }
}
