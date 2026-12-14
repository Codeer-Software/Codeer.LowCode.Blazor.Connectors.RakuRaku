# 楽楽販売のコネクター

楽楽販売の DB を Elaphos のデータソースにします。モジュールの一覧・検索・集計・詳細・保存 (追加・更新・削除)・明細の行の編集が、楽楽販売のレコードの読み書きになります。
ほかに、楽楽販売の CSV 取込の予約と状況の照会を、サーバーの処理から呼べます (8 章)。

- 読み書きは楽楽販売の API 連携 (CSV エクスポート・レコード参照・レコード登録・レコード更新・レコード削除)。楽楽販売の利用者 1 人の API トークンでつなぎます
- 楽楽販売の DB が、テーブルとして見えます。デザイナでは DB のテーブルと同じ手順でモジュールを作れます
- 楽楽販売の側にプラグイン・カスタマイズは要りません

> **0.1.0 は、実物の楽楽販売に一度もつないでいません。** この文書はコネクターの実装の動きを書いたもので、実物で確かめた結果ではありません。
> 公開の「API連携マニュアル」に書かれていない点 (ID を文字で送るか・ページの数え方・応答の形・値の書式・明細の CSV の形など) は、コネクターが仮定を置いています。
> 仮定の一覧は [CLAUDE.md](../CLAUDE.md) の「未確認」、残りの作業は [TODO.md](TODO.md) にあります。

## 使い方の流れ

1. 楽楽販売の側の準備 (API 連携・API トークン・ID を控える・一覧画面設定)
2. データソースに接続を書く
3. アプリとデザイナに組み込む
4. デザイナでメタ情報を更新し、ファイルの型・項目 ID・明細を直して、モジュールを作る

動くものを先に見たいときは、モックにつないだサンプルアプリ ([Example.md](Example.md)) があります。

## 1. 楽楽販売の側の準備

公開の「API連携マニュアル」と調査資料 ([03-RakuRaku-Test.md](03-RakuRaku-Test.md) の 2 章) による手順です。画面の名前は、お使いの楽楽販売の版で確かめてください。

- **API 連携のオプション**と、**接続元の IP アドレスの許可**が要ります (アプリを動かすサーバーの IP アドレスを許可します)
- **API トークン**: 楽楽販売の利用者 1 人に API トークンを作ります (管理者設定 > ユーザ設定 > ユーザ管理 の、その利用者の設定)。
  楽楽販売で読み書きする主体はこの利用者です。調査資料によると、API ではこの利用者が画面で権限を持たない項目も操作できる場合があります。**アプリにログインした利用者ごとの見える・見えない・書ける・書けない・消せる・消せないは、モジュールの権限設定で決めてください**
- **ID を控える**: 使う DB ごとに、DB スキーマ ID・レコード一覧画面設定 ID・(絞るなら) 絞込み ID を控えます。項目の項目 ID も控えます (メンテナンスの「APIパラメータ情報」で見られると資料にあります)
- **レコード一覧画面設定**: コネクターは、この設定の列を CSV エクスポートで読みます。
  - モジュールで使う項目を全部入れます。**レコードの ID の列**を入れ、見出しを `ID` にしておくと、メタ情報の更新がキーの列にします
  - 見出しが重ならないようにします (重なるとエラー)
  - 明細の項目を入れた一覧画面設定は、メタ情報のファイルに明細 (`Details`) を書いた表でだけ使います (5 章)。書いていない表では 1 つのレコードが複数の行になり、読み出しがエラーになります
- **絞込み**: レコードの多い DB は、楽楽販売に絞込みを保存し、その ID を接続に書きます (下の `Tables` の 4 つ目)。コネクターはその絞込みに合うレコードだけを読みます

## 2. データソース

アプリの `appsettings.json` とデザイナの設定の DataSources に、DB と同じ並びで書きます。`ConnectionString` を `Provider=RakuRakuHanbai;` で始めたものが楽楽販売のデータソースです。

```json
{
  "DataSources": [
    {
      "Name": "Hanbai",
      "DataSourceType": "Connector",
      "ConnectionString": "Provider=RakuRakuHanbai;Url=https://example.com/account/;ApiToken=<API トークン>;Tables=Orders:101:2001,Customers:102:2002,ActiveCustomers:102:2002:3001"
    }
  ]
}
```

`DataSourceType` は `Connector` にします (SQL のデータソースではないデータソースの種別です)。楽楽販売のアカウント (と API トークン) 1 つにデータソースを 1 つ書きます。

