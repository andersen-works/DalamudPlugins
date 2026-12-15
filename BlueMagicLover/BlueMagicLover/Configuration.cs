using System;
using System.Collections.Generic;
using Dalamud.Configuration;

namespace BlueMagicLover;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 0;

    /// <summary>自動実行の対象から外した魔法（青魔導書の番号）。</summary>
    public HashSet<int> Excluded { get; set; } = [];

    /// <summary>攻撃に使う魔法の番号。既定は水鉄砲。</summary>
    public int AttackSpell { get; set; } = 1;

    /// <summary>敵が技を使わないまま、この秒数が過ぎたら倒します。</summary>
    public int HoldTimeoutSeconds { get; set; } = 90;

    /// <summary>引き寄せ用の魔法が無いとき、攻撃魔法で引き寄せる。</summary>
    public bool PullWithAttack { get; set; }

    /// <summary>0 は無制限（覚えるまで周回）。</summary>
    public int MaxDutyRuns { get; set; } = 30;

    public int FieldWaitMinutes { get; set; } = 5;

    /// <summary>フィールドの移動で飛行する（飛行を解放している場合のみオンにする）。</summary>
    public bool Fly { get; set; }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
