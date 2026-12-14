# 楽楽シリーズ ｜ コネクタ仕様・設計書

**Codeer.LowCode.Blazor.Connectors.RakuRaku**　｜　Elaphos（CLB）向け　｜　設計案 1.0　｜　2026年12月14日

## 1. 製品として何を提供するか

CLBの業務画面に、顧客が使っている楽楽製品への操作を追加する。業務担当者は転記やCSVの列調整を省ける。開発者は製品、接続名、項目対応、実行できる人を設定する。**導入はシリーズ単位、設定と有効化は製品・接続・操作単位**とする。

| 業務画面 | 利用者が行うこと | 終わったと判断する根拠 |
|---|---|---|
| 案件管理 | 確定した案件を楽楽精算のプロジェクトに登録 | 取込結果の件数。更新・スキップを区別し、要確認なら管理画面で照合 |
| 案件別収支 | 経理が作成した仕訳を回収し、案件別の経費を表示 | 世代・重複・レイアウトを確認し、自社DBへ一度だけ反映 |
| 受注照会 | 楽楽販売の受注一覧から1件を開く | 許可された一覧と詳細を同じ業務キーで突合 |
| 請求書発行 | CLBが作ったPDFを宛先付きで楽楽明細へ引き渡す | 取込・発行・ダウンロードの状態を別々に表示 |
| 請求書受領 | 取引先等を楽楽請求へ渡し、後で仕訳を取得 | マスタ取込結果と仕訳作成・受領履歴を分離 |
| 現場打刻 | 記録済みの社員・打刻を楽楽勤怠に反映 | 取込結果または先方画面で対象イベントを照合 |
| 証憑保存 | 帳票PDFと検索項目を楽楽電子保存へ送る | `file_id` の状態と要求した登録先を確認 |

これは完成時の仕様案。第10節の段階ごとに提供範囲を広げる。製品仕様の根拠と未確定項目は同梱のAPI調査書に記載。型、画面名、設定ファイル、既定値はCLB側の提案である。

### 最初に通す業務シナリオ

案件 `000031` を元のシステムで確定する。CLBの「精算に登録」で送信内容を確認し、1件だけ予約する。担当者は処理中に画面を閉じられる。取込完了後、社員が楽楽精算で案件を選び、経費を申請する。経理が仕訳を作成して出力したらCLBが回収し、自社の案件表に関連付ける。**売上は基幹、費用は計上済み仕訳、差額の表示はCLB**。案件コードが欠ける仕訳は未割当として分離する。

最初の実証に楽楽販売の契約は不要。後から案件の取得元を楽楽販売に差し替えられる。販売製品と精算製品のどちらを先に検証できるかで開発を止めない。

## 2. 配布単位と責務

| 項目 | 採用案 |
|---|---|
| リポジトリ・名前空間の幹 | `Codeer.LowCode.Blazor.Connectors.RakuRaku` |
| 実行用NuGet | `Codeer.LowCode.Blazor.Connectors.RakuRaku.Server`（net8.0）。WPF依存なし |
| 設計用NuGet | `Codeer.LowCode.Blazor.Connectors.RakuRaku.Designer`（net8.0-windows）。同じ版のServerを参照 |
| テスト | 同じ幹に `.Test` と `.DesignerTest`。通常・モック・Live・画面試験。配布しない |
| サンプル | `Example` にCLB画面、SQLite等の履歴実装、バックグラウンド処理、合成データ。`Docs` に日本語手順 |

**1リポジトリ、利用先別に2つのNuGet**。製品ごとのNuGet、共通部だけのNuGet、追加の一括導入用パッケージは初版に設けない。楽楽精算単独の旧案は `.Server.Seisan` と `.Designer.Seisan` に統合する。利用契約やトークンは有効化した接続の分だけ必要。

