using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BlueMagicLover.Data;

/// <summary>spells.json の入手元1件。</summary>
public sealed record SpellSource(string Info, string Tips, int Type, uint Territory, float X, float Y);

public enum SourceKind
{
    /// <summary>ダンジョン・討滅戦・レイド。</summary>
    Duty,

    /// <summary>フィールドの通常の敵。</summary>
    Field,

    /// <summary>FATE、モブハント、トーテム、クエスト、仮面闘技場など。</summary>
    Manual,
}

/// <summary>BlueMageHelper の spells.json を読むための、ゲームに依存しない処理。</summary>
public static class SpellData
{
    private const int TypeFieldMob = 2;
    private const int TypeTotemOrQuest = 3;

    // 100・101 は FATE、102 はモブハント
    private const int FirstManualType = 100;

    private const uint ContentDungeon = 2;
    private const uint ContentTrial = 4;
    private const uint ContentRaid = 5;
    private const uint UseOpenWorld = 1;

    public static Dictionary<int, List<SpellSource>> Parse(string json)
    {
        var result = new Dictionary<int, List<SpellSource>>();
        using var document = JsonDocument.Parse(json);
        foreach (var spell in document.RootElement.EnumerateObject())
        {
            if (!int.TryParse(spell.Name, out var number) || !spell.Value.TryGetProperty("Sources", out var sources))
                continue;

            result[number] = sources.EnumerateArray()
                .Select(s => new SpellSource(
                    Text(s, "Info"),
                    Text(s, "AcquiringTips"),
                    (int)Number(s, "Type"),
                    (uint)Number(s, "TerritoryTypeID"),
                    (float)Number(s, "xCoord"),
                    (float)Number(s, "yCoord")))
                .Distinct()
                .ToList();
        }

        return result;
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;

    private static double Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;

    /// <summary>
    /// "(Last Boss) Gobmachine G-VI" や "Lvl. 12-17 Treant Sapling" のような説明から敵名を取り出します。
    /// 複数の敵がまとめて書かれている場合は分割します。
    /// </summary>
    public static List<string> EnemyNames(string info)
    {
        var text = Regex.Replace(info, @"\([^)]*\)", " ");
        return Regex.Split(text, @"\s+&\s+|\s+and\s+")
            .Select(part => Regex.Replace(part.Trim(), @"^Lvl?\.?\s*\d+(\s*-\s*\d+)?\.?\s*", string.Empty, RegexOptions.IgnoreCase))
            .Select(part => Regex.Replace(part, @"\s+", " ").Trim())
            .Where(part => part.Length > 0)
            .ToList();
    }

    public static SourceKind Classify(int type, uint territory, uint contentType, uint intendedUse)
    {
        if (territory == 0 || type == TypeTotemOrQuest || type >= FirstManualType)
            return SourceKind.Manual;
        if (contentType is ContentDungeon or ContentTrial or ContentRaid)
            return SourceKind.Duty;
        return type == TypeFieldMob && intendedUse == UseOpenWorld ? SourceKind.Field : SourceKind.Manual;
    }

    /// <summary>AutoDuty の DutyMode 名。</summary>
    public static string DutyMode(uint contentType) => contentType switch
    {
        ContentTrial => "Trial",
        ContentRaid => "Raid",
        _ => "Regular",
    };

    /// <summary>XIVLauncher に導入されている BlueMageHelper のうち、一番新しい版の spells.json。</summary>
    public static string? FindDataFile(string launcherDirectory)
    {
        var root = Path.Combine(launcherDirectory, "installedPlugins", "BlueMageHelper");
        if (!Directory.Exists(root))
            return null;

        return Directory.GetDirectories(root)
            .OrderByDescending(d => Version.TryParse(Path.GetFileName(d), out var v) ? v : new Version(0, 0))
            .Select(d => Path.Combine(d, "spells.json"))
            .FirstOrDefault(File.Exists);
    }
}
