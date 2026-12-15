using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace GetMount.Game;

/// <summary>ゲームのメモリを読む。メインスレッドからのみ呼ぶこと。</summary>
public static unsafe class GameState
{
    public static bool IsMountOwned(uint mountId)
    {
        var playerState = PlayerState.Instance();
        return playerState != null && playerState->IsMountUnlocked(mountId);
    }

    public static int ItemCount(uint itemId)
    {
        var inventory = InventoryManager.Instance();
        return inventory == null ? 0 : inventory->GetInventoryItemCount(itemId);
    }

    public static bool InDuty
        => Plugin.Condition[ConditionFlag.BoundByDuty] || Plugin.Condition[ConditionFlag.BoundByDuty56];

    public static bool BetweenAreas
        => Plugin.Condition[ConditionFlag.BetweenAreas] || Plugin.Condition[ConditionFlag.BetweenAreas51];
}
