using System;
using System.Collections;
using System.Linq;
using System.Numerics;
using BlueMagicLover.Data;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;

namespace BlueMagicLover.Automation;

/// <summary>ゲーム内の基本操作。すべて通常のクライアント操作で、パケットは扱いません。</summary>
internal static class Game
{
    public static bool Between =>
        Plugin.Condition[ConditionFlag.BetweenAreas] || Plugin.Condition[ConditionFlag.BetweenAreas51];

    public static bool Busy =>
        Between ||
        Plugin.Condition[ConditionFlag.Occupied] ||
        Plugin.Condition[ConditionFlag.OccupiedInQuestEvent] ||
        Plugin.Condition[ConditionFlag.OccupiedInEvent] ||
        Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent] ||
        Plugin.Condition[ConditionFlag.Casting] ||
        Plugin.Condition[ConditionFlag.InCombat];

    public static bool Mounted => Plugin.Condition[ConditionFlag.Mounted];

    public static bool Dead => Plugin.Objects.LocalPlayer is { CurrentHp: 0 };

    public static IEnumerator Delay(double seconds)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
            yield return null;
    }

    /// <summary>条件が成立するまで待ちます。時間切れは例外にして全体を停止します。</summary>
    public static IEnumerator WaitFor(Func<bool> condition, double timeoutSeconds, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (!condition())
        {
            if (DateTime.UtcNow > until)
                throw new TimeoutException($"{what} がタイムアウトしました。");
            yield return null;
        }
    }

    /// <summary>その地域のエーテライトへテレポします。すでに地域内なら何もしません。</summary>
    public static IEnumerator TeleportTo(Runner runner, uint territory)
    {
        if (Plugin.ClientState.TerritoryType == territory)
            yield break;

        var aetheryte = Aetheryte(territory)
            ?? throw new InvalidOperationException("移動先のエーテライトがありません。手動で移動してください。");

        yield return WaitFor(() => !Busy, 120, "行動可能になるまでの待機");
        runner.OnExit(Ipc.AbortTeleport);
        if (!Ipc.Teleport(aetheryte))
            throw new InvalidOperationException("テレポできませんでした（未開放、またはギル不足）。");
        yield return WaitFor(
            () => Plugin.ClientState.TerritoryType == territory && !Between && Plugin.Objects.LocalPlayer != null,
            60,
            "テレポ");
    }

    public static uint? Aetheryte(uint territory)
    {
        var row = Plugin.DataManager.GetExcelSheet<Aetheryte>()
            .FirstOrDefault(a => a.IsAetheryte && a.Territory.RowId == territory);
        return row.RowId == 0 ? null : row.RowId;
    }

    /// <summary>今いる地域の中で、指定の位置の近くまで移動します。遠ければマウントに乗ります。</summary>
    public static IEnumerator MoveTo(Runner runner, Vector3 destination, float range, bool fly)
    {
        runner.OnExit(Ipc.StopMoving);
        yield return WaitFor(() => Ipc.NavReady() && !Busy, 600, "ナビメッシュの準備");
        if (Distance(destination) <= range + 1)
            yield break;

        if (Distance(destination) > 40 && !Mounted)
        {
            UseGeneralAction(9); // マウントルーレット
            var until = DateTime.UtcNow.AddSeconds(5);
            while (!Mounted && DateTime.UtcNow < until)
                yield return null;
        }

        if (!Ipc.MoveCloseTo(destination, fly && Mounted, range))
            throw new InvalidOperationException("vnavmesh が経路を作れませんでした。");
        yield return Delay(1);
        yield return WaitFor(() => !Ipc.Moving() || Plugin.Condition[ConditionFlag.InCombat], 600, "移動");
        Ipc.StopMoving();
    }

    public static IEnumerator Dismount()
    {
        if (!Mounted)
            yield break;

        // 飛行中は1回目で着地、2回目で降りる
        for (var i = 0; i < 3 && Mounted; i++)
        {
            UseGeneralAction(23);
            yield return Delay(2);
        }
    }

    /// <summary>マップ座標を、地面の上のワールド座標にします。</summary>
    public static Vector3 FieldPosition(uint territory, float mapX, float mapY)
    {
        var map = Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRow(territory).Map.Value;
        var x = MapMath.ToWorld(mapX, map.SizeFactor, map.OffsetX);
        var z = MapMath.ToWorld(mapY, map.SizeFactor, map.OffsetY);
        return Ipc.PointOnFloor(new Vector3(x, 1024, z))
            ?? throw new InvalidOperationException($"X:{mapX} Y:{mapY} の地面が見つかりません。");
    }

    public static float Distance(Vector3 point) =>
        Plugin.Objects.LocalPlayer is { } player ? Vector3.Distance(player.Position, point) : float.MaxValue;

    private static unsafe void UseGeneralAction(uint id) =>
        ActionManager.Instance()->UseAction(ActionType.GeneralAction, id);
}
