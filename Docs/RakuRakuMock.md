# 楽楽シリーズのモック (RakuRaku.Mock)

楽楽販売・楽楽精算・楽楽請求・楽楽電子保存の API の代わりに動く、手元用のサーバーです (`Source/RakuRaku.Mock`)。楽楽シリーズの環境が無くても、ライブラリを組み込んだアプリとデザイナを動かせます。テストもこのモックを使います。

> **モックは実物の楽楽シリーズで確かめたものではありません。** 公開資料から作った想像の形で、資料に書かれていない点 (offset の起点・応答の中の位置・CSV と値の書式・明細の CSV の形・レコードが無いときの応答など) は、ライブラリが置いた仮定と同じ形にしてあります。
> そのため、モックで通ることは「ライブラリが仮定どおりに動く」ことしか示しません。実物で違いが分かったら、ライブラリ (`HanbaiApi`・`HanbaiValues`・`SeisanApi`・`SeikyuApi`・`DenshiHozonApi` など) とモックを一緒に直します。

## 起動

```
dotnet run --project Source/RakuRaku.Mock
dotnet run --project Source/RakuRaku.Mock -- --urls http://localhost:5091
```

既定は `http://localhost:5091` です。1 つのプロセスに 4 製品が立ちます。起動するとコンソールに、製品ごとの Url・API トークン・楽楽販売の `Tables` の例・DB ごとの件数を出します。終了は Ctrl+C。
データはプロセスの中だけにあり、止めると初期データに戻ります。データはすべて架空です。

| 製品 | Url (ライブラリに渡すもの) | API トークン (架空) | トークンのヘッダー |
|---|---|---|---|
| 楽楽販売 | `http://localhost:5091/mock/` | `mock-api-token-0000000000000000` | `X-HD-apitoken` |
| 楽楽精算 | `http://localhost:5091/seisan-mock/` | `mock-seisan-token-000000000000` | `X-RS-apitoken` |
| 楽楽請求 | `http://localhost:5091/seikyu-mock/` | `mock-seikyu-token-000000000000` | `X-SK-apitoken` |
| 楽楽電子保存 | `http://localhost:5091/mocktenant1/` | `mock-denshihozon-token-0000000000` | `X-WB-apitoken` |

ライブラリは `http://` をループバックのアドレス (`localhost` など) だけ受け付けるので、モックはこのまま使えます。

## 楽楽販売

### 接続文字列

```
Provider=RakuRakuHanbai;Url=http://localhost:5091/mock/;ApiToken=mock-api-token-0000000000000000;Tables=Customers:101:2001,Orders:102:2101,OrderLines:102:2102,ActiveCustomers:101:2001:3001
```

メタ情報のファイルの例 (型・項目 ID・キー・明細を書いた後のもの) は、サンプルアプリの `Source/Example/Design/ServerFiles/rakurakuhanbai.RakuRaku.metadata.json` にあります。

### 口

| 口 | URL |
|---|---|
| CSV エクスポート | `POST /mock/api/csvexport/version/v1` |
| レコード参照 | `POST /mock/apirecord/view/version/v1` |
| レコード登録 | `POST /mock/apirecord/regist/version/v1` |
| レコード更新 | `POST /mock/apirecord/update/version/v1` |
| レコード削除 | `POST /mock/apirecord/delete/version/v1` |
| ファイルアップロード | `POST /mock/api/fileupload/version/v1` (multipart) |
| CSV ファイルインポート | `POST /mock/api/csvimport/version/v1` |
| CSV データインポート | `POST /mock/api/csvdataimport/version/v1` (multipart) |
| CSV インポート状況確認 | `POST /mock/api/checkcsvimportprocess/version/v1` |

本文は JSON (`Content-Type: application/json`) です (ファイルの口は multipart)。`/mock` が楽楽販売のアカウントのパスに当たります。

### データ

| DB スキーマ ID | DB | レコード一覧画面設定 | 絞込み | 件数 |
|---|---|---|---|---|
| 101 | 顧客 | 2001 (ID・顧客コード・顧客名・業種・地域・与信限度額・取引開始日・取引状況・削除日時・登録日時・更新日時) | 3001 (取引状況が「取引中」) | 12 |
| 102 | 受注 | 2101 (ID・受注番号・件名・顧客ID・金額・受注日・納期日時・状態・訪問時刻・税込金額・登録日時・更新日時)、2102 (明細つき。ID・受注番号・件名・金額・明細キー・品名・数量・単価・明細番号・納品日・更新日時) | なし | 15 |

