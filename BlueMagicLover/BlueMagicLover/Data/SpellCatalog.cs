using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BlueMagicLover.Combat;
using Dalamud.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using Action = Lumina.Excel.Sheets.Action;

namespace BlueMagicLover.Data;

/// <summary>入手元に、ゲームデータから引いた情報を足したもの。</summary>
internal sealed class Source
{
    public required SpellSource Data { get; init; }
    public required SourceKind Kind { get; init; }
    public required uint Territory { get; init; }
    public required string Place { get; init; }
    public uint ContentType { get; init; }
    public int Level { get; init; }

    /// <summary>敵の BNpcName 行ID。空なら敵を特定できていません。</summary>
    public HashSet<uint> EnemyIds { get; init; } = [];
}

internal sealed class Spell
{
    public required int Number { get; init; }
    public required uint ActionId { get; init; }
    public required uint UnlockLink { get; init; }
    public required string Name { get; init; }
    public required string GameHint { get; init; }
    public List<Source> Sources { get; init; } = [];

    /// <summary>敵がこの技を使うときの Action 行ID。</summary>
    public HashSet<uint> EnemyActionIds { get; init; } = [];

    public SpellOverride Override { get; init; } = new();

    public unsafe bool Learned => UIState.Instance()->IsUnlockLinkUnlockedOrQuestCompleted(UnlockLink);

    public Wanted ToWanted() => new(Number, Override.HoldAtHpPercent, Override.SelfDestructs);
}

internal sealed class SpellCatalog
{
    public List<Spell> Spells { get; } = [];

    /// <summary>入手元データが読めなかった理由。読めていれば null。</summary>
    public string? DataError { get; private set; }

    public IEnumerable<Spell> Missing => Spells.Where(s => !s.Learned);

    public SpellCatalog()
    {
        var sources = LoadSources();
        var overrides = LoadOverrides();

        var data = Plugin.DataManager;
        var transients = data.GetExcelSheet<AozActionTransient>();
        var actions = data.GetExcelSheet<Action>();
        var englishActions = data.GetExcelSheet<Action>(ClientLanguage.English);
        var actionsByName = englishActions
            .Where(a => !a.Name.IsEmpty)
            .ToLookup(a => Normalize(a.Name.ExtractText()), a => a.RowId);
        var enemiesByName = data.GetExcelSheet<BNpcName>(ClientLanguage.English)
            .Where(n => !n.Singular.IsEmpty)
            .ToLookup(n => Normalize(n.Singular.ExtractText()), n => n.RowId);

        foreach (var aoz in data.GetExcelSheet<AozAction>())
        {
            if (aoz.Rank == 0 || transients.GetRowOrDefault(aoz.RowId) is not { } transient || transient.Number == 0)
                continue;

            var number = (int)transient.Number;
            var action = actions.GetRow(aoz.Action.RowId);
            var special = overrides.GetValueOrDefault(number) ?? new SpellOverride();

            var enemyActions = special.ActionNames
                .Append(englishActions.GetRow(action.RowId).Name.ExtractText())
                .SelectMany(name => actionsByName[Normalize(name)])
                .Concat(special.ActionIds)
                .Where(id => id != action.RowId)
                .ToHashSet();

            Spells.Add(new Spell
            {
                Number = number,
                ActionId = action.RowId,
                UnlockLink = action.UnlockLink.RowId,
                Name = action.Name.ExtractText(),
                GameHint = GameHint(transient),
                EnemyActionIds = enemyActions,
                Override = special,
                Sources = (sources.GetValueOrDefault(number) ?? [])
                    .Select(s => Resolve(s, special, enemiesByName))
                    .ToList(),
            });
        }

        Spells.Sort((a, b) => a.Number.CompareTo(b.Number));
    }

    public Spell? ByNumber(int number) => Spells.FirstOrDefault(s => s.Number == number);

    /// <summary>今いる場所のこの敵から覚えられる、未習得の魔法。</summary>
    public List<Spell> WantedFrom(uint territory, uint enemyNameId) => Missing
        .Where(spell => spell.Sources.Any(source =>
            source.Territory == territory &&
            (source.EnemyIds.Contains(enemyNameId) ||
             // 敵名が分からないコンテンツは、どの敵でも技を待つ
             (source.Kind == SourceKind.Duty && source.EnemyIds.Count == 0))))
        .ToList();

    private Dictionary<int, List<SpellSource>> LoadSources()
    {
        // pluginConfigs\BlueMagicLover の2つ上が XIVLauncher のフォルダー
        var launcher = Plugin.PluginInterface.ConfigDirectory.Parent?.Parent?.FullName;
        var file = launcher == null ? null : SpellData.FindDataFile(launcher);
        if (file == null)
        {
            DataError = "入手元データがありません。プラグイン「Blue Mage Helper」を導入してから、このプラグインを読み込み直してください。";
            return [];
        }

        try
        {
            return SpellData.Parse(File.ReadAllText(file));
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "spells.json を読めませんでした");
            DataError = $"入手元データを読めませんでした: {ex.Message}";
            return [];
        }
    }

    private static Dictionary<int, SpellOverride> LoadOverrides()
    {
        using var stream = typeof(SpellCatalog).Assembly.GetManifestResourceStream("overrides.json")!;
        using var reader = new StreamReader(stream);
        return Overrides.Parse(reader.ReadToEnd());
    }

    private static Source Resolve(SpellSource source, SpellOverride special, ILookup<string, uint> enemiesByName)
    {
        var territories = Plugin.DataManager.GetExcelSheet<TerritoryType>();
        var territory = territories.GetRowOrDefault(source.Territory);

        // 改修されたダンジョンは古いIDのままなので、同じ地名で今も突入できる方に読み替える
        if (territory is { } old && old.TerritoryIntendedUse.RowId == 0 && old.ContentFinderCondition.RowId == 0)
        {
            var current = territories.FirstOrDefault(t =>
                t.PlaceName.RowId == old.PlaceName.RowId && t.ContentFinderCondition.RowId != 0);
            if (current.RowId != 0)
                territory = current;
        }

        var content = territory?.ContentFinderCondition.ValueNullable;
        var contentType = content?.ContentType.RowId ?? 0;
        var kind = SpellData.Classify(source.Type, source.Territory, contentType, territory?.TerritoryIntendedUse.RowId ?? 0);

        var enemies = SpellData.EnemyNames(source.Info)
            .Concat(special.EnemyNames)
            .SelectMany(name => enemiesByName[Normalize(name)])
            .ToHashSet();

        // フィールドは敵を特定できないと自動で探せない
        if (kind == SourceKind.Field && enemies.Count == 0)
            kind = SourceKind.Manual;

        var place = kind == SourceKind.Duty
            ? content?.Name.ExtractText()
            : territory?.PlaceName.ValueNullable?.Name.ExtractText();

        return new Source
        {
            Data = source,
            Kind = kind,
            Territory = territory?.RowId ?? 0,
            Place = place ?? string.Empty,
            ContentType = contentType,
            Level = content?.ClassJobLevelRequired ?? 0,
            EnemyIds = enemies,
        };
    }

    private static string GameHint(AozActionTransient transient)
    {
        if (transient.Location.TryGetValue<ContentFinderCondition>(out var content))
            return content.Name.ExtractText();
        return transient.Location.TryGetValue<PlaceName>(out var place) ? place.Name.ExtractText() : string.Empty;
    }

    private static string Normalize(string name) => name.Replace('-', ' ').Trim().ToLowerInvariant();
}