| キー | 必須 | 内容 |
|---|---|---|
| `Provider` | ○ | `RakuRakuHanbai` |
| `Url` | ○ | 楽楽販売の URL `https://{ドメイン}/{アカウント}/`。API のパスはこの後ろに付きます。`https://` だけ (`http://` は `localhost` などのループバックのアドレスだけ。モック用)。クエリ・`#`・利用者名は書けません |
| `ApiToken` | ○ | API トークン |
| `Tables` | ○ | 使う DB を `表名:DB スキーマ ID:レコード一覧画面設定 ID` か `表名:DB スキーマ ID:レコード一覧画面設定 ID:絞込み ID` で並べる (`,` 区切り)。**表名はここで付ける名前**で、モジュールの DbTable になります (英数字と `_`)。ID は数字。ここに無い DB は読み書きしません |
| `MaxRows` | | 1 つの表から読むレコードの上限。既定 1000、最大 100000。超えると (黙って切り捨てずに) エラーになります。明細のある表では親のレコードで数えます |
| `TimeoutSeconds` | | 1 回の要求のタイムアウト (秒)。既定 60。要求の数の上限で待つ時間の上限も兼ねます |
| `UseRecordViewApi` | | `true` にすると、Id での 1 件の読み出し (詳細の表示・更新と削除の前の確かめ) にレコード参照 API を使います (6 章の「一覧・検索」)。既定 `false` (表を全部読む)。レコード参照と CSV エクスポートで同じレコードの値の文字が同じかを実物で確かめてから使ってください |
| `RequestsPerMinute` | | 1 分間に送る要求の数の上限。既定 15、1〜20 (楽楽販売の公表の上限は 1 アカウントにつき毎分 20)。同じ `Url` と `ApiToken` の接続どうしで要求の数を合わせて数え、送る接続のこの値と比べます (下の「流量」) |

- `Tables` の区切りは `,` です。`;` は接続文字列の項目の区切りなので使いません (値を `"` で囲めば `;` でも区切れます)
- 同じ DB を、一覧画面設定や絞込みの違う別の表名で並べられます (例の `Customers` と `ActiveCustomers`。明細の無い一覧と明細つきの一覧を別の表名にすることもできます)
- 表名を ID と分けてあるので、検証と本番で ID が違っても、接続文字列の `Tables` を変えるだけでデザインはそのまま使えます
- 書き方の誤りは既定値にせずエラーにします。エラーの文言に API トークン・URL は出しません
- 接続文字列は DB の接続文字列と同じ扱いにしてください (デザインのファイルやリポジトリに入れない。運用環境では環境変数やシークレット ストアから渡す)

## 3. 組み込み

| プロジェクト | パッケージ |
|---|---|
| アプリ (サーバー) | `Codeer.LowCode.Blazor.Connectors.RakuRaku.Server` |
| デザイナ | `Codeer.LowCode.Blazor.Connectors.RakuRaku.Designer` |

### アプリ (サーバー)

`ModuleDataIO` に渡す `DbAccessor` (Codeer.LowCode.Blazor.DbAccess の型) の `Connectors` に、楽楽販売のコネクター (`HanbaiConnector`) を渡します。
楽楽販売のデータソース 1 つにコネクターを 1 つ作ります。

```csharp
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;

var metadataFile = HanbaiMetadataFile.FromDeployedDesign(SystemConfig.Instance.DesignFileDirectory);
DbAccess = new DbAccessor(SystemConfig.Instance.DataSources)
{
    Connectors = HanbaiConnection.FromDataSources(SystemConfig.Instance.DataSources).Select(e => new HanbaiConnector(e, metadataFile)).ToArray(),
};
```

- `HanbaiConnection.FromDataSources` は、同じ設定には同じ接続を返します (要求の数の制御を共有するため)
- `HanbaiMetadataFile.FromDeployedDesign` は、デザインを配り直すと (App.zip が変わると) メタ情報のファイルを読み直します
- モジュールを読み書きするほかの機能 (AI チャットのデータアクセスなど) にも、同じ `DbAccess` を渡してください
- ほかのコネクターと一緒に使うときは、`Connectors` の配列に並べます
- 楽楽販売への書き込みはトランザクションに入らないので、保存が途中で失敗すると、先に書いたレコードは楽楽販売に残ります。本体は失敗した保存の結果の `UnrevertedRecords` にそれを載せます。
  利用者に伝える文言はホストが作ります (サンプルアプリの `ExceptionHandlerUtils` が例です)

