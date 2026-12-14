# サンプルアプリ (Source/Example) を手元で動かす

`Source/Example` は、コネクターを組み込んだ Web アプリ (Cookie 認証のテンプレート) とデザイナ、そのデザインのプロジェクトです。
楽楽販売のモックにつないで、顧客・受注・受注の明細の一覧・検索・並び替え・ページング・詳細・保存・削除と、
リンク越しの項目での検索・明細の行の編集・楽観ロック・集計を試せます。
受注の詳細からは、楽楽精算のモックのプロジェクト マスタへ受注を登録する (取込を予約して状況を照会する) 見本も試せます (下の「楽楽精算に登録する見本」)。

| フォルダ | 内容 |
|---|---|
| `LowCodeApp.Server` / `LowCodeApp.Client` / `LowCodeApp.Client.Shared` | Web アプリ。コネクターの組み込みは `LowCodeApp.Server/Infrastructure/DataService.cs` (`DbAccess`)。保存の失敗の文言に、楽楽販売に書き込み済みのレコードを書き添えるのは `LowCodeApp.Server/Infrastructure/ExceptionHandlerUtils.cs`。楽楽精算の操作を呼ぶのは `LowCodeApp.Server/Controllers/SeisanProjectController.cs` |
| `LowCodeApp.Designer` | コネクターを組み込んだデザイナ (`App.xaml.cs` と `DbAccessorFactory.cs`) |
| `Design` | デザインのプロジェクト (`app.clprj`)。モジュール `Customer` / `Order` / `OrderWithLines` / `OrderLine` (楽楽販売)、`OrdersByCustomer` (集計の画面)、`Home` と `AppUser` (ログインするユーザー・SQLite)。`Order.mod.cs` が楽楽精算に登録するボタンのスクリプト |
| `Design/ServerFiles/rakurakuhanbai.RakuRaku.metadata.json` | 表の定義 (メタ情報)。モックの一覧画面設定の見出しに、型・項目 ID・キー・明細を書いたもの |
| `Data/main.sql` | ログインするユーザーの表と、最初のユーザー (admin / admin) |

.NET 10 の SDK が要ります (デザイナとモックは .NET 8)。Elaphos のライセンスを登録したマシンで動かします (下の「ライセンス」)。

作業用のファイル (ログインするユーザーの SQLite・送ったデザインの `App.zip`・添付のファイル) は、`Source/Example/.local` に置きます (リポジトリには入りません。`.gitignore` 済み)。
Web アプリの `LowCodeApp.Server/appsettings.Development.json` は、このフォルダを `LowCodeApp.Server` のフォルダからの相対パス (`../.local/...`) で指しています
(`dotnet run --project` でも Visual Studio でも、Web アプリはプロジェクトのフォルダを作業フォルダにして起動します)。
置き場所を変えるときは、`appsettings.Development.json` を書き換えずに環境変数で上書きできます (`ConnectionStrings__Main`・`DesignFileDirectory`・`FileSystemStorages__0__Directory`・`FontFileDirectory`)。
以下の `<リポジトリ>` は、このリポジトリを置いたフォルダの絶対パスです (例: `D:/work/Codeer.LowCode.Blazor.Connectors.RakuRaku`)。

## 1. モックを起動する

```
dotnet run --project Source/RakuRaku.Mock
```

`http://localhost:5091` で待ち受けます。楽楽販売・楽楽精算・楽楽請求・楽楽電子保存のモックが 1 つのプロセスに立ちます。楽楽販売のモックのデータは 顧客 (DB `101`・一覧画面設定 `2001`) 12 件と、受注 (DB `102`・一覧画面設定 `2101`、明細つきの一覧画面設定 `2102`) 15 件です。
接続文字列は次のとおりで、このあと 2 か所で使います。

```
Provider=RakuRakuHanbai;Url=http://localhost:5091/mock/;ApiToken=mock-api-token-0000000000000000;Tables=Customers:101:2001,Orders:102:2101,OrderLines:102:2102
```

- `Tables` の `Customers` / `Orders` / `OrderLines` は、デザインのモジュールの表名 (`DbTable`) です。実物の楽楽販売につなぐときは、DB スキーマ ID と一覧画面設定 ID をその環境のものにします (表名は変えません)
- `ApiToken` はモックの API トークン (架空のもの) です。`http` の `Url` はループバックのアドレスのときだけ使えます (実物は `https`)

