# Codeer.LowCode.Blazor.Connectors.RakuRaku

[Elaphos](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Manual) (NuGet: `Codeer.LowCode.Blazor`) を、ラクスの楽楽シリーズにつなぐライブラリです。

| 製品 | できること | 文書 |
|---|---|---|
| 楽楽販売 | DB をデータソースの 1 つにして、DB のテーブルと同じ手順でモジュールを作れます。一覧・検索・集計・詳細・追加・更新・削除・明細の行の編集が、楽楽販売のレコードの読み書きになります。CSV 取込の予約もできます | [Docs/Hanbai.md](Docs/Hanbai.md) |
| 楽楽精算 | マスタの CSV 取込の予約と状況の照会、自動ファイル出力 (仕訳データなど) のファイルの取得 | [Docs/Seisan.md](Docs/Seisan.md) |
| 楽楽請求 | マスタの取込の予約と状況の照会 | [Docs/Seikyu.md](Docs/Seikyu.md) |
| 楽楽電子保存 | 帳票登録・外部取込のファイルの登録と、処理状況の照会 | [Docs/DenshiHozon.md](Docs/DenshiHozon.md) |

- 各製品の API 連携 (API トークン) で呼びます。楽楽シリーズの側へのプラグインの配備は要りません
- 楽楽精算・楽楽請求・楽楽電子保存にはレコードを読む API が無いので、データソースにはなりません。アプリのサーバーの処理 (C#) から呼ぶ操作です。画面やデザイナの部品はありません
- 楽楽明細・楽楽勤怠には対応していません

> **0.1.0 は、実物の楽楽シリーズに一度もつないでいません。** 公開されている資料から作り、手元のモック (楽楽シリーズの API の代わり) で確かめただけです。
> 資料に書かれていない点はライブラリが仮定を置いています。実物で確かめるまでは業務で使わないでください ([Docs/TODO.md](Docs/TODO.md))。

## 楽楽販売

| できる | できない |
|---|---|
| 一覧・検索・並び・ページ・件数・集計 (表のレコードを全部読んでアプリの側で処理) | 明細の行の削除・並べ替え |
| 詳細・追加・更新 (楽観ロックは更新日時で)・削除 | ファイル・画像の項目の中身 |
| 明細 (行の表示・変更・追加) | 承認フロー |
| リンク・親子の一覧 (同じデータソースの表どうし) | 1 つの表で `MaxRows` (既定 1,000 件) を超えるレコード |
| CSV 取込の予約と状況の照会 | |

アプリ (サーバー) に `Codeer.LowCode.Blazor.Connectors.RakuRaku.Server`、デザイナに `Codeer.LowCode.Blazor.Connectors.RakuRaku.Designer` を追加します。

データソースに楽楽販売の接続を書き (`Tables` に使う DB を `表名:DB スキーマ ID:レコード一覧画面設定 ID[:絞込み ID]` で並べる)、

```json
{
  "Name": "Hanbai",
  "DataSourceType": "Connector",
  "ConnectionString": "Provider=RakuRakuHanbai;Url=https://example.com/account/;ApiToken=<API トークン>;Tables=Orders:101:2001,Customers:102:2002"
}
```

アプリとデザイナの `DbAccessor` (Codeer.LowCode.Blazor.DbAccess の型) の `Connectors` に、楽楽販売のコネクターを渡します。

```csharp
//アプリ (サーバー)。表の定義は、配られたデザインに入っているメタ情報のファイルから読む
var metadataFile = HanbaiMetadataFile.FromDeployedDesign(designFileDirectory);
var dbAccess = new DbAccessor(dataSources)
{
    Connectors = HanbaiConnection.FromDataSources(dataSources).Select(e => new HanbaiConnector(e, metadataFile)).ToArray(),
};

//デザイナ (表の定義は、Tools > 楽楽販売のメタ情報を更新 でプロジェクトに保存したファイルから読む)
var dbAccess = new DbAccessor(dataSources) { Connectors = HanbaiDesignerInitializer.CreateConnectors(dataSources) };
```

楽楽販売には列の定義を返す API が無いので、メニューの更新で足した列の型と項目 ID・明細の宣言は、人がメタ情報のファイルに書きます。
設定の項目・メタ情報のファイル・モジュールの作り方・明細・CSV 取込・動きと制限は [Docs/Hanbai.md](Docs/Hanbai.md) にあります。

## 楽楽精算・楽楽請求・楽楽電子保存

アプリ (サーバー) に `Codeer.LowCode.Blazor.Connectors.RakuRaku.Server` を追加し、設定の型を作って操作の型に渡します。失敗は例外にせず、結果で返します。

```csharp
var seisan = new SeisanOperations(new SeisanSettings { Url = "https://example.com/account/", ApiToken = apiToken });
var reserved = await seisan.ReserveMasterImportAsync(new SeisanMasterImportRequest
{
    MasterType = SeisanMasterType.Project,
    FileName = "project.csv",
    Content = RakuRakuCsv.ToMs932(rows),
});
if (reserved.IsSucceeded)
{
    var status = await seisan.GetMasterImportStatusAsync(reserved.ProcessId!, expectedRecordCount: rows.Count - 1);
}
```

## 試す

楽楽シリーズの環境が無くても、モック ([Docs/RakuRakuMock.md](Docs/RakuRakuMock.md)) とサンプルアプリ ([Docs/Example.md](Docs/Example.md)) で楽楽販売のコネクターを動かせます。
サンプルアプリには、受注を楽楽精算のプロジェクト マスタに登録する (取込の予約と状況の照会) 画面の見本もあります (楽楽請求・楽楽電子保存の画面はありません)。

## ライセンス

MIT License
