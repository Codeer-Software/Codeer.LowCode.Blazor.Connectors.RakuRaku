# 楽楽シリーズ ｜ API調査書

**Elaphos（Codeer.LowCode.Blazor）向け**　2026年12月14日調査　｜　対象6製品　｜　公開資料を確認、実テナント未検証

## 1. どこまで連携できるか

**案件をCLBで確定したら楽楽精算にプロジェクトを登録し、後日、計上済み経費を案件別に表示する。** 最初のデモに適している。取引先や案件の元データは自社DB、kintone、NetSuite、楽楽販売のいずれにも置ける。製品ごとに方向、受付の意味、照合手段が異なる。

| 製品 | CLBで提供する操作案 | 公開情報で確認できた範囲 | 残る条件 |
|---|---|---|---|
| 楽楽販売 | 受注一覧・詳細、業務画面から登録・更新 | CSV系5操作とレコード系4操作 | 顧客DBの項目ID、権限、ページ境界、更新時の副作用 |
| 楽楽精算 | 案件を登録、作成済み仕訳を取込、申請明細CSVを生成 | HTTP 3操作と画面用CSV | マスタ予約のJSON型、重複時の計数、仕訳のレイアウト |
| 楽楽明細 | CLB帳票を請求先ごとに渡し発行状況を確認 | CSV・PDF、顧客連携、発行運用 | WebAPI詳細資料、発行保留・通知抑止の条件 |
| 楽楽請求 | 取引先・案件を同期、受領側の計上／支払仕訳を取得 | マスタと仕訳の手順、主要項目 | 仕訳等で仕様表と実行例が不一致 |
| 楽楽勤怠 | 社員・打刻履歴・PCログを送る | 対象データと方向 | 通信仕様、重複・訂正と締め済み期間の扱い |
| 楽楽電子保存 | PDFと検索項目を保存し、登録結果を追跡 | 2種類の登録と状態照会 | テナントのラベル、書類区分、大きさ、失敗時の確認 |