モックを止めるとデータは最初に戻ります。モックの使い方は [RakuRakuMock.md](RakuRakuMock.md) にあります。

## 2. デザイナの設定を作る

`Source/Example/Design/designer.settings.Development.json` を作ります (リポジトリには入れません。`.gitignore` 済み)。
デザイナは起動したフォルダが決まらないので、パスは `<リポジトリ>` を実際のフォルダにした絶対パスで書きます。

```json
{
  "ConnectionStrings": {
    "Main": "Data Source=<リポジトリ>/Source/Example/.local/Data/rakuraku_example.db;",
    "RakuRaku": "Provider=RakuRakuHanbai;Url=http://localhost:5091/mock/;ApiToken=mock-api-token-0000000000000000;Tables=Customers:101:2001,Orders:102:2101,OrderLines:102:2102"
  },
  "CurrentDeployInfoName": "local",
  "DeployInfo": {
    "local": {
      "DeployMethod": "FileSystem",
      "AppName": "App",
      "Directory": "<リポジトリ>/Source/Example/.local/Designs"
    }
  }
}
```

コマンドで送る (下の 4.) ときは、`local` に `"AllowCliDeploy": true` も書きます。

表と列の定義は `Design/ServerFiles/rakurakuhanbai.RakuRaku.metadata.json` から読みます。デザイナも Web アプリもこのファイルを読み、楽楽販売 (モック) に列の定義を取りに行きません (Web アプリはデプロイした `App.zip` の中のものを読みます)。
楽楽販売には列の定義を返す API が無いので、このファイルはデザイナの Tools > 楽楽販売のメタ情報を更新 (CSV エクスポートの見出しを読み、新しい見出しを文字の列として足す) と、人の手 (型・項目 ID・キー・明細を書く) で作ります。
モックに対して更新を実行しても、このファイルは変わりません (見出しがそろっているので、足す列も無くなった見出しもありません)。

## 3. ログインするユーザーの DB を作る

`Source/Example/.local/Data` のフォルダを作ってから、デザイナをビルドして (WPF なので VS の MSBuild)、`sql` コマンドで `Data/main.sql` を流します。
デザイナは `Source/Example/LowCodeApp.Designer/bin/Debug/net8.0-windows/LowCodeApp.Designer.exe` にできます。

```
LowCodeApp.Designer.exe sql <リポジトリ>/Source/Example/Design --datasource Main --file <リポジトリ>/Source/Example/Data/main.sql --out sql-result.json
```

## 4. デザインを送る

デザイナで `Source/Example/Design/app.clprj` を開き、デプロイします。`Source/Example/.local/Designs/App.zip` ができます。
コマンドなら `LowCodeApp.Designer.exe deploy <リポジトリ>/Source/Example/Design --out deploy-result.json` です (設定に `AllowCliDeploy` が要ります)。

## 5. アプリを起動する

楽楽販売の接続文字列と楽楽精算の設定 (Url・API トークン) は `appsettings` に書かず、環境変数で渡します (PowerShell の例。値はモックのもの)。

```
$env:ConnectionStrings__RakuRaku = "Provider=RakuRakuHanbai;Url=http://localhost:5091/mock/;ApiToken=mock-api-token-0000000000000000;Tables=Customers:101:2001,Orders:102:2101,OrderLines:102:2102"
$env:RakuRakuSeisan__Url = "http://localhost:5091/seisan-mock/"
$env:RakuRakuSeisan__ApiToken = "mock-seisan-token-000000000000"
dotnet run --project Source/Example/LowCodeApp.Server --launch-profile http
```

楽楽精算の設定が無くてもアプリは動きます (楽楽精算に登録するボタンが「設定がありません」と出すだけです)。

`http://localhost:5093` を開き、admin / admin でログインします。保存はモックのデータに入ります。

