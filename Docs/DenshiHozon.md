# 楽楽電子保存の操作

楽楽電子保存の Web API を、アプリのサーバーの処理 (C#) から呼ぶ操作です。楽楽電子保存にはレコードを読む API が無いので、データソース (モジュールの表) にはなりません。画面やデザイナの部品もありません。

| 操作 | 楽楽電子保存の API | 内容 |
|---|---|---|
| `RegisterReportAsync` | 帳票登録 (`POST v1/files/reports`) | ファイルと登録項目を帳票として登録する。ファイル ID を返す |
| `RegisterPreReportAsync` | 外部取込 (`POST v1/files/pre-reports`) | ファイルを外部取込に登録する。ファイル ID を返す |
| `GetStatusAsync` | 処理状況 (`GET v1/files/{ファイル ID}/status`) | 登録の処理状況 |

> **実物の楽楽電子保存には一度もつないでいません。** 公開資料に書かれていない点 (値の無い項目の送り方など) はライブラリが仮定を置いています ([CLAUDE.md](../CLAUDE.md) の「未確認」の E1〜E6)。

## 設定

アプリ (サーバー) に `Codeer.LowCode.Blazor.Connectors.RakuRaku.Server` を追加し、`DenshiHozonSettings` を作って `DenshiHozonOperations` に渡します。設定の置き場はアプリが決めます。

```csharp
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;

var hozon = new DenshiHozonOperations(new DenshiHozonSettings
{
    Url = "https://api.rakuraku-e-hozon.jp/<テナント識別子>/",
    ApiToken = apiToken,
});
```

| 項目 | 内容 |
|---|---|
| `Url` | API 専用のホストの `https://api.rakuraku-e-hozon.jp/{テナント識別子}/`。テナント識別子はログイン URL にある 11 文字です (ログイン URL そのものではありません)。`v1/` はライブラリが付けます |
| `ApiToken` | 楽楽電子保存の「設定 → API 連携設定」で発行した API トークン (有効期限があります) |
| `TimeoutSeconds` | 1 回の要求のタイムアウト (秒)。既定 60。順番待ち・要求の数の上限で待つ時間の上限も兼ねます |
| `RequestsPerMinute` | 1 分間に送る要求の数の上限。既定 45、1〜60 (楽楽電子保存の公表の上限は毎分 60)。同じ `Url` と `ApiToken` の操作どうしで共有します |

- 同じ `Url` と `ApiToken` への要求は 1 つずつ送ります (前の応答を受け取ってから次を送ります)。同時にたくさん呼ぶと、順番待ちで遅くなります
- 設定の誤りは、`DenshiHozonOperations` を作るときに `RakuRakuException` (`NotSupported`) になります。文言に URL・トークンは出しません

## 登録する

```csharp
var registered = await hozon.RegisterReportAsync(new DenshiHozonDocument
{
    FileName = "invoice-0001.pdf",
    Content = pdfBytes,
    ReceivedDate = new DateOnly(2026, 4, 1),
    CounterpartyName = "架空商事",
    TransactionDocCategory = DenshiHozonTransactionDocCategory.Received,
    SaveCategory = DenshiHozonSaveCategory.Electronic,
    TransactionDate = new DateOnly(2026, 3, 31),
    Amount = 110000m,
});
```

| 項目 | 内容 |
|---|---|
| `FileName` | ファイル名 (200 文字まで)。拡張子は pdf・png・jpg・jpeg・tif・tiff・txt・csv・doc・docx・xls・xlsx・ppt・pptx・eml・msg・xdw・xbd・xct |
| `Content` | ファイルの中身。ファイルと登録項目を合わせた要求の全体で 4,000,000 バイトまで |
| `ReceivedDate` | 受領日 (2020-01-01 から当日まで)。**帳票登録では必須** |
| `CounterpartyName` | 取引先名。**帳票登録では必須** |
| `TransactionDocCategory` | 取引書類区分 (必須): 未選択 `None`・受領 `Received`・発行 `Issued` |
| `SaveCategory` | 保存区分 (必須): 未選択 `None`・電子取引 `Electronic`・スキャナ保存 `Scanned` |
| `TransactionDate` | 取引年月日 (2020-01-01 から 2099-12-31 まで) |
| `Amount` | 帳票金額 (整数 13 桁・小数 6 桁まで。負の値も可) |
| `Currency` | 通貨コード (省略すると楽楽電子保存の既定の JPY) |
| `InvoiceRegistrationNumber` | 事業者登録番号 (`T` + 13 桁の数字) |
| `ReportTypeName`・`SlipNumber`・`Memo` | 帳票種別・伝票番号・帳票メモ |
| `StoredByName` | アップロードユーザー (省略すると API 連携設定の API 連携名) |
| `Label` | ラベル名 (楽楽電子保存に登録済みのものだけ。省略すると既定のラベル) |
| `CustomFields` | 帳票追加項目 (`Name` と `Value`。楽楽電子保存に登録済みの項目だけ・10 項目まで。日付の項目は `yyyy-MM-dd`) |

- ファイル名・空のファイル・日付の範囲・金額の桁・通貨コード・事業者登録番号の形・帳票追加項目の数・要求の大きさは、送る前に確かめます。合わなければ送らずに失敗 (`Failed`) で返します
- 文字数の上限 (取引先名 40・帳票種別 100 など) と、ラベル・帳票追加項目名が楽楽電子保存にあるかは、楽楽電子保存が確かめます (エラーの文言は `ServiceMessages` に入ります)
- 値を入れなかった任意の項目は送りません
- 外部取込 (`RegisterPreReportAsync`) は受領日・取引先名が無くても登録できます
- 登録が通れば `FileId` (楽楽電子保存が付けた ID) が入ります。登録は受け付けまでで、保存できたかは処理状況で見ます (メンテナンス中も受け付けて、処理は保留されます)

## 処理状況を見る

```csharp
var status = await hozon.GetStatusAsync(registered.FileId!);
```

| `FileStatus` | 意味 | すること |
|---|---|---|
| `Processing` | 処理中 (メンテナンス中は保留されてこのまま) | 時間を置いてもう一度照会する |
| `Processed` | 登録が終わった。帳票登録ならタイムスタンプを付けて帳票として、外部取込なら外部取込のファイルとして保存した | なし |
| `TimestampFailed` | タイムスタンプを付けられず、外部取込に保存した | 登録し直さずに、楽楽電子保存の画面で確かめる (ファイルは外部取込にある) |
| `MetadataFailed` | 登録項目に誤りがあり、保存できなかった | 項目を直して登録し直す |
| `SystemError` | そのほかのエラー | 画面で確かめる |
| `ExpiredOrNotFound` | 照会の期限 (3 日) が切れたか、その ID が無い | 登録されていないとは限らないので、画面で確かめる |

`IsFinished` は `Processing` でない (照会の期限切れも含む) ことです。照会できるのはファイル ID が返ってから 3 日です。

## 結果の見方

どの操作も、失敗を例外にせず結果で返します (例外になるのは、呼び出し側が `cancellationToken` で取り消したときだけです)。
`Status` (`Succeeded` / `Failed` / `Unknown`)・`ErrorKind`・`Message` (ログ用。送ったファイル・登録項目は入りません)・`ServiceMessages` (楽楽電子保存の文言。送った値を含むことがある) の意味は [Seisan.md](Seisan.md) の「結果の見方」と同じです。

- 403 は `Authentication` の失敗として返します (資料では「API トークンが無効」)。トークンの有効期限が切れていないかを確かめてください
- 照会は、混み合い (429)・一時的な障害 (502・503・504)・通信の失敗を、時間を置いて 3 回までやり直します

## 送り直さない規則

- **登録 (`RegisterReportAsync`・`RegisterPreReportAsync`) はライブラリが送り直しません。** 送った後に応答を受け取れなければ `Unknown` です。
  そのまま登録し直すと同じファイルが二重に保存されることがあります。楽楽電子保存の画面 (帳票管理・外部取込) で確かめてから登録し直してください
- `Failed` は受け付けられていないので、原因を直して登録し直してかまいません
- 処理状況の照会は何度呼んでもかまいません

## できないこと

- 保存した帳票の検索・ダウンロード・変更・削除
- 照会の期限 (3 日) を過ぎた登録の状況の確認 (画面で確かめます)