### デザイナ

`IDbAccessorFactory` の実装で、`DbAccessor` の `Connectors` に楽楽販売のコネクターを渡します。

```csharp
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Designer;

public class DbAccessorFactory : IDbAccessorFactory
{
    public IDbAccessor Create(DataSource[] dataSources)
        => new DbAccessor(dataSources) { Connectors = HanbaiDesignerInitializer.CreateConnectors(dataSources) };
}
```

デザイナのアプリの `OnStartup` に 2 行足します。

```csharp
protected override void OnStartup(StartupEventArgs e)
{
    HanbaiDesignerInitializer.Initialize(DesignerEnvironment);   //base.OnStartup より前
    base.OnStartup(e);
    HanbaiDesignerInitializer.Setup(DesignerEnvironment);        //base.OnStartup の後
}
```

- `Initialize` は、AI がこのデータソースのモジュールを設計するための仕様 (`_specs/RakuRakuHanbai.md`) を登録します
- `Setup` は、メニュー **Tools > 楽楽販売のメタ情報を更新** と、デザインチェックの案内 (メタ情報が無い・接続文字列の誤り・モジュールの表が使えない理由) を足します
- 接続文字列が誤っているデータソースは、デザイナのコネクターを作りません (プロジェクトは開けて、誤りはデザインチェックに出ます)
- プロジェクトを開いても、楽楽販売には要求を送りません (表の定義はメタ情報のファイルから読みます)

## 4. メタ情報のファイル

デザイナとアプリは、表の定義 (メタ情報) をファイル `rakurakuhanbai.<データソース名>.metadata.json` から読みます。
ファイルはデザインのプロジェクトの**サーバー専用ファイル** (`ServerFiles/`) に置かれ、デザインと一緒にアプリへ配られます (画面には送られません)。
デザイナもアプリも、動いている間に楽楽販売へ定義を取りに行くことはありません。

**楽楽販売には、列の定義 (項目の型・項目 ID) を返す API がありません。** そのためファイルは、メニューの更新と人の手で作ります。

1. デザイナのメニュー **Tools > 楽楽販売のメタ情報を更新** を実行します。`Tables` の表ごとに CSV エクスポートの見出しを読み (1 件だけ頼みます)、
   - 新しい見出しを、文字 (`String`) の列として足します。列名は見出しと同じです
   - ファイルに無かった表では、見出しが `ID` の列をキーの列 (数値・空を許さない・読み取り専用) にします。列名も見出しのまま `ID` です
   - 既にある列の設定 (型・項目 ID・キー・列名) と、明細 (`Details`) に書いた列は変えません
   - CSV に無くなった見出しの列は消さずに、結果で知らせます
   - 終わると、足した見出し・無くなった見出し・キーの列が決まっていない表を画面に出します
   - 失敗したとき (トークンの誤り・つながらない・`Tables` の一覧画面設定が無いなど) は、ファイルを変えません
2. ファイル (`ServerFiles/rakurakuhanbai.<データソース名>.metadata.json`) をテキスト エディタで開き、型・項目 ID・明細などを直します
3. デザインをデプロイし直します

```json
{
  "Tables": [
    {
      "Name": "Orders",
      "KeyColumn": "Id",
      "Columns": [
        { "Name": "Id", "Header": "ID", "ItemId": null, "Type": "Number", "Nullable": false, "ReadOnly": true },
        { "Name": "Title", "Header": "件名", "ItemId": "1102", "Type": "String", "Nullable": false, "ReadOnly": false },
        { "Name": "CustomerId", "Header": "顧客ID", "ItemId": "1103", "Type": "Number", "Nullable": true, "ReadOnly": false },
        { "Name": "Amount", "Header": "金額", "ItemId": "1104", "Type": "Number", "Nullable": true, "ReadOnly": false },
        { "Name": "OrderDate", "Header": "受注日", "ItemId": "1105", "Type": "Date", "Nullable": true, "ReadOnly": false },
        { "Name": "Updated", "Header": "更新日時", "ItemId": "updateDate", "Type": "DateTime", "Nullable": true, "ReadOnly": true }
      ]
    }
  ]
}
```