[ラクスの製品一覧](https://www.rakus.co.jp/rakurakucloud/)にある製品のうち上の6製品を今回の設計対象とした。**楽楽明細は発行側、楽楽請求は受領側**。一方が発行した請求書を別サービスで扱えるという[製品間の連携例](https://www.rakus.co.jp/rakurakucloud/meisai/faq/api/rakuraku-cloud-integration.php)だけでは、CLBから同じ操作ができるとは判断できない。

### 調査結果の読み方

- **仕様記載**　公式マニュアルに操作方法・パスがある。実機で正常応答を確認した印ではない。
- **要照合**　同じ資料内の記載差、サンプル依存またはパラメータ型などの未確定事項がある。候補を切り替えて送信しない。
- **要資料**　機能情報を確認。HTTPのパス、項目、権限等を補う資料が必要。
- **対象外**　危険性や初期用途を考慮してCLBから公開しない。未確認の機能について製品自体に存在しないとは断定しない。

ZIP内の `contract/operations.json` はこの区分を機械可読にした調査台帳。機能候補も含むため、行数はAPI数を表さない。各節のURLは末尾 `/` を含む基底と先頭 `/` を持たない相対パスに分けた。

### 通信条件の早見表

| 製品 | 基底URL | 認証ヘッダー | リクエスト制限と例外 |
|---|---|---|---|
| 販売 | `https://{domain}/{account}/` | `X-HD-apitoken` | 毎分20件に関する区分あり。個別章でCSVは2 MB。詳細は第2節 |
| 精算 | `https://{domain}/{account}/api/v1/` | `X-RS-apitoken` | 1アカウント毎分20件。CSV 5 MB・5万行。保守中に200 HTMLあり |
| 明細 | 要資料 | トークンの発行方法まで確認 | 画面での上限をAPIに転用しない |
| 請求 | `https://{domain}/{tenant}/api/v1/` | `X-SK-apitoken` | 1アカウント毎分20件。CSV 10 MB。保守中は503 |
| 勤怠 | 要資料 | 要資料 | 取込単位と上限を個別確認 |
| 電子保存 | `https://api.rakuraku-e-hozon.jp/{tenant}/` | `X-WB-apitoken` | 1要求4 MB以下、毎分60件以下、直列。保守中は受け付けて処理を保留 |

## 2. 楽楽販売 ｜ データソースと一括取込

根拠は[API連携マニュアル 2026年9月版・1～7章、9～17章](https://success-navi.rakurakuhanbai.jp/hubfs/hanbai/site/general/dlsiryo/RHCS_030_API%E9%80%A3%E6%90%BA%E3%83%9E%E3%83%8B%E3%83%A5%E3%82%A2%E3%83%AB.pdf)、[製品FAQ](https://www.rakus.co.jp/rakurakucloud/hanbai/faq/function/api-integration.php)、[読み取り専用への制限に関するFAQ](https://success-navi.rakurakuhanbai.jp/faq/detail/2532)。API連携オプション、接続元IPの許可、対象ユーザーのトークンを準備。以下はいずれも **POST**。通常はUTF-8 JSON、ファイル送信はmultipart。

| 相対パス | 入力の要点 | 応答と注意 |
|---|---|---|
| `api/csvexport/version/v1` | `dbSchemaId`、任意の `searchId`、`listId`、`limit`、`offset` | UTF-8の見出し付きCSV。エラー時のJSONと区別 |
| `apirecord/view/version/v1` | `dbSchemaId`、`id` または `keyId`、`responseType`、必要に応じ `viewId` | `responseType=0` で項目IDをキーに取得。明細は `details` |
| `apirecord/regist/version/v1` | `dbSchemaId`、`values`、条件により `approvalFlowId`、`keyMode` | 登録先の `id`、キー利用時の `keyId` |
| `apirecord/update/version/v1` | DB、対象ID、`values`。明細キーは `updateDetailKeyId` 等 | 更新したID。明細キー不一致で追加され得る |
| `apirecord/delete/version/v1` | DB、対象の `id` または `keyId` | 初期公開対象外 |
| `api/fileupload/version/v1` | multipartの `uploadFile` | 一時 `fileId`。アップロードから1日後の深夜に削除 |
| `api/csvimport/version/v1` | `dbSchemaId`、`importId`、`fileId` | 取込予約。数値の `processId` を保存 |
| `api/csvdataimport/version/v1` | `json` 部にDBと取込設定、`uploadFile` 部にCSV | ファイル転送と予約を1要求で実行し `processId` を取得 |
| `api/checkcsvimportprocess/version/v1` | `processId` | `processStatus` と `items` 内の進捗・件数を確認 |

**読み取り。** 一覧の絞り込みは保存済み設定のIDを指定する。任意のWHEREやORDER BYを受け付ける仕様は確認できない。limitの既定は10、最大200で、数えるのは親レコード。offset省略時は先頭。明細行を含むCSVの物理行数を次ページ位置にしない。列定義を自動列挙する操作は上記に含まれない。管理画面のAPIパラメータ情報と実際のCSV見出しを突合する。見出しと単件JSONの項目IDも別に管理する。

**権限と副作用。** トークンを参照専用に制限できない。マニュアル第14～17章には、画面での項目編集や参照の権限を持たないユーザーのトークンでも、レコードAPIでは操作できる場合が明記されている。顧客に見せる行・列はCLB側で制限する。登録・更新後の自動処理は走らず、通知は設定に依存する。CSV取込後に自動処理を実行する設定がある場合は別途確認。レコードAPIを使ったファイル・画像の直接登録は初期対象外。

**非同期取込。** `wait`、`active`、`complete` に加えて `nowCondition` の強制終了、`succeedCount`、`failureCount` を判定する。エラー行は画面で照合。取込後の自動処理を指定する場合は5,000件が上限。CSVデータインポートの章ではプロの場合20,000件とある。一般の制限章は2 MB、プロで10 MBとする一方、個別のCSV操作では2 MBとある。大きい値の適用可否を確かめるまでは2 MB以内とする。回数もCSV系、変更系、単件参照の各枠とアカウントの記述があるため、当初は合算20件以下で運用する。

## 3. 楽楽精算 ｜ マスタ送信と仕訳回収

[マスタ取込・状況照会](https://success-navi.rakurakucloud.jp/seisan/manual/detail/1246)・[楽楽販売から送る場合のJSON指定](https://success-navi.rakurakuhanbai.jp/manual/detail/1080)・[仕訳出力](https://success-navi.rakurakucloud.jp/seisan/manual/detail/1236)・[申請明細の画面取込](https://success-navi.rakurakucloud.jp/seisan/manual/detail/1538)・[保守応答](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2493)

| メソッドと相対パス | 通信内容 | 正しい完了判定 |
|---|---|---|
| `POST csvimport` | multipart。制御用 `json` とMS932の `uploadFile` | 成功応答と空でない文字列 `processId` で予約成立 |
| `GET csvimportprocess/{processId}` | 予約IDの先頭ゼロを保持 | `complete` 後に成功・失敗件数を送信件数と照合。中止や不一致は要照合 |
| `GET fileGenerate/{fileGenerateId}/result` | 画面の自動出力設定IDを指定 | その設定の最新生成物のみ。取得で仕訳を新規生成しない |

**プロジェクト送信。** `{"masterId":4,"duplicateKey":0}` を候補とする。既存コードをスキップし、更新は明示指定の場合だけとする。制御部の型とContent-Typeはベンダー例または試験で確定。CSVはMS932、CRLF、5 MB・50,000行以内。[対象マスタ](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2497)は社員、部門、役職、支払先、プロジェクト、汎用、承認者の設定、レート管理。レート管理のIDは未確定。ZIPには公式Excel由来の8シート計212項目行を収録。重複する見出しを位置で区別する。

**仕訳回収。** 申請・承認・経理による仕訳作成を経て出力されたファイルを受け取る。前回までに出力済みの仕訳を任意に再指定する機能はない。出力形式は設定次第でMS932のCSV、タブ区切り、固定長、複数ならZIP。前回と同じ内容でも空結果とは限らない。未回収の間に複数世代が出れば[出力履歴](https://success-navi.rakurakucloud.jp/seisan/manual/detail/1513)から手動で回収する。

**明細の受け渡し。** 顧客の申請書テンプレートに合わせて、1伝票ごとに最大99明細のCSVを作る。利用者が申請画面で取り込む。この操作で申請・承認・振込は実行されない。HTTP 200で先頭が `Status: 503 Maintenance mode` のHTMLを返す場合があるため、仕訳ファイルにも予約成功にも数えない。

ZIPの `Seisan/API-Details.md` にパラメータ表、実データを含まない要求・応答例、列規則、エラー、公式資料一覧を収録。`Seisan/contract/rakuraku-seisan.openapi.yaml` は非公式の検討用定義。

## 4. 楽楽明細 ｜ CLB帳票を発行業務へ渡す

[公式機能表](https://www.rakus.co.jp/rakurakucloud/meisai/function/api/)・[API設定と詳細マニュアルの依頼先](https://success-navi.rakurakumeisai.jp/manual/detail/1084)・[発行フローとダウンロード状況](https://success-navi.rakurakumeisai.jp/hint/detail/3010)・[楽楽販売からの連携例](https://success-navi.rakurakuhanbai.jp/manual/detail/1079)

| 機能単位 | 公開情報から分かること | 実装を決める前の確認 |
|---|---|---|
| 顧客情報 | CSV一括取込、顧客情報の取得に関する機能、削除が案内されている | 取得側と検索キー、通知先の反映、更新か新規か、認可。削除は対象外 |
| 帳票CSV | 請求書・納品書等のデータを一括取込 | 列定義、帳票テンプレート、請求先単位の分割、端数・再発行 |
| 既存PDF | 外部で作成したファイルを連携できる | ファイルと請求先の対応方法、管理番号、サイズ、通知抑止、発行保留 |
| 発行・照会 | 外部主導または楽楽明細側で承認・発行する運用、ダウンロード状況の活用 | 操作の分離可否、発行結果ID、明細の状態、郵送・メール・公開の条件 |

**最初に取り寄せる資料は「楽楽明細」WebAPI連携設定マニュアル。** API連携オプションを確認し、管理画面「基本設定 → API設定 → 新規登録」で連携先と通知設定を登録後、詳細からトークンを確認する。製品間オプションの例や他社のSDKからパスやヘッダーを推定しない。表の各行は機能単位であり、HTTP操作数を表すものではない。

最初の試験ではCLBで生成済みのPDF 1枚を利用する。取込と同時に公開・郵送・メール送信される設定の可能性がある。保留の可否を確認できるまでは、宛先・ファイル・合計の検査とプレビューで止める。ダウンロード済みから入金済みや先方の検収を推定しない。

## 5. 楽楽請求 ｜ 受領業務に必要なマスタと仕訳

[連携オプション概要](https://www.rakus.co.jp/support/seikyu/option/detail/api-integration-option)・[マスタの仕様](https://www.rakus.co.jp/support/seikyu/option/detail/api-integration-option-master-setup)・[仕訳の仕様](https://www.rakus.co.jp/support/seikyu/option/detail/api-integration-option-journal-setup)・[対象マスタ](https://www.rakus.co.jp/support/seikyu/faq/detail/api-csv-import-supported-masters)・[容量](https://www.rakus.co.jp/support/seikyu/faq/detail/api-csv-import-max-file-size)

有料のAPI連携オプションが必要。マスタと仕訳の両資料でサンプルプログラムの提供案内がある。管理者が「設定 → システム設定 → API連携設定」でトークンを発行。表示は生成直後のみ。再生成すると古いトークンが無効になる。「セキュリティ設定」でAPI用IP制限を確認する。楽楽精算の認証、パート名、処理状況の値は流用しない。

### 5.1 マスタ

| メソッドと相対パス | 入出力 | 判定 |
|---|---|---|
| `POST masters/import` | multipartの `data` はUTF-8 JSON、`file` はMS932の `text/csv`。数値の `masterImportJobId` を返す | プロジェクトから検証 |
| `GET masters/import/{masterImportJobId}` | `status` は1準備、2処理中、3成功、4失敗。終了時に `successCount` と `errorCount` | 両方の件数と実際の反映を照合 |
| `POST masters/delete` | 表では `type` と `code` 等。例では `api/master/delete` と表記 | パスに相違。削除は公開しない |

`data.type` は取引先1、社員2、部門3、プロジェクト4、勘定科目5、補助科目6、税区分7、汎用8、役職9。`isSkippedFirstLine` はヘッダを飛ばすかを示す必須の真偽値。社員では `isSendPasswordMail` が必須。汎用は表の `customMasterSettingName` と例の `customMasterName` が異なるため保留。

```json
{"type":4,"isSkippedFirstLine":true}
```

これはプロジェクト用 `data` 部だけの例。ファイルには楽楽請求の該当テンプレートを使う。`type=4` と楽楽精算の `masterId=4` が同じ数値でも設定を共有しない。重複時の処理を精算の `duplicateKey` から類推しない。

### 5.2 計上仕訳と支払仕訳

**作成範囲に注意。** 計上・支払それぞれの作成画面で、実行時に仕訳が未作成の確定済み請求書すべてが対象になる。案件や日付で絞り込めない。過去の出力を指定するAPIはなく、過去分は画面から取得する。ファイルは作成完了の翌月末に自動削除される。

共通の流れは作成依頼、作成状況、出力設定ごとのファイル取得。以下は**マニュアルの記載を比較するための表**。不一致を解消するまでは一連の操作を無効とする。

| 操作 | 本文のメソッド・相対パス | 照合事項 |
|---|---|---|
| 計上作成 | `POST invoice_journals/output` | `isItemNameOutputted` → `invoiceJournalOutputId`。出力対象や再出力の扱いを確認 |
| 計上状況 | `GET invoice_journals/output/{invoiceJournalOutputId}` | 実行例が `masters/import/1` |
| 計上取得 | `GET invoice_journals/output/{invoiceJournalOutputId}/download` | 実行例はPOSTで `payment_journals`。設定名の送信位置も確認 |
| 支払作成 | 本文では `POST invoice_journals/output` | 実行例は `payment_journals/output`。応答は `paymentJournalOutputId` |
| 支払状況 | `GET payment_journals/output/{paymentJournalOutputId}` | 同名の計上IDと混在させない |
| 支払取得 | `POST payment_journals/output/{paymentJournalOutputId}/download` | `journalOutputSettingName` を指定。再取得時のフラグ更新を確認 |

支払作成の `postingDateAdoptType` は1で振込日、2は `postingDate` 指定。出力状態は1準備、2作成中、3完了、4失敗、5取消。ファイルごとに出力設定名、`expiredAt`、`isDownloaded` 等を追跡する。未作成や期限超過でも404となるため自動再作成しない。請求書の原本を任意にアップロードする操作や振込の実行は上記資料からは確定できない。

## 6. 楽楽勤怠 ｜ 勤怠の元データを渡す

[外部からのAPI連携](https://www.rakus.co.jp/rakurakucloud/kintai/faq/function/api-integration.php)・[給与システム向け出力](https://www.rakus.co.jp/rakurakucloud/kintai/faq/function/payroll-integration.php)

- **社員情報**　社内の社員マスタから連携する。社員の識別子、発令の有効日、異動、退職、所属コード、必須項目と更新方法を確認する。
- **打刻履歴**　現場端末等の記録を渡す。発生時刻・タイムゾーン・社員・打刻種別・元イベントIDをCLBで保持する。夜勤の日付帰属、休憩、訂正、同時刻重複、締め済み期間はテナントで確認する。
- **PCログ**　打刻とは別の記録として扱う。送信が認められた項目だけをマッピングする。PC起動を出勤に読み替えない。
- **給与向け**　公式FAQにCSVダウンロードあり。任意期間の集計値をAPIで取得する設計は保留。

API連携オプションと呼び出しプログラムが必要。公開FAQで裏付けられるのは外部から勤怠への連携対象。HTTP方式、トークン、ファイル形式、上限、結果照会は詳細資料取得後に決める。上の識別子はCLBの保持項目案であり、外部パラメータ名を定めたものではない。

## 7. 楽楽電子保存 ｜ 直接登録と外部取込

[Web API連携設定マニュアル 第7版・2025年8月21日 pp.4–17](https://rakurakudenshihozon.rakurakuseisan.jp/hubfs/%E3%80%8C%E6%A5%BD%E6%A5%BD%E9%9B%BB%E5%AD%90%E4%BF%9D%E5%AD%98%E3%80%8DWeb%20API%E9%80%A3%E6%90%BA%E8%A8%AD%E5%AE%9A%E3%83%9E%E3%83%8B%E3%83%A5%E3%82%A2%E3%83%AB.pdf?hsLang=ja)・[取込機能](https://www.rakus.co.jp/rakurakucloud/denshihozon/faq/function/api-data-import.php)・[自動化の範囲](https://www.rakus.co.jp/rakurakucloud/denshihozon/faq/function/api-automation.php)

本体とAPI連携オプションが必要。「設定 → API連携設定」で発行・有効化・期限を確認する。基底のテナント識別子はログインURLの11文字。API専用ホストを使い、登録の応答を受けてから次の要求を送る。

| メソッドと相対パス | 意味 | 入出力 |
|---|---|---|
| `POST v1/files/reports` | タイムスタンプを付け帳票管理へ | multipartの `file` と `json` → `file_id` |
| `POST v1/files/pre-reports` | 外部取込に置き、後工程へ引き渡す | 同じパート。受領日と取引先名は任意 → `file_id` |
| `GET v1/files/{file_id}/status` | 登録先と処理結果を確かめる | 照会の保持期間は3日。原本の保存期間を意味しない |

**直接登録。** 必須項目は `received_date`（2020-01-01から当日）、`counterparty_name`（40文字以内）、`transaction_doc_category`、`save_category`。後者2項目は外部取込でも必要。区分は第7版の表記に従い、取引書類は `none`、`Received`、`issued`、保存は `none`、`electronic`、`scanned`。`Received` の大文字小文字は実機確認対象。ファイル名上限200文字、PDF等の許可形式は付録を参照。4 MBは要求全体で検査する。

```json
{
  "received_date": "2026-12-01",
  "counterparty_name": "架空商事",
  "transaction_doc_category": "issued",
  "save_category": "electronic",
  "transaction_date": "2026-12-01",
  "amount": "11000",
  "currency": "JPY",
  "slip_number": "DEMO-000031"
}
```

金額は文字列で整数13桁・小数6桁以内、負値可。ラベルは登録済みを指定し、追加項目は登録済みの最大10件。400応答の `messages` は仕様表と例で文字列／配列の差がある。いずれもエラーとして取り扱い、値をそのままログへ転記しない。

| `status` | 事実 | 操作画面の表示案 |
|---|---|---|
| `processing` | 処理中。保守中も受付あり | 照会待ち |
| `processed` | 呼び出した登録方法に応じて完了 | 帳票登録済み、または外部取込済み |
| `timestamp_failed` | タイムスタンプ付与に失敗し外部取込に残った | 外部取込を要確認。再登録しない |
| `metadata_failed` | 登録項目に問題があり未保存 | 入力を見直す |
| `system_error` | サービス処理に問題 | 要照合 |
| `expired_or_not_found` | HTTP 400。照会期限切れまたは該当なし | 管理画面で照合。未登録とは断定しない |

## 8. 今後の追加候補

これは6製品を実装した後の調査先。現段階のAPI台帳・機能数には含めない。

| 製品 | 判断材料 | 次に確認すること |
|---|---|---|
| [楽楽債権管理](https://www.rakus.co.jp/rakurakucloud/saikenkanri/faq/function/) | 外部の請求データをCSV・APIで取り込める | CLB発行分を渡す。消込結果を外部に返す方法とキーを確認。販売・明細との重複送信を避ける |
| [楽楽人事労務](https://www.rakus.co.jp/rakurakucloud/jinjiroumu/faq/function/employee-data-reuse.php) | 楽楽勤怠とのAPI連携がある | 外部開発者にも開かれたAPIかを確認。人事データの二重反映を避ける |
| [楽楽自動応対](https://www.rakus.co.jp/support-rakus/jidootai/config/api_linkage/) | API連携拡張と固有のトークン設定あり | 会計や帳票と分け、問い合わせとCLB上の顧客・案件を関連付ける機能を評価する |

製品名や同じベンダーであることを根拠に認証や書込権限を共有しない。追加判定の基準は、接続資料の入手、再現可能な評価環境、実際の顧客業務がひとつ完結すること。
