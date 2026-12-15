# Phase 0 調査結果（2026-12-09）

IPCの全一覧は [ipc.md](ipc.md)。

## 1. プラグインのバージョン
| プラグイン | 版 | リポジトリ | refs/ のコミット |
|---|---|---|---|
| Questionable | 15.756.3.64 | PunishXIV/Questionable | 8c04115e（DLL埋め込みと一致） |
| vnavmesh | 1.2.3.15 | awgil/ffxiv_navmesh（マニフェストにRepoUrlなし） | 5c2a97e（一致） |
| Lifestream | 2.6.1.5 | NightmareXIV/Lifestream | d478087（タグ2.6.1.5。DLL埋め込みの5a10d2a0は非公開） |
| TextAdvance | 3.3.0.1 | NightmareXIV/TextAdvance | 64e7a480（一致） |
| Boss Mod | 7.5.8.19 | awgil/ffxiv_bossmod | e1da3f58（一致） |
| AutoDuty | 0.0.0.403 | erdelf/AutoDuty | a2f0a00（一致） |
| Quest Map | 15.755.2.0 | GemPlugins/QuestMap | 5926c83（一致） |

- BossModReborn 7.5.1.34 も入っているがプロファイルで無効。同じ `BossMod.` 接頭辞のIPCを持つ可能性があるため無効のままにする（Reborn側のソースは未確認）。
- devPlugins の Questionable 登録はDLLが存在せず読み込まれていない（API 14の古いマニフェストのみ）。

## 2. 確認事項
### Questionableの停止機能とGC設定
- 停止条件あり: `Stop.QuestsToStopAfter` / `QuestsToStopWhenAccepted` / レベル停止。**IPCからは設定できない**。
- GC選択あり: `General.GrandCompany`。IPCからは設定できない。未指定(None)だとランダムで、680か681しか選ばれない。
- `StartSingleQuest("680"|"681"|"682")` で指定GCのクエストを1件だけ実行して止められる。`Stop(label)` もある。
- キャラ別プロファイル（ContentId単位）の機能がある。現在は未使用。
- 現在の設定: GC=黒渦団、681完了で停止、`RemoveWhenCompleteConditionMet=true`（達成すると停止条件を削除して保存する）、AutoDuty・BossMod連携は有効。

### Quest Map
IPCは2つあるがUIを開くだけで、データは取れない。依存させず、LuminaのQuestシートを使う。

### Questionable Companion
未インストール。掲載情報では、1つのクライアントでAutoRetainerを使いキャラを順番に切り替えて進めるプラグイン。3窓同時の協調・ダッシュボード・排他制御とは役割が異なり、重なるのは停止点の指定程度。ソースは未確認（ミラーの掲載情報のみ: https://github.yxlr123.workers.dev/WigglyMuffin/DalamudPlugins ）。

## 3. 3窓同時の衝突（ソースを読んだ結果。実機では未検証）
| 対象 | 書き込み方 | 起きうること | 危険度 |
|---|---|---|---|
| Dalamudのプラグイン設定（Questionable.json等） | 共有SQLite(dalamudVfs.db)＋一時ファイル置換 | 破損はしにくいが、各窓がメモリ上の設定全体を書くため後勝ちで他窓の変更が消える。DB競合で保存失敗の可能性 | 中 |
| Questionable固有 | 同上 | GC・停止条件が3窓共通。1窓が停止条件を削除して保存する | 高（挙動） |
| vnavmesh 設定 | File.WriteAllText（ロックなし） | 保存失敗（ログのみ） | 低 |
| vnavmesh キャッシュ | FileMode.Create + FileShare.None、置換なし | 同じエリアを同時生成すると後の窓の書き込みがIOExceptionになり、その窓のメッシュ読み込みが失敗する | 高 |
| AutoDuty 設定 | 固定名の `.new` に書いてMove | 同時保存で失敗、「保存に失敗したファイル」警告と退避 | 中 |
| 自作プラグイン | ContentIdごとの別ファイルにする | 衝突なし | なし |
| その他のインストール済みプラグイン全部 | — | 3窓すべてで読み込まれる（自動操作系・経済系を含む） | 要確認 |