| 項目 | 人が直すか | 内容 |
|---|---|---|
| 表の `Name` | | `Tables` の表名 |
| `KeyColumn` | 新しい表で `ID` の見出しが無ければ書く | レコードの ID の列の `Name` (数値か文字の列)。決まっていない表は使えません |
| `KeyMode` | 要るときだけ書く | レコード登録のときに送る `keyMode` (`0` か `1`)。書かなければ送りません |
| 列の `Name` | 変えてよい | 列名 (モジュールの DbColumn)。英数字にしておくとデザインで扱いやすくなります |
| `Header` | **変えない** | CSV エクスポートの見出しそのもの |
| `ItemId` | 書く | 項目 ID。登録・更新・1 件の読み出し (レコード参照) で使います。無い列は書けません。`UseRecordViewApi` を使うときは、キー以外の全部の列 (明細の列も) に書いておきます (登録日時・更新日時のような読み取り専用の列も。例の `updateDate` はモックの項目 ID で、実物の値は確かめていません) |
| `Type` | 直す | `String`・`Number`・`Date`・`DateTime`・`Time` |
| `Nullable` | 直す | 空を許すか (既定 `true`) |
| `ReadOnly` | 直す | 書けない列 (登録日時・更新日時・計算の項目など)。追加では送らず、更新の対象にするとエラー |
| `Details` | 明細を使うときに書く | 5 章 |

- 読み出しのたびに、CSV の見出しの集まりとファイルの見出しの集まり (明細の列も含む) を比べます (順は問いません)。違えばその表の読み出しはエラーになります。楽楽販売の一覧画面設定の項目を変えたら、メニューの更新を実行し、ファイルを直してデプロイし直します
- ファイルの書き方の誤り (表名・列名・見出し・項目 ID の重なり、`KeyColumn` が列に無い、`KeyMode` が 0 / 1 でない、知らない `Type`、明細の宣言の誤り) はエラーになります。壊れたファイルは、メニューの更新でも上書きしません
- ファイルに API トークン・URL・DB の ID・レコードの中身は入りません。DB の ID は接続文字列の `Tables` のものが使われます (ファイルを別の環境に持って行っても、その環境の接続文字列の DB を読み書きします)

### 列の型

| `Type` | .NET | 読む値 (CSV・レコード参照) | 書く値 (登録・更新) | フィールド |
|---|---|---|---|---|
| `String` | `string` | そのまま | そのまま | TextField (選択肢の項目も文字) |
| `Number` | `decimal` | 数。桁区切り (`1,234`) も読む | 桁区切りなし | NumberField |
| `Date` | `DateOnly` | `yyyy/MM/dd`・`yyyy/M/d`・`yyyy-MM-dd`・`yyyy-M-d`・`yyyyMMdd`・`yyyy年M月d日` | `yyyy-MM-dd` | DateField |
| `DateTime` | `DateTime` (時差なし) | `yyyy/MM/dd HH:mm:ss`・`yyyy/M/d H:mm:ss`・`yyyy-MM-dd HH:mm:ss`・`yyyy-M-d H:mm:ss`・`yyyyMMdd HHmmss`・`yyyy年M月d日 H時m分s秒` と、それぞれの秒の無い形 (`yyyyMMdd HHmmss` を除く) | `yyyy-MM-dd HH:mm:ss` | DateTimeField (SaveAsUtc はオフ) |
| `Time` | `TimeOnly` | `HH:mm:ss`・`H:mm`・`HHmmss`・`H時m分` など | `HH:mm:ss` | TimeField |

- 空の値は空 (null) として読みます。どの書式にも合わない値は、別の値にせず、その表の読み出しをエラーにします (どの表・どの列かが文言に出ます)。型か、楽楽販売の項目の表示用書式を確かめてください
- 書くとき、空にした列は空の文字を送ります (更新)。追加で値を入れなかった列は送りません (楽楽販売の既定値になります)

## 5. 明細

楽楽販売の明細 (1 レコードの中の明細の行) は、親の表の列 1 つとして見えます。列の値は、行ごとのオブジェクトを並べた JSON の配列です。
モジュールでは、この列を一覧 (ListField) にして行を表示・変更・追加します。

### メタ情報の書き方

明細の項目を入れたレコード一覧画面設定の表に、`Details` を書きます。メニューの更新は明細の見出しを親の列として足すので、明細の列を `Columns` から `Details.Columns` へ移します。

