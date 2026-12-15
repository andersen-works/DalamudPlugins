using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BlueMagicLover.Combat;
using BlueMagicLover.Data;
using Dalamud.Game.ClientState.Objects.Types;

namespace BlueMagicLover.Automation;

internal sealed class Tasks(Configuration config, SpellCatalog catalog, Runner runner, LearnController combat)
{
    /// <summary>自動実行の対象（未習得で、チェックが外されていないもの）。</summary>
    private IEnumerable<Spell> Selected => catalog.Missing.Where(s => !config.Excluded.Contains(s.Number));

    /// <summary>フィールドで取れるものはフィールドを優先します。</summary>
    public List<IGrouping<uint, (Spell Spell, Source Source)>> FieldPlan() => Selected
        .Select(s => (Spell: s, Source: s.Sources
            .Where(x => x.Kind == SourceKind.Field)
            .OrderByDescending(x => Game.Aetheryte(x.Territory) != null)
            .FirstOrDefault()!))
        .Where(x => x.Source != null)
        .GroupBy(x => x.Source.Territory)
        .ToList();

    /// <summary>コンテンツごとにまとめた周回の予定。レベルの低い順です。</summary>
    public List<IGrouping<uint, (Spell Spell, Source Source)>> DutyPlan()
    {
        var candidates = Selected
            .Where(s => s.Sources.All(x => x.Kind != SourceKind.Field))
            .SelectMany(s => s.Sources.Where(x => x.Kind == SourceKind.Duty).Select(x => (Spell: s, Source: x)))
            .ToList();

        // 同じ魔法が複数のコンテンツで取れる場合は、まとめて取れる数が多く、レベルの低い方を選ぶ
        var counts = candidates.GroupBy(c => c.Source.Territory).ToDictionary(g => g.Key, g => g.Count());
        var hasPath = Ipc.Loaded("AutoDuty")
            ? counts.Keys.Where(Ipc.DutyHasPath).ToHashSet()
            : [];

        return candidates
            .GroupBy(c => c.Spell.Number)
            .Select(g => g
                .OrderByDescending(c => hasPath.Contains(c.Source.Territory))
                .ThenByDescending(c => counts[c.Source.Territory])
                .ThenBy(c => c.Source.Level)
                .First())
            .GroupBy(c => c.Source.Territory)
            .OrderBy(g => g.First().Source.Level)
            .ToList();
    }

    public IEnumerator All()
    {
        yield return Fields();
        yield return Duties();
    }

    public IEnumerator Fields()
    {
        var plan = FieldPlan();
        if (plan.Count == 0 || !Require("vnavmesh", "Lifestream"))
            yield break;

        runner.OnExit(combat.Stop);
        foreach (var area in plan)
        {
            if (Game.Aetheryte(area.Key) == null && Plugin.ClientState.TerritoryType != area.Key)
            {
                runner.Report($"{area.First().Source.Place}: テレポできないため手動です。");
                continue;
            }

            foreach (var (spell, source) in area.ToList())
            {
                if (!spell.Learned)
                    yield return Hunt(spell, source);
            }
        }

        combat.Stop();
    }

    private IEnumerator Hunt(Spell spell, Source source)
    {
        var label = $"{spell.Name}（{source.Place} X:{source.Data.X} Y:{source.Data.Y}）";
        runner.Status = $"移動中: {label}";
        combat.Stop();
        yield return Game.TeleportTo(runner, source.Territory);
        yield return Game.WaitFor(() => Ipc.NavReady(), 600, "ナビメッシュの準備");
        var spot = Game.FieldPosition(source.Territory, source.Data.X, source.Data.Y);
        yield return Game.MoveTo(runner, spot, 10, config.Fly);
        combat.Start(automatic: true);

        var lastSeen = DateTime.UtcNow;
        while (!spell.Learned)
        {
            if (Game.Dead)
                throw new InvalidOperationException("戦闘不能になったため停止します。");

            if (Plugin.ClientState.TerritoryType != source.Territory)
                throw new InvalidOperationException("地域が変わったため停止します。");

            runner.Status = $"ラーニング中: {label}";
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat])
            {
                lastSeen = DateTime.UtcNow;
                yield return Game.Dismount();
                yield return null;
                continue;
            }