- 項目 ID: 顧客は 1001〜1008 (1008 が削除日時)、受注は 1101〜1109、受注の明細は 1201〜1205。登録日時・更新日時は `registDate` / `updateDate`、レコードの ID は `id`
- 必須: 顧客名 (1002)・件名 (1102)・明細の品名 (1201)。明細番号 (1204) は明細の重複不可項目
- 顧客 C009 は最初から削除日時が入っている (論理削除のレコード)
- 受注の税込金額 (1109) は数値計算の項目 (金額 × 1.1 の切り捨て)。書くと入力エラー
- 受注の顧客ID は顧客のレコードの ID。1 件だけ、顧客に無い ID (999) を持つ受注がある (リンク先の無い行)
- 明細があるのは受注 1・4・7 (2・3・1 行)。明細キーは「受注番号-行番号」(例 `J-0004-2`)。行番号はレコードの中で採番し、変えない。明細の行数の上限は 20
- 顧客の CSV 取込設定は 5001 (顧客コード・顧客名・業種・地域・与信限度額・取引開始日・取引状況。CSV の 1 行目は見出し)
- 表示の書式: 数値は桁区切り (`1,234`)、日付は `yyyy/MM/dd`、日時は `yyyy/MM/dd HH:mm:ss`、時刻は `HH:mm:ss`。空は空の文字
- 時刻は 2026-04-01 09:00:00 から、レコードを書くたびに 1 秒進む (登録日時・更新日時がこの時刻になる)

### 動き

| 操作 | 動き |
|---|---|
| CSV エクスポート | `dbSchemaId`・`listId`・`searchId` (任意)・`limit` (既定 10、1〜200 でなければ 400)・`offset` (0 起点の読み飛ばす件数)。UTF-8 の CSV で、1 行目が見出し。ID の順。limit・offset は親のレコードで数える。明細つきの一覧は、明細の行ごとに 1 行で、2 行目以降も親の値を繰り返す |
| レコード参照 | `dbSchemaId`・`id`。`items` の中にレコード (キーは項目 ID・値は表示の書式の文字)。明細は `details` の配列。無いレコードは 404 |
| レコード登録 | `dbSchemaId`・`values` (項目 ID → 文字。明細は `details` の配列)。応答の `id` に採番した ID |
| レコード更新 | `dbSchemaId`・`id`・`values`・`updateDetailKeyId`。空の文字は値を消す。明細は、指す値が今の明細にある行を直し、無い行を末尾に足す。送らなかった今の行は残す。無いレコードは 404 |
| レコード削除 | `dbSchemaId`・`id`。レコードを明細ごと消す。無いレコードは 404 (共通の形のエラーの本文) |
| CSV 取込 | アップロードはファイル ID を返す。予約は処理 ID を返す。状況の確認は、1 回目は取込待ち (nowCondition 0)・2 回目に取り込んで完了 (2) |

- API トークンが違えば 401、`Content-Type` が JSON でなければ 400、本文が JSON でなければ 400
- 入力の検証: 必須の項目・数値計算の項目・値が文字でない・書式の誤り・明細の行数の上限。エラーは 400 で、`errors.description[].header[]` に `{name, msg}` を入れる
- 書く値の書式: 日付は `yyyy-MM-dd`・`yyyy/MM/dd`・`yyyyMMdd`・`yyyy年MM月dd日`、日時と時刻もそれに合わせた数種
- アップロード・取込のファイルの大きさの上限は 2 MiB (2,097,152 バイト。ライブラリは 2,000,000 バイトを超えると送らない)

### 状態の口

楽楽販売には無い、モックの操作用の口です。

| 口 | 内容 |
|---|---|
| `GET /mock-control/requests` | 受けた要求の記録 (パス・トークン・本文) |
| `POST /mock-control/reset` | 初期データに戻し、記録と障害の予約を消す |

### 障害を起こす

