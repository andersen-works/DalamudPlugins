using Dalamud.Configuration;

namespace GetMount;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public HashSet<uint> Favorites { get; set; } = [];

    public bool UnownedOnly { get; set; } = true;

    public int MaxRuns { get; set; } = 20;

    public int RunTimeoutMinutes { get; set; } = 15;

    public bool StopAtCurrencyTarget { get; set; } = true;

    /// <summary>AutoDuty の事前・合間・終了アクションを実行するか。</summary>
    public bool UseAutoDutyActions { get; set; }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