| 配置 | 担当するもの | 担当させないもの |
|---|---|---|
| `Server.Common` | 接続解決、認可、流量、送信履歴、原本保管の抽象、CSV入出力、マスク処理 | APIのパス、製品の必須列、成功応答の判定 |
| `Server.Hanbai` | `HanbaiConnector`、メタデータ、構造化クエリの変換、レコード、CSV取込 | 他製品のテーブル化 |
| `Server.Seisan / Meisai / Seikyu / Kintai / DenshiHozon` | 製品別クライアント、DTO、マッピング、状態変換、業務サービス | UIコントロール、他製品クライアントの直接呼び出し |
| `Designer` | 1つの初期化処理、共通メニュー、接続名、製品別の設定・検証、AI向け説明 | トークン永続化、本番の送信ボタン |
| ホストアプリ | 会社・利用者・業務権限、業務データ再読込、ジョブ永続化、ワーカーの起動、原本の保管先 | ラクスの通信規約の再実装 |

### 既存実装との対応

M365の参照版は `9b56bd78`、参照CLBは1.3.76。導入先の版で再ビルドし、差分の有無を確認する。

| 既存ソース | 適用先 |
|---|---|
| [SharePointConnector](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.M365/blob/9b56bd7833228da1fed6fa7d4bcfb1865a205a75/Source/Codeer.LowCode.Blazor.Connectors.M365.Server/SharePointConnector.cs)・[QueryPlanner](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.M365/blob/9b56bd7833228da1fed6fa7d4bcfb1865a205a75/Source/Codeer.LowCode.Blazor.Connectors.M365.Server/QueryPlanner.cs) | `IDataSourceConnector` で構造化された条件を受ける。サポート範囲は販売APIに合わせて判定 |
| [TeamsNotifier](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.M365/blob/9b56bd7833228da1fed6fa7d4bcfb1865a205a75/Source/Codeer.LowCode.Blazor.Connectors.M365.Server/TeamsNotifier.cs)・[LiveTeamsTest](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.M365/blob/9b56bd7833228da1fed6fa7d4bcfb1865a205a75/Source/Codeer.LowCode.Blazor.Connectors.M365.Test/Live/LiveTeamsTest.cs) | サーバーで型付き操作を呼ぶ。受理不明と明確な拒否を区別し、HTTPと時計を試験で差し替える |
| [SharePointDesignerInitializer](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.M365/blob/9b56bd7833228da1fed6fa7d4bcfb1865a205a75/Source/Codeer.LowCode.Blazor.Connectors.M365.Designer/SharePointDesignerInitializer.cs)・[SharePointMetadataFile](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.M365/blob/9b56bd7833228da1fed6fa7d4bcfb1865a205a75/Source/Codeer.LowCode.Blazor.Connectors.M365.Server/SharePointMetadataFile.cs) | メニュー・設計チェックの登録と、設計時／配布後のファイル参照を分ける |
| [SalesforceConnector](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.Salesforce/blob/f9932806a527c0de0de6c4098d85a2889c959e64/Source/Codeer.LowCode.Blazor.Connectors.Salesforce.Server/SalesforceConnector.cs) | 許可された名前から処理を選ぶ方式を参考にする。データソースを要求する手続きコネクタは精算等に要求しない |

## 3. CLBの接続方法

### 3.1 データソースと業務操作の併用

`DbAccessor` はホストのものを1つ使用し、楽楽販売だけを `Connectors` に追加する。kintone・NetSuite・M365を含む既存の登録を残す。DBや他製品をラップしてSQLの文字列を再解析する処理は作らない。ホスト組立時の概念例を示す。

```csharp
// existing と hanbai は初期化済みの IDataSourceConnector 群。
var all = existing.Concat(hanbai).ToArray();
var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
foreach (var connector in all)
    if (!names.Add(connector.DataSourceName))
        throw new InvalidOperationException("データソース名が重複しています。");

var accessor = new DbAccessor(dataSources) { Connectors = all };
```

通常DBの論理名との衝突も構成検査で拒否。精算等はアプリのサーバー側イベントかワーカーから呼ぶ。CLB本体に新しいSQL構文や全製品共通のデータソース追加を要求しない。外部データ間の突合・集計が要る場合は、認可したスナップショットと受領結果を自社DBで接続する。

