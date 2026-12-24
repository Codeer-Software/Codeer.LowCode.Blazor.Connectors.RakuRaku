# Codeer.LowCode.Blazor.Connectors.RakuRaku - Project Guide

## プロジェクト概要

製品名は Elaphos (パッケージ ID・名前空間・リポジトリ名は `Codeer.LowCode.Blazor` のまま。文中の CLB はその略)。

Elaphos を、ラクスの楽楽シリーズにつなぐライブラリ。製品ごとに形が違う。

| 製品 | 形 | 使う API |
|---|---|---|
| 楽楽販売 | **データソースのコネクター** (本体の `IDataSourceConnector`)。DB をモジュールの表にする (一覧・検索・集計・追加・更新・削除・明細)。ほかに CSV 取込の予約 (`HanbaiCsvImporter`) | CSV エクスポート・レコード参照・登録・更新・削除・ファイルアップロード・CSV 取込の 3 つ。ヘッダー `X-HD-apitoken` |
| 楽楽精算 | 型つきの操作 (`SeisanOperations`)。マスタの CSV 取込の予約と状況・自動ファイル出力の取得 | `api/v1/csvimport`・`csvimportprocess`・`fileGenerate`。ヘッダー `X-RS-apitoken` |
| 楽楽請求 | 型つきの操作 (`SeikyuOperations`)。マスタの取込の予約と状況 | `api/v1/masters/import`。ヘッダー `X-SK-apitoken` |
| 楽楽電子保存 | 型つきの操作 (`DenshiHozonOperations`)。帳票登録・外部取込と、その状態 | `v1/files/reports`・`pre-reports`・`{id}/status`。ヘッダー `X-WB-apitoken` |

楽楽精算・請求・電子保存にはレコードを読む API が無いので、データソースにはならない。サーバーの処理 (ホストのコード・サーバーサイドスクリプトから呼ぶ .NET の処理) から呼ぶ型つきの操作にした。
楽楽明細・楽楽勤怠は通信の仕様が分からないので作っていない。

NuGet パッケージ `Codeer.LowCode.Blazor.Connectors.RakuRaku.Server` / `Codeer.LowCode.Blazor.Connectors.RakuRaku.Designer` (MIT) として配布する (まだ公開していない。版は 0.1.0)。

**実物の楽楽シリーズには一度もつないでいない (実測 0 件)。** 公開資料に書かれていない点はライブラリが仮定を置き、モックも同じ仮定で作った。仮定は末尾の「未確認」に製品ごとの番号で並べてある。

- **ターゲット**: .NET 8.0 / C# (Nullable 有効, ImplicitUsings 有効)。`.Designer` と `.DesignerTest` は net8.0-windows (WPF)。Example の Web アプリと `.SeleniumTest` は net10.0
- **本体**: NuGet パッケージ `Codeer.LowCode.Blazor` 1.4.1 (デザイナは `Codeer.LowCode.Blazor.Designer` 1.4.1) で参照する (ビルドとテストはパッケージだけでできる)。本体のソースは直接編集しない (このリポの都合で本体を変えない。足りない口はユーザーに相談)。
  コネクターの約束 (条件の形・空の値・日時・並び・書き込み) は、マニュアルの「データソースのコネクターを作る」
  (https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Manual/blob/main/JP/user_code/data_source_connector.md) にある。
  読み出し・集計・書き込みの組み立て (`QueryPlanner`・`QueryExecutor`・`HanbaiConnector`) を変える前に読む。書いていないことは手本のコネクターの実装が手がかり (約束を推測で広げない)
- **作りの手本**: M365 版 (https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.M365) と desknet's NEO 版 (https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.DeskNets)。
  手元に無ければこのリポの隣に clone して読む。プロジェクトの分け方・csproj・テストのハーネス・Designer の結線・Example・GUI テスト・文書の構成はここに揃える。
  `QueryPlanner.cs`・`QueryPlans.cs`・`QueryExecutor.cs`・`HanbaiFilter.cs` は M365 版 (元は Pleasanter 版 https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.Pleasanter) の写し。共通化は先送り。
  明細を親の表の文字の列 (行の JSON 配列) として見せる形は、kintone 版・NetSuite 版と同じ
- **現在地と次にやること**: `Docs/Handover.md` (人が読む引き継ぎ) と `Docs/TODO.md`。このファイルの末尾の「確認済み・未確認・未実装」も
- **実物の検証環境**: `Docs/TestEnvironment.md` (4 製品それぞれの環境を、担当者と会話しながら作る手順と、仮定ごとの確かめ方)。まだ環境は無い。
  検証は楽楽精算から始める。環境の入手について分かっていることは `Docs/TestEnvironment.md` の 4.1 (公開ページの内容と、ラクスの回答: 無料トライアルは自社での利用の見込みが前提)
- **利用者向けの文書**: `README.md`・`Docs/Hanbai.md` (楽楽販売)・`Docs/Seisan.md`・`Docs/Seikyu.md`・`Docs/DenshiHozon.md`・`Docs/RakuRakuMock.md` (モック)・`Docs/Example.md` (サンプルアプリ)
- **調査資料**: `Docs/01-RakuRaku-API.md` (API の調査) / `Docs/02-RakuRaku-Design.md` (設計の提案) / `Docs/03-RakuRaku-Test.md` (検証環境と受入試験の案)。
  **外部の調査者の資料で、提案であって決定ではない** (食い違うところはこのファイルが優先。中身は変えない)。採らなかった点は下の「調査資料から採らなかったもの」。
  `Docs/04-Research-Request.md` は、資料から決まらなかった挙動を外部の調査者に頼む追加調査の依頼書 (回答はまだ無い)。下の「未確認」の各仮定に、当たる質問の番号を書いてある。回答が来たら、実測と区別して反映する

## リポジトリ構成

