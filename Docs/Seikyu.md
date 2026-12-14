# 楽楽請求の操作

楽楽請求の API を、アプリのサーバーの処理 (C#) から呼ぶ操作です。楽楽請求にはレコードを読む API が無いので、データソース (モジュールの表) にはなりません。画面やデザイナの部品もありません。

| 操作 | 楽楽請求の API | 内容 |
|---|---|---|
| `ReserveMasterImportAsync` | マスタ取込 (`POST api/v1/masters/import`) | マスタの CSV の取込を予約する。取込のジョブ ID を返す |
| `GetMasterImportStatusAsync` | マスタ取込の状況 (`GET api/v1/masters/import/{ジョブ ID}`) | 取込の状況・件数・結末 |

> **実物の楽楽請求には一度もつないでいません。** 公開資料に書かれていない点 (応答の形など) はライブラリが仮定を置いています ([CLAUDE.md](../CLAUDE.md) の「未確認」の K1〜K5)。

## 設定

アプリ (サーバー) に `Codeer.LowCode.Blazor.Connectors.RakuRaku.Server` を追加し、`SeikyuSettings` を作って `SeikyuOperations` に渡します。設定の置き場はアプリが決めます。

```csharp
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;

var seikyu = new SeikyuOperations(new SeikyuSettings
{
    Url = "https://example.com/tenant/",
    ApiToken = apiToken,
});
```

| 項目 | 内容 |
|---|---|
| `Url` | 楽楽請求の URL `https://{ドメイン}/{テナント}/`。`api/v1/` はライブラリが付けます。`https://` だけ (`http://` はループバックのアドレスだけ。モック用) |
| `ApiToken` | 楽楽請求の管理者が「API 連携設定」で発行した API トークン (作り直すと古いトークンは使えなくなります) |
| `TimeoutSeconds` | 1 回の要求のタイムアウト (秒)。既定 60。要求の数の上限で待つ時間の上限も兼ねます |
| `RequestsPerMinute` | 1 分間に送る要求の数の上限。既定 15、1〜20 (楽楽請求の公表の上限は 1 アカウントにつき毎分 20)。同じ `Url` と `ApiToken` の操作どうしで共有します |

- 設定の誤りは、`SeikyuOperations` を作るときに `RakuRakuException` (`NotSupported`) になります。文言に URL・トークンは出しません
- `SeikyuOperations` は使い回してかまいません (同時に呼んでも安全です)

## マスタの取込

```csharp
var reserved = await seikyu.ReserveMasterImportAsync(new SeikyuMasterImportRequest
{
    MasterType = SeikyuMasterType.BusinessPartner,
    SkipFirstLine = true,          //1 行目が見出しの CSV
    FileName = "partners.csv",
    Content = RakuRakuCsv.ToMs932(rows),
});
```

| 項目 | 内容 |
|---|---|
| `MasterType` | 取込先のマスタ。取引先 `BusinessPartner`・社員 `Employee`・部門 `Department`・プロジェクト `Project`・勘定科目 `Account`・補助科目 `SubAccount`・税区分 `TaxCategory`・役職 `Position`。汎用マスタ `GenericMaster` は送れません (下の「できないこと」) |
| `SkipFirstLine` | 1 行目 (見出し) を飛ばして 2 行目から取り込むか。**必ず指定します** (見出しの無い CSV で `true` にすると 1 件目が取り込まれません) |
| `SendPasswordMail` | 社員の登録に成功したらパスワードのメールを送る。社員だけ (社員のときは false でも必ず送ります) |
| `FileName` | ファイル名 (`.csv`・フォルダを含めない) |
| `Content` | CSV の中身。MS932・10,000,000 バイトまで。`RakuRakuCsv.ToMs932(rows)` で作れます。列は楽楽請求のマスタごとのテンプレートに合わせます |

- 上の決まりに合わない要求は、送らずに失敗 (`Failed`) で返します
- 予約が通れば `MasterImportJobId` (取込のジョブ ID) が入ります。予約は受け付けまでで、取り込めたかは次の照会で見ます
- マスタの種類の値は楽楽精算とは別のものです (同じ名前でも共有しません)

### 状況を見る

```csharp
var status = await seikyu.GetMasterImportStatusAsync(reserved.MasterImportJobId!.Value, expectedRecordCount: 100);
```

| 結果 | 内容 |
|---|---|
| `State` | 準備中 `Preparing`・取込中 `Importing`・成功 `Succeeded`・失敗 `Failed` |
| `SuccessCount` / `ErrorCount` | 取り込めた件数・取り込めなかった件数 (返らなければ null) |
| `StartedAt` / `FinishedAt` | 開始・終了の日時 (楽楽請求が返した文字のまま) |
| `IsFinished` | 終わった (成功・失敗) |
| `Outcome` | ライブラリが分類した結末 (`InProgress`・`Succeeded`・`PartiallySucceeded`・`Failed`・`NeedsReview`) |

`expectedRecordCount` には取り込ませた行の数を渡します (分かれば)。結末の意味と、それぞれですることは [Seisan.md](Seisan.md) の「状況を見る」と同じです。
失敗した行の中身は API では返りません。楽楽請求の画面で確かめます。

## 結果の見方

どの操作も、失敗を例外にせず結果で返します (例外になるのは、呼び出し側が `cancellationToken` で取り消したときだけです)。
`Status` (`Succeeded` / `Failed` / `Unknown`)・`ErrorKind`・`Message` (ログ用)・`ServiceMessages` (楽楽請求の文言。送った値を含むことがある) の意味は [Seisan.md](Seisan.md) の「結果の見方」と同じです。

- メンテナンス中 (503) は `ServiceUnavailable` の失敗です
- 照会は、混み合い (429)・一時的な障害 (502・503・504)・通信の失敗を、時間を置いて 3 回までやり直します

## 送り直さない規則

- **予約 (`ReserveMasterImportAsync`) はライブラリが送り直しません。** 送った後に応答を受け取れなければ `Unknown` です。
  楽楽請求の画面で取込が入ったかを確かめてから予約し直してください (二重に取り込まないため)
- `Failed` は受け付けられていないので、原因を直して予約し直してかまいません
- 照会は何度呼んでもかまいません

## できないこと

- 汎用マスタの取込 (汎用マスタ名を送る項目の名前が資料の表と例で食い違っていて決まらないため。送る前に `NotSupported` で失敗します)
- マスタの削除
- 仕訳 (計上・支払) の作成・状況・取得 (資料の本文と例が食い違っていて決まらないため)
- 楽楽請求の請求書などのデータの読み書き
