namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>楽楽精算のマスタの CSV 取込の予約 (<see cref="SeisanOperations.ReserveMasterImportAsync"/>) の中身。</summary>
    public sealed class SeisanMasterImportRequest
    {
        /// <summary>取込先のマスタ。</summary>
        public required SeisanMasterType MasterType { get; init; }

        /// <summary>同じキーのデータが既にあるときの動作 (既定は飛ばす。承認者の設定は更新だけ)。</summary>
        public SeisanDuplicateAction OnDuplicate { get; init; } = SeisanDuplicateAction.Skip;

        /// <summary>取込と同時にパスワード設定のメールを送る (社員マスタだけ。ほかのマスタで true なら送る前に断る)。</summary>
        public bool SendPasswordEmail { get; init; }

        /// <summary>CSV に無いカテゴリを新しく作る (支払先・プロジェクト・汎用マスタだけ。既定は false = 無いカテゴリはエラー。ほかのマスタで true なら送る前に断る)。</summary>
        public bool CreateCategories { get; init; }

        /// <summary>ファイル名 (.csv。フォルダは含めない。楽楽精算の資料は英数字を勧めている)。</summary>
        public required string FileName { get; init; }

        /// <summary>CSV の中身 (MS932・改行 CRLF。5 MB・50,000 行 (見出しの行を含む) まで。<see cref="RakuRakuCsv.ToMs932"/> で作れる)。</summary>
        public required byte[] Content { get; init; }
    }
}
