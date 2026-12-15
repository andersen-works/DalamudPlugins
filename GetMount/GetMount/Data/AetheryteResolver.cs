using Dalamud.Game;
using Lumina.Excel.Sheets;

namespace GetMount.Data;

public sealed record Destination(uint AetheryteId, string Name);

/// <summary>入手方法の英語テキストから、テレポ先のエーテライトを推定する。</summary>
public sealed class AetheryteResolver
{
    private Dictionary<string, Destination>? byArea;
    private readonly Dictionary<string, Destination?> cache = [];

    public Destination? Resolve(string englishSourceText)
    {
        if (cache.TryGetValue(englishSourceText, out var cached))
            return cached;

        byArea ??= BuildIndex();
        var area = AreaMatcher.FindFirstArea(englishSourceText, byArea.Keys);
        return cache[englishSourceText] = area == null ? null : byArea[area];
    }

    private static Dictionary<string, Destination> BuildIndex()
    {
        var result = new Dictionary<string, Destination>(StringComparer.OrdinalIgnoreCase);
        // TerritoryType は言語を持たないシートで、そこから参照を辿るとクライアント言語になる。
        // 英語名は PlaceName シートを直接引く。
        var englishNames = Plugin.DataManager.GetExcelSheet<PlaceName>(ClientLanguage.English);

        foreach (var aetheryte in Plugin.DataManager.GetExcelSheet<Aetheryte>())
        {
            if (!aetheryte.IsAetheryte || aetheryte.RowId <= 1)
                continue;

            var displayName = aetheryte.PlaceName.ValueNullable?.Name.ExtractText();
            if (string.IsNullOrEmpty(displayName))
                continue;

            var destination = new Destination(aetheryte.RowId, displayName);
            var placeName = englishNames.GetRowOrDefault(aetheryte.PlaceName.RowId)?.Name.ExtractText();
            var zoneName = aetheryte.Territory.ValueNullable is { } territory
                ? englishNames.GetRowOrDefault(territory.PlaceName.RowId)?.Name.ExtractText()
                : null;

            if (!string.IsNullOrEmpty(placeName))
                result.TryAdd(placeName, destination);
            if (!string.IsNullOrEmpty(zoneName))
                result.TryAdd(zoneName, destination);
        }

        return result;
    }
}
