namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽精算の自動ファイル出力の最新のファイルの取得 (<see cref="SeisanOperations.GetGeneratedFileAsync"/>) の結果。
    /// 中身はバイト列のまま (このライブラリは解析しない。CSV・タブ区切り・固定長は MS932 の文字、複数のファイルなら ZIP。形は楽楽精算の出力設定で決まる)。
    /// 取れるのはその設定の最新の 1 つだけ (前回と同じものが返ることもある。過去の分は楽楽精算の「自動ファイル出力履歴」の画面から取る)。
    /// 出力がまだ無い・直近の出力が異常終了した・ID が無いときは Failed (NotFound)。
    /// </summary>
    public sealed class SeisanGeneratedFileResult : RakuRakuOperationResult
    {
        /// <summary>ファイル名 (応答の Content-Disposition。返らなければ null)。</summary>
        public string? FileName { get; init; }

        /// <summary>応答の Content-Type (application/octet-stream など。返らなければ null)。</summary>
        public string? ContentType { get; init; }

        /// <summary>ファイルの中身 (Succeeded のとき。空のこともある)。</summary>
        public byte[]? Content { get; init; }
    }
}