| モジュール | 内容 |
|---|---|
| `Customer` (メニューの「顧客」) | 顧客 DB (表 `Customers`)。Id はレコードの ID の列 (`Id`)。取引状況は Enum の選択、登録日時・更新日時は表示だけ。削除は論理削除 (削除日時の列 `DeletedAt` に書く更新。楽楽販売のレコードは残り、一覧には出ない。モックの C009 は最初から削除済み)。楽観ロック (更新日時)。詳細の下に「この顧客の受注」の一覧 |
| `Order` (「受注」) | 受注 DB (表 `Orders`)。顧客へのリンク (顧客の ID を入れた数値の列 `CustomerId`)・計算の項目の税込金額 (表示だけ)・楽観ロック (更新日時)。削除は楽楽販売のレコードを消す。一覧は受注日の降順で 10 件ずつ。詳細の下に楽楽精算に登録するボタン |
| `OrderWithLines` (「受注の明細」) | 受注 DB の明細つきの一覧画面設定 (表 `OrderLines`)。明細 (列 `Lines`) を詳細の中で足す・直す。楽観ロック (更新日時) |
| `OrderLine` | 明細の行 (行の JSON をノードにした JsonField)。メニューには出しません |
| `OrdersByCustomer` (「顧客別の受注」) | 受注の件数を 顧客 × 状態 で集計するクロス集計 (スクリプトの `ModuleAggregator`)。件数の多い 5 社だけを出す |

そのほかの見本と、楽楽販売ならではの点:

- 受注の一覧に顧客名 (リンク越しの項目 `Customer.CustomerName`) を出し、顧客名で検索します。顧客の無い受注 (モックの J-0013 は顧客 ID 999) の顧客名は空です
- 楽楽販売は任意の条件・並び・集計を受け付けないので、コネクターは表のレコードを全部読んでから、アプリの側で絞り、並べ、数えます
- 楽楽販売への要求は 1 分あたりの数が限られます (接続文字列の `RequestsPerMinute`、既定 15・上限 20)。上限に達すると空くまで待つので、続けて画面を開くと表示が数十秒待たされることがあります (モックでも同じです)
- 明細の行は消せません (コネクターが断るので、明細の一覧に削除のボタンを置いていません)。行の追加と変更は受注と一緒に 1 回で保存されます
- 楽観ロックは更新日時の列で見ます (`IncrementVersion` は false。更新日時は楽楽販売が保存のたびに変えます)
- 更新日時・登録日時のフィールドの名前は `ModifiedAt` / `RegisteredAt` です (`UpdatedAt` / `CreatedAt` は本体が保存のたびに値を入れる名前なので、読み取り専用の列には使えません)
- 楽楽販売への書き込みはトランザクションに入りません。保存の途中で失敗したとき、楽楽販売に書き込み済みのレコードはエラーの文言に書き添えます (`ExceptionHandlerUtils`)

DB とデザインの置き場所は `LowCodeApp.Server/appsettings.Development.json` (`ConnectionStrings:Main`・`DesignFileDirectory`) です。環境変数 `ConnectionStrings__Main`・`DesignFileDirectory` でも上書きできます。

## 楽楽精算に登録する見本

調査資料 ([02-RakuRaku-Design.md](02-RakuRaku-Design.md) の「最初に通す業務シナリオ」) の最初の一歩 (案件を楽楽精算に登録する) を、最小の形にしたものです。
受注 (`Order`) の詳細の下の「楽楽精算のプロジェクトに登録」を押すと、受注番号をプロジェクトコード、件名をプロジェクト名にした 1 行の CSV で、楽楽精算のプロジェクト マスタへの CSV 取込を予約します。
「取込の状況を見る」を押すと状況を照会して、結果を画面に出します (モックは 1 回目の照会で取込待ち、2 回目に完了します)。

| 置き場所 | 内容 |
|---|---|
| `Design/Modules/Order.mod.cs` | ボタンのスクリプト。`WebApiService.Post` / `Get` (ホストのテンプレートのスクリプト オブジェクト) で下の API を呼び、返った文を `SeisanResult` (ラベル) に出す |
| `LowCodeApp.Server/Controllers/SeisanProjectController.cs` | `POST api/rakuraku/seisan/project/reserve` (受注をログインしているユーザーの権限で読み、`SeisanOperations.ReserveMasterImportAsync` で予約する) と `GET api/rakuraku/seisan/project/status/{処理 ID}` (`GetMasterImportStatusAsync`)。楽楽精算の設定は環境変数 `RakuRakuSeisan__Url`・`RakuRakuSeisan__ApiToken` (設定のセクション `RakuRakuSeisan`) から読む |

