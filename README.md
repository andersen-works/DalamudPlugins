# DalamudPlugins

自作 Dalamud プラグインのカスタムリポジトリ（API Level 15）。
このリポジトリには `repo.json`（プラグインマスター）だけを置き、ソースとビルドは各プラグインのリポジトリで管理します。

| プラグイン | 内容 | リポジトリ |
|---|---|---|
| BlueMagicLover | 青魔導書コンプリート支援 | [andersen-works/BlueMagicLover](https://github.com/andersen-works/BlueMagicLover) |
| GetMount | 未所持マウントの取得アシスト | [andersen-works/GetMount](https://github.com/andersen-works/GetMount) |
| HousingScout | ハウスの空き区画と抽選の入札数を集める（送信なし） | [andersen-works/HousingScout](https://github.com/andersen-works/HousingScout) |
| MsqToGc | MSQ をグランドカンパニー入隊まで進める | [andersen-works/MsqToGc](https://github.com/andersen-works/MsqToGc) |
| RoadtoMagicCard | トリプルトライアド収集支援 | [andersen-works/RoadtoMagicCard](https://github.com/andersen-works/RoadtoMagicCard) |
| SubmarineLogSheet | 潜水艦ログをスプレッドシートへ送信 | [andersen-works/SubmarineLogSheet](https://github.com/andersen-works/SubmarineLogSheet) |

## カスタムリポジトリとして使う

Dalamud の設定 → 試験的機能 → カスタムプラグインリポジトリに次を追加します。

```
https://raw.githubusercontent.com/andersen-works/DalamudPlugins/main/repo.json
```

## 新しいバージョンを出す

1. 各プラグインのリポジトリで `.csproj` の `<Version>` を上げ、タグ `v*`（例 `v0.1.1`）を push します。GitHub Actions がビルドし、Release に `<InternalName>.zip` を添付します。
2. このリポジトリの `repo.json` で、そのプラグインの `AssemblyVersion` を同じ値に更新します。

ダウンロード先は各リポジトリの `releases/latest/download/<InternalName>.zip` なので、URL の変更は不要です。

## 新しいプラグインを追加する

1. `andersen-works/<InternalName>` を公開リポジトリとして作り、`.github/workflows/build.yml` を既存プラグインからコピーしてプロジェクトのパスを書き換えます。
2. タグ `v0.1.0` を push してリリースを作ります。
3. `repo.json` にエントリを追加します（`RepoUrl` と `DownloadLink*` はそのリポジトリを指す）。