### 3.2 操作サービスの契約案

公開型を製品ごとに分ける。以下はホストとの境界を示す抜粋であり、既にNuGetに含まれる型ではない。

```csharp
public sealed record JobReceipt(Guid JobId, JobState State, DateTimeOffset SubmittedAt);
public sealed record FieldIssue(int? RowNumber, string Field, string Code, string Message);
public sealed record PreviewResult(int RowCount, long ByteCount,
    IReadOnlyList<FieldIssue> Issues, string InputHash);
public sealed record ProjectRow(string Code, string Name, string? AccountingKey = null);
public sealed record ProjectSubmission(string ConnectionName, string MappingId,
    string OperationKey, OnDuplicate OnDuplicate, IReadOnlyList<ProjectRow> Rows);

public interface ISeisanActions
{
    Task<PreviewResult> PreviewAsync(ProjectSubmission request, CancellationToken ct);
    Task<JobReceipt> SubmitProjectsAsync(ProjectSubmission request, CancellationToken ct);
    Task<ImportStatus> GetStatusAsync(Guid jobId, CancellationToken ct);
    Task<JournalReceipt> FetchLatestAsync(string connection, string profile, CancellationToken ct);
    Task<JournalReceipt> ImportHistoryFileAsync(string connection, string profile,
        Stream source, string sourceReference, CancellationToken ct);
    Task<FileReceipt> BuildExpenseCsvAsync(ExpenseDraft draft, CancellationToken ct);
}
```

`JobReceipt` は自社で受理したID。外部受付IDが判明する前にも返せる。`GetStatusAsync` は自社の履歴を読む。`PreviewResult` はマスクした行を別途UI用に渡せる形にする。警告とエラーの区別、プレビュー後の版照合をサーバーに持たせる。

```csharp
// 会社と権限を確認してから、サーバーが再取得した案件を使用する。
var request = new ProjectSubmission("ExpenseJp", "projects.v1",
    $"project/{project.Id}/{project.Revision}", OnDuplicate.Skip,
    [new ProjectRow(project.Code, project.Name)]);
var receipt = await seisan.SubmitProjectsAsync(request, cancellationToken);
```

業務レコードの保存と送信待ち登録を同じローカルDBで扱える場合は、同じトランザクションで送信予定を記録し、コミット後にワーカーが送る。外部の販売DBやNetSuite等が元の場合は確定済みの版を再読込し、未登録を検出できる照合処理を用意する。2製品の同時コミットや自動巻き戻しは保証しない。

## 4. 接続・操作・マッピング

```json
{
  "RakuRaku": {
    "Connections": {
      "ExpenseJp": {
        "Product": "Seisan",
        "Enabled": false,
        "Host": "tenant.example.invalid",
        "Account": "example",
        "AllowedOperations": ["Master.Submit", "Master.Poll"],
        "RequestsPerMinute": 15,
        "TimeoutSeconds": 60,
        "AllowWrite": false
      }
    }
  }
}
```

- これは構成例。サーバー側で `RakuRaku__Connections__ExpenseJp__ApiToken` などを秘密管理機構から注入。`Account` は製品によりアカウントまたはテナント識別子。接続名は会社内で一意、大小文字衝突も拒否。会社は認証済みスコープで解決する。
- 有効な接続、製品の一致、実装済み操作、操作許可、会社・利用者の認可をすべて確認。送信にはさらに `AllowWrite=true` が必要。`AllowedOperations` が空か未指定なら外部操作を拒否。書込予約は後続の照会権限も確認。無効化した製品の設定不足で他の製品の起動を止めない。
- 操作名は製品内の相対名。例の `Master.Submit` は `Product=Seisan` で `Seisan.Master.Submit` に解決する。`Master.Poll` はワーカー専用。台帳は設計の根拠として使い、実行時のルーティングは実装に固定。外部から任意URL・メソッド・ヘッダーを注入できる機能を設けない。
- ホストは管理者がHTTPSの許可先と突合し、URLにユーザー情報・クエリ・断片を許さない。各IDは1パス要素として検証し、別ホストへリダイレクトしない。秘密は要求単位で付け、異なる接続間で共有しない。
- 設計ファイルは `RakuRaku.{Product}.Mappings.v1.json` 等。項目の入力元、対象、型、必須性、変換、重複方針、テンプレート版を保持。外部IDや環境差分は配布先のプロファイルで解決。任意コードの評価は行わない。

