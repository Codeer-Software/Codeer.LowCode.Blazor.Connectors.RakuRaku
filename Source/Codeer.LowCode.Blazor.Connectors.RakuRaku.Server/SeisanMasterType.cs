namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>
    /// 楽楽精算の CSV 取込の対象のマスタ (送る masterId の値)。値は楽楽販売から楽楽精算へ送る設定の資料の表から決めたもの。
    /// レート管理は値が資料から決まらないので無い。CSV の列は楽楽精算のマスタごとのテンプレートに合わせる。
    /// </summary>
    public enum SeisanMasterType
    {
        /// <summary>社員マスタ (0)。</summary>
        Employee = 0,
        /// <summary>部門マスタ (1)。</summary>
        Department = 1,
        /// <summary>役職マスタ (2)。</summary>
        Position = 2,
        /// <summary>支払先マスタ (3)。</summary>
        Payee = 3,
        /// <summary>プロジェクトマスタ (4)。</summary>
        Project = 4,
        /// <summary>承認者の設定 (18)。重複時の動作は更新 (<see cref="SeisanDuplicateAction.Update"/>) だけ。</summary>
        ApproverSetting = 18,
        /// <summary>汎用マスタ 1 (81)。</summary>
        GenericMaster1 = 81,
        /// <summary>汎用マスタ 2 (82)。</summary>
        GenericMaster2 = 82,
        /// <summary>汎用マスタ 3 (83)。</summary>
        GenericMaster3 = 83,
        /// <summary>汎用マスタ 4 (84)。</summary>
        GenericMaster4 = 84,
        /// <summary>汎用マスタ 5 (85)。</summary>
        GenericMaster5 = 85,
    }

    /// <summary>楽楽精算の CSV 取込で、同じキーのデータが既にあるときの動作 (送る duplicateKey の値)。</summary>
    public enum SeisanDuplicateAction
    {
        /// <summary>取込を飛ばす (0)。</summary>
        Skip = 0,
        /// <summary>既にあるデータを更新する (1)。</summary>
        Update = 1,
    }
}
