using System;
using Dalamud.Configuration;

namespace SubmarineLogSheet;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>自動送信を有効にするか。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Apps Script を「ウェブアプリ」としてデプロイしたURL（…/exec）。</summary>
    public string WebAppUrl { get; set; } = string.Empty;

    /// <summary>Apps Script 側の SECRET と同じ文字列。</summary>
    public string Secret { get; set; } = string.Empty;

    /// <summary>新しいログを確認する間隔（分）。</summary>
    public int IntervalMinutes { get; set; } = 5;

    /// <summary>送信済みの loot テーブルの最後の rowid。</summary>
    public long LastRowId { get; set; }

    /// <summary>空なら pluginConfigs/SubmarineTracker/submarine-sqlite.db を使う。</summary>
    public string DbPathOverride { get; set; } = string.Empty;
}