```
Source/
├── Codeer.LowCode.Blazor.Connectors.RakuRaku.slnx
├── Codeer.LowCode.Blazor.Connectors.RakuRaku.Server/   # サーバー側ライブラリ (WPF・ASP.NET に依存しない。依存は本体だけ)
│   ├── Hanbai*.cs                       # 楽楽販売
│   │   ├── HanbaiConnectionSettings.cs  # 接続文字列の解釈と検証 (public)・HanbaiTableSetting (Tables の 1 つ)
│   │   ├── HanbaiConnection.cs          # 接続 1 つ (public): データソースから作る・全件の読み出し (明細のまとめ)・1 件・登録・更新・削除
│   │   ├── HanbaiConnector.cs           # IDataSourceConnector の実装 (public)
│   │   ├── HanbaiDetails.cs             # 明細の値 (行の JSON) と登録・更新の details の変換 (internal)
│   │   ├── HanbaiCsvImporter.cs ほか    # CSV 取込 (public): HanbaiFileUploadResult・HanbaiCsvImportResult・HanbaiCsvImportStatusResult・HanbaiCsvImportCondition・HanbaiRequestStatus
│   │   ├── HanbaiMetadataFile.cs        # メタ情報のファイル (public): 読む・更新する・結果 (HanbaiMetadataUpdateResult)
│   │   ├── HanbaiTableDefinition.cs     # 表と列と明細の定義 (internal)・本体の DbTableDefinition への変換
│   │   ├── HanbaiApi.cs                 # 楽楽販売の要求の形と応答の読み方 (internal)。仮定の大半はここ
│   │   ├── HanbaiClient.cs              # HTTP の送信 (internal): やり直し・エラーの分類・流量
│   │   ├── HanbaiRateLimiter.cs         # 毎分の要求の数の制御 (internal。4 製品で共用)
│   │   ├── HanbaiValues.cs              # 値の読み書きの書式と比較 (internal)
│   │   └── HanbaiFilter.cs / QueryPlanner.cs / QueryPlans.cs / QueryExecutor.cs   # 条件・読み出し・集計 (internal。写し)
│   ├── Seisan*.cs                       # 楽楽精算: SeisanSettings・SeisanOperations・要求と結果の型・SeisanApi (internal)
│   ├── Seikyu*.cs                       # 楽楽請求: SeikyuSettings・SeikyuOperations・要求と結果の型・SeikyuApi (internal)
│   ├── DenshiHozon*.cs                  # 楽楽電子保存: DenshiHozonSettings・DenshiHozonOperations・DenshiHozonDocument・結果・DenshiHozonApi (internal)
│   └── RakuRaku*.cs                     # 3 製品の共通: RakuRakuApiSettings・RakuRakuOperationResult・RakuRakuRequestStatus・RakuRakuImportOutcome・
│                                        #   RakuRakuCsv (MS932)・RakuRakuApiClient / RakuRakuApiSupport / RakuRakuProduct (internal)・RakuRakuException (4 製品共通)
├── Codeer.LowCode.Blazor.Connectors.RakuRaku.Designer/   # デザイナの拡張 (WPF。楽楽販売だけ)
│   ├── HanbaiDesignerInitializer.cs     # Initialize / Setup / CreateConnectors
│   └── SpecDocs/RakuRakuHanbai.md       # AI 用の仕様 (埋め込み。ai-refresh が _specs/RakuRakuHanbai.md に書き出す)
├── Codeer.LowCode.Blazor.Connectors.RakuRaku.Test/   # NUnit (291 件)
│   ├── Harness/MockHarness.cs           # モック (TestServer) + 本物のコネクター + 本体の ModuleDataIO。モジュールのデザインもここ
│   ├── Harness/FakeHarness.cs           # 偽の HTTP (FakeHanbai) + 接続。送る要求の形・エラーの分類を細かく見る
│   ├── Harness/ApiHarness.cs            # 精算・請求・電子保存のモック (TestServer) + 操作の型
│   ├── Harness/TestParts.cs             # TestDbAccessor・FakeClock・FakeHanbai・一時フォルダなど
│   └── *Test.cs                         # 下の「ビルド・テスト」
├── Codeer.LowCode.Blazor.Connectors.RakuRaku.DesignerTest/   # デザイナの GUI テスト (Friendly。11 件)
├── Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest/   # Example の Web アプリのブラウザのテスト (21 件)
├── Example/                             # サンプルアプリ (Starter の Cookie のテンプレート + コネクター)。Docs/Example.md
│   ├── LowCodeApp.Server / LowCodeApp.Client / LowCodeApp.Client.Shared / LowCodeApp.Designer
│   ├── LowCodeApp.Server/Controllers/SeisanProjectController.cs   # 受注を楽楽精算のプロジェクト マスタへ登録する見本 (予約と照会)
│   ├── Design/                          # デザインのプロジェクト。ServerFiles/rakurakuhanbai.RakuRaku.metadata.json がメタ情報。Modules/Order.mod.cs が楽楽精算のボタン
│   ├── Data/main.sql                    # ログインするユーザー (SQLite)
│   └── .local/                          # 手で動かすときの作業フォルダ (SQLite・App.zip。git に入れない。appsettings.Development.json が ../.local/ で指す)
└── RakuRaku.Mock/                       # 4 製品の API のモック (ASP.NET。dotnet run で立つ・テストは TestServer / Kestrel で使う)
Docs/                                    # 利用者向けの文書・引き継ぎ・TODO・検証環境・調査資料
IconNuget.png / LICENSE / README.md
```

## ビルド・テスト

```bash
cd Source
MSBUILDDISABLENODEREUSE=1 dotnet test Codeer.LowCode.Blazor.Connectors.RakuRaku.Test -m:1
dotnet build-server shutdown
```

- 単体テスト (モック相手のものを含む) は 291 件で数秒。楽楽シリーズの環境は要らない。時計は `FakeClock` に差し替えてあり、流量の制御とやり直しの待ちは実際には待たない。
  ファイル: Client (楽楽販売の送信・エラーの分類)・CsvAndValues・Settings・MetadataFile・DetailClient (明細の CSV のまとめ方と details の形)・CsvImporter・RateLimiter・
  MockRead / MockWrite / MockJoinAggregate / MockDetail (モック + 本体の ModuleDataIO)・RakuRakuApiCommon・SeisanOperations・SeikyuOperations・DenshiHozonOperations
- dotnet CLI は `MSBUILDDISABLENODEREUSE=1` と `-m:1` を付け、終わったら `dotnet build-server shutdown` (残ったプロセスが dll をつかんで次のビルドが失敗する)
- `.Designer`・`.DesignerTest`・`Example/LowCodeApp.Designer` は WPF なので dotnet CLI ではなく VS の MSBuild でビルドする
  (`vswhere` で MSBuild.exe を探し、環境変数 `MSBUILDDISABLENODEREUSE=1` で `<csproj> -restore -m:1 -v:m -p:UseSharedCompilation=false -nodeReuse:false`)。slnx 全体も同じ MSBuild でビルドできる
