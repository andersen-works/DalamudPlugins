using System.Numerics;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Memory;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using MsqToGc.Shared;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace MsqToGc.Plugin;

/// <summary>NPC（リムサ上甲板層の魚商 ホラスフィス）への売却。フレームワークのスレッドから呼ぶこと。</summary>
internal sealed unsafe class ShopAdapter(Services services, Ipc ipc) : IShop
{
    private const uint VendorId = 1001016;
    private const uint VendorTerritory = 128;
    private static readonly Vector3 VendorPosition = new(-42.66f, 40f, 119.93f);

    /// <summary>かばんだけ。装備中の品とアーマリーチェストは見ない。</summary>
    private static readonly InventoryType[] Bags =
        [InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4];

    public bool InVendorTerritory => services.ClientState.TerritoryType == VendorTerritory;

    public bool NearVendor => services.ObjectTable.LocalPlayer is { } me && Vector3.Distance(me.Position, VendorPosition) < 4f;

    public bool Walking => ipc.NavMoving();

    public void WalkToVendor() => ipc.NavMoveCloseTo(VendorPosition, 3f);

    public void StopWalking() => ipc.NavStop();

    public bool ShopOpen => Visible("Shop") != null;

    public void TalkToVendor()
    {
        var vendor = services.ObjectTable.FirstOrDefault(o => o.ObjectKind == ObjectKind.EventNpc && o.BaseId == VendorId);
        if (vendor != null) TargetSystem.Instance()->InteractWithObject((GameObject*)vendor.Address, false);
    }

    public void CloseShop()
    {
        var shop = Visible("Shop");
        if (shop != null) shop->FireCallbackInt(-1);
    }

    public IReadOnlyList<SellItem> Sellable()
    {
        var items = new List<SellItem>();
        var registered = GearsetItems();
        var sheet = services.Data.GetExcelSheet<Item>();
        foreach (var bag in Bags)
        {
            var container = InventoryManager.Instance()->GetInventoryContainer(bag);
            if (container == null) continue;
            for (var i = 0; i < container->Size; i++)
            {
                var slot = container->GetInventorySlot(i);
                if (slot == null || slot->ItemId == 0) continue;
                var id = slot->GetBaseItemId();
                // 売値が無いもの、ギアセットに登録したもの、魔晶石を付けたものは残す
                if (sheet.GetRowOrDefault(id) is not { PriceLow: > 0 } row) continue;
                if (registered.Contains(id) || slot->GetMateriaCount() > 0) continue;
                items.Add(new SellItem((int)bag, i, slot->ItemId, slot->Quantity, row.Name.ExtractText()));
            }
        }
        return items;
    }

    public void OpenItemMenu(SellItem item)
    {
        var inventory = AgentModule.Instance()->GetAgentByInternalId(AgentId.Inventory);
        AgentInventoryContext.Instance()->OpenForItemSlot((InventoryType)item.Container, item.Slot, 0, inventory->GetAddonId());
    }

    public SellMenu ChooseSell(SellItem item)
    {
        var menu = Visible("ContextMenu");
        var agent = AgentInventoryContext.Instance();
        if (menu == null || (int)agent->TargetInventoryId != item.Container || agent->TargetInventorySlotId != item.Slot)
            return SellMenu.NotReady;

        // ゲームの「売却する」の文面と一致する項目だけを選ぶ
        var label = services.Data.GetExcelSheet<Addon>().GetRow(93).Text.ExtractText();
        for (var i = 0; i < agent->ContextItemCount; i++)
        {
            if (Text(agent->EventParams[agent->ContexItemStartIndex + i]) != label) continue;
            if ((agent->ContextItemDisabledMask & (1u << i)) != 0) break;
            var values = stackalloc AtkValue[5];
            values[0].SetInt(0);
            values[1].SetInt(i);
            values[2].SetUInt(0);
            values[3].SetInt(0);
            values[4].SetInt(0);
            menu->FireCallback(5, values, true);
            return SellMenu.Chosen;
        }
        menu->FireCallbackInt(-1);
        return SellMenu.NotSellable;
    }

    public void ConfirmSale()
    {
        var addon = Visible("SelectYesno");
        if (addon == null || addon->AtkValuesCount == 0) return;
        if (Text(addon->AtkValues[0])?.Contains("売却") == true) addon->FireCallbackInt(0);
    }

    public long Gil => InventoryManager.Instance()->GetGil();

    private AtkUnitBase* Visible(string name)
    {
        var addon = (AtkUnitBase*)services.GameGui.GetAddonByName(name).Address;
        return addon != null && addon->IsVisible ? addon : null;
    }

    private static string? Text(AtkValue value) =>
        value.Type is AtkValueType.String or AtkValueType.ManagedString && value.String.Value != null
            ? MemoryHelper.ReadSeStringNullTerminated((nint)value.String.Value).TextValue
            : null;

    private static HashSet<uint> GearsetItems()
    {
        var ids = new HashSet<uint>();
        var module = RaptureGearsetModule.Instance();
        for (var i = 0; i < 100; i++)
        {
            if (!module->IsValidGearset(i)) continue;
            foreach (var item in module->GetGearset(i)->Items)
                if (item.ItemId != 0) ids.Add(item.ItemId % 1_000_000);
        }
        return ids;
    }
}
