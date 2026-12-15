using Dalamud.Plugin.Ipc;

namespace GetMount.Ipc;

public sealed class AutoDutyIpc
{
    private readonly ICallGateSubscriber<uint, int, bool, object> run;
    private readonly ICallGateSubscriber<object> stop;
    private readonly ICallGateSubscriber<bool> isStopped;
    private readonly ICallGateSubscriber<uint, bool> contentHasPath;
    private readonly ICallGateSubscriber<object, bool> pushOverrides;
    private readonly ICallGateSubscriber<bool> popOverrides;

    // IPCはUIの毎フレーム描画から呼ぶには重いので結果を覚えておく
    private readonly Dictionary<uint, bool> pathCache = [];
    private DateTime pathCacheExpires;

    public AutoDutyIpc()
    {
        var pi = Plugin.PluginInterface;
        run = pi.GetIpcSubscriber<uint, int, bool, object>("AutoDuty.Run");
        stop = pi.GetIpcSubscriber<object>("AutoDuty.Stop");
        isStopped = pi.GetIpcSubscriber<bool>("AutoDuty.IsStopped");
        contentHasPath = pi.GetIpcSubscriber<uint, bool>("AutoDuty.ContentHasPath");
        pushOverrides = pi.GetIpcSubscriber<object, bool>("AutoDuty.PushConfigOverrides");
        popOverrides = pi.GetIpcSubscriber<bool>("AutoDuty.PopConfigOverrides");
    }

    public bool IsAvailable => PluginPresence.IsLoaded("AutoDuty");

    public bool HasPath(uint territoryId)
    {
        if (DateTime.UtcNow >= pathCacheExpires)
        {
            pathCache.Clear();
            pathCacheExpires = DateTime.UtcNow.AddSeconds(30);
        }

        if (pathCache.TryGetValue(territoryId, out var cached))
            return cached;

        try
        {
            return pathCache[territoryId] = contentHasPath.InvokeFunc(territoryId);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "AutoDuty.ContentHasPath の呼び出しに失敗しました");
            return pathCache[territoryId] = false;
        }
    }

    /// <summary>討滅戦・制限解除の設定を一時的に上書きする。<see cref="RestoreSettings"/> で戻す。</summary>
    public bool OverrideForUnrestrictedTrial()
        => pushOverrides.InvokeFunc(new Dictionary<string, string>
        {
            ["Meta.DutyModeEnum"] = "Trial",
            ["Meta.Unsynced"] = "true",
        });

    public void RestoreSettings()
    {
        try
        {
            popOverrides.InvokeFunc();
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "AutoDuty の設定を戻せませんでした");
        }
    }

    /// <param name="bareMode">true なら AutoDuty の事前・合間・終了アクションを実行しない。</param>
    public void RunOnce(uint territoryId, bool bareMode) => run.InvokeAction(territoryId, 1, bareMode);

    public bool IsStopped() => isStopped.InvokeFunc();

    public void Stop()
    {
        try
        {
            stop.InvokeAction();
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "AutoDuty を停止できませんでした");
        }
    }
}