```json
{
  "Name": "OrderLines",
  "KeyColumn": "Id",
  "Columns": [
    { "Name": "Id", "Header": "ID", "ItemId": null, "Type": "Number", "Nullable": false, "ReadOnly": true },
    { "Name": "OrderNo", "Header": "受注番号", "ItemId": "1101", "Type": "String", "Nullable": true, "ReadOnly": false },
    { "Name": "Title", "Header": "件名", "ItemId": "1102", "Type": "String", "Nullable": false, "ReadOnly": false },
    { "Name": "Updated", "Header": "更新日時", "ItemId": "updateDate", "Type": "DateTime", "Nullable": true, "ReadOnly": true }
  ],
  "Details": {
    "Name": "Lines",
    "KeyColumn": "Key",
    "Columns": [
      { "Name": "Key", "Header": "明細キー", "ItemId": "detailKey", "Type": "String", "Nullable": true, "ReadOnly": false },
      { "Name": "Product", "Header": "品名", "ItemId": "1201", "Type": "String", "Nullable": false, "ReadOnly": false },
      { "Name": "Quantity", "Header": "数量", "ItemId": "1202", "Type": "Number", "Nullable": true, "ReadOnly": false },
      { "Name": "Delivery", "Header": "納品日", "ItemId": "1205", "Type": "Date", "Nullable": true, "ReadOnly": false }
    ]
  }
}
```

| 項目 | 内容 |
|---|---|
| `Details.Name` | 親の表に見える明細の列の名前 (モジュールの ListField の DbColumn)。親の列名と重ねない |
| `Details.KeyColumn` | 明細の行を指す列の `Name`。次のどちらか: **明細キー** (`ItemId` が `detailKey` の列。楽楽販売が付ける) か、**明細の重複不可項目** (利用者が値を入れる項目) |
| `Details.Columns` | 明細の列。書き方は親の列と同じ。見出しは親の列とも重ねない |

- 行を指す列は `ItemId` が要り、型は `Number` か `String` です。重複不可項目で指すときは `ReadOnly` にできません
- 明細キー (`ItemId` が `detailKey`) と明細の行番号 (`ItemId` が `line`) の列は、`ReadOnly` の値によらず書きません
- 明細の行の有無は、行を指す列で決めます (その列が空の行は「明細の行なし」。そのときほかの明細の列に値があればエラー)。明細の無いレコードの明細の列の値は空 (null) です
- 明細のある表のページは親のレコードで数えます。ページの境目で、重ねて読んだ親の明細が前のページと違えば、ページがつながらないエラーになります

### 画面の組み方

サンプルアプリの `OrderWithLines` (親) と `OrderLine` (行) が例です。

- 親のモジュール: ListField を置き、`DbColumn` に `Details.Name` の列、検索先に行のモジュールを指定します。行を変える・足すなら `CanUpdate`・`CanCreate` をオンにします。**`CanDelete` はオフにします** (行は消せません)
- 行のモジュール: データソースを持たないモジュールにし、ルートに JsonField を 1 つ置いて、`Details.Columns` の列名をノードのキーにします (数値は Number、日付は Date のノード)。
  行の項目のフィールドは、`DbColumn` にノードのキー (列名) を書きます。行を指す列 (明細キー) はフィールドにしなくても、行の JSON に残って保存まで運ばれます
- 行の並べ替えはできないので、行のモジュールの一覧のレイアウトで列の見出しのクリックでの並べ替え (`CanUserSort`) をオフにしておきます
- 楽観ロック (OptimisticLockingField) は親のモジュールに置きます (下の 6 章)。明細の行の変更も、親の更新日時で確かめます

### 書くときの決まり

- 追加: 親と一緒に、行の書ける列のうち値のあるものを送ります
- 更新: 更新の前にレコードを読み直し、今の明細と突き合わせてから、今の行を全部 (変えていない行も) 送ります。足した行は末尾に入ります
- 次の書き方は、楽楽販売に送る前にエラーになります (何も書きません)
  - 行を消す (楽楽販売の API に明細の行を消す口がありません。楽楽販売の画面で消してください)
  - 行を並べ替える・足した行を今の行より前に置く (楽楽販売は足した行を末尾に入れます)
  - 読んだ後に楽楽販売で明細が変わり、画面の行の明細キーが今の明細に無い (競合。読み直してからやり直してください)
  - 重複不可項目で指す明細で、足した行の値が空・同じ値の行が 2 つ
  - 明細キーなど読み取り専用の列の値を変える
- レコードを削除すると、明細も一緒に消えます

### できないこと

