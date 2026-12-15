using GetMount.Data;
using GetMount.Game;
using GetMount.Ipc;

namespace GetMount.Farming;

/// <summary>Auto FATE Grind を開始し、通貨が目標数に達したら止める。</summary>
public sealed class FateWatcher
{
    public const string PluginName = "AutoFateGrind";

    public CurrencyCost? Target { get; private set; }

    public bool IsActive => Target != null;

    public void Start(CurrencyCost target)
    {
        if (GameState.ItemCount(target.ItemId) >= target.Count)
        {
            Plugin.Notify($"{target.Name} はすでに必要数あります");
            return;
        }

        if (!Plugin.CommandManager.ProcessCommand("/afg start"))
        {
            Plugin.Notify("Auto FATE Grind を開始できませんでした");
            return;
        }

        Target = target;
    }

    public void Stop()
    {
        if (Target == null)
            return;

        Target = null;
        Plugin.CommandManager.ProcessCommand("/afg stop");
    }

    public void Update()
    {
        if (Target == null || GameState.ItemCount(Target.ItemId) < Target.Count)
            return;

        Plugin.CommandManager.ProcessCommand("/afg stop soft");
        Plugin.Notify($"{Target.Name} が {Target.Count} 個集まりました");
        Target = null;
    }
}