QuestCompletionLog.json とPathData更新の同時書き込みは未確認。

vnavmeshは入場時に自動でメッシュを作るため、司令塔の排他区間では同時生成を**防ぎきれない**。共有のまま使うなら、失敗を検知して `vnavmesh.Nav.Reload` で再試行する対策になる。

### 推奨: 窓ごとにroaming pathを分ける
XIVLauncherは `--roamingPath="<フォルダ>"` を受け付ける（ソースで確認。`--account` `--noautologin` もある。手元の版での動作は未確認）。

移行手順（ユーザー作業。こちらでは %APPDATA% を書き換えない）:
1. ゲームとXIVLauncherをすべて終了する。
2. `%APPDATA%\XIVLauncher` を `D:\XIVL\win1` `win2` `win3` にコピーする（`*.dmp` `*.log` `backups` `dalamudVfs.db` は除外。vnavmeshのキャッシュは約1.5GB×3）。
3. ショートカットを3つ作る: `XIVLauncher.exe --roamingPath="D:\XIVL\win1" --noautologin`
4. 各窓でログインし直し、不要なプラグインを無効化、QuestionableのGCと停止条件を窓ごとに設定する。
5. 元の `%APPDATA%\XIVLauncher` は残す（戻すときはショートカットを使わないだけ）。

コピー先で絶対パスを持つ設定（Dev Plugin Locations等）は確認が必要。

## 4. Dalamud / .NET
- Dalamud 15.0.4.2、API Level 15、ゲーム 2026.11.25.0000.0000
- 必要: .NET 10（`net10.0-windows`、`Dalamud.NET.Sdk/15.0.0`）
- **このPCのSDKは8.0.301のみ。.NET 10 SDKのインストールが必要**（`winget install Microsoft.DotNet.SDK.10`）

## 5. クエストIDとMSQチェーン
| ID | 行ID | 名前 | Lv | 前提 |
|---|---|---|---|---|
| 680 | 66216 | 我が行く道は……（双蛇党） | 20 | 511 英雄の卵 |
| 681 | 66217 | 同（黒渦団） | 20 | 511 |
| 682 | 66218 | 同（不滅隊） | 20 | 511 |

### チェーンの求め方
1. 目標から `Quest.PreviousQuest` を逆にたどって前提の閉包を作る（94件、3都市分が混在）。
2. 開始都市の最初のクエスト（グリダニア39 / リムサ107 / ウルダハ594）から、`PreviousQuestJoin`（1=すべて、2=いずれか）に従って到達できるものだけを残す。
3. 「冒険者への手引き」（クラス別の分岐）は1件に数え、GCは選んだ1件だけ数える。

結果: グリダニア41件、リムサ41件、ウルダハ42件。進行率 = 完了数 ÷ この件数（件数ベースで、所要時間とは比例しない）。
閉包の全クエストと681/682にQuestionableの攻略データがある。

## 6. 設計に影響する発見
- **414「ヴィクトリー号炎上」（リムサ開始）のソロ戦闘はQuestionableで既定無効**。手動操作が必要になる可能性がある。
- ダンジョン: 245サスタシャ(CFC4)、677タムタラ(CFC2)、660カッパーベル(CFC3)、343イフリート討滅(CFC56)。Questionableが適正レベルではコンテンツサポーター(Support)でAutoDutyを呼ぶため、他プレイヤーとのマッチングは使わない。
- AutoDutyのレベル上げは `SetLevelingMode(1)` → `Run`。**Lv15未満と非戦闘職では使えない**。その場合は停止して理由を報告する。
- GCクエストは511完了直後にQuestionableが自動で受けに行くため、指定GCにするには窓ごとのQuestionable設定が確実。共有設定のままなら、プラグインが511完了を検知して `Stop` → `StartSingleQuest(指定ID)` する（タイミング競合の可能性あり）。
- 完了判定は `QuestManager.IsQuestComplete(680/681/682)`。