- 明細の行の削除・並べ替え
- 明細の列での検索・並び・集計 (エラーになります)
- **明細キーで指す明細のあるモジュールに AutoSubmitField (自動保存) を置かないでください。** 自動保存は保存の後にレコードを読み直さず、次の自動保存でも明細を全部送り直します。
  そのため、自動保存で足した行は明細キーを持たないまま送り直され、楽楽販売の今の行 (足した行) を消すことになるので、保存は書く前にエラーになります (行は二重になりません。楽楽販売には何も書きません)。
  親の項目だけを直しても明細を送り直すので、画面を開き直す (読み直す) まで自動保存はエラーになり続けます。開き直せば続きを保存できます。
  重複不可項目で指す明細では、足した行も値で指せるので、送り直しても同じ行に当たり、エラーにも二重にもなりません。
  なお、楽観ロック (OptimisticLockingField) のあるモジュールでは、自動保存そのものが使えません (Elaphos の制限)

## 6. モジュールを作る

デザイナで、楽楽販売のデータソースの表からモジュールを作ります (DB のテーブルから作るのと同じ手順)。

- モジュールの DbTable は `Tables` で付けた表名、フィールドの DbColumn はメタ情報のファイルの列の `Name`
- Id フィールドの DbColumn はキーの列 (レコードの ID。楽楽販売が採番します)
- 読み取り専用の列のフィールドは表示だけにします。フィールド名を `CreatedAt`・`UpdatedAt`・`Creator`・`Updater` にすると、システムのフィールドとして本体が値を書くので、読み取り専用の列に結ぶと更新がエラーになります
- 明細の列は文字の列として見えるので、表から作ると文字のフィールドになります。5 章のとおり ListField と行のモジュールに作り替えます

### 削除

- 削除の権限 (CanDelete) をオンにすると、モジュールの削除が楽楽販売のレコードの削除になります。**楽楽販売の削除は元に戻せません** (明細も一緒に消えます)
- 消す前にレコードを読み、この表に見えるレコード (絞込みのある表では、絞込みに合うもの) だけを消します。無いレコードの削除は何もせずに成功します。
  ただし削除の要求に、楽楽販売のエラーの形でない 404 (URL の誤りなど) が返ったときは `NotFound` のエラーになります
- 読んでから消すまでの間に楽楽販売で入った変更は防げません
- 消さずに残したいときは、論理削除にします。楽楽販売に削除日時の項目 (日時) を作って一覧画面設定に入れ、その列を DateTimeField `DeletedAt` に結びます。
  削除は削除日時を書く更新になり、削除日時のあるレコードは一覧・検索に出なくなります (サンプルアプリの `Customer` が例です)

### ほかの表との関係

相手の表のレコードの ID をそのまま持つ数値の列は、LinkField にできます (DbColumn にその列、検索先に相手の表のモジュール、値に相手の Id)。
親子 (親の詳細の中に子の一覧) は、子の表の親の ID の列を使って、DB のテーブルと同じように ListField で作れます。相手の表も同じデータソースの `Tables` に入れておきます。

楽楽販売の「DB 参照」のような項目が CSV にどんな値で出るか (相手のレコードの ID か、表示の文字か) は確かめていません。

### 楽観ロック

OptimisticLockingField の DbColumn に更新日時の列 (`DateTime`・読み取り専用) を指定します (IncrementVersion はオフ)。

- 更新の前にレコードを読み、更新日時が画面で読んだときと同じかを確かめてから書きます。違えば保存は競合のエラーになり、書きません。
  楽楽販売の更新 API は版を条件にできないので、**確かめてから書くまでの間に入った別の更新は防げません** (後から書いた方が残ります)
- 見分けられるのは、CSV に出る更新日時の細かさまでです (表示の書式が分までなら、同じ分の中の別の更新は見分けられません)

## 7. 動き

### 一覧・検索

モジュールの検索条件・並び・ページング・件数・集計は、DB のテーブルのモジュールと同じように使えます (LinkField 越しの項目・子の一覧の項目での検索も)。

楽楽販売の API は任意の条件・並びを受け付けない (保存した絞込みの ID を指定するだけ) ので、コネクターは**表のレコードを全部読んでから**、絞り、並べ、ページを切り、数えます。

- 読むのは CSV エクスポートで、1 回に 200 件ずつです。2 回目からは前の回の最後の 1 件を重ねて読み、つながっていること (読んでいる間に表が変わっていないこと) を確かめます。つながっていなければエラーになります。
  新しいレコードが 1 件も来ない回まで読むので、N 件の表を読むのに要求はおよそ N ÷ 199 + 1 回かかります (1,000 件なら 7 回)