- **送り直さない規則**: 予約を送った後に応答を受け取れなかった (`Unknown`) ときは、「予約されたかは分かりません。楽楽精算の画面で取込の状況を確かめてから」と出し、ボタンをその画面では押せなくします (予約が受け付けられたときも同じ)。サーバーもやり直しません
- **画面を開いている間の照会だけです**: 予約の処理 ID はスクリプトの変数に持つだけで、保存しません。画面を閉じたら、取込の結果は楽楽精算の画面で確かめます。予約の記録・後で照会するワーカー (ジョブ) は作っていません (実際のアプリでは、処理 ID を記録して、ジョブで照会する形をアプリが作ります)
- 保存していない変更があるときは送りません (保存した受注の内容を送ります)
- CSV の列は見本です。実物の楽楽精算では、プロジェクト マスタの CSV のテンプレートに合わせます ([Seisan.md](Seisan.md))
- **サンプルの画面は楽楽精算だけです。** 楽楽請求・楽楽電子保存の操作と、楽楽販売の CSV 取込を呼ぶ画面はありません (単体テストとモックのテストで確かめています。使い方は [Seikyu.md](Seikyu.md)・[DenshiHozon.md](DenshiHozon.md)・[Hanbai.md](Hanbai.md))

## ライセンス

- Elaphos の開発ライセンス (またはトライアル) のあるマシンで動かします。Web アプリ・デザイナのビルドも、ライセンスの無いマシンでは止まります (エラー `CLB0001`)。ライセンスの登録のしかたは Elaphos のマニュアルの「ライセンス」にあります
- ドメイン単位のライセンスを使うサーバーでは、キーを環境変数 `DomainLicense` で渡します (`appsettings` に書いてリポジトリに入れない)。ライセンスの自動更新は `IsLicenseAutoUpdate` (`appsettings.Development.json` は `true`)

## デザイナのテスト

`Source/Codeer.LowCode.Blazor.Connectors.RakuRaku.DesignerTest` は、Example のデザイナを起動して Friendly で操作します (`Example/Design` を一時フォルダに写して使い、モックはテストのプロセスの中に立てます)。
WPF なので VS の MSBuild でビルドします。Elaphos のライセンスを登録したマシンが要ります。

```
cd Source
set MSBUILDDISABLENODEREUSE=1
MSBuild.exe Codeer.LowCode.Blazor.Connectors.RakuRaku.DesignerTest -restore -m:1
dotnet test Codeer.LowCode.Blazor.Connectors.RakuRaku.DesignerTest --no-build
```

プロジェクトを開いて落ちないこと (メタ情報のファイルが無い・接続文字列が誤っているときも)、メタ情報の更新 (モックに対してファイルが変わらない・ファイルが無いときに見出しから作る・見出しを足した / 外したときの報告・API トークンの誤り・つながらないとき)、デザインチェックの案内、表からモジュールを作ることを試します。

## ブラウザのテスト

`Source/Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest` は、ここまでの手順を一時フォルダで自動で行い (モック・DB・App.zip・アプリの起動)、ヘッドレスの Chrome で操作します。
上の手順で作った設定や DB は使いません。Chrome と、Elaphos のライセンスを登録したマシンが要ります。

```
cd Source
MSBUILDDISABLENODEREUSE=1 dotnet build Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest -m:1
dotnet test Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest --no-build
```

顧客の一覧・検索・並び替え・詳細・作成・更新・削除と楽観ロックの競合、受注のページング・リンク越しの検索・更新・削除、明細の行の変更と追加、顧客別の受注の集計、楽楽販売がエラーを返したときの文言、
楽楽精算への登録 (予約 → 完了の表示・結果が分からないときの表示。楽楽精算のモックもテストのプロセスの中に立てる) を試します。
自動保存 (AutoSubmitField) と明細の組み合わせ (`AutoSubmitLinesTest`) は、デザインを写して自動保存を足した Web アプリを、そのテストだけで別に起動して試します。
楽楽販売の要求数の上限 (毎分 20) で待つので、全部で数分かかります。
