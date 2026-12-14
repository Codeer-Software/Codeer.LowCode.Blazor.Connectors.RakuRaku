using System.Globalization;
using System.Text;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽精算・楽楽請求のマスタの取込に送る CSV (MS932・改行 CRLF) を作る補助。列と並び (見出しの行を入れるか・各列の値の書式) は呼び出し側が
    /// サービスのテンプレートに合わせて決める。ここは値を CSV の書式 (',' 区切り・必要なときだけ '"' で囲む・中の '"' は重ねる) にして MS932 にするだけ。
    /// </summary>
    public static class RakuRakuCsv
    {
        static readonly Lazy<Encoding> _ms932 = new(() =>
            CodePagesEncodingProvider.Instance.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
            ?? throw new RakuRakuException("RakuRaku: the MS932 encoding is not available on this platform."));

        /// <summary>MS932 (変換できない文字は置き換えずに例外にする)。</summary>
        internal static Encoding Ms932 => _ms932.Value;

        /// <summary>
        /// 行 (列の値の並び) → MS932・CRLF の CSV のバイト列 (最後の行の後ろにも CRLF)。null の値は空。
        /// MS932 にできない文字 (絵文字・一部の異体字など) があれば、置き換えずに RakuRakuException (InvalidRequest。文言は行と列の番号だけで、値は入れない)。
        /// </summary>
        public static byte[] ToMs932(IEnumerable<IEnumerable<string?>> rows)
        {
            ArgumentNullException.ThrowIfNull(rows);
            using var stream = new MemoryStream();
            var rowNumber = 0;
            foreach (var row in rows)
            {
                rowNumber++;
                var columnNumber = 0;
                foreach (var value in row ?? Enumerable.Empty<string?>())
                {
                    columnNumber++;
                    if (1 < columnNumber) stream.WriteByte((byte)',');
                    byte[] bytes;
                    try
                    {
                        bytes = Ms932.GetBytes(Quote(value ?? string.Empty));
                    }
                    catch (EncoderFallbackException e)
                    {
                        throw new RakuRakuException(
                            $"RakuRaku CSV: row {rowNumber.ToString(CultureInfo.InvariantCulture)}, column {columnNumber.ToString(CultureInfo.InvariantCulture)} has a character that cannot be written in MS932. Replace the character.",
                            RakuRakuErrorKind.InvalidRequest, e);
                    }
                    stream.Write(bytes);
                }
                stream.WriteByte((byte)'\r');
                stream.WriteByte((byte)'\n');
            }
            return stream.ToArray();
        }

        /// <summary>バイト列が MS932 として読めるか (読めないバイトの並びがあれば false)。</summary>
        public static bool IsMs932(byte[] content)
        {
            ArgumentNullException.ThrowIfNull(content);
            try
            {
                Ms932.GetCharCount(content);
                return true;
            }
            catch (DecoderFallbackException)
            {
                return false;
            }
        }

        //区切り・'"'・改行を含む値と、前後に空白のある値 (読む側で空白を落とされないように) だけ囲む
        static string Quote(string value)
            => value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0 && (value.Length == 0 || (!char.IsWhiteSpace(value[0]) && !char.IsWhiteSpace(value[^1])))
                ? value : "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

        /// <summary>
        /// MS932 の CSV の行 (レコード) の数。'"' で囲んだ中の改行は行を分けない。最後の改行の後ろの空は数えない。見出しの行も 1 行と数える。
        /// (MS932 の 2 バイト目は 0x40 以上なので、'"'・CR・LF のバイトは文字の途中に現れない)
        /// </summary>
        internal static int CountRecords(byte[] content)
        {
            var count = 0;
            var inQuotes = false;
            var hasContent = false;
            for (var i = 0; i < content.Length; i++)
            {
                var b = content[i];
                if (b == (byte)'"')
                {
                    inQuotes = !inQuotes;
                    hasContent = true;
                }
                else if (!inQuotes && (b == (byte)'\n' || b == (byte)'\r'))
                {
                    if (b == (byte)'\r' && i + 1 < content.Length && content[i + 1] == (byte)'\n') i++;
                    count++;
                    hasContent = false;
                }
                else
                {
                    hasContent = true;
                }
            }
            return hasContent ? count + 1 : count;
        }
    }
}