- 1 つの表から読むレコードが `MaxRows` (既定 1,000) を超えるとエラーになります (切り捨てません)。レコードの多い DB は、楽楽販売の絞込みで絞った表 (`Tables` の 4 つ目) にしてください
- LinkField の表示名・リンク越しの項目・子の一覧の項目での条件は、相手の表も全部読みます。1 回の問い合わせの中では、同じ表を 2 回は読みません (問い合わせをまたいでは持ちません)
- 文字の比較: 等しいは大文字・小文字を区別し、部分一致は区別しません。空欄は、昇順で後に並びます
- 詳細の表示 (Id での 1 件の読み出し) と更新・削除の前の確かめも、既定では表を全部読みます。
  接続文字列に `UseRecordViewApi=true` を書くと、絞込みの無い表で、キー以外の全部の列に項目 ID があれば、レコード参照 API で 1 件だけ読みます (応答に文字でない値があれば、表を全部読み直します)。
  既定でオフなのは、レコード参照と CSV エクスポートで同じ値が同じ文字で返るか (数値の丸め・日時の秒) を確かめていないためです (違うと、一覧で読んだ更新日時と比べる楽観ロックが合わなくなります)。
  絞込みのある表で 1 件を直接読まないのは、絞込みの外のレコードを読めてしまうためです

### 要求の数と待ち

楽楽販売の API には 1 アカウントにつき毎分の要求の数の上限があります。コネクターは `RequestsPerMinute` (既定 15) を超えないように、超えるときは空くまで待ちます。待つ時間が `TimeoutSeconds` を超えるときは、送らずにエラー (`ServiceUnavailable`) にします。

- **画面が遅くなります。** 表を全部読むので、1 つの画面を開くのに、表の大きさとリンク先・子の一覧の数に応じた要求が要ります。上限に達すると、次の要求は前の要求から 1 分たつまで待ちます。
  毎分 15 要求なら、1,000 件の表 (7 要求) を 2 回読むだけで上限に近づきます。レコードの多い表を一覧・リンク先に持つ画面を続けて開くと、数十秒待つことがあります
- 待ちを減らすには: 絞込みで表を小さくする・1 つの画面に楽楽販売の一覧やリンクを多く並べない・`UseRecordViewApi` を使える表で使う
- 同じ `Url` と `ApiToken` の接続は、アプリの中で送った要求の数を合わせて数えます (CSV 取込の口も同じ)。ほかのアプリ・ほかの連携が同じアカウントで API を使うなら、その分を見込んで小さくします
- 上限は接続ごとの `RequestsPerMinute` です。送るときに、同じ `Url` と `ApiToken` の全部の要求を合わせた数を、その接続の上限と比べます (値の違う接続が混ざると、小さい値の接続は合計がその値に届いている間は待ちます)
- `RequestsPerMinute` を変えると、変えた後に作られた接続から効きます。小さくした後に大きくし直しても、アプリの再起動は要りません

### 保存

- 更新・削除の前にレコードを読み直して、楽観ロックと条件を確かめます。`UseRecordViewApi` を使わない表では、更新・削除 1 件ごとに表を全部読みます
- 追加は「レコード登録」、更新は「レコード更新」、削除は「レコード削除」で、1 件ずつ楽楽販売に送られ、**トランザクションに入りません**。1 回の保存で複数のレコードを書いたとき、後のレコードで失敗しても先に書いたレコードは戻りません
- 書き込みは送り直しません。送った後に応答が無かったときは「結果が分からない」エラーになります。楽楽販売の画面でレコードを確かめてからやり直してください
- 楽楽販売の入力チェックのエラー (必須・書式など) は、項目 ID と楽楽販売の文言つきで保存のエラーになります

## 8. CSV 取込

楽楽販売の CSV 取込 (画面で作った「CSV 取込設定」に従って、楽楽販売が後でまとめて取り込む機能) を、サーバーの処理から予約できます。データソースの口ではないので、モジュールの保存では使いません。

```csharp
var connection = HanbaiConnection.FromDataSources(dataSources).Single(e => e.Settings.Name == "Hanbai");
var importer = new HanbaiCsvImporter(connection);

var reserved = await importer.UploadAndReserveAsync("Customers", importId, "customers.csv", csvBytes);
if (reserved.Status == HanbaiRequestStatus.Succeeded)
{
    var status = await importer.GetStatusAsync(reserved.ProcessId!);
    //status.IsFinished になるまで、時間を置いて GetStatusAsync を繰り返す
}
```

