namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Server
{
    /// <summary>楽楽電子保存の取引書類区分 (transaction_doc_category)。</summary>
    public enum DenshiHozonTransactionDocCategory
    {
        /// <summary>未選択 (none)。</summary>
        None,
        /// <summary>受領 (資料の第 7 版の表記どおり "Received" で送る)。</summary>
        Received,
        /// <summary>発行 (issued)。</summary>
        Issued,
    }

    /// <summary>楽楽電子保存の保存区分 (save_category)。</summary>
    public enum DenshiHozonSaveCategory
    {
        /// <summary>未選択 (none)。</summary>
        None,
        /// <summary>電子取引 (electronic)。</summary>
        Electronic,
        /// <summary>スキャナ保存 (scanned)。</summary>
        Scanned,
    }

    /// <summary>楽楽電子保存の帳票追加項目 1 つ (楽楽電子保存に登録済みの項目だけ)。</summary>
    public sealed class DenshiHozonCustomField
    {
        /// <summary>帳票追加項目名。</summary>
        public required string Name { get; init; }

        /// <summary>値 (テキストの項目は 100 文字以内、日付の項目は yyyy-MM-dd)。</summary>
        public required string Value { get; init; }
    }

    /// <summary>
    /// 楽楽電子保存に登録するファイルと登録項目 (<see cref="DenshiHozonOperations.RegisterReportAsync"/>・<see cref="DenshiHozonOperations.RegisterPreReportAsync"/>)。
    /// 文字の項目は前後の空白・改行を楽楽電子保存が取り除く。文字数の上限 (取引先名 40・帳票種別 100・伝票番号 100・メモ 200 など) は楽楽電子保存が確かめる。
    /// </summary>
    public sealed class DenshiHozonDocument
    {
        /// <summary>ファイル名 (200 文字まで。拡張子は pdf・png・jpg・jpeg・tif・tiff・txt・csv・doc・docx・xls・xlsx・ppt・pptx・eml・msg・xdw・xbd・xct)。</summary>
        public required string FileName { get; init; }

        /// <summary>ファイルの中身。要求の全体 (ファイルと登録項目) で 4 MB まで。</summary>
        public required byte[] Content { get; init; }

        /// <summary>受領日 (received_date。帳票登録では必須。2020-01-01 から当日まで)。</summary>
        public DateOnly? ReceivedDate { get; init; }

        /// <summary>取引先名 (counterparty_name。帳票登録では必須)。</summary>
        public string? CounterpartyName { get; init; }

        /// <summary>取引書類区分 (transaction_doc_category。必須)。</summary>
        public required DenshiHozonTransactionDocCategory TransactionDocCategory { get; init; }

        /// <summary>保存区分 (save_category。必須)。</summary>
        public required DenshiHozonSaveCategory SaveCategory { get; init; }

        /// <summary>取引年月日 (transaction_date。2020-01-01 から 2099-12-31 まで)。</summary>
        public DateOnly? TransactionDate { get; init; }

        /// <summary>帳票金額 (amount。整数 13 桁・小数 6 桁まで。負の値も可。文字で送る)。</summary>
        public decimal? Amount { get; init; }

        /// <summary>通貨コード (currency。省略すると楽楽電子保存の既定の JPY)。</summary>
        public string? Currency { get; init; }

        /// <summary>事業者登録番号 (invoice_registration_number。T + 13 桁の数字)。</summary>
        public string? InvoiceRegistrationNumber { get; init; }

        /// <summary>帳票種別 (report_type_name)。</summary>
        public string? ReportTypeName { get; init; }

        /// <summary>アップロードユーザー (stored_by_name。省略すると API 連携設定の API 連携名)。</summary>
        public string? StoredByName { get; init; }

        /// <summary>ラベル名 (label。楽楽電子保存に登録済みのラベルだけ。省略すると既定のラベル)。</summary>
        public string? Label { get; init; }

        /// <summary>伝票番号 (slip_number)。</summary>
        public string? SlipNumber { get; init; }

        /// <summary>帳票メモ (memo)。</summary>
        public string? Memo { get; init; }

        /// <summary>帳票追加項目 (custom_fields。10 項目まで)。</summary>
        public IReadOnlyList<DenshiHozonCustomField> CustomFields { get; init; } = Array.Empty<DenshiHozonCustomField>();
    }
}