            var mob = Plugin.Objects.OfType<IBattleNpc>()
                .Where(n => source.EnemyIds.Contains(n.NameId) && n.IsTargetable && n.CurrentHp > 0)
                .OrderBy(n => Game.Distance(n.Position))
                .FirstOrDefault();
            if (mob == null)
            {
                if ((DateTime.UtcNow - lastSeen).TotalMinutes >= config.FieldWaitMinutes)
                {
                    runner.Report($"{label}: 敵が見つからないため次へ進みます。");
                    break;
                }

                runner.Status = $"敵の出現待ち: {label}";
                if (Game.Distance(spot) > 20)
                    yield return Game.MoveTo(runner, spot, 10, config.Fly);
                yield return Game.Delay(3);
                continue;
            }

            lastSeen = DateTime.UtcNow;
            if (Game.Distance(mob.Position) > 15)
                yield return Game.MoveTo(runner, mob.Position, 12, config.Fly);
            yield return Game.Dismount();
            Plugin.Targets.Target = mob;
            yield return Game.Delay(2);
        }

        combat.Stop();
        if (spell.Learned)
            runner.Report($"「{spell.Name}」を習得しました。");
    }

    public IEnumerator Duties()
    {
        if (!Require("AutoDuty", "vnavmesh"))
            yield break;

        var plan = DutyPlan();
        runner.OnExit(combat.Stop);
        foreach (var duty in plan)
        {
            var spells = duty.Select(x => x.Spell).ToList();
            var source = duty.First().Source;
            var names = string.Join("、", spells.Select(s => s.Name));
            if (!Ipc.DutyHasPath(duty.Key))
            {
                runner.Report($"{source.Place}（{names}）: AutoDuty にパスが無いため手動です。突入して「ラーニング支援」を使ってください。");
                continue;
            }

            runner.OnExit(Ipc.PopDutyOverrides);
            var shortRuns = 0;
            for (var run = 1; spells.Any(s => !s.Learned); run++)
            {
                if (config.MaxDutyRuns > 0 && run > config.MaxDutyRuns)
                {
                    runner.Report($"{source.Place}: 周回の上限に達しました。");
                    break;
                }

                var remaining = string.Join("、", spells.Where(s => !s.Learned).Select(s => s.Name));
                runner.Status = $"{source.Place} を周回中（{run}回目、目当て: {remaining}）";
                yield return Game.WaitFor(() => !Game.Busy, 600, "行動可能になるまでの待機");
                runner.OnExit(Ipc.StopDuty);

                // AutoDuty は周回が止まるたびに一時設定を元へ戻すため、毎回かけ直す
                Ipc.PopDutyOverrides();
                if (!Ipc.PushDutyOverrides(new Dictionary<string, string>
                    {
                        ["Meta.Unsynced"] = "true",
                        ["Meta.DutyModeEnum"] = SpellData.DutyMode(source.ContentType),
                        ["DutyConfig.AutoManageRotationPluginState"] = "false",
                    }))
                {
                    runner.Report($"{source.Place}: AutoDuty の設定を切り替えられないためスキップします。");
                    break;
                }

                var started = DateTime.UtcNow;
                combat.Start(automatic: true);
                Ipc.RunDuty(duty.Key);
                yield return Game.Delay(15);
                yield return Game.WaitFor(() => Ipc.DutyStopped() && !Game.Busy, 3600, "コンテンツ周回");
                combat.Stop();

                // 突入に失敗し続ける状態で回し続けないための保険
                shortRuns = (DateTime.UtcNow - started).TotalSeconds < 60 ? shortRuns + 1 : 0;
                if (shortRuns >= 3)
                {
                    runner.Report($"{source.Place}: 突入できないか、すぐに終了します。手動で確認してください。");
                    break;
                }

                yield return Game.Delay(3);
            }

            foreach (var spell in spells.Where(s => s.Learned))
                runner.Report($"「{spell.Name}」を習得しました。");
        }

        Ipc.PopDutyOverrides();
    }

    private bool Require(params string[] plugins)
    {
        var missing = plugins.Where(p => !Ipc.Loaded(p)).ToList();
        if (missing.Count == 0)
            return true;
        runner.Report($"必要なプラグインが無効です: {string.Join(", ", missing)}（この工程はスキップ）");
        return false;
    }
}