- モックを手で立てるときは `dotnet run --project Source/RakuRaku.Mock` (既定 http://localhost:5091。4 製品が 1 つのプロセスに立つ。`Docs/RakuRakuMock.md`)
- ソース (`.cs`・`.csproj`)・文書の改行は CRLF。Git Bash の `sed -i` は CRLF を壊すので使わない
- 製品のアセンブリへの InternalsVisibleTo は出さない (`.Server` の internal を見せるのはテストだけ)

### GUI テスト (DesignerTest)

```bash
cd Source
MSBUILDDISABLENODEREUSE=1 "<VS の MSBuild.exe>" Codeer.LowCode.Blazor.Connectors.RakuRaku.DesignerTest/Codeer.LowCode.Blazor.Connectors.RakuRaku.DesignerTest.csproj -restore -m:1 -v:m -p:UseSharedCompilation=false
dotnet test Codeer.LowCode.Blazor.Connectors.RakuRaku.DesignerTest/bin/Debug/net8.0-windows/Codeer.LowCode.Blazor.Connectors.RakuRaku.DesignerTest.dll --no-build
```

- DesignerTest をビルドすると Example のデザイナも先にビルドされる。実行するとデザイナの画面が実際に立ち上がる (テストごとに起動して閉じる)。操作中はマウス・キーボードに触らない。Elaphos のライセンスを登録したマシンで動かす
- モックはテストのプロセスの中で Kestrel に立てる (127.0.0.1 の空きポート)。止めてから同じポートで立て直せる (つながらないときのテスト)
- デザインのプロジェクトはテストごとの一時フォルダに `Example/Design` を写したもの (`Example/Design` そのものは変えない)。設定 `designer.settings.Development.json` (API トークン入り) はその写しに書き、テストの後にフォルダごと消す
- 1 回の起動に上限 (120 秒)。止めるのはそのテストが起動したデザイナだけ
- 表からのモジュール作成とデザインチェックは、対象プロセスの中の API を直接呼ぶ (WebView の中は WPF のラッパーで触れない)
- 確かめていること: 開いても楽楽販売に要求しない・メタ情報が無いとデザインチェックが直し方を言う・接続文字列の誤りで落ちない・メニューの更新 (Example のファイルが変わらない・ファイルが無ければ見出しから作る・見出しの増減を知らせる)・トークンの誤り / つながらない / 無い一覧でファイルを変えない・表からモジュールを作る
- **モックの見出しを変えたら、Example のメタ情報のファイルもメニューで更新し直す** (`UpdateMetadata_AgainstMock_KeepsExampleFile` が、更新した結果と `Example/Design/ServerFiles/rakurakuhanbai.RakuRaku.metadata.json` を比べる)

### ブラウザのテスト (SeleniumTest)

```bash
cd Source
MSBUILDDISABLENODEREUSE=1 dotnet build Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest -m:1
dotnet test Codeer.LowCode.Blazor.Connectors.RakuRaku.SeleniumTest --no-build
```

- ビルドすると Example の Server も同じ構成でビルドされ、テストはその出力 (`bin/<構成>/net10.0`) を別プロセスで起動する。Elaphos のライセンスを登録したマシンで動かす。Chrome はヘッドレス
- モック (楽楽販売と楽楽精算) はテストのプロセスの中で Kestrel に立てる (127.0.0.1 の空きポート)。一時フォルダに SQLite (`Example/Data/main.sql`) と App.zip (`Example/Design` から作る) を作り、設定 (楽楽販売の接続文字列・楽楽精算の `RakuRakuSeisan__Url`・`RakuRakuSeisan__ApiToken`) は環境変数で Web アプリに渡す
- 接続文字列は `RequestsPerMinute=20;TimeoutSeconds=300` (連続して画面を開くので要求の上限に達する)。**上限の待ちで全体に数分かかる**。画面の変化の待ちの上限は 120 秒 (`WebDriverManager.WaitTimeout`)
- シナリオ: Customer (一覧・検索・並び・詳細の受注・作成 / 更新 / 論理削除・競合)・Order (ページング・リンク越しの検索・更新・削除)・OrderLines (明細の表示・行の変更と追加・明細のない受注に行を足す・競合)・OrdersByCustomer (クロス集計)・Error (入力エラー・サーバーエラー・メンテナンス中の HTML)・
  Seisan (受注を楽楽精算のプロジェクトに予約 → 照会で完了の表示・予約の結果が分からないときに送り直さず画面で確かめるよう出す)・
  AutoSubmitLines (自動保存と明細キーの明細。デザインを写して OrderWithLines の楽観ロックを外し AutoSubmitField を置いた Web アプリを、このテストだけで別に起動する)

## 設計: 楽楽販売 (データソースのコネクター)

### 設定 (`HanbaiConnectionSettings`)

```
Provider=RakuRakuHanbai;Url=https://example.com/account/;ApiToken=...;Tables=表名:dbSchemaId:listId[:searchId],…;MaxRows=1000;TimeoutSeconds=60;RequestsPerMinute=15;UseRecordViewApi=false
```

- データソースの種別は `DataSourceType.Connector`。`Provider=RakuRakuHanbai` で楽楽販売のデータソースと見分ける
- `Url` は https だけ (http はループバックのアドレスだけ = モック用)。クエリ・断片・利用者の情報は不可、アカウントのパスが必須
- `Tables`: 表名は `^[A-Za-z0-9_]+$`、ID は `^[0-9]{1,18}$`。3 つか 4 つの部分。表名の重複はエラー。
  **区切りは `,`** (文書ではこれだけを案内する。`;` は接続文字列の項目の区切りと重なるため)。コードは値を `"` で囲めば `;` でも区切れる (テスト「引用符で囲めばTablesをセミコロンで区切れる」)
- **楽楽販売の ID は接続文字列で表名に結び付け、メタ情報のファイルに入れない**。検証と本番で ID が違っても、接続文字列だけを変えればデザインとメタ情報はそのまま使える
- `MaxRows` 既定 1000 (上限 `MaxRowsLimit` = 100000)・`TimeoutSeconds` 既定 60 (上限 int.MaxValue/1000)・`RequestsPerMinute` 既定 15 (1〜20)・`UseRecordViewApi` 既定 false (`true` / `false` 以外はエラー)
- 接続文字列そのものが読めない (Tables を `;` で区切ったなど) とき、自分の `Provider` が書いてあれば「自分のでない」にせずエラーにする
- 誤りは既定値にせず `RakuRakuException` (NotSupported)。文言に API トークン・URL を入れない。Tables の誤りの文言は、表名と ID に使える文字だけのときに限って部分を出す

### 公開の型

| 型 | 内容 |
|---|---|
| `HanbaiConnectionSettings` / `HanbaiTableSetting` | 接続文字列の解釈 |
| `HanbaiConnection` | 接続 1 つ。`FromDataSources` は同じ設定 (`GetIdentityKey`) に同じ接続を返す (流量の枠を共有するため)。`Settings.Name` がデータソース名 |
| `HanbaiConnector` | `IDataSourceConnector`。`new HanbaiConnector(connection, metadataFile)` |
| `HanbaiCsvImporter` と結果の型 | CSV 取込 (下の「CSV 取込」) |
| `HanbaiMetadataFile` / `HanbaiMetadataUpdateResult` / `HanbaiMetadataTableUpdate` | メタ情報のファイル。`FromProject` (デザイナ)・`FromDeployedDesign` (アプリ。App.zip の更新日時と大きさで読み直す)・`GetFileName`・`UpdateAsync` |
| `RakuRakuException` / `RakuRakuErrorKind` | 失敗 (4 製品共通)。`Kind`・`StatusCode`・`ErrorCode` |

### 表と列 (メタ情報のファイル `HanbaiMetadataFile`)

楽楽販売には列の定義を列挙する API が無い。そのため表の定義は、プロジェクトのサーバー専用ファイル `ServerFiles/rakurakuhanbai.<データソース名>.metadata.json` に置き、人が直す。
ファイル名のデータソース名は、英数字・`_`・`-`・`.` 以外を `_` にする。

- **更新 (`UpdateAsync`) は見出しを足すだけ**: Tables の表ごとに CSV エクスポートを limit 1 で読み、新しい見出しを String の列として足す (列名は見出しと同じ。重なれば `_2` など)。
  ファイルに無かった表は、見出し "ID" の列をキー (Number・Nullable false・ReadOnly) にする (**列名も見出しのまま "ID"**)。既にある列の設定は変えない。無くなった見出しの列は消さずに結果 (`MissingHeaders`) で知らせる。
  `Details` に書いた明細の列の見出しは親の列にしない (明細の列は人が Details へ移す)
- 型と項目 ID は人が直す。直した値は次の更新でも残る
- 壊れたファイルは上書きしない。書く内容を読み直して確かめる。同じファイルの更新は直列
- 検証: 表名・列名・見出し (親と明細をまたいで)・項目 ID の重複、`KeyColumn` が列にあり Number か String、`KeyMode` は 0 か 1、明細の宣言 (下)
- 型の対応: Number→decimal、Date→DateOnly、DateTime→DateTime (`IsUtcInstant` false・Kind Unspecified)、Time→TimeOnly、String→string。`RawDbTypeName` は `rakuraku_*`。明細の列は `rakuraku_details` の string
- `GetTableDefinitionsAsync` は「メタ情報にあり・Tables にもあり・キーの列が決まっている」表だけを返す。`GetTableDefinitionAsync` は無い・キーが無いと例外 (直し方の文言つき)

### 明細 (`HanbaiDetails`・`HanbaiConnection.GroupRecords`)

明細は親の表の列 1 つ (`Details.Name`。値は行の JSON 配列の文字) として見せる。モジュールでは ListField の DbColumn にし、行のモジュールのルートの JsonField で受ける (Example の `OrderWithLines` / `OrderLine`)。

- 宣言: `Details` = `{Name, KeyColumn, Columns}`。`KeyColumn` は行を指す列で、項目 ID が `detailKey` なら明細キー、それ以外なら明細の重複不可項目 (Number か String・ItemId 必須・重複不可項目なら ReadOnly 不可)。
  明細キー (`detailKey`) と行番号 (`line`) の列は書けない (読み取り専用として扱う)。`Details.Name` は親の列名と重ならないこと
- 行の JSON: 数値は number、日付は `yyyy-MM-dd`、日時は `yyyy-MM-ddTHH:mm:ss`、時刻は `HH:mm:ss`、空は null。行が無ければ列の値は null。行を指す列も行の JSON に入る (行のモジュールで結線しなくても保存まで残る)
- 読む (仮定 D1): 明細のある表では、同じキーの続く行 (またはキーが空で親の列が全部空の行) を 1 件にまとめる。2 行目からの親の列が 1 行目と違う値ならエラー。
  明細の行の有無は行を指す列で決める (空なのにほかの明細の列に値があればエラー。同じキーが 2 つならエラー)。ページと `MaxRows` は親のレコードで数える (資料: 取得件数は親のレコードの件数)。重ねた親の明細が前のページと違えば「ページがつながらない」のエラーにする (limit・offset が CSV の行で数えられる環境の検知。仮定 D5)。数値の列の空白だけのセルは空として読む。
  レコード参照 (`UseRecordViewApi=true`) では `details` の配列を読み (仮定 D2)、形が違えば CSV で読み直す
- 明細の列は条件・並び・集計に使えない (エラー)。本体も ListField の項目での検索は断る
- 追加: 書ける列のうち値のあるものを `details` で送る (読み取り専用の列は黙って外す。レコードのコピーが明細キーも写すため)
- 更新: 更新の前に読んだ今の明細と突き合わせ、`updateDetailKeyId` と今の行を全部 (変えていない行も) 送る (仮定 D3: 送らなかった行を楽楽販売が残すか消すかが資料から決まらないので、どちらでも同じ結果になる要求にする)。新しい行は末尾に足す。
  送る前にエラーにするもの: 行の削除 (NotSupported。楽楽販売の API に口が無い)・並べ替えと新しい行が今の行より前 (NotSupported)・今の明細に無い明細キー (Conflict。読んでから明細が変わった)・
  重複不可項目で指す明細で新しい行のキーが空・同じキーの行が 2 つ・今の行の読み取り専用の列の値を変えた (InvalidRequest)
- **AutoSubmitField (自動保存) と明細キーの明細**: 自動保存 (本体の軽量の保存) は保存の後にレコードを読み直さず、明細の行の変更の状態も残す (本体の `ListField.AcceptChanges`。次の自動保存でも明細を全部送り直す)。
  そのため足した行は明細キーを持たないまま送り直され、今の明細の「足した行」が送る明細に無いので、行の削除として**書く前に断る** (NotSupported。行は二重にならない。文言に「自動保存などで足した行なら読み直す」を足してある)。
  親の項目だけを直した自動保存も明細を送り直すので、読み直すまで同じエラーが続く。読み直せば続きを保存できる。
  重複不可項目で指す明細では、足した行も値でキーを持つので、送り直しても今の行に当たり、行は増えない。
  確かめたテスト: `MockDetailTest` の「自動保存のように足した行を明細キーなしで送り直すと書く前に断る」「重複不可項目で指す明細は足した行を送り直しても行は増えない」と、SeleniumTest の `AutoSubmitLinesTest` (実際のブラウザで、足した行の数量を直す・親の件名を直す → エラーで楽楽販売に送らない・読み直せば保存できる)。
  なお本体は楽観ロック (OptimisticLockingField) のあるモジュールの自動保存を断るので、Example の `OrderWithLines` に自動保存は置けない

### 読み出し (`QueryPlanner` → `QueryExecutor`・`HanbaiConnection.ReadAllRowsAsync`)

楽楽販売は任意の条件・並びを受け付けない (保存した絞込みの ID を指定するだけ) ので、**CSV エクスポートで表を全部読み、条件・並び・ページ・件数・集計をメモリで処理する**。

- 200 件ずつ読む。**2 ページ目からは前のページの最後のレコードを重ねて読み** (`offset = 読んだ件数 − 1`)、重ねたレコードのキーが前のページの最後と違えば全体をエラー (読んでいる間に表が変わった・offset の起点の仮定が違う)。
  `limit = min(200, MaxRows + 1 − 読んだ件数 + 重ねる 1)`。「頼んだ数より少ない = 最後」では打ち切らず、新しいレコードが 1 つも来ないページまで読む (1,000 件の表で 7 要求)。`MaxRows` を超えたら切り捨てずにエラー (InvalidRequest。文言は「SearchId で絞るか MaxRows を上げる」)
- キーが空・キーの重複 (明細の宣言の無い表に明細を入れた一覧・ページの重なり)・見出しの集まりがメタ情報と違う (順は問わない。明細の列も含む) はエラー
- 結合・exists は相手の表を読んで値を集めて置き換える。集計はメモリ (日付の軸・週は月曜始まり・年度・時差。WithinGroupsOf も)。並びは空が昇順で後、最後にキー
- `HanbaiReader` は 1 回の問い合わせの中で同じ表を 1 回だけ読む (問い合わせをまたいでは持たない)
- **Id での 1 件の読み出し (と更新・削除の前の読み直し) にレコード参照 API を使うのは、接続文字列で `UseRecordViewApi=true` を書き、searchId の無い表で、キー以外の全部の列 (明細の列も) に ItemId があるときだけ** (`CanReadByView`・`HanbaiFilter.TryGetSingleId` = 根か根の and の直下にあるキーの Equal で正の整数)。
  既定でオフなのは、参照 API と CSV で同じレコードの値の文字 (丸め・秒) が同じかを実物で確かめていないため (違えば一覧で読んだ版での更新が競合になる)。既定では表を全部読む = 更新・削除 1 件ごとに表を全部読む。
  searchId のある表で使わないのは、絞込みの外の行を読ませないため。404 は 0 行。値が文字でなければ (配列・オブジェクト) CSV で読み直す
- 文字の比較: 等しいは序数、部分一致は OrdinalIgnoreCase

### 値 (`HanbaiValues`)

- 読む: 数値は桁区切りも読む。日付 `yyyy/MM/dd`・`yyyy/M/d`・`yyyy-MM-dd`・`yyyy-M-d`・`yyyyMMdd`・`yyyy年M月d日`、日時はそれに時刻 (秒なしも)・`yyyyMMdd HHmmss`・年月日時分秒、
  時刻 `HH:mm:ss`・`H:mm:ss`・`HH:mm`・`H:mm`・`HHmmss`・`H時m分s秒`・`H時m分`。空の文字は null。合わなければ別の値にせずエラー
- 書く: 日付 `yyyy-MM-dd`・日時 `yyyy-MM-dd HH:mm:ss`・時刻 `HH:mm:ss`・数値は桁区切りなし。null は `""`

### 書き込み (`HanbaiConnector`)

- 追加: キーの列 1 つだけを返す。登録の応答の id は直下の `id` (無ければ `items.id`)。数字 18 桁までで、先頭の 0 を落とす。取れなければ WriteResultUnknown。明細は `details` で一緒に送る
- 更新: 先にレコードを読み、`ExpectedVersion` と Where をメモリで確かめてから書く。書く列が無ければ送らずに true。404 は `IsUpdated=false`。明細は上の「明細」
- **削除**: 先にキーで読み、この表に見えるレコード (絞込みのある表は絞込みに合うもの) のときだけ削除の API を送る (レコード ID で指す・送り直さない)。無ければ何もしない。404 も何もしない (仮定 R1) が、それは本文が共通の形のエラー (エラーコードあり) のときだけ。本文の無い 404・HTML の 404 (Url の誤り・API が無効) は NotFound の例外にする (消せたかを黙って捨てない)。
  楽楽販売の削除はレコード単位で明細も消える (仮定 R2: 戻せない)。読んでから消すまでの間の変更は防げない。
  論理削除のモジュール (削除日時の列を持つ) では、本体が削除を更新として渡すので削除の API は使わない
- **楽観ロック**: 本体の `ExpectedVersion` (OptimisticLockingField の DbColumn が指す列) を、読んだ値とメモリで比べる。楽楽販売の更新 API は版を条件にできないので、確かめてから書くまでの間の更新は防げない。
  設計では更新日時の列を DbColumn にして `IncrementVersion=false` にする (Example のとおり)。見分けられるのは CSV の更新日時の表示の細かさまで
- 書く値 (`CreateValues`): 読み取り専用の列とキーの列は、追加では黙って送らない (キーに値があればエラー)。更新の対象にあればエラー。追加で null の列は送らない。更新の null は `""`。ItemId の無い列は書けない (エラー)
- 書き込みはトランザクションに入らない (本体の約束どおり。失敗した保存では書けた行が `UnrevertedRecords` に載る。Example の `ExceptionHandlerUtils` がそれを文言に書き添える)
- keyMode はメタ情報に任意 (0/1)。approvalFlowId は送らない

### CSV 取込 (`HanbaiCsvImporter`)

データソースの口ではない。サーバーの処理から呼ぶ。取込は楽楽販売の画面で作った「CSV 取込設定」(importId) に従って楽楽販売が後で行うので、予約と状況の確認だけをする。

- `UploadAsync(fileName, content)` → FileId / `ReserveAsync(tableName, importId, fileId)` → ProcessId / `UploadAndReserveAsync(tableName, importId, fileName, content)` → ProcessId / `GetStatusAsync(processId)` → ProcessStatus・Condition (nowCondition 0〜3)・Progress・SucceedCount・FailureCount・IsFinished
- ファイルは .csv で 2,000,000 バイトまで (送る前に断る)。文字コードは呼び出し側が取込設定に合わせる。表の名前は Tables の名前 (その dbSchemaId に送る)
- 失敗は例外にせず結果 (`HanbaiRequestStatus` Succeeded / Failed / Unknown) で返す。アップロードと予約は送り直さない。アップロードが Unknown ならもう一度アップロードしてよい (使われないファイルが残るだけ。楽楽販売が翌日の 0 時に消す)。予約が Unknown なら画面で確かめてから。状況の確認は読み出しとしてやり直す
- 要求数の制御は同じ接続 (`HanbaiConnection`) の読み書きと共有する
- `IsFinished` は nowCondition (完了 2・強制終了 3) だけで決める。nowCondition の無い応答は想定外の応答として Unknown の失敗にする (Succeeded なら `Condition` は必ずある。受け入れると終わったことが分からないまま待ち続けるため) (仮定 I3)

### 接続 (`HanbaiClient`・`HanbaiApi`・`HanbaiRateLimiter`)

- すべて POST・JSON (UTF-8。日本語をエスケープしない = UnsafeRelaxedJsonEscaping)。CSV 取込のファイルの口は multipart。`AllowAutoRedirect=false`
- ID・件数 (dbSchemaId・listId・searchId・id・limit・offset・responseType・keyMode・importId・fileId) は JSON の文字で送る。offset は 0 起点の読み飛ばす件数で、最初のページは送らない (`OffsetOf`)
- 応答の判定: 先頭が `{` なら JSON のエラー、`<` か text/html なら HTML で成功にしない (ServiceUnavailable)、空なら 0 行。2xx でも `status` が success でなければ失敗
- エラーの分類 (`CreateError`): 401→Authentication、402/403→Forbidden、404→NotFound、429→ServiceUnavailable、5xx→読み出しは ServiceUnavailable・書き込みは WriteResultUnknown、ほかの 4xx→InvalidRequest、3xx→Unknown (書き込みは WriteResultUnknown)。
  2xx で本文が error なら本文の code で分類し、code < 500 なら書き込みは「書いていない」。文言に `errors.msg` と description の詳細 (最大 20 件・500 文字で切る)
- やり直し: 読み出しだけ。429/502/503/504・通信の失敗で、送る回数は最大 4 回 (やり直しは 3 回)。待ちは Retry-After があればそれ (60 秒を超えるなら待たずに失敗)、無ければ 2^(n-1) 秒 + 揺らぎ。
  書き込みはやり直さない。つながる前の失敗は「送っていない」(ServiceUnavailable)、送った後の失敗は WriteResultUnknown
- 流量: 直近 60 秒の窓。単位は製品 + Url (小文字) + トークンで、同じ単位の接続・操作は予約の記録 (送った・送る予定の時刻) を共有する。上限は接続・操作ごとに持つ (その設定の `RequestsPerMinute`)。
  送るたびに単位の全部の要求を合わせた数を、送る接続の上限と比べる (上限の違う設定が同じ単位にあれば、上限の小さい接続は合計がその上限に届いている間は送らない)。設定を変えて作り直した接続は、その時点の設定の上限で数える (前の設定の値は残らない。下げた後に上げても再起動は要らない)。
  予約は最後の予約より前に入れない (上限の違う接続が混ざっても、後ろの予約の直近 60 秒の数を増やさない)。やり直しも数える。API の種類で枠を分けない。
  送る時刻を予約してから待つ。待つ時間が `TimeoutSeconds` を超えるなら、予約せずに ServiceUnavailable (送っていない)
- 例外の文言にトークン・ホスト名を入れない

## 設計: 楽楽精算・楽楽請求・楽楽電子保存 (型つきの操作)

ホストが設定の型 (`SeisanSettings`・`SeikyuSettings`・`DenshiHozonSettings`。共通の基底 `RakuRakuApiSettings` = Url・ApiToken・TimeoutSeconds・RequestsPerMinute) を作り、操作の型に渡す。設定の誤りは操作の型を作るときに `RakuRakuException` (NotSupported)。
操作の型は使い回してよい (スレッドセーフ)。データソースの接続文字列には書かない (データソースではない)。

### 共通 (`RakuRakuApiClient`・`RakuRakuApiSupport`)

- **失敗は例外にせず結果で返す** (`RakuRakuOperationResult`: `Status` = Succeeded / Failed / Unknown・`ErrorKind`・`Message`・`ServiceMessages`)。例外にするのは呼び出し側の取り消し (OperationCanceledException) だけ。
  `Message` はログ用 (トークン・ホスト名・送った中身・応答の中身を入れない)。サービスの文言 (入力チェックの指摘) は送った値を含みうるので `ServiceMessages` に分ける (最大件数・長さで切る)
- 送る前に確かめるもの (ファイル名・大きさ・行数・MS932・マスタと設定の組み合わせ・項目の範囲) は送らずに Failed (InvalidRequest か NotSupported)
- 予約・登録 (POST) は送り直さない。送った後に応答を受け取れなければ Unknown (受け付けられたか分からない。画面で確かめてから送り直す)。照会・取得 (GET) は楽楽販売と同じ規則でやり直す。リダイレクトに従わない
- エラーの分類 (`KindOf`) は楽楽販売と同じ。409 は Conflict
- 取込の結末 `RakuRakuImportOutcome` (`DecideOutcome`): 終わっていない→InProgress、件数が返らない・合計が期待する件数と違う・0 件ずつ (期待 0 で正常終了を除く)→NeedsReview、異常終了で取り込めた行が 0→Failed・1 以上→NeedsReview、正常終了で失敗 0→Succeeded・取り込めた 0→Failed・両方→PartiallySucceeded
- `RakuRakuCsv.ToMs932(rows)`: 行から MS932・CRLF の CSV を作る (MS932 にできない文字は例外)。`IsMs932` で確かめられる
- 流量は楽楽販売と同じ `HanbaiRateLimiter` (単位は製品 + Url + トークン)。楽楽電子保存は同じ単位の要求を直列に送る (`IsSerial`。前の応答を受け取ってから次を送る)

### 楽楽精算 (`SeisanOperations`)

- 設定: Url は `https://<domain>/<account>/` (api/v1 は付けない。付けるとエラー)。RequestsPerMinute 既定 15・上限 20
- `ReserveMasterImportAsync(SeisanMasterImportRequest)`: POST `api/v1/csvimport`。multipart の `json` (masterId・duplicateKey・社員のときだけ sendPasswordEmail 0/1・createCategory は true のときだけ 1。値は数 = 仮定 S1) と `uploadFile` (application/octet-stream)。
  送る前に: .csv・ファイル名 200 文字・MS932・5,000,000 バイト・50,000 行 (見出しを含む)・承認者の設定は更新だけ・パスワードのメールは社員だけ・カテゴリの作成は支払先・プロジェクト・汎用だけ。→ ProcessId (文字のまま。先頭の 0 も保つ)
- `GetMasterImportStatusAsync(processId, expectedRecordCount?)`: GET `api/v1/csvimportprocess/{id}` → State (wait / active / complete / abort / error)・SuccessCount・FailureCount・Outcome。processStatus は直下、件数は items の中 (どちらも無ければもう一方。仮定 S3)
- `GetGeneratedFileAsync(fileGenerateId)`: GET `api/v1/fileGenerate/{id}/result` → FileName・ContentType・Content (バイト列のまま。解析しない)。出力が無いのは 400 でエラーコード 200 の応答で NotFound (仮定 S4)。Content-Type によらず、本文が `status` を持つ JSON ならファイルにしない (status が error ならそのエラー、ほかは Unknown)。text/html・application/json の本文もファイルにしない
- `SeisanMasterType`: 社員 0・部門 1・役職 2・支払先 3・プロジェクト 4・承認者の設定 18・汎用マスタ 1〜5 = 81〜85。**レート管理は値が決まらないので無い**
- メンテナンス: HTTP 200 で本文の 1 行目が `Status: 503` → ServiceUnavailable

### 楽楽請求 (`SeikyuOperations`)

- 設定: Url は `https://<domain>/<tenant>/`。RequestsPerMinute 既定 15・上限 20
- `ReserveMasterImportAsync(SeikyuMasterImportRequest)`: POST `api/v1/masters/import`。multipart の `data` (JSON: type・isSkippedFirstLine・社員のときだけ isSendPasswordMail) と `file` (text/csv)。
  `SkipFirstLine` は required (見出しの無い CSV で飛ばすと 1 件目が落ちるので、必ず指定させる)。送る前に: .csv・MS932・10,000,000 バイト・パスワードのメールは社員だけ・**汎用マスタ (8) は NotSupported** (汎用マスタ名の項目名が資料の表と例で違う)。→ MasterImportJobId (long)
- `GetMasterImportStatusAsync(jobId, expectedRecordCount?)`: GET `api/v1/masters/import/{id}` → State (準備中 1・取込中 2・成功 3・失敗 4)・SuccessCount・ErrorCount・StartedAt・FinishedAt (文字のまま)・Outcome
- `SeikyuMasterType`: 取引先 1・社員 2・部門 3・プロジェクト 4・勘定科目 5・補助科目 6・税区分 7・汎用 8・役職 9 (楽楽精算の値とは別)
- 仕訳の 6 操作・マスタの削除は作っていない (資料の本文と例が食い違う。`04-Research-Request.md` の C-4)

### 楽楽電子保存 (`DenshiHozonOperations`)

- 設定: Url は `https://api.rakuraku-e-hozon.jp/<テナント識別子>/` (テナント識別子 1 つだけ。ログイン URL そのものではない)。RequestsPerMinute 既定 45・上限 60。直列に送る
- `RegisterReportAsync(DenshiHozonDocument)` (帳票登録。POST `v1/files/reports`。受領日・取引先名が必須) / `RegisterPreReportAsync` (外部取込。POST `v1/files/pre-reports`) → FileId。
  multipart の `file` (application/octet-stream) と `json` (application/json)。要求の全体が 4,000,000 バイトを超えるなら送らない
- 送る前に確かめるもの: ファイル名 (200 文字・拡張子の一覧)・空のファイル・区分の値・受領日 (2020-01-01 以降)・取引年月日 (2020〜2099)・金額 (整数 13 桁・小数 6 桁。文字で送る)・通貨コードの一覧・事業者登録番号 (T + 13 桁)・帳票追加項目 10 まで。
  文字数の上限・ラベルと帳票追加項目名があるかは楽楽電子保存が確かめる。値の無い任意の項目は送らない (仮定 E1)。取引書類区分の受領は `Received` (先頭が大文字。資料の第 7 版の表記)
- `GetStatusAsync(fileId)`: GET `v1/files/{id}/status` → `DenshiHozonFileStatus` Processing / Processed / TimestampFailed / MetadataFailed / SystemError / ExpiredOrNotFound (400 の `expired_or_not_found`)。照会できるのは 3 日
- 403 は Authentication (資料: API トークンが無効。仮定 E3)。エラーの `messages` は文字でも配列でも読む

## Designer (楽楽販売だけ)

M365 版と同じ形 (`HanbaiDesignerInitializer`)。精算・請求・電子保存のデザイナの拡張は無い。

| 呼ぶもの | 呼ぶ所 | 内容 |
|---|---|---|
| `Initialize(DesignerEnvironment)` | `OnStartup` の `base.OnStartup(e)` より前 | `SpecDocs/*.md` を `SpecDocCatalog` に登録する (ai-refresh が `_specs/RakuRakuHanbai.md` に書き出す) |
| `Setup(DesignerEnvironment)` | `base.OnStartup(e)` の後 | メニュー Tools > 楽楽販売のメタ情報を更新 とデザインチェックの案内 |
| `CreateConnectors(dataSources)` | `IDbAccessorFactory` の実装 | 接続ごとの `new HanbaiConnector(connection, HanbaiMetadataFile.FromProject(プロジェクトのフォルダ))` |

- `CreateConnectors`: 接続文字列が誤っているデータソースは飛ばす (例外にするとプロジェクトを開いた時点でデザイナが止まる)。プロジェクトを開いていなければ空の配列 (`CurrentFileDirectory` は開いていないと NullReferenceException を投げるので捕まえる)
- デザインチェック (モジュールが使うデータソースだけ): 接続文字列の誤り → メタ情報のファイルが無い (Tables が空なら案内しない) → モジュールの表ごとに `GetTableDefinitionAsync` を試し、`RakuRakuException` の文言を案内する (Tables に無い・メタ情報に無い・キーの列が決まっていない)。
  本体のチェックは「テーブルが無い」としか言わないので、直し方をここで補う。メタ情報のファイルを読むだけで楽楽販売には送らない
- メニューの更新: 全部の楽楽販売のデータソースを `UpdateAsync` し、`RefreshDatabase`・トースト。足した見出し・無くなった見出し・キーの列が決まっていない表・新しい表があれば、トーストの後に `[データソース / 表]` ごとに `MessageWindow` で見せる。失敗は `MessageWindow` (Error) で、ファイルは変えない
- `SpecDocs/RakuRakuHanbai.md` には**デザインする側のことだけ**を書く (ホストの挙動は書かない)
- デザイナの画面での動きは DesignerTest (モック相手) で確かめた

## 決めてあること (理由つき)

- **楽楽販売はデータソース、ほかの 3 製品は型つきの操作**: レコードを読む API があるのは楽楽販売だけ
- **ID は接続文字列、型と項目 ID はメタ情報のファイル**: 環境ごとに違う ID とデザインに属する定義を分けるため
- **Tables の区切りは `,`**: `;` は接続文字列の項目の区切りと重なるため
- **全件を読んでメモリで処理し、MaxRows を超えたらエラー**: 楽楽販売が条件・並びを受け付けないため。切り捨てると件数・集計が黙って誤る
- **1 件の読み出しのレコード参照は、`UseRecordViewApi=true` を書いた searchId の無い表だけ**: 参照と CSV の値の文字が同じかを確かめていない (既定オフ)・絞込みの外の行を読ませない
- **ページは 1 件重ねて読む**: offset の起点が仮定と違ったり、読んでいる間に表が変わったりしたときに、レコードを黙って落としたり重ねたりしないため
- **メタ情報の更新は見出しを足すだけ**: 列の定義を列挙する API が無いため。型を推測で決めると、読めない値でエラーになるか、別の値に読む
- **削除は読んでから送る**: 削除の API はレコード ID だけを受け取るので、絞込みの外のレコードを消させないため。無いレコードの削除は成功扱い (本体の約束: 削除の結果は件数を持たない)
- **明細の行は消せない・並べ替えられない (送る前にエラー)**: 楽楽販売の更新 API に行を消す口が無く、新しい行は末尾に足されるため。黙って違う結果にしない
- **明細の更新は今の行を全部送る**: 送らなかった行の扱いが資料から決まらないため (仮定 D3)
- **楽観ロックは先に読んで比べる**: 楽楽販売の更新 API に版の条件が無いため
- **書き込み・予約・登録は送り直さない**: 送った後の失敗で書いたかどうかが分からず、送り直すと二重に登録しうるため
- **型つきの操作は失敗を結果で返す**: 呼び出し側 (サーバーの処理) が Unknown を見分けて「画面で確かめてから送り直す」を選べるようにするため。サービスの文言は送った値を含みうるので `Message` に混ぜない
- **楽楽請求の汎用マスタ・楽楽精算のレート管理は送れない**: 送る値・項目名が資料から決まらないため (推測で送らない)
- **本体 1.4.1・DbAccess 0.3.1 (テストだけ)**: Elaphos 化の後の desknet's NEO 版に合わせた

## 調査資料から採らなかったもの

`Docs/02-RakuRaku-Design.md` (と 03) の提案のうち、採らなかったものと理由。

| 提案 | 採らなかった理由 |
|---|---|
| `Server.Common` と製品別のプロジェクトへの分割 | 1 つのパッケージで、型名の接頭辞 (`Hanbai`・`Seisan`・`Seikyu`・`DenshiHozon`・共通は `RakuRaku`) で分けた |
| appsettings の `RakuRaku:Connections` (Product / AllowedOperations / AllowWrite など) | 楽楽販売はほかのコネクターと同じく、データソースの接続文字列に揃えた (本体の `DataSources` の 1 つとして結線するため)。書き込みを許すかはモジュールの権限で決める。ほかの 3 製品はホストが設定の型を作って渡す (設定の置き場はホストが決める) |
| `MaxParents=1000` などの親の数の上限 | 表ごとの `MaxRows` 1 つにした (結合・exists も表を読むので同じ上限で足りる。明細のある表は親で数える) |
| 集計 (Aggregate) は初版で未対応 | 全件をメモリに読むので、集計も同じ部品 (写し) で処理できる。追加の要求は無い |
| ジョブ・履歴・ワーカー・業務操作の型 (`ISeisanActions` など) | 操作 1 つを 1 メソッドにし、状況の照会は呼び出し側が繰り返す。履歴・ワーカーは持たない (ホストの責任) |
| デザイナの Tools → 楽楽シリーズの多画面 | メニュー 1 つ (メタ情報の更新) とデザインチェックにした (ほかのコネクターと同じ) |
| 流量の既定 毎分 15・照会の再試行 5 回 | 流量の既定 15 は採った (電子保存は 45)。やり直しは M365 版などと同じ最大 4 回の送信にした |

## 守ること

- **公開リポジトリ**。楽楽シリーズの URL (ドメイン・アカウント・テナント)・API トークン・DB の ID・利用者名・レコードの実物を、コード・テスト・文書・ログ出力に書かない (例は `example.com` と架空のデータ)。
  このPCの絶対パスも書かない。本体のリポは非公開なので、そのパスや非公開の文書名を参照先として書かない (公開マニュアルと手本の公開リポの URL は書いてよい)
- 実物の検証の接続情報は、リポジトリの外 (環境変数など。`Docs/TestEnvironment.md` の「接続情報の置き場所」) に置く。`Live/` のテストを足すときは、設定が無ければ飛ばす (`Assert.Ignore`) 形にする
- 実物で分かったことは、このファイルの「確認済み・未確認・未実装」と `Docs/TODO.md` に仮定の番号で反映する。**仮定が違ったら、ライブラリとモックを一緒に直す** (モックはライブラリと同じ仮定で作ってある)
- 実物で確かめていないことを「確認済み」と書かない。「モックで確かめた」と「実物で確かめた」を分ける。文書はコードを読んで確かめた事実だけを書く
- `Docs/01`〜`03` は外部の調査者の資料なので変えない。`04-Research-Request.md` に質問を足すときは、既存の番号を変えずに各節の末尾に続けて足す
- 本体はこのリポから直接編集しない。足りない口はユーザーに相談
- ホストに置くべきもの (Controller・DI の要求・画面) をライブラリに持ち込まない
- 文書 (README・Docs・CLAUDE.md・コメント) は日本語。会社名の表記は Codeer、製品名は Elaphos。`PackageReleaseNotes` だけ英語

## リリース (NuGet パッケージ)

- **最初の公開の方針 (2026-12-16)**: まず楽楽精算だけを対応としてリリースする。nuget.org に登録するのは `.Server` だけ (楽楽精算の実物での検証の後)。
  リポジトリは 4 製品のコードを公開したままで、パッケージの中身も 4 製品のまま出す (検証の済んでいない機能も載せる。README とパッケージの説明に、実物で確かめた製品を書く)。
  `.Designer` は楽楽販売だけのものなので、楽楽販売を検証するまで登録しない。下の手順は 2 つを一緒に出す前提なので、公開の前に `.Server` だけを出す形に直す (`Docs/TODO.md` の 3)
- パッケージは 2 つ (`.Server`・`.Designer`)。どちらも `GeneratePackageOnBuild`。版 (`<Version>`) は 2 つそろえて上げる (いまは 0.1.0・未公開)
- `.Designer` が WPF なので VS の MSBuild で、`.Designer` の csproj を `-restore -t:Rebuild -p:Configuration=Release -m:1` でビルドすると、参照している `.Server` も一緒に pack される (各プロジェクトの `bin/Release` に nupkg)
- 先に nuget.org でその版がまだ無いことを確かめる (公開済みの版の番号で pack し直さない)。変更の無いパッケージの版は上げない。同じ版を手元で作り直したら、NuGet のグローバル パッケージ フォルダの `codeer.lowcode.blazor.connectors.rakuraku*` を消してから使う
- `PackageReleaseNotes` は英語で、その版の変更を機能名 1 行程度で書く (前の版のノートは消して書き直す。いまは "Initial release.")
- 依存する本体の版を上げたときは、本体の `ModuleDataIO` を通すテスト (`Mock*Test`)・DesignerTest・SeleniumTest で確かめてから出す
- コミットの前に、接続先の URL・API トークン・ID の実物が差分に入っていないことを確かめる (公開リポ)
- 公開したら、マニュアル (https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Manual の `JP/user_code/data_source_connector.md`) と本体の AI 用の仕様の「公開しているコネクター」の一覧に足す (本体の担当に頼む)
- nuget.org への公開は、Codeer のパッケージの公開の権限を持つ人が行う

## 確認済み・未確認・未実装 (2026-12-24 時点)

### 確かめたこと (モックと偽の HTTP で)

- 単体テスト (モック相手のものを含む) 291 件: 楽楽販売 (設定・CSV と値・メタ情報・読み出し・結合と集計・書き込み・削除・明細・CSV 取込・接続とエラー・流量) と、楽楽精算・楽楽請求・楽楽電子保存の操作 (送る形・送る前の確かめ・結果の分類・やり直し・直列)。
  **モックはライブラリと同じ仮定で作ってあるので、仮定どおりに動くことしか示さない**
- DesignerTest 11 件: Example のデザイナを起動し、モック相手にメタ情報の更新・デザインチェック・表からのモジュール作成
- SeleniumTest 21 件: Example の Web アプリをモック相手に、一覧・検索・並び・ページング・詳細・作成・更新・論理削除・物理削除・明細の行の変更と追加・楽観ロックの競合・集計・エラーの表示・
  楽楽精算への登録の見本 (予約・照会・結果が分からないとき)・自動保存と明細キーの明細 (送り直しを書く前に断る)
- slnx 全体のビルド (VS の MSBuild)。`.Designer` の埋め込みのリソース名 (`Codeer.LowCode.Blazor.Connectors.RakuRaku.Designer.SpecDocs.RakuRakuHanbai.md`)

### 実物で確かめたこと

なし (4 製品とも実測 0 件)。

### 未確認 (仮定。実物で確かめる。確かめ方は `Docs/TestEnvironment.md`。括弧は `Docs/04-Research-Request.md` の質問の番号)

**楽楽販売 (共通・読み出し・書き込み)**

1. 流量: `RequestsPerMinute` は 1〜20。API の種類で枠を分けず合算。Url + トークンで共有 (A-4)
2. ID と件数 (dbSchemaId・listId・searchId・id・limit・offset・responseType・keyMode) は JSON の文字で送る (A-1)
3. offset は 0 起点の読み飛ばす件数。最初のページは送らない。2 ページ目からは 1 件重ねる (1 起点だったら、重ねたレコードが前のページの最後と合わずにエラーになる) (A-6)
4. limit の上限は 200 (`limit = min(200, MaxRows + 1 − 読んだ件数 + 1)`)。新しいレコードが来ないページまで読む (A-7)
5. CSV は UTF-8 (BOM を除く)・RFC 4180・1 行目が見出し・空の文字は null (A-9)
6. 応答の先頭が `{` なら JSON のエラー。`<` か text/html なら HTML で成功にしない。2xx でも `status` が success でなければ失敗 (A-2・A-3)
7. エラーは HTTP のステータスで分類。2xx で本文が error なら本文の code で分類し、書き込みは「書いていない」(A-2・A-3)
8. レコード参照 (`UseRecordViewApi=true` のときだけ): レコードは `items` の中 (無ければ直下)。キーは項目 ID。ID は `id`。無いときは 404 で 0 行。値が配列やオブジェクトなら CSV で読み直す。viewId は送らない。CSV と同じ文字で値が返る (A-14〜A-17)
9. 登録の応答の id は直下の `id` (無ければ `items.id`)。取れなければ結果不明 (A-21)
10. キーの列はレコードの ID。新しい表では見出し "ID" の列 (A-10)
11. keyMode はメタ情報に任意 (0/1)。approvalFlowId は未対応 (A-21・A-24)
12. 読む値の書式: 数値は桁区切り可、日付は yyyy/MM/dd など数種 (上の「値」)、合わなければエラー (A-11)
13. 書く値の書式: 日付 yyyy-MM-dd、日時 yyyy-MM-dd HH:mm:ss、時刻 HH:mm:ss、空にするときは空の文字 (A-19・A-20)
14. 書き込みの 429 は「書いていない」で送り直さない。更新の 404 は `IsUpdated=false` (A-4・A-22)
15. CSV の見出しの集まりがメタ情報と一致しなければエラー (順は問わない) (A-10)
16. JSON の日本語はエスケープせず UTF-8 (A-5)
17. 読み出しのやり直しは送る回数が最大 4 回 (やり直し 3 回)。Retry-After が 60 秒を超えるなら待たずに失敗 (A-4)
18. 楽観ロックの版は更新日時の列 (精度は表示の書式しだい) (A-25)
19. 登録日時・更新日時の項目 ID は `registDate` / `updateDate` (テスト・モック・Example のメタ情報がこの値。実物の値は確かめていない) (A-36)

**楽楽販売の明細**

- D1. 明細のある一覧画面設定の CSV は、親の列と明細 1 行の列を 1 行に並べ、明細の行の数だけ行が続く。2 行目からの親の列は同じ値か空 (キーも空なら前のレコードの続き)。明細の無いレコードは 1 行で、明細の列は空 (A-12・A-32)
- D2. レコード参照の明細は `details` の配列で、行は項目 ID・`detailKey`・`line` をキーにしたオブジェクト (A-14・A-33)
- D3. 更新の details に送らなかった今の行の扱いが分からない (残すか消すか)。ライブラリは今の行を全部送るので、どちらでも同じ結果になる。モックは残す (A-23・A-34)
- D4. 明細キーの項目 ID は `detailKey`、行番号は `line`。明細キーは行を足しても変わらない (モックの値は「キー項目の値-行番号」の形) (A-23・A-33)
- D5. 明細のある一覧で limit・offset が数えるのは親のレコード (資料による)。行で数えられていれば、重ねた親の明細が前のページと違うことで検知してエラーにする。ただし 1 件の親の明細がページの大きさ (200 行) 以上あると、行で数えられていても見分けられない (A-12・A-32)

**楽楽販売の削除**

- R1. 無いレコードの削除は、共通の形のエラー本文 (エラーコードあり) の 404 (A-22・A-37)
- R2. 削除はレコード単位で、明細も一緒に消え、戻せない (A-26・A-37)

**楽楽販売の CSV 取込**

- I1. importId・fileId・dbSchemaId は JSON の文字で送る (A-1・A-27)
- I2. アップロード・予約の応答の ID (fileId・processId) は直下 (無ければ items の中)。文字か数 (A-27・A-35)
- I3. 状況の応答の processStatus・nowCondition・progress・succeedCount・failureCount は直下か items の中で、数は数か数字の文字。終わったかは nowCondition (完了 2・強制終了 3) で決め、nowCondition の無い応答は Unknown の失敗にする (実物が nowCondition を返さないことがあれば、状況を読めない)。強制終了のときの processStatus は分からない (モックは complete) (A-29・A-35)
- I4. ファイルの上限は 2,000,000 バイト (A-30)

**楽楽精算**

楽楽精算のマニュアルは公開ページで読める (リンクと、書いてあること・無いことは `Docs/Seisan.md` の「楽楽精算の公式の資料」。2026-12-16 に読んだ)。下の括弧の「資料」はその内容で、実測ではない。

- S1. `json` の部の値 (masterId・duplicateKey・sendPasswordEmail・createCategory) は数で送る。項目名 sendPasswordEmail・createCategory (B-1・B-8)。
  資料: 楽楽精算のマニュアルに `json` の項目の表も例も無い。項目名と値の意味は楽楽販売のマニュアル (楽楽精算連携オプションの設定方法) にあるが、数か文字かは書かれていない。
  楽楽精算のマニュアルの成功の応答の例は、送った値の写し (`query`) を引用符つきの文字で書いている (文字で送るのが正しい可能性がある。**実物で最初に確かめる**)
- S2. 予約の応答の processId は直下 (無ければ items の中)。文字か数 (B-1)
- S3. 照会の応答の processStatus は直下、successCount・failureCount は items の中 (資料の表と例で位置が違うので、どちらも探す。件数の型も表は数値・例は文字なので、数も数字の文字も読む) (B-4・B-9)
- S4. 自動ファイル出力が無いときは 400 でエラーコード 200 (B-5)
- S5. masterId の値 (社員 0〜汎用 85) と、承認者の設定 (18) は更新だけ。レート管理の値は分からない (B-2・B-10)。
  資料: 値の一覧は楽楽販売のマニュアルにある (楽楽精算のマニュアルには無い)。レート管理は対象のマスタに挙がっているが、値はどの資料にも無い
- S6. メンテナンス中は HTTP 200 で、本文の 1 行目が `Status: 503` (資料による・未実測) (B-6)
- 仮定ではないが分かっていないこと (確かめ方は `Docs/TestEnvironment.md` の 4.3 の末尾): 自動ファイル出力の実行タイミングの細かさ・同じファイルを続けて取ったときの中身・自動出力が画面での出力の操作に与える影響・発行済みのトークンの再表示と複数のトークン・API が 3 つで全部か (公開ページからは 3 つと読める)。
  SSL クライアント認証オプションを契約している環境は、接続元に証明書が要る (資料)。ライブラリは証明書を指定できないので未対応

**楽楽請求**

- K1. 予約の成功の応答は成否の項目を持たない (資料の例は `{"masterImportJobId": 1}` だけ) (C-7)
- K2. masterImportJobId は応答の直下の整数 (数字の文字も受ける) (C-1)
- K3. 状況の応答の項目は直下 (status は 1〜4 の整数・件数は整数・日時は文字) (C-2・C-8)
- K4. 汎用マスタは、汎用マスタ名の項目名 (`customMasterSettingName` か `customMasterName`) が決まらないので送らない (C-1)
- K5. メンテナンス中は 503 (資料による・未実測) (C-6)

**楽楽電子保存**

- E1. 値の無い任意の項目は送らない (空の文字も送らない) (D-7)
- E2. 登録の応答の file_id は直下の文字 (数も受ける) (D-1・D-8)
- E3. 403 は認証の失敗 (資料: API トークンが無効) (D-6)
- E4. エラーの `messages` は文字か文字の配列 (資料の表と例で違う) (D-4)
- E5. 取引書類区分の受領は `Received` (先頭が大文字。資料の第 7 版の表記) (D-2)
- E6. 4 MB の上限は要求の全体 (ファイルと登録項目) (D-5)

このほか: 楽楽販売の「DB 参照」・選択肢・チェックボックス・複数行の文字・ファイルの項目が CSV とレコード参照にどう出るか (A-11・A-15)。

### 未実装

- 楽楽販売: ファイル / 画像の項目の中身・承認フロー・明細の行の削除 (楽楽販売の口が分からない。A-23・A-34)
- 楽楽請求: 仕訳の 6 操作 (計上・支払の作成 / 状況 / 取得)・マスタの削除・汎用マスタの取込 (C-1・C-4・C-9)
- 楽楽精算: レート管理マスタの取込 (B-2)・SSL クライアント認証オプションを契約している環境への接続 (クライアント証明書の指定。設定の型に口が無い)
- 楽楽明細・楽楽勤怠 (通信の仕様が無い。E・F)
- 実物を相手にしたテスト (`Live/`)。Example に請求・電子保存・CSV 取込を呼ぶ画面 (サンプルの画面は精算の登録だけ)
- NuGet への公開と、マニュアル・本体の AI 用の仕様の「公開しているコネクター」の一覧への追加