テストからは `MockRakuRakuHanbai.FailNext(new MockFault(...))` で、次の要求 (`PathContains` を指定すれば、その文字を含むパスの要求だけ) に障害を起こします。HTTP の口はありません。

| `MockFaultKind` | 動き |
|---|---|
| `Status` | 指定したステータスと楽楽販売のエラーの本文を返す (`RetryAfterSeconds` で Retry-After を付けられる) |
| `Html` | 200 で HTML (メンテナンス中の画面のつもり) を返す |
| `Abort` | 処理せずに接続を切る |
| `AbortAfterProcessing` | 処理した (書いた) 後で接続を切る |
| `ErrorEnvelope` | 200 で、JSON の `status` が `error` の本文を返す |

ほかに次の設定があります (`MockRakuRakuHanbai` のプロパティ)。

- `DuplicateRowsDatabases`: その DB の CSV エクスポートで、各レコードを 2 行ずつ出す (明細の宣言の無い表に明細つきの一覧を読ませたつもり)
- `ExtraHeaders`: CSV の見出しの後ろに列を足す (一覧画面設定が変わったつもり)
- `ForceTerminate(processId)`: CSV 取込を強制終了したことにする (nowCondition 3。モックはそのときも processStatus を `complete` で返す。実物の値は分からない)

## 楽楽精算

| 口 | 動き |
|---|---|
| `POST /seisan-mock/api/v1/csvimport` | multipart の `json` (masterId・duplicateKey は数) と `uploadFile`。マスタの値・承認者の設定 (18) は更新だけ・5,000,000 バイト・50,000 行・MS932 を確かめる。応答の直下に `processId` (6 桁の文字) |
| `GET /seisan-mock/api/v1/csvimportprocess/{processId}` | 直下に `processStatus`、`items` の中に `successCount`・`failureCount` (文字)。1 回目は `wait`、2 回目に取り込んで `complete`。取込は 1 行目 (見出し) を飛ばし、コードが空の行を失敗に数える |
| `GET /seisan-mock/api/v1/fileGenerate/{id}/result` | `301` は架空の仕訳の CSV (application/octet-stream)。`302` は出力なし (400 でエラーコード 200) |

- トークンが違えば 401 (エラーコード 1)
- `ForceTerminate(processId)`: 取込を強制終了したことにする (`abort`・取り込めた件数 0)

## 楽楽請求

| 口 | 動き |
|---|---|
| `POST /seikyu-mock/api/v1/masters/import` | multipart の `data` (type・isSkippedFirstLine・社員なら isSendPasswordMail が必須) と `file`。10,000,000 バイト・MS932 を確かめる。汎用マスタ (8) は `customMasterSettingName` が必須。応答は `{"masterImportJobId": 1}` |
| `GET /seikyu-mock/api/v1/masters/import/{id}` | 直下に `status` (1 準備中 → 1 回目の照会で 2 取込中 → 2 回目に 3 成功)・`startedAt`・`finishedAt`・`successCount`・`errorCount`。無い ID は 404 |

- トークンが違えば 401
- `Fail(jobId)`: 取込を失敗で終わったことにする (status 4)

## 楽楽電子保存

| 口 | 動き |
|---|---|
| `POST /mocktenant1/v1/files/reports` | 帳票登録。multipart の `file` と `json`。要求の全体が 4,000,000 バイトを超えれば 413。項目の誤りは 400 で `messages` (配列) に入れる。応答は `{"file_id": "<UUID の形>"}` |
| `POST /mocktenant1/v1/files/pre-reports` | 外部取込。同上 |
| `GET /mocktenant1/v1/files/{fileId}/status` | `{"status": ...}`。1 回目は `processing`、2 回目に `FinalStatus` (既定 `processed`)。無い ID は 400 の `expired_or_not_found` |

- トークンが無ければ 401、違えば 403
- 登録済みのラベルは「未分類」「経理」、帳票追加項目は「部門コード」「支払期日」。今日は 2026-04-01 (受領日の上限)
- `Maintenance`: true の間は登録を受け付けても `processing` のまま
- `MessagesAsString`: エラーの `messages` を文字で返す (資料の表の形)
- `Expire(fileId)`: 照会の期限が切れたことにする
- 各ファイルの `FinalStatus` を変えると、終わったときの状態 (`timestamp_failed` など) を変えられる