### 例　案件の対応付け

| CLBの値 | 楽楽精算 | 楽楽請求 | 楽楽販売 |
|---|---|---|---|
| `Projects.Code` ＝ `000031` | プロジェクトコード。文字列、初版はMS932で15バイト以内 | プロジェクト用公式テンプレートのコード列に合わせる | 顧客が指定した案件コードの項目ID |
| `Projects.Name` | プロジェクト名。初版はMS932で100バイト以内 | 同テンプレートの名称列に合わせる | 顧客の設定に従う |
| `Projects.Revision` | ローカルの送信操作キーに含める | 同左 | 顧客のDBに版管理の根拠がなければ排他保証に使わない |

画面上は1つの案件でも送信ジョブは接続別に分離する。片方だけ成功した場合、成功先を再処理しない。削除での巻き戻しや、同一コードを理由にした自動上書きを行わない。

## 5. 楽楽販売のデータソース仕様

`HanbaiConnector : IDataSourceConnector` は1データソース名につき1個。`GetTableDefinitionsAsync` と `GetTableDefinitionAsync` は配置済みメタデータの許可表だけを返す。公開例は `examples/hanbai-table.json`。DB・一覧・絞込・詳細の各ID、列ID、CSV見出し、型、キーを顧客環境で差し替える。

| 要求 | 実行規則 | 失敗時 |
|---|---|---|
| `SelectAsync` で一意キー一致 | 許可範囲を単件APIでも担保できる場合のみ `view`。IDと業務キーの扱いを定義で決める | 一覧の絞込を経由しないと認可できない場合は許可一覧から検索。直参照による越権を防ぐ |
| 一覧・件数・任意の並び | `csvexport` の保存済み設定を固定。初版は親だけの一覧を上限内で読み、条件・安定ソート・総件数・ページの順に評価 | 見出し違い、親キー欠落・重複、取得上限超過、途中失敗は全体を失敗させる |
| 条件木 | `ConnectorSelectQuery` の列、比較、AND、OR、NULL判定、順序、offset、limit、総件数要求を検査 | 未対応の関数、比較規則未設定、Join、サブクエリは通信前に説明付きで拒否 |
| `AggregateAsync` | 初版は未対応。集計が必要なら検証済み受信データを自社DBへ | ダミーの0を返さない。件数付き一覧の `IncludeTotalCount` は別途対応 |
| `InsertAsync / UpdateAsync` | 次段階。1件、許可列のみ。更新には一意キーの完全一致と明示許可が必要 | 複数行条件、明細の暗黙追加、未確定の版照合、添付書込は拒否 |
| `DeleteAsync` | 初版無効 | 通信前に明示エラー |
| 一括更新 | 型付き取込操作として登録・追跡する | 個々のSQL更新へ展開しない |

**ページング。** 既定案の `MaxParents=1000`、1要求最大200親。保存設定には一意な親キーと再現可能な順序が必要。先頭位置の数値は実機で確定する。上限ちょうどで最後のページが埋まった場合は、次の1件の有無を検査。1001件以上を1000件として表示しない。`TotalCount` は権限と条件の適用後、ページ切出し前に算出。IDの型・空値・日付・比較規則と同値時のキー順を固定する。並行更新時の完全なスナップショットは保証しないため、厳密な帳簿集計には確定済み出力を使う。

**更新。** 更新前の再読込は競合を減らす手段であり、原子的な楽観ロック保証には使えない。排他が必須の案件は有効化しない。通信結果が不明なときは操作履歴と対象キーを提示し、再試行を止める。登録の通知・承認・自動処理は経路ごとに試験する。

