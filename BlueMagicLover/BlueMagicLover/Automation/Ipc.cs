using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Plugin;

namespace BlueMagicLover.Automation;

internal static class Ipc
{
    private static IDalamudPluginInterface Pi => Plugin.PluginInterface;

    public static bool Loaded(string internalName) =>
        Pi.InstalledPlugins.Any(p => p.InternalName == internalName && p.IsLoaded);

    public static bool NavReady() => Pi.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady").InvokeFunc();

    public static bool MoveCloseTo(Vector3 destination, bool fly, float range) =>
        Pi.GetIpcSubscriber<Vector3, bool, float, bool>("vnavmesh.SimpleMove.PathfindAndMoveCloseTo")
            .InvokeFunc(destination, fly, range);

    public static Vector3? PointOnFloor(Vector3 point) =>
        Pi.GetIpcSubscriber<Vector3, bool, float, Vector3?>("vnavmesh.Query.Mesh.PointOnFloor")
            .InvokeFunc(point, false, 10f);

    public static bool Moving() =>
        Pi.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress").InvokeFunc() ||
        Pi.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning").InvokeFunc();

    public static void StopMoving() => Quietly(() => Pi.GetIpcSubscriber<object>("vnavmesh.Path.Stop").InvokeAction());

    public static bool Teleport(uint aetheryte) =>
        Pi.GetIpcSubscriber<uint, byte, bool>("Lifestream.Teleport").InvokeFunc(aetheryte, 0);

    public static void AbortTeleport() => Quietly(() => Pi.GetIpcSubscriber<object>("Lifestream.Abort").InvokeAction());

    public static bool DutyHasPath(uint territory) =>
        Pi.GetIpcSubscriber<uint, bool>("AutoDuty.ContentHasPath").InvokeFunc(territory);

    /// <summary>周回の間だけ AutoDuty の設定を一時的に上書きします（Pop で元に戻ります）。</summary>
    public static bool PushDutyOverrides(Dictionary<string, string> overrides) =>
        Pi.GetIpcSubscriber<object, bool>("AutoDuty.PushConfigOverrides").InvokeFunc(overrides);

    public static void PopDutyOverrides() =>
        Quietly(() => Pi.GetIpcSubscriber<bool>("AutoDuty.PopConfigOverrides").InvokeFunc());

    public static void RunDuty(uint territory) =>
        Pi.GetIpcSubscriber<uint, int, bool, object>("AutoDuty.Run").InvokeAction(territory, 1, true);

    public static bool DutyStopped() => Pi.GetIpcSubscriber<bool>("AutoDuty.IsStopped").InvokeFunc();

    public static void StopDuty() => Quietly(() => Pi.GetIpcSubscriber<object>("AutoDuty.Stop").InvokeAction());

    /// <summary>
    /// 他の自動攻撃を止めます。戻り値を呼ぶと、戻せるもの（BossMod のプリセット）を戻します。
    /// RotationSolver と Wrath Combo は直前の状態を取得できないため、オフのままです。
    /// </summary>
    public static Action SuppressRotations()
    {
        if (Loaded("RotationSolver"))
            Plugin.CommandManager.ProcessCommand("/rotation Off");
        if (Loaded("WrathCombo"))
            Plugin.CommandManager.ProcessCommand("/wrath auto off");

        List<string>? presets = null;
        Quietly(() =>
        {
            if (!Loaded("BossMod") && !Loaded("BossModReborn"))
                return;
            presets = Pi.GetIpcSubscriber<List<string>>("BossMod.Presets.GetActiveList").InvokeFunc();
            Pi.GetIpcSubscriber<bool>("BossMod.Presets.SetForceDisabled").InvokeFunc();
        });

        return () => Quietly(() =>
        {
            if (presets == null)
                return;
            if (presets.Count > 0)
                Pi.GetIpcSubscriber<List<string>, bool>("BossMod.Presets.SetActiveList").InvokeFunc(presets);
            else
                Pi.GetIpcSubscriber<bool>("BossMod.Presets.ClearActive").InvokeFunc();
        });
    }

    /// <summary>後始末などで使用。相手のプラグインが無くても失敗しません。</summary>
    private static void Quietly(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Plugin.Log.Debug(ex, "IPC call failed");
        }
    }
}
