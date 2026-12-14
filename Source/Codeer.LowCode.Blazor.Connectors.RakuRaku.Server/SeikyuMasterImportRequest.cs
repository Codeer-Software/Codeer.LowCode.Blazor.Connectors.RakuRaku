namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>楽楽請求のマスタの取込 (<see cref="SeikyuOperations.ReserveMasterImportAsync"/>) の中身。</summary>
    public sealed class SeikyuMasterImportRequest
    {
        /// <summary>取込先のマスタ (汎用マスタは送れない)。</summary>
        public required SeikyuMasterType MasterType { get; init; }

        /// <summary>CSV の 1 行目 (見出し) を飛ばして 2 行目から取り込む (isSkippedFirstLine)。見出しの無い CSV で true にすると 1 件目が取り込まれないので、必ず指定させる。</summary>
        public required bool SkipFirstLine { get; init; }

        /// <summary>社員の登録に成功したらパスワードのメールを送る (isSendPasswordMail。社員のときだけ送る。ほかのマスタで true なら送る前に断る)。</summary>
        public bool SendPasswordMail { get; init; }

        /// <summary>ファイル名 (.csv。フォルダは含めない)。</summary>
        public required string FileName { get; init; }

        /// <summary>CSV の中身 (MS932。10 MB まで。<see cref="RakuRakuCsv.ToMs932"/> で作れる)。</summary>
        public required byte[] Content { get; init; }
    }
}