## 6. 業務操作の仕様

下表のメソッドはCLBの操作案。`Prepare` やファイル作成はローカル処理。外部APIに1対1で対応させる必要はない。

| サービス | 操作と主要入力 | 出力・有効化条件 |
|---|---|---|
| `ISeisanActions` | `SubmitProjectsAsync`、`FetchLatestAsync`、`BuildExpenseCsvAsync` | 取込ジョブ、仕訳原本、画面用CSV。APIの詳細は精算別冊 |
| `IMeisaiActions` | `PrepareStatementAsync` に帳票番号・版、顧客コード、帳票種別、PDF参照またはCSVプロファイル、配信予定 | プレビューと検証結果。発行保留、取込単位、照会方法の確定後に取込を解放 |
| `ISeikyuActions` | `SubmitProjectsAsync` に請求専用の取込テンプレートと行。将来の仕訳用に種類、設定名、仕訳日 | 整数のマスタ取込IDを保存。仕訳は計上と支払を別処理とし、資料の相違解消まで無効 |
| `IKintaiActions` | `PreparePunchesAsync` に社員コード、イベントID、日時とオフセット、打刻種別、端末の論理ID | 書込前の重複・締め・所属の検査。実際のAPI項目名と訂正方法の確定後に送信 |
| `IDenshiHozonActions` | `SubmitReportAsync` または `SubmitPreReportAsync` にファイル参照、日付、取引先、区分、金額、伝票番号 | `file_id` と登録先を保持。照会結果により帳票登録・外部取込・要確認を区別 |

### 6.1 仕訳と申請用CSV

精算側の自動出力設定ごとに時刻、タイムゾーン、形式、上限、列定義、対象仕訳・通貨を持つ。原本を保存した後に解析する。書式不一致なら原本のみ受領し集計を止める。履歴から手動で回収した原本も同じ処理を通す。支払と計上を重ねて経費に加えない。仕訳を一意に識別できない重複候補は人が照合する。

例では計上分の旅費と消耗品を対象に借方を加算、貸方を減算し、案件別に表示する。この集計式はサンプルに限定する。申請明細のCSVは1伝票1～99行とし、出力時点の表示は「ファイル作成済み」。読み込みと申請は精算画面で行う。

### 6.2 帳票の発行と保存

`DocumentRef` は認可済み保管先の参照、SHA-256、版、サイズ、MIME、表示名を持つ。公開URLを受け取ってダウンロードしない。請求先、帳票番号、金額、ページの宛先分離を確認し、確認後の再生成や差替えがあればやり直す。複数顧客分を含むPDFを単一顧客に送らない。初版の楽楽明細は1顧客1ファイル中心。メール・郵送・公開は外部影響のある別権限。APIで保留できない場合、取込自体にこの権限が要る。

電子保存は直接登録と外部取込を別操作にする。`timestamp_failed` は既に外部取込にファイルがあるため、履歴に保管先を残し要照合。`processed` でも外部取込を「タイムスタンプ済み」と表示しない。明細の発行結果と電子保存の結果は別ジョブ。製品間の自動連携が既に設定されている場合、帳票種別ごとに保存主体を1つに固定する。

### 6.3 勤怠と請求

勤怠の打刻は `会社 + 接続 + 発生元 + 元イベントID` を重複判定に使う。社員と時刻しかないデータは同時刻の複数イベントを識別できないため照合対象。夜勤の日付を一律に午前0時で切らない。訂正は元イベントと関連付ける。楽楽請求の仕訳作成は未作成の確定済み請求書すべてに影響する。経理バッチに限定し、実行前に対象範囲の確認を求める。画面上の作成担当者名だけに頼らず、実行者をCLB側に残す。仕訳は `接続 + 計上／支払 + 出力ID + 出力設定名` で原本を追跡し、作成とダウンロードを区別する。ダウンロード不能を理由に仕訳を再作成しない。

