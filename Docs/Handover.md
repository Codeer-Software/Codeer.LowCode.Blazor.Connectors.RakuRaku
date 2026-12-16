# 引き継ぎ

Codeer.LowCode.Blazor.Connectors.RakuRaku の作業を引き継ぐ人が、最初に読む文書です (2026-12-15 時点)。

## これは何か

Elaphos (NuGet の ID・名前空間は Codeer.LowCode.Blazor) から、ラクスの楽楽シリーズにつなぐパッケージです。

| 製品 | 形 | 利用者向けの文書 |
|---|---|---|
| 楽楽販売 | モジュールのデータソース (一覧・検索・集計・詳細・追加・更新・削除・明細)。CSV 取込はサーバーの処理から呼ぶ操作 | [Hanbai.md](Hanbai.md) |
| 楽楽精算 | サーバーの処理から呼ぶ型つきの操作 (マスタの CSV 取込・自動ファイル出力の取得) | [Seisan.md](Seisan.md) |
| 楽楽請求 | 同上 (マスタの取込) | [Seikyu.md](Seikyu.md) |
| 楽楽電子保存 | 同上 (帳票登録・外部取込・処理状況) | [DenshiHozon.md](DenshiHozon.md) |

楽楽販売以外はレコードを読む API が無いので、データソースにはしていません。楽楽明細・楽楽勤怠は通信の仕様が分からないので作っていません。
作りは先行のコネクター (M365 版・desknet's NEO 版。どちらも Pleasanter 版の写し) と同じ構成です。

## いまの状態

**コードは一通り書いてあり、モックを相手にした自動テストが通ります。実物の楽楽シリーズには 4 製品とも一度もつないでいません (実測 0 件)。公開もしていません (版は 0.1.0)。**

| 項目 | 状態 |
|---|---|
| `.Server` | 楽楽販売のコネクター・メタ情報のファイル・CSV 取込と、精算・請求・電子保存の操作 |
| `.Designer` (楽楽販売だけ) | メニュー「Tools > 楽楽販売のメタ情報を更新」・デザインチェック・表からのモジュール作成・AI 用の仕様 |
| `.Test` | 291 件成功 (単体とモック相手)。数秒 |
| `.DesignerTest` | 11 件成功。Example のデザイナを起動し、モック相手にメニューの更新・デザインチェック・モジュール作成 |
| `.SeleniumTest` | 21 件成功。Example の Web アプリをモック相手にブラウザで操作 |
| `RakuRaku.Mock` (4 製品の API の代わり) | 公開資料から作った想像の形 ([RakuRakuMock.md](RakuRakuMock.md)) |
| `Example` | 楽楽販売の顧客・受注・明細のサンプルアプリ ([Example.md](Example.md))。受注を楽楽精算のプロジェクト マスタに登録する見本 (ホストの Controller + スクリプト・画面を開いている間の照会だけ) がある。請求・電子保存・楽楽販売の CSV 取込を呼ぶ画面は無い |
| 実物での確認 | **していない**。検証の環境もまだありません |
| NuGet への公開 | していない |

公開資料に書かれていない点 (ID を文字で送るか・offset の起点・応答の形・値の書式・明細の CSV の形など) は、ライブラリが仮定を置いて作り、モックも同じ仮定で作りました。
そのため**モックのテストが通ることは「仮定どおりに動く」ことしか示しません。** 仮定は [CLAUDE.md](../CLAUDE.md) の「未確認」に、製品ごとの番号 (楽楽販売 1〜19・明細 D1〜D5・削除 R1〜R2・CSV 取込 I1〜I4、精算 S1〜S6、請求 K1〜K5、電子保存 E1〜E6) で並べてあります。

## 準備

- Visual Studio (2022 以降。.NET デスクトップ開発。`.Designer` と `.DesignerTest` が WPF のため)
- .NET 8 SDK と .NET 10 SDK (Example の Web アプリと `.SeleniumTest` が .NET 10)
- `.SeleniumTest` を流すなら Chrome
- 参照するパッケージ (`Codeer.LowCode.Blazor` 1.4.1 など) は nuget.org から取れます

### 手元に置くリポジトリ

| リポジトリ | 要るとき |
|---|---|
| このリポジトリ | いつも。ビルドとテストはこれだけでできます |
| M365 版 https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.M365 | 作りを揃えるとき (実物を相手にしたテスト `Live/` の手本) |
| desknet's NEO 版 https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.DeskNets | 同上 |
| Pleasanter 版 https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.Pleasanter | 読み出しの組み立て (`QueryPlanner` など) の元 |
| マニュアル https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Manual | 本体がコネクターに渡すものの約束が [データソースのコネクターを作る](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Manual/blob/main/JP/user_code/data_source_connector.md) にあります |
| Starter https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Starter | Example のホストを作り直すとき (ホストのテンプレート) |

### ビルドとテスト

Visual Studio なら `Source/Codeer.LowCode.Blazor.Connectors.RakuRaku.slnx` を開いて、ビルドとテスト エクスプローラーでの実行ができます。
コマンドでの手順と、GUI テスト・ブラウザのテストの流し方は [CLAUDE.md](../CLAUDE.md) の「ビルド・テスト」にあります。

```bash
cd Source
dotnet test Codeer.LowCode.Blazor.Connectors.RakuRaku.Test -m:1
```

楽楽シリーズの環境は要りません。モックを手で動かすときは `dotnet run --project Source/RakuRaku.Mock` です。

## 読む順

1. この文書
2. [README.md](../README.md) と、製品ごとの利用者向けの文書 (上の表) — 使い方と制限
3. [CLAUDE.md](../CLAUDE.md) — 設計の全部 (なぜそうしたか・仮定の一覧)。Claude Code 用ですが、人が読む設計書でもあります
4. [TODO.md](TODO.md) — 残っている作業
5. [TestEnvironment.md](TestEnvironment.md) — 実物の検証環境の作り方。[RakuRakuMock.md](RakuRakuMock.md) — モックの使い方

`01-RakuRaku-API.md`・`02-RakuRaku-Design.md`・`03-RakuRaku-Test.md` は、作り始める前の外部の調査資料です。提案であって決定ではありません (採らなかった点と理由は CLAUDE.md。食い違う所は CLAUDE.md が正)。
`04-Research-Request.md` は、資料から決まらなかった挙動を外部の調査者に頼む追加調査の依頼書です (回答はまだありません)。

## 知っておくこと

### 楽楽販売の API は「読み出し」が弱い

- 条件・並びを受け付けません (保存した絞込みの ID を指定するだけ)。ライブラリは表を全部読んでメモリで処理し、1 つの表が `MaxRows` (既定 1,000) を超えたらエラーにします
- 1 アカウントにつき毎分 20 要求までと公表されています。1 回に 200 件ずつしか読めず、ページのつながりを確かめるために 1 件ずつ重ねて読むので、1,000 件の表を読むのに 7 要求かかります。既定では更新・削除 1 件ごとにも表を全部読みます。要求の数の上限で待つと、画面の応答が数十秒遅れることがあります
- 列の定義を返す API がありません。メタ情報のファイルの型・項目 ID・明細の宣言は人が書きます

レコードの多い DB は、楽楽販売に絞込みを作って、その ID を接続文字列に書いた表にする運用を想定しています。実物でどこまで実用になるかは、検証で確かめる必要があります。

### 書き込み

- 楽楽販売の削除は戻せません (明細も一緒に消えます)。消さずに残すなら論理削除 (削除日時の項目) にします
- 楽観ロックは、書く前に読んで更新日時を比べる方式で、確かめてから書くまでの間の更新は防げません
- 書き込みはトランザクションに入りません。保存が途中で失敗すると、楽楽販売に書いた分は残ります
- 明細の行は削除できません (楽楽販売で明細の行を消す書き方が分からないため)
- 精算・請求・電子保存の取込・登録は、応答を受け取れなかったとき (`Unknown`) にライブラリが送り直しません (二重の取込・登録を避けるため)

## 次にやること

残りは [TODO.md](TODO.md) にあります。順番は次のとおりです。

1. **追加調査の依頼書 ([04-Research-Request.md](04-Research-Request.md)) を外部の調査者に渡し、回答で仮定を詰める**。回答は資料の読み取りで、実測の代わりにはなりません
2. **実物の検証環境を用意し ([TestEnvironment.md](TestEnvironment.md))、仮定を実物で確かめる**。違えばライブラリとモックを一緒に直し、確かめたものは CLAUDE.md の「確認済み」に移す。**楽楽精算から始めます** (2026-12-16 の方針: まず楽楽精算だけを対応としてリリースする。確かめる仮定は S1〜S6 の 6 つ)。環境の入手について分かっていることは [TestEnvironment.md](TestEnvironment.md) の 4.1。楽楽販売はその後です (仮定が一番多く、データソースとして画面に直接効きます)
3. 確かめた後に、実物を相手にしたテスト (`Live/`) を作る
4. 回答しだいで作れるもの (楽楽請求の仕訳・汎用マスタ、楽楽精算のレート管理、楽楽販売の明細の行の削除など)
5. NuGet への公開と、マニュアル・本体の仕様の「公開しているコネクター」の一覧への追加。最初の公開は `.Server` だけです (楽楽精算の検証の後。中身は 4 製品のまま。`.Designer` は楽楽販売の検証まで出しません。[TODO.md](TODO.md) の 3)

## 守ること

- **公開リポジトリです。** 楽楽シリーズの URL (ドメイン・アカウント・テナント)・API トークン・DB の ID・利用者名・レコードやファイルの実物を、コード・テスト・文書・コミットに入れません (例は `example.com` と架空のデータ)。
  検証の接続情報は、リポジトリの外 (環境変数など) に置きます。実測の応答を文書に貼るときは ID と名前を伏せます
- 実物で確かめていないことを「確認済み」と書かない。「モックで確かめた」と「実物で確かめた」を分ける
- 本体 (Elaphos) は、このリポジトリの都合で直接は変えません
- 文書は日本語。会社名の表記は Codeer、製品名は Elaphos

## Claude Code で作業するとき

このリポジトリのフォルダで Claude Code を開けば、[CLAUDE.md](../CLAUDE.md) が自動で読み込まれ、設計・ビルドの手順・守ることが伝わります。準備は要りません。

- 最初の依頼は「`Docs/Handover.md` と `Docs/TODO.md` を読んで、現在地を教えて」で通じます
- 実物の検証は「`Docs/TestEnvironment.md` に沿って楽楽販売の検証環境を作りたい」のように、製品を指定して始められます
- 設計を変えた・実物で何かが分かったときは、CLAUDE.md も一緒に直させてください (次に開いたときの前提になります)