| メソッド | 内容 |
|---|---|
| `UploadAsync(fileName, content)` | ファイルをアップロードし、ファイル ID を返す。楽楽販売はアップロードしたファイルを翌日の 0 時に消します |
| `ReserveAsync(tableName, importId, fileId)` | アップロードしたファイルで取込を予約し、処理 ID を返す |
| `UploadAndReserveAsync(tableName, importId, fileName, content)` | アップロードと予約を 1 回で行う |
| `GetStatusAsync(processId)` | 取込の状況 (`Condition` = 取込待ち・取込中・完了・強制終了、`Progress`、`SucceedCount`、`FailureCount`、`IsFinished`) |

- `tableName` は接続文字列の `Tables` の表名です (その DB に取り込みます)。`importId` は楽楽販売の CSV 取込設定の ID です。列の対応・文字コードは取込設定に従うので、CSV はそれに合わせて作ります
- ファイルは拡張子 `.csv`・2,000,000 バイトまでです (超えると送らずに失敗)
- 失敗は例外にせず、結果の `Status` (`Succeeded` / `Failed` / `Unknown`)・`ErrorKind`・`Message` で返します
- **送り直さない**: アップロードと予約は、送った後に応答が無いと `Unknown` になります。アップロードの `Unknown` はもう一度アップロードしてかまいません (使われないファイルが 1 つ残るだけ)。
  予約の `Unknown` は、取込が予約されたかを楽楽販売の画面で確かめてから予約し直してください (二重に取り込まないため)。状況の照会は、混み合い・通信の失敗をやり直します
- 楽楽販売の応答に処理の状態が無いときは、状況を読めなかった失敗 (`Unknown`) になります
- 「完了」でも取り込めなかった行があることがあります。`FailureCount` を見て、行の中身は楽楽販売の画面のエラーデータで確かめます (API では返りません)
- 要求の数は、同じ接続の読み書きと同じ枠で数えます

## 9. 使えないもの

- 明細の行の削除・並べ替え・明細の列での検索
- ファイル / 画像の項目の中身・承認フロー
- QueryField のモジュール・ExecuteSqlField (SQL も、名前で呼ぶ処理も実行できません)
- 楽楽精算・楽楽請求・楽楽電子保存は、このコネクターではなく型つきの操作です ([Seisan.md](Seisan.md)・[Seikyu.md](Seikyu.md)・[DenshiHozon.md](DenshiHozon.md))。楽楽明細・楽楽勤怠には対応していません

## エラー

コネクターの失敗は `RakuRakuException` で、`Kind` で種類が分かります。`StatusCode` に HTTP のステータス、`ErrorCode` に楽楽販売のエラーのコード (応答の `errors.code`) が入ります。
API トークン・URL (ホスト名)・接続文字列はメッセージに入りません。

| Kind | 内容 |
|---|---|
| `Authentication` | 認証できない (API トークンの誤り・無効。401) |
| `Forbidden` | 使えない (API 連携オプションの契約・接続元の IP の許可。402・403) |
| `NotFound` | 対象が無い (404。URL の誤り)。表が接続文字列の `Tables` やメタ情報に無い |
| `InvalidRequest` | 要求の誤り・楽楽販売の入力チェックのエラー、`MaxRows` の超過、明細の書き方の誤り (足した行のキーが空など) |
| `Conflict` | 読んだ後に楽楽販売で明細が変わっていた (画面の行の明細キーが今の明細に無い)。409 |
| `NotSupported` | 設定の誤り・コネクターが扱えない操作 (明細の行の削除・並べ替えなど)・メタ情報と CSV の見出しの違い |
| `ServiceUnavailable` | 楽楽販売の側・通信の障害、要求の数の上限 (429)、メンテナンス中の画面 (HTML) が返った。つながらず何も送られなかった書き込みもこれです |
| `WriteResultUnknown` | 書き込みを送ったが、処理されたかどうかが分からない (楽楽販売のレコードを確かめてからやり直してください) |
| `Unknown` | 上のどれにも当たらない応答 (想定外の形の応答・読めない値など) |

楽観ロックの失敗 (更新日時が違う) は、`RakuRakuException` ではなく保存の失敗として本体が伝えます。

読み出しは一時的な失敗 (429・502・503・504・通信の失敗) を、時間を置いて 3 回までやり直します (待ち時間は `Retry-After` があればそれ。60 秒を超えるなら待たずにエラー)。書き込みはやり直しません。
