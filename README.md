# DalamudPlugins

自作 Dalamud プラグインのリポジトリ（API Level 15）。

| プラグイン | 内容 |
|---|---|
| BlueMagicLover | 青魔導書コンプリート支援 |
| GetMount | 未所持マウントの取得アシスト |
| HousingScout | ハウスの空き区画と抽選の入札数を集める（送信なし）。ソースは [andersen-works/HousingScout](https://github.com/andersen-works/HousingScout) |
| MsqToGc | MSQ をグランドカンパニー入隊まで進める |
| RoadtoMagicCard | トリプルトライアド収集支援 |
| SubmarineLogSheet | 潜水艦ログをスプレッドシートへ送信 |

## カスタムリポジトリとして使う

`repo.json` が Dalamud 用のプラグインマスターです。タグ `v*` を push すると GitHub Actions が各プラグインをビルドし、Release に `<InternalName>.zip` を添付します。

Dalamud の設定 → 試験的機能 → カスタムプラグインリポジトリに次を追加します。

```
https://raw.githubusercontent.com/andersen-works/DalamudPlugins/main/repo.json
```

> [!NOTE]
> このリポジトリは非公開のため、ゲーム内の Dalamud から上記 URL へは認証なしで届きません。実際に配布・導入するには公開にするか、ビルドした zip を手動で DevPlugins に置いてください。
