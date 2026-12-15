using GetMount.Data;
using GetMount.Farming;
using Xunit;

namespace GetMount.Tests;

public class FarmRulesTests
{
    private static readonly FarmProgress Fresh = new(
        MountOwned: false, DropItemCount: 0, CurrencyCount: 0, CurrencyTarget: 99, CompletedRuns: 0, MaxRuns: 20);

    [Fact]
    public void ContinuesWhenNothingIsReached()
        => Assert.Equal(FarmStopReason.None, FarmRules.Evaluate(Fresh));

    [Fact]
    public void StopsWhenOwned()
        => Assert.Equal(FarmStopReason.MountOwned, FarmRules.Evaluate(Fresh with { MountOwned = true }));

    [Fact]
    public void StopsWhenDropped()
        => Assert.Equal(FarmStopReason.DropObtained, FarmRules.Evaluate(Fresh with { DropItemCount = 1 }));

    [Fact]
    public void StopsWhenCurrencyReached()
        => Assert.Equal(FarmStopReason.CurrencyReached, FarmRules.Evaluate(Fresh with { CurrencyCount = 99 }));

    [Fact]
    public void IgnoresCurrencyWithoutTarget()
        => Assert.Equal(FarmStopReason.None, FarmRules.Evaluate(Fresh with { CurrencyTarget = 0 }));

    [Fact]
    public void StopsAtRunLimit()
        => Assert.Equal(FarmStopReason.RunLimit, FarmRules.Evaluate(Fresh with { CompletedRuns = 20 }));
}

public class AreaMatcherTests
{
    private static readonly string[] Areas = ["Mor Dhona", "Radz-at-Han", "Ultima Thule", "Old Sharlayan", "The Lochs"];

    [Fact]
    public void PrefersVendorLocationOverFateLocation()
        => Assert.Equal("Radz-at-Han", AreaMatcher.FindFirstArea(
            "Nesvaaz - Radz-at-Han - 12 Chi Bolts (FATE \"Omicron Recall\" - Ultima Thule)", Areas));

    [Fact]
    public void PicksFirstOfSeveralVendors()
        => Assert.Equal("Old Sharlayan", AreaMatcher.FindFirstArea(
            "J'lakshai (Old Sharlayan) / Wilmetta (Radz-at-Han) - 3,200 Sacks Of Nuts", Areas));

    [Fact]
    public void ReturnsNullWhenUnknown()
        => Assert.Null(AreaMatcher.FindFirstArea("The Bowl of Embers (Extreme)", Areas));
}

public class MountDataParserTests
{
    private const string English =
        """{"results":[{"id":28,"name":"Aithon","item_id":7844,"sources":[{"type":"Trial","text":"The Bowl of Embers (Extreme)","related_type":"Instance","related_id":63}]}]}""";

    private const string Japanese =
        """{"results":[{"id":28,"name":"アイトーン","item_id":7844,"sources":[{"type":"Trial","text":"極イフリート討滅戦","related_type":"Instance","related_id":63}]}]}""";

    [Fact]
    public void MergesJapaneseTextWithEnglishType()
    {
        var mount = Assert.Single(MountDataParser.Parse(English, Japanese));
        var source = Assert.Single(mount.Sources);

        Assert.Equal("アイトーン", mount.Name);
        Assert.Equal(7844u, mount.ItemId);
        Assert.Equal(SourceTypes.Trial, source.Type);
        Assert.Equal("極イフリート討滅戦", source.Text);
        Assert.Equal("The Bowl of Embers (Extreme)", source.TextEn);
        Assert.Equal(63u, source.RelatedId);
    }

    [Fact]
    public void FallsBackToEnglishWhenJapaneseIsMissing()
    {
        var mount = Assert.Single(MountDataParser.Parse(English, """{"results":[]}"""));

        Assert.Equal("Aithon", mount.Name);
        Assert.Equal("The Bowl of Embers (Extreme)", mount.Sources[0].Text);
    }
}