## 7. 受付・履歴・復旧

```mermaid
stateDiagram-v2
    [*] --> Queued
    Queued --> Canceled : 送信前取消
    Queued --> Sending : 送信権取得
    Sending --> Accepted : 外部IDあり
    Sending --> Rejected : 明確な拒否
    Sending --> Unknown : 受付結果不明
    Accepted --> Running : 状態照会
    Running --> Running : 処理継続
    Running --> Completed : 完了条件一致
    Running --> Partial : 一部反映
    Running --> Failed : 失敗確定
    Running --> NeedsReview : 件数不一致や期限切れ
    Unknown --> NeedsReview : 手動照合
    NeedsReview --> Accepted : 受付ID確認
```

対象は非同期送信。即時更新・ローカル出力・仕訳受信には該当する状態だけを使う。履歴の表示には `State` と別に製品固有の `Outcome` を保存する。

| 保存対象 | 最低限の項目と制約 |
|---|---|
| `IntegrationJob` | JobId、会社、Product、接続先の固定識別子、操作名、OperationKey、入力ハッシュ、版、状態、結果、実行者、日時、行版、リース期限。会社×製品×接続先×操作×操作キーで一意 |
| `Attempt` | JobId、試行番号、送信開始、受信時刻、相関ID、HTTP分類、業務コード、外部ID種別と値、次回確認。入力内容は保護した別領域 |
| `JobItem` | 元の行キー・版とCSV行位置、マッピング版、行別結果があれば根拠。件数だけから失敗した行を推定しない |
| `Artifact` | 原本、ファイル名、長さ、ハッシュ、設定ID、出力世代、受領者、保管期限。別の会社の同一内容を共有しない |
| `Application / Resolution` | 原本と反映先の一意性、行識別子、確認者、日時、照合根拠、修正ジョブID |

ホストが永続ストアとワーカーを提供し、例にSQLite実装を付ける。精算別冊の `ImportJob` 等はこのモデルを精算向けに表現したもの。送信履歴を二重に作らない。

1. 操作キーが同じで入力も同じなら既存のJobIdを返す。キーが同じで入力、ファイル、送信先、マッピング版、更新方針が違えば競合を返す。確認用プレビューの後も再認可し、版を再照合。
2. ワーカーが条件付き更新で送信権を取得。`Sending` を永続化してから送信。既知の外部IDがあれば照会だけを再開する。途中停止で送信済みか判断できない場合は `Unknown`。リース切れだけを理由に送信し直さない。
3. 構造の正しい拒否応答は `Rejected`。変更要求後の切断、不正本文、5xx等で受理を断定できなければ `Unknown`。保守HTMLを成功や原本と扱わない。処理IDのある照会失敗は同じIDで待つ。
4. 件数型では非負整数、終了状態、送信対象との合計一致を確認。部分反映時は `Partial`。不明なステータス、強制終了、件数の矛盾、重複除外の内訳不明は `NeedsReview`。電子保存の状態型はAPI調査書7節に従う。
5. 失敗行が確定した場合だけ、訂正したデータを新しい操作キーで予約。確認者・根拠を残す。ブラウザーを閉じても外部処理は継続する。取消可能なのは `Queued` の間だけ。

### 共有の流量制御と再試行

- 製品と正規化した外部契約アカウントをキーに、全ワーカーで直近60秒の枠を共有。別名接続やトークン更新で枠を増やさない。販売・精算・請求のCLB既定は毎分15、電子保存は毎分45で同時1。通常の照会は5、10、20、以後30秒を目安にし、15分で自動照会をいったん止める。これは実装の初期値。電子保存の照会期限より前に担当者へ通知する。
- 安全性を確認した参照・照会操作だけ、429・一時障害で待機し最大5回、`Retry-After` を尊重する。販売の一覧・単件参照はPOSTでも読み取り。変更、発行、作成、影響不明な取得には汎用再試行を適用しない。認証失敗時は接続単位で停止する。
- 自システム側の一意制約は、外部サービスによる一回限りの実行保証にはならない。複数のホストが同じ顧客環境を利用する場合は送信枠と対象業務の責任分担も決める。

