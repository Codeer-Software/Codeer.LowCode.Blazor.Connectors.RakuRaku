# 楽楽精算の操作

楽楽精算の API を、アプリのサーバーの処理 (C#) から呼ぶ操作です。楽楽精算にはレコードを読む API が無いので、データソース (モジュールの表) にはなりません。画面やデザイナの部品もありません。

| 操作 | 楽楽精算の API | 内容 |
|---|---|---|
| `ReserveMasterImportAsync` | CSV 取込 API (`POST api/v1/csvimport`) | マスタの CSV 取込を予約する。処理 ID を返す |
| `GetMasterImportStatusAsync` | CSV 取込状況確認 API (`GET api/v1/csvimportprocess/{処理 ID}`) | 取込の状況・件数・結末 |
| `GetGeneratedFileAsync` | 自動ファイル出力の取得 API (`GET api/v1/fileGenerate/{ID}/result`) | 自動ファイル出力の設定 (仕訳データなど) の最新のファイルを取る |

> **実物の楽楽精算には一度もつないでいません。** 公開資料に書かれていない点 (送る値の型・応答の項目の位置など) はライブラリが仮定を置いています ([CLAUDE.md](../CLAUDE.md) の「未確認」の S1〜S6)。

## 設定

アプリ (サーバー) に `Codeer.LowCode.Blazor.Connectors.RakuRaku.Server` を追加し、`SeisanSettings` を作って `SeisanOperations` に渡します。設定の置き場 (appsettings・シークレット ストアなど) はアプリが決めます。

```csharp
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;

var seisan = new SeisanOperations(new SeisanSettings
{
    Url = "https://example.com/account/",
    ApiToken = apiToken,
});
```

| 項目 | 内容 |
|---|---|
| `Url` | 楽楽精算の URL `https://{ドメイン}/{アカウント}/`。`api/v1/` は付けません (ライブラリが付けます。付けるとエラー)。`https://` だけ (`http://` はループバックのアドレスだけ。モック用) |
| `ApiToken` | 楽楽精算の管理者が発行した API トークン |
| `TimeoutSeconds` | 1 回の要求のタイムアウト (秒)。既定 60。要求の数の上限で待つ時間の上限も兼ねます |
| `RequestsPerMinute` | 1 分間に送る要求の数の上限。既定 15、1〜20 (楽楽精算の公表の上限は 1 アカウントにつき毎分 20)。同じ `Url` と `ApiToken` の操作どうしで共有します (照会・取得も数えます) |

- 設定の誤りは、`SeisanOperations` を作るときに `RakuRakuException` (`NotSupported`) になります。文言に URL・トークンは出しません
- `SeisanOperations` は使い回してかまいません (同時に呼んでも安全です)

## マスタの CSV 取込

```csharp
var rows = new List<string?[]>
{
    new[] { "プロジェクトコード", "プロジェクト名" },   //列は楽楽精算のマスタのテンプレートに合わせる
    new[] { "P001", "新製品の開発" },
};
var reserved = await seisan.ReserveMasterImportAsync(new SeisanMasterImportRequest
{
    MasterType = SeisanMasterType.Project,
    OnDuplicate = SeisanDuplicateAction.Update,
    FileName = "project.csv",
    Content = RakuRakuCsv.ToMs932(rows),
});
```

| 項目 | 内容 |
|---|---|
| `MasterType` | 取込先のマスタ。社員 `Employee`・部門 `Department`・役職 `Position`・支払先 `Payee`・プロジェクト `Project`・承認者の設定 `ApproverSetting`・汎用マスタ 1〜5 `GenericMaster1`〜`5` |
| `OnDuplicate` | 同じキーのデータが既にあるとき: 飛ばす `Skip` (既定)・更新する `Update`。承認者の設定は `Update` だけ |
| `SendPasswordEmail` | 取込と同時にパスワード設定のメールを送る。社員マスタだけ |
| `CreateCategories` | CSV に無いカテゴリを新しく作る。支払先・プロジェクト・汎用マスタだけ (既定 false = 無いカテゴリはエラー) |
| `FileName` | ファイル名 (`.csv`・200 文字まで・フォルダを含めない) |
| `Content` | CSV の中身。MS932・5,000,000 バイト・50,000 行 (見出しの行を含む) まで。`RakuRakuCsv.ToMs932(rows)` で作れます (MS932 にできない文字があれば例外) |

- 上の決まりに合わない要求は、送らずに失敗 (`Failed`) で返します
- 予約が通れば `ProcessId` (処理 ID。楽楽精算が返した文字のまま) が入ります。予約は受け付けまでで、取り込めたかは次の照会で見ます
- レート管理マスタは、送る値が資料から決まらないので選べません

### 状況を見る

```csharp
var status = await seisan.GetMasterImportStatusAsync(reserved.ProcessId!, expectedRecordCount: rows.Count - 1);
```

| 結果 | 内容 |
|---|---|
| `State` | 取込待ち `Waiting`・取込中 `Active`・完了 `Completed`・強制終了 `Aborted`・異常終了 `Error` |
| `SuccessCount` / `FailureCount` | 取り込めた件数・取り込めなかった件数 (返らなければ null) |
| `IsFinished` | 終わった (完了・強制終了・異常終了) |
| `Outcome` | ライブラリが分類した結末 (下の表) |

`expectedRecordCount` には取り込ませた行の数 (見出しの行を除く) を渡します。分かれば、件数の合計と比べて結末を決めます。

| `Outcome` | 意味 | すること |
|---|---|---|
| `InProgress` | まだ終わっていない | 時間を置いてもう一度照会する |
| `Succeeded` | 全部取り込めた | なし |
| `PartiallySucceeded` | 取り込めた行と失敗した行がある | 失敗した行を楽楽精算の画面のログで確かめ、直した行だけを取り込み直す |
| `Failed` | 1 行も取り込めなかった | 楽楽精算の画面のログで原因を確かめる |
| `NeedsReview` | 結末を言い切れない (強制終了・異常終了なのに取り込めた行がある・件数が返らない・合計が期待する件数と合わない・0 件ずつ) | 一部が取り込まれていることがあるので、画面で確かめてから訂正の取込を予約する |

失敗した行の中身は API では返りません。楽楽精算の画面で確かめます。

## 自動ファイル出力の取得

```csharp
var file = await seisan.GetGeneratedFileAsync("301");   //自動ファイル出力の設定の ID (数字)
if (file.IsSucceeded) File.WriteAllBytes(file.FileName ?? "output.csv", file.Content!);
```

- 楽楽精算の自動ファイル出力の設定が作った最新のファイルを、`FileName`・`ContentType`・`Content` (バイト列のまま。中身は解析しません) で返します。取るだけで、楽楽精算に新しく出力させることはありません
- 出力がまだ無いときは `Failed` で `ErrorKind` が `NotFound` です
- 本文がファイルでなく楽楽精算の応答 (JSON・HTML) だったときは、ファイルにせず失敗で返します (エラーの応答ならそのエラー、ほかは `Unknown` の種類)

## 結果の見方

どの操作も、失敗を例外にせず結果で返します (例外になるのは、呼び出し側が `cancellationToken` で取り消したときだけです)。

| 項目 | 内容 |
|---|---|
| `Status` | `Succeeded` (受け付けた・読めた)・`Failed` (受け付けられていない)・`Unknown` (予約を送ったが結果を受け取れなかった。受け付けられたか分からない) |
| `IsSucceeded` | `Status` が `Succeeded` |
| `ErrorKind` | 失敗の種類 (`RakuRakuErrorKind`。[Hanbai.md](Hanbai.md) の「エラー」と同じ分け方) |
| `Message` | 失敗の理由 (ログ用。API トークン・ホスト名・送った CSV・応答の中身は入りません) |
| `ServiceMessages` | 楽楽精算がエラーの応答で返したメッセージ (入力チェックの指摘など)。送った値がそのまま含まれることがあるので、`Message` とは分けてあります。ログに出すか・利用者に見せるかはアプリが決めます |

- メンテナンス中 (HTTP 200 で返るメンテナンスの画面) は成功にせず、`ServiceUnavailable` の失敗です
- 照会・取得は、混み合い (429)・一時的な障害 (502・503・504)・通信の失敗を、時間を置いて 3 回までやり直します

## 送り直さない規則

- **予約 (`ReserveMasterImportAsync`) はライブラリが送り直しません。** 送った後に応答を受け取れなければ `Unknown` です。
  `Unknown` のまま予約し直すと、同じ CSV を二重に取り込むことがあります。楽楽精算の画面で予約が入ったかを確かめてから予約し直してください
- `Failed` は受け付けられていないので、原因を直して予約し直してかまいません
- 照会と取得は何度呼んでもかまいません
- 画面のボタンから予約して照会する見本は、サンプルアプリの「楽楽精算に登録する見本」([Example.md](Example.md)) にあります

## 楽楽精算の公式の資料

楽楽精算の API は有料の「API 連携オプション」の機能ですが、マニュアルはサポートサイト (楽楽精算サクセスナビ) でログインなしに読めます (2026-12-16 と 2026-12-24 に読んだ内容です。ページは変わることがあります)。

### API の仕様

| 資料 | 書いてあること |
|---|---|
| [API連携オプション CSV取込の初期設定](https://success-navi.rakurakucloud.jp/seisan/manual/detail/1246) | CSV 取込 API と CSV 取込状況確認 API の URL・メソッド・ヘッダー (`X-RS-apitoken`)・応答の項目・JSON の例・エラーコード・要求の上限 (1 アカウントにつき毎分 20)・ファイルの上限 (5 MB・50,000 行・MS932)。取り込める項目の一覧 (Excel) へのリンク |
| [API連携オプション 仕訳データの自動出力の初期設定](https://success-navi.rakurakucloud.jp/seisan/manual/detail/1236) | 自動ファイル出力の取得 API の URL・パラメーター・失敗の応答の例・エラーコード。成功の応答はファイルの中身 (設定によって CSV・TXT・ZIP) |
| [「楽楽精算」連携オプション：設定方法](https://success-navi.rakurakuhanbai.jp/manual/detail/1080) (楽楽販売のマニュアル) | CSV 取込 API に渡す `json` の項目 (`masterId`・`duplicateKey`・`sendPasswordEmail`・`createCategory`) と値の意味。`masterId` とマスタの対応 (社員 0〜汎用マスタ 5 の 85) |
| [CSV 自動取込で連携できるマスタ](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2497) | 対象のマスタ (社員・部門・役職・支払先・プロジェクト・汎用・承認フローの設定・レート管理)。CSV 取込は新規登録と変更だけで、削除はできない |
| [サーバーが停止中のときの API の挙動](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2493) | 停止中は 3 つの API とも HTTP 200 でメンテナンスの HTML を返し、1 行目が `Status: 503 Maintenance mode` |
| [API で取り込める項目名一覧 (Excel)](https://success-navi.rakurakucloud.jp/hubfs/seisan/site/success-navi/manual/mcat_6/scat_1/RSCS_118_API%E3%81%A7%E5%8F%96%E3%82%8A%E8%BE%BC%E3%82%81%E3%82%8B%E9%A0%85%E7%9B%AE%E5%90%8D%E4%B8%80%E8%A6%A7.xlsx) | マスタごとの、取り込める項目 (中身は読んでいません) |

### オプションの範囲と、関係するオプション

| 資料 | 書いてあること |
|---|---|
| [API連携オプション ご利用検討中の方へ](https://success-navi.rakurakucloud.jp/seisan/option/detail/4008) | オプションの紹介。IP アドレス制限・SSL クライアント認証のオプションを契約している環境では、接続元の IP アドレスの登録・証明書が要る。販売代理店経由の契約では使えないことがある |
| [API連携オプションのよくある質問](https://success-navi.rakurakucloud.jp/seisan/option/detail/4010) | 下の FAQ の一覧 |
| [「伝票データ出力」を API で自動出力・連携できるか](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2489) | できない。オプションでできるのは、仕訳データの自動出力と、マスタの CSV 自動取込の 2 つ |
| [仕訳データ連携で自動化できる範囲](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2492) | 自動になるのは仕訳データの出力だけ。仕訳の作成 (計上仕訳・支払仕訳)・支払確定・FB データの出力は画面での手作業 |
| [IPアドレス制限オプション ご利用検討中の方へ](https://success-navi.rakurakucloud.jp/seisan/option/detail/4016) | API 連携とは別のオプション。契約している環境では、API を呼ぶサーバーの IP アドレスを登録する (固定のグローバル IP が要る。IPv6 は登録できない) |
| [SSLクライアント認証オプション ご利用検討中の方へ](https://success-navi.rakurakucloud.jp/seisan/option/detail/4018) | API 連携とは別のオプション。契約している環境では、API を呼ぶサーバーに SSL クライアント証明書を入れる。専用の URL になる |

### マスタの CSV 取込の運用

| 資料 | 書いてあること |
|---|---|
| [CSV 自動取込のファイルのサイズと行数の上限](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2495) | 5 MB・50,000 行まで。超えると 1 件も取り込まずに終わる |
| [CSV 自動取込で取り込める CSV のフォーマット](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2487) | 文字コードは MS932、改行は CR+LF。囲み文字の付いた値は、囲み文字を除いた中身を取り込む |
| [CSV 自動取込の連携タイミングの制限](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2488) | 日付・時刻の制限は無い。取込からマスタに反映されるまで、少し時間がかかる |
| [CSV 自動取込中も楽楽精算を使えるか](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2486) | 使える (取込中も画面は通常どおり) |
| [排他ロック中でも CSV 自動取込はされるか](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2490) | される。排他ロックは画面の操作を制限するもので、取込には影響しない |

### 自動ファイル出力の運用

| 資料 | 書いてあること |
|---|---|
| [過去に出力した仕訳データを自動で取得できるか](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2496) | できない。過去の出力分は、画面の「自動ファイル出力履歴」からのダウンロードか、「仕訳データ出力」からの再出力で、手で取る |
| [仕訳データの出力を手動実行する手順](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2466) | 「自動ファイル出力の設定」で「手動実行」をすると、その場で出力される。テストでは、手動実行の後に自動ファイル出力の取得 API でファイルを取る |
| [特定の日付だけ自動出力しない設定](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2485) | 実行タイミングは、毎週の曜日か毎月の日付を選ぶ形。出力を始める時刻は設定の一覧の画面で決める |
| [実行タイミングを毎月 31 日にしたときの挙動](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2491) | 31 日の無い月は出力しない |
| [指定した時間に自動出力が始まらない原因](https://success-navi.rakurakucloud.jp/seisan/faq/detail/2029) | 確かめる設定の一覧。開始時刻がメンテナンスと重なると、終わってから出力する。エラーのときは「自動ファイル出力履歴」のレポートを見る |

### 資料から決まらない点

資料から決まらない点があり、ライブラリは仮定を置いています ([CLAUDE.md](../CLAUDE.md) の「未確認」の S1〜S6)。

- **送る `json` の形**: 楽楽精算のマニュアルには「JSON 形式で指定」としか無く、項目の表も例もありません。項目名と値は楽楽販売のマニュアルにありますが、JSON の上で数か文字かは書かれていません。
  ライブラリは数で送ります (S1)。一方、楽楽精算のマニュアルの成功の応答の例は、送った値の写し (`query`) を引用符つきの文字で書いています
- **状況の応答の形**: 表では `processStatus`・`successCount`・`failureCount` が同じ階層で件数は数値、例では件数が `items` の中で文字です。ライブラリはどちらの位置も探し、数も数字の文字も読みます (S3)
- **レート管理マスタ**: 対象のマスタには挙がっていますが、`masterId` の値がどの資料にもありません
- 応答の例には、閉じ括弧が無い・その API に無いパラメーターが写しに入っている、といった乱れがあります (例は実際の応答そのものではないようです)

サンプルプログラムは、契約者がサポートサイトの「お問い合わせ > 機能・操作の質問」から依頼すると提供されます (ダウンロードはできません。動作の保証は無いと書かれています)。ライブラリはサンプルプログラムを見ずに作っています。

### 資料から分かる、使うときの制限

- **仕訳データを取れる頻度は、楽楽精算の自動ファイル出力の設定で決まります。** 読んだ資料では、実行タイミングは曜日か日付の指定と開始時刻で、何分おきという指定は見当たりません (設定できる最短の間隔は確かめていません)。
  `GetGeneratedFileAsync` を短い間隔で呼んでも、楽楽精算が次に出力するまでは新しいファイルになりません。すぐに出力させるには、画面で「手動実行」をします (API からは出力させられません)
- **過去に出力した仕訳データは、API では取れません** (画面で取ります)。取り逃がさないためには、出力のたびに取る運用にします。どの時点の出力までを API で取れるかは、資料に書かれていません
- **マスタの取込は、予約してから反映されるまでに時間がかかります。** 取込の予約に日付・時刻の制限はありません
- 資料に書かれていない点: 自動ファイル出力で出力した仕訳が、画面での出力の操作 (出力済みの扱いなど) にどう影響するか・同じファイルを何度取っても同じ中身が返るか

## できないこと

- レート管理マスタの取込 (送る値が分かりません)
- マスタの行の削除 (楽楽精算の CSV 取込は新規登録と変更だけです。画面で消します)
- 取り込めなかった行の中身の取得 (API に無い。画面で見ます)
- 楽楽精算のデータ (経費精算の伝票など) の読み書き。伝票データの出力も、楽楽精算の API にありません
- 過去に出力した仕訳データの取得・仕訳データをその場で出力させること (楽楽精算の API にありません)
- **SSL クライアント認証オプションを契約している環境への接続**。接続元にクライアント証明書が要りますが、ライブラリには証明書を指定する設定がありません (未対応)。
  IP アドレス制限オプションを契約している環境には、アプリのサーバーの IP アドレスを楽楽精算に登録すれば接続できます (資料による。確かめていません)
