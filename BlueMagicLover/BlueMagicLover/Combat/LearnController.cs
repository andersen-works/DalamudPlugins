using System;
using System.Linq;
using System.Numerics;
using BlueMagicLover.Automation;
using BlueMagicLover.Data;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using ECommons.Hooks;
using ECommons.Hooks.ActionEffectTypes;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace BlueMagicLover.Combat;

/// <summary>
/// 戦闘中の動作。目当ての技を見るまで攻撃を止め、見たら倒します。
/// </summary>
internal sealed class LearnController : IDisposable
{
    private const int JobBlueMage = 36;

    // ダメージを与えずに敵と戦闘状態になれる魔法（青魔導書の番号）：
    // オフガード、リブラ、怪光、まとわりつく舌
    private static readonly int[] PullSpells = [20, 76, 43, 31];

    private readonly Configuration config;
    private readonly SpellCatalog catalog;
    private readonly LearnTracker tracker = new();
    private Action? restoreRotations;
    private DateTime nextAction;
    private bool warnedNoPull;
    private bool warnedNoAttack;

    /// <summary>true なら、戦闘になっていなくてもターゲットした敵に仕掛けます（自動実行用）。</summary>
    private bool allowPull;

    public bool Active { get; private set; }

    /// <summary>手動で支援をオンにした状態か。</summary>
    public bool Manual => Active && !allowPull;

    public string Status { get; private set; } = string.Empty;

    public LearnController(Configuration config, SpellCatalog catalog)
    {
        this.config = config;
        this.catalog = catalog;
        Plugin.Framework.Update += Update;
        ActionEffect.ActionEffectEvent += OnActionEffect;
    }

    public void Start(bool automatic)
    {
        allowPull = automatic;
        if (Active)
            return;

        tracker.Reset();
        warnedNoPull = false;
        warnedNoAttack = false;
        restoreRotations = Ipc.SuppressRotations();
        Active = true;
        Status = "待機中";
    }

    public void Stop()
    {
        if (!Active)
            return;

        Active = false;
        Status = string.Empty;
        restoreRotations?.Invoke();
        restoreRotations = null;
    }

    public void Dispose()
    {
        Stop();
        ActionEffect.ActionEffectEvent -= OnActionEffect;
        Plugin.Framework.Update -= Update;
    }

    private void OnActionEffect(ActionEffectSet set)
    {
        if (!Active || set.Header.ActionType != ActionType.Action || set.Source is not IBattleNpc enemy)
            return;
        MarkSeen(enemy, set.Header.ActionID);
    }

    private void MarkSeen(IBattleNpc enemy, uint actionId)
    {
        foreach (var spell in catalog.WantedFrom(Plugin.ClientState.TerritoryType, enemy.NameId))
        {
            if (spell.EnemyActionIds.Contains(actionId) && tracker.MarkSeen(enemy.GameObjectId, spell.Number))
                Plugin.Notify($"「{spell.Name}」を確認しました。{(spell.Override.SelfDestructs ? "生き残ってください。" : "倒します。")}");
        }
    }

