namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽請求のマスタの取込の対象 (送る type の値)。CSV の列は楽楽請求のマスタごとのテンプレートに合わせる。
    /// 楽楽精算のマスタの値とは別のもの (同じ数でも設定を共有しない)。
    /// </summary>
    public enum SeikyuMasterType
    {
        /// <summary>取引先 (1)。</summary>
        BusinessPartner = 1,
        /// <summary>社員 (2)。パスワードのメールを送るかの指定 (<see cref="SeikyuMasterImportRequest.SendPasswordMail"/>) を必ず送る。</summary>
        Employee = 2,
        /// <summary>部門 (3)。</summary>
        Department = 3,
        /// <summary>プロジェクト (4)。</summary>
        Project = 4,
        /// <summary>勘定科目 (5)。</summary>
        Account = 5,
        /// <summary>補助科目 (6)。</summary>
        SubAccount = 6,
        /// <summary>税区分 (7)。</summary>
        TaxCategory = 7,
        /// <summary>汎用マスタ (8)。汎用マスタ名を送る項目の名前が資料の表と例で違って決まらないので、このライブラリでは送らない (送る前に NotSupported)。</summary>
        GenericMaster = 8,
        /// <summary>役職 (9)。</summary>
        Position = 9,
    }
}
