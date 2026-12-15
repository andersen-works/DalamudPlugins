namespace GetMount.Data;

/// <summary>入手経路。<see cref="Type"/> と <see cref="TextEn"/> は英語版の値(分類と照合に使う)。</summary>
public sealed record MountSource(string Type, string Text, string TextEn, string? RelatedType, uint? RelatedId);

public sealed record MountEntry(uint Id, string Name, uint? ItemId, IReadOnlyList<MountSource> Sources)
{
    public bool HasSourceType(string type) => Sources.Any(s => s.Type == type);
}

public static class SourceTypes
{
    public const string Trial = "Trial";
    public const string AlliedSociety = "Allied Society";
    public const string Fate = "FATE";
    public const string Hunts = "Hunts";
}

public sealed record CurrencyCost(uint ItemId, string Name, int Count);

/// <summary>交換方法1通り分のコスト。</summary>
public sealed record ExchangeOption(IReadOnlyList<CurrencyCost> Costs)
{
    public bool IsAffordable(Func<uint, int> countOf) => Costs.All(c => countOf(c.ItemId) >= c.Count);
}