    private void Update(IFramework framework)
    {
        if (!Active)
            return;

        try
        {
            Tick();
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "learn controller failed");
            Stop();
            Plugin.Notify($"エラーのためラーニング支援を停止しました: {ex.Message}");
        }
    }

    private void Tick()
    {
        var player = Plugin.Objects.LocalPlayer;
        if (player == null || player.CurrentHp == 0 || player.ClassJob.RowId != JobBlueMage || Plugin.Condition[ConditionFlag.Mounted])
            return;

        // 詠唱を最後まで終えた技も、使ったものとして扱う
        foreach (var caster in Plugin.Objects.OfType<IBattleNpc>())
        {
            if (caster.IsCasting && caster.CurrentCastTime >= caster.TotalCastTime - 0.1f)
                MarkSeen(caster, caster.CastActionId);
        }

        var inCombat = Plugin.Condition[ConditionFlag.InCombat];
        if (!allowPull && !inCombat)
            return;

        var target = Plugin.Targets.Target as IBattleNpc;
        if (target == null || !Attackable(target))
        {
            if (!inCombat)
                return;

            target = NearestEngaged(player.Position);
            if (target == null)
                return;
            Plugin.Targets.Target = target;
        }

        var wanted = catalog.WantedFrom(Plugin.ClientState.TerritoryType, target.NameId);
        var decision = tracker.Decide(
            target.GameObjectId,
            wanted.Select(s => s.ToWanted()).ToList(),
            100.0 * target.CurrentHp / Math.Max(1, target.MaxHp),
            Engaged(target),
            DateTime.UtcNow,
            TimeSpan.FromSeconds(config.HoldTimeoutSeconds));

        var names = string.Join("、", wanted.Select(s => s.Name));
        switch (decision)
        {
            case Decision.Hold:
                Status = $"{target.Name} の「{names}」を待っています";
                StopAutoAttack();
                break;
            case Decision.Pull:
                Status = $"{target.Name} を引き寄せています";
                StopAutoAttack();
                Pull(target);
                break;
            default:
                Status = tracker.GaveUp(target.GameObjectId)
                    ? $"{target.Name} が技を使わないため倒します"
                    : $"{target.Name} を攻撃中";
                Attack(target);
                break;
        }
    }

    private void Pull(IBattleNpc target)
    {
        var spell = PullSpells.Select(catalog.ByNumber).FirstOrDefault(s => s != null && Slotted(s.ActionId));
        if (spell != null)
        {
            Use(spell.ActionId, target);
            return;
        }

        // コンテンツの敵はHPが多いので、攻撃で引き寄せても一撃では倒れにくい。止まったままになるのを避ける
        if (config.PullWithAttack || Plugin.Condition[ConditionFlag.BoundByDuty])
        {
            Attack(target);
            return;
        }

        if (!warnedNoPull)
        {
            warnedNoPull = true;
            Plugin.Notify("引き寄せ用の魔法（オフガード、リブラ、怪光、まとわりつく舌）がセットされていません。敵に近づいて手動で戦闘を始めるか、設定で攻撃魔法による引き寄せを許可してください。");
        }
    }

    private void Attack(IBattleNpc target)
    {
        var spell = catalog.ByNumber(config.AttackSpell);
        if (spell != null && Slotted(spell.ActionId))
        {
            Use(spell.ActionId, target);
            return;
        }

        if (!warnedNoAttack)
        {
            warnedNoAttack = true;
            Plugin.Notify($"攻撃に使う魔法「{spell?.Name ?? config.AttackSpell.ToString()}」がセットされていません。青魔導書でセットしてください。");
        }
    }

    private unsafe void Use(uint actionId, IBattleNpc target)
    {
        if (DateTime.UtcNow < nextAction || Plugin.Condition[ConditionFlag.Casting])
            return;

        var manager = ActionManager.Instance();
        if (manager->GetActionStatus(ActionType.Action, actionId, target.GameObjectId) != 0)
            return;

        manager->UseAction(ActionType.Action, actionId, target.GameObjectId);
        nextAction = DateTime.UtcNow.AddSeconds(0.5);
    }

    private static unsafe bool Slotted(uint actionId)
    {
        foreach (var id in ActionManager.Instance()->BlueMageActions)
        {
            if (id == actionId)
                return true;
        }

        return false;
    }

    private unsafe void StopAutoAttack()
    {
        if (DateTime.UtcNow < nextAction || !UIState.Instance()->WeaponState.AutoAttackState.IsAutoAttacking)
            return;

        // 汎用アクション1 はオートアタックの切り替え
        ActionManager.Instance()->UseAction(ActionType.GeneralAction, 1);
        nextAction = DateTime.UtcNow.AddSeconds(0.5);
    }

    private unsafe bool Attackable(IBattleNpc npc)
    {
        // 水鉄砲を撃てる相手なら敵
        var attack = catalog.ByNumber(1);
        return attack != null && npc.IsTargetable && npc.CurrentHp > 0 &&
               ActionManager.CanUseActionOnTarget(attack.ActionId, (GameObjectStruct*)npc.Address);
    }

    private static bool Engaged(IBattleNpc npc) => (npc.StatusFlags & StatusFlags.InCombat) != 0;

    private IBattleNpc? NearestEngaged(Vector3 from) => Plugin.Objects
        .OfType<IBattleNpc>()
        .Where(n => Engaged(n) && Attackable(n) && Vector3.Distance(from, n.Position) <= 30f)
        .OrderBy(n => Vector3.Distance(from, n.Position))
        .FirstOrDefault();
}
