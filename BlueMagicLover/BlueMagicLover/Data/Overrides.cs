using System.Collections.Generic;
using System.Text.Json;

namespace BlueMagicLover.Data;

/// <summary>魔法ごとの特別な攻略条件（overrides.json）。</summary>
public sealed class SpellOverride
{
    /// <summary>敵のHPがこの割合以下にならないと技を使わない。</summary>
    public int? HoldAtHpPercent { get; set; }

    /// <summary>技を使うと敵が自滅するので、こちらからは倒さない。</summary>
    public bool SelfDestructs { get; set; }

    /// <summary>敵側の技の名前（英語）が青魔法と違う場合の追加指定。</summary>
    public string[] ActionNames { get; set; } = [];

    /// <summary>敵側の技の Action 行ID。</summary>
    public uint[] ActionIds { get; set; } = [];

    /// <summary>spells.json の敵名が誤っている場合の追加指定（英語）。</summary>
    public string[] EnemyNames { get; set; } = [];
}

public static class Overrides
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    public static Dictionary<int, SpellOverride> Parse(string json) =>
        JsonSerializer.Deserialize<Dictionary<int, SpellOverride>>(json, Options) ?? [];
}