## 精算・請求・電子保存の共通の障害

テストからは各モック (`MockRakuRakuSeisan`・`MockRakuRakuSeikyu`・`MockRakuRakuDenshiHozon`) の `FailNext(new MockApiFault(...))` で、次の要求に障害を起こします。

| `MockApiFaultKind` | 動き |
|---|---|
| `Status` | 指定したステータスと、その製品のエラーの本文を返す (Retry-After を付けられる) |
| `Maintenance` | メンテナンス中の応答 (楽楽精算は HTTP 200 で 1 行目が `Status: 503 Maintenance mode` の HTML、楽楽請求は 503)。楽楽電子保存は `Maintenance` のプロパティを使う |
| `Html` | 200 で、知らない HTML を返す |
| `UnexpectedJson` | 200 で、知らない形の JSON を返す |
| `Abort` | 処理せずに接続を切る |
| `AbortAfterProcessing` | 処理した (受け付けた) 後で接続を切る |

- `ProcessingDelay`: 要求ごとに処理の前に待つ時間。`MaxInFlight`: 同時に処理していた要求の数の最大 (電子保存の直列を確かめるとき)
- `Requests` / `RequestsTo(path)`: 受けた要求の記録 (ヘッダーのトークン・Content-Type・本文のバイト列)

## テストから使う

単体テスト (`Source/Codeer.LowCode.Blazor.Connectors.RakuRaku.Test`) の `MockHarness` (楽楽販売) と `ApiHarness` (ほかの 3 製品) が、モックを TestServer で立てて、ライブラリ・メタ情報のファイル・`ModuleDataIO` を組んでいます。ポートは使いません。
DesignerTest と SeleniumTest は、相手のプロセス (デザイナ・Web アプリ) から届くように、モックを Kestrel で 127.0.0.1 の空きポートに立てます。

```csharp
await using var h = await MockHarness.StartAsync();
h.Mock.FailNext(new MockFault(MockFaultKind.Status, 503, RetryAfterSeconds: 1));
var list = await h.IO.GetListAsync(new SearchCondition("Customer") { LimitCount = null }, 0);   //503 のあとにやり直して読める
```

- 時計 (`FakeClock`) を差し替えてあるので、要求の数の制御とやり直しの待ちは実際には待ちません

## モックが決めた動き

公開資料に無く、ライブラリの仮定に合わせて決めたものです。実物と違うことがあります (番号は [CLAUDE.md](../CLAUDE.md) の「未確認」)。

- 楽楽販売: `offset` は 0 起点の読み飛ばす件数 (3)・ID と件数は JSON の文字で受け取る (2。数で送っても読む)・レコード参照のレコードは `items` の中 (8)・登録の応答の ID は直下の `id` (9)・CSV の見出しは、レコードの ID が `ID`、登録日時・更新日時が `登録日時`・`更新日時` (10)
- 楽楽販売の明細: CSV の 2 行目以降も親の値を繰り返す (D1)・明細キーは「キー項目の値-行番号」(D4)・更新で送らなかった行は残す (D3)
- 楽楽販売の削除: 無いレコードは 404 (R1)。CSV 取込: 応答の ID は直下 (I2)・強制終了の processStatus は `complete` (I3)
- 楽楽精算: `json` の値は数 (S1)・processStatus は直下で件数は `items` の中 (S3)
- 楽楽請求: 成功の応答は `masterImportJobId` だけ (K1)・状況の項目は直下 (K3)
- 楽楽電子保存: `file_id` は直下の文字 (E2)・`messages` は既定で配列 (E4)
- 毎分の要求の数の上限は持たない (429 は障害の注入で起こす)

## 実装していないもの

- 楽楽販売: ファイル / 画像の項目・承認フロー・`keyMode` の意味 (送られても無視する)・CSV の大きさの上限 (エクスポート)
- 楽楽精算・楽楽請求: 取り込んだマスタの中身の検証 (列の数・必須など)。仕訳など、ライブラリが使わない口
- 毎分の要求の数の上限
- 権限 (どのトークンでも全部を読み書きできる。トークンは製品ごとに 1 つだけ)
