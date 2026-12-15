# MsqToGc

3つのFF14クライアントで、メインクエストを「我が行く道は……」（既定は黒渦団 681）の完了まで進めて止めます。
クエストの実行は Questionable が行います。

- 調査: [docs/phase0.md](docs/phase0.md) / IPC: [docs/ipc.md](docs/ipc.md) / 設計: [docs/design.md](docs/design.md)
- ゲーム内の確認項目: [TESTING.md](TESTING.md)

## ビルドとテスト
```powershell
dotnet build -c Release
dotnet test
```

## プラグインの登録（窓ごと）
DLL: `<リポジトリのパス>\MsqToGc\src\MsqToGc.Plugin\bin\x64\Release\MsqToGc.dll`

1. 先に roaming path を分ける（docs/phase0.md の3章）。
2. ゲーム内で `/xlsettings` → 「試験的機能(Experimental)」→ Dev Plugin Locations に上のDLLのフルパスを追加して保存。
3. `/xlplugins` → 開発プラグインの一覧で MsqToGc を有効にする。
4. 3つの窓すべてで 2〜3 を行う。

使い方: `/msqgc`（画面）、`/msqgc start | stop | status`（`pause` `resume` `sell` もあります）。

## 完走後の売却
開始してからメインクエスト（41個）を完走すると、リムサ上甲板層の「魚商 ホラスフィス」まで歩き、かばんの中身をすべて売ります。

- 残すもの: 装備中の品、アーマリーチェストの中、ギアセット登録品、魔晶石を付けた品、売値の無い品、クリスタルや大事なもの。
- 開始した時点で完走済みのキャラは、自動では売りません。`/msqgc sell` で手動で売れます。
- `/msqgc` の画面の「完走したら持ち物を全部NPCに売る」を外すと売りません。
- 売った品と金額は1件ずつ記録します。マーケットボード・リテイナー・トレードは使いません。

## 司令塔
```powershell
dotnet run --project src/MsqToGc.Coordinator -c Release
```
または `src\MsqToGc.Coordinator\bin\Release\net10.0\MsqToGc.Coordinator.exe`。

管理画面: <http://127.0.0.1:5757/>

設定と記録は `%LOCALAPPDATA%\MsqToGc\`（`coordinator.json`、`events.jsonl`）。`--data <フォルダ>` で変更できます。

- 順番と開始遅延は管理画面で窓ごとに指定します。初回は接続した順に 0 / 10 / 20 分です。
- 「全窓を開始」で開始遅延が効きます。カードの「開始」はすぐに始めます。

### スマホ（Tailscale）から見る
`coordinator.json` の `TailscaleEnabled` を `true`、`TailscaleAddress` をこのPCの Tailscale IP にして再起動します。
起動時にトークン付きのURLが表示されます。ほかのPCの窓をつなぐ場合は、`/msqgc` の画面にURLとトークンを入れます。
通信は Tailscale の暗号化に任せています（HTTPです）。

## 模擬クライアント
```powershell
dotnet run --project src/MsqToGc.MockClient -- --autostart            # 3窓
dotnet run --project src/MsqToGc.MockClient -- --autostart --drop 1   # 30秒後に1窓を落とす
dotnet run --project src/MsqToGc.MockClient -- --autostart --stuck 3  # 3窓目を停滞させる
```
本物の司令塔につなぐと窓の設定に `mock-*` が残るため、確認用には司令塔を `--data <別フォルダ>` で起動してください。

## 制限
- ナビメッシュの生成は事前に止められません。生成中は他の窓のダンジョン入場を待たせるだけです。
- 排他区間の入口はクエストと段階の固定の表（`RunnerMachine.DutyGates`）です。Questionable の経路が変わるとずれることがあります。
- 一時停止はダンジョン内で動いている AutoDuty を止めません。停止は AutoDuty も止めます。
- Questionable の設定は読むだけで、書き換えません。