## 8. Designerと運用画面

`Initialize` で `SpecDocCatalog.RegisterEmbedded`、`Setup` で `AddMainMenu` と `AddCustomDesignCheckHandler` を登録する案。メニューの入口は **Tools → 楽楽シリーズ**。起動や設計チェックでは外部と通信しない。

| 画面 | 設定・表示 | ブロック条件 |
|---|---|---|
| 接続選択 | 製品、接続名、使用可能な操作の範囲、資料待ちの理由 | 製品不一致、重複名、無効な接続 |
| 販売テーブル | DB・一覧・絞込・詳細・キー、CSV見出しと項目ID、権限 | 未定義列・重複キー・主キーなし・更新許可なし |
| 操作と項目対応 | CLBモジュール、対象行、変換、必須、スキップ方針、版 | 列不足、曖昧な見出し、未対応形式、誤った製品テンプレート |
| 実行前確認 | 宛先、件数、金額、マスク済みサンプル、文字コード、バイト数、実行の影響 | 変換不能、必須欠落、重複、確認後の版変更 |
| 実行履歴 | 送信結果、外部ID、最終照会、成功・失敗件数、要照合理由、次の操作 | 権限のない会社・ジョブは検索、参照、ダウンロードを拒否 |

`DesignDataFileManager` のサーバー用ファイルへ保存し、プロジェクトと配布先で読取経路を分ける。明示的な試験接続は許可済みの無害な読取がある場合のみ。検査用の架空データを自動登録しない。最初はホストがボタンのイベントと型付き操作を接続する。将来的にCLB共通の操作機構が整えば、既存の入力と結果を変換する。

## 9. セキュリティ・障害運用

認証情報、CSV本文、PDF、個人情報、口座、宛先、APIのエラー生文を通常ログ・AI向け説明・設計ファイルへ含めない。接続別に送信権限、ダウンロード権限、照合権限を分ける。バックグラウンド処理では会社・操作・権限の失効を再確認する。原本は暗号化した領域に保管し、アクセス監査、保管期限、削除手順を顧客単位で定める。未知のZIPは自動展開しない。

CSVは製品ごとに書式と列順を決め、MS932は .NET の `CodePagesEncodingProvider` と例外フォールバックを用いる。置換文字での送信を拒否し、改行・引用符・見出し・位置・バイト数は変換後に検査する。表示用の整形で連携用の値を変更しない。

監視は接続別の処理待ち時間、最終受信時刻、欠落疑い、照会期限、受付不明、一部失敗、認証エラー、流量制限を対象にする。権限停止やトークン失効後の再開は管理者が確認し、既知のIDの照会から開始する。

## 10. 実装順と出荷条件

| 段階 | 作業 | 合格条件 |
|---|---|---|
| 0 | 6製品の名前空間、設定、権限、台帳、送信履歴、HTTP差替え | 未設定製品が他製品を妨げない。二重送信とデータ混在の試験に合格 |
| 1 | 精算の案件登録・状態照会・仕訳回収・明細CSV。並行して販売の一覧・詳細 | 精算の案件別費用をサンプル画面で再現。販売の一覧と単件が同じ権限範囲で一致。各製品は単独で出荷可 |
| 2 | 電子保存の2登録と照会、請求のプロジェクト取込。明細の詳細資料入手時はPDF連携を優先可能 | 保存先と受付を区別。請求と精算のデータ形式を取り違えない。明細の意図しない発行ゼロ |
| 3 | 販売の単件書込・一括取込、明細の追加機能、請求の仕訳、勤怠の取込 | 操作ごとに仕様差を解消し、実環境の結果と業務担当者の照合が一致 |

最初から全製品の環境を契約する必要はない。各機能は個別に「調査済み」「模擬試験済み」「実機確認済み」を区別して記録する。実機で通った製品・操作だけをサポート範囲に記載する。
