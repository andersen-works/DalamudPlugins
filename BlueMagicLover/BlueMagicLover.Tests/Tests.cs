using BlueMagicLover.Combat;
using BlueMagicLover.Data;
using Xunit;

namespace BlueMagicLover.Tests;

public class SpellDataTests
{
    [Theory]
    [InlineData("(Last Boss) Gobmachine G-VI", "Gobmachine G-VI")]
    [InlineData("Lvl. 50 Magitek Vanguard H-2", "Magitek Vanguard H-2")]
    [InlineData("Lvl. 13. Killer Wespe", "Killer Wespe")]
    [InlineData("Lvl 12-17 Treant Sapling", "Treant Sapling")]
    [InlineData("Lvl. 29  Sandstone Golem", "Sandstone Golem")]
    [InlineData("Attic Bat (Trash before 1st Boss)", "Attic Bat")]
    public void EnemyNameIsExtracted(string info, string expected) =>
        Assert.Equal([expected], SpellData.EnemyNames(info));

    [Fact]
    public void MultipleEnemiesAreSplit()
    {
        Assert.Equal(["Dantalion", "Phantom Knight"], SpellData.EnemyNames("(Trash) Dantalion and (Trash) Phantom Knight"));
        Assert.Equal(["Goblin Fisher", "Goblin Gambler"], SpellData.EnemyNames("Lvl. 5-7 Goblin Fisher & Goblin Gambler"));
        Assert.Empty(SpellData.EnemyNames(string.Empty));
    }

    [Theory]
    [InlineData(99, 142u, 4u, 10u, SourceKind.Duty)]
    [InlineData(13, 1063u, 2u, 3u, SourceKind.Duty)]
    [InlineData(2, 147u, 0u, 1u, SourceKind.Field)]
    [InlineData(2, 240u, 0u, 9u, SourceKind.Manual)] // フィールドではない地域
    [InlineData(101, 147u, 0u, 1u, SourceKind.Manual)] // FATE
    [InlineData(102, 816u, 0u, 1u, SourceKind.Manual)] // モブハント
    [InlineData(99, 796u, 27u, 45u, SourceKind.Manual)] // 仮面闘技場
    [InlineData(3, 0u, 0u, 0u, SourceKind.Manual)] // トーテム
    public void SourcesAreClassified(int type, uint territory, uint contentType, uint use, SourceKind expected) =>
        Assert.Equal(expected, SpellData.Classify(type, territory, contentType, use));

    [Fact]
    public void JsonIsParsedAndDuplicatesRemoved()
    {
        const string source = """{"Info":"(1st Boss) ADS","AcquiringTips":"","Type":99,"TerritoryTypeID":241,"xCoord":0.0,"yCoord":0.0}""";
        var spells = SpellData.Parse("{\"6\":{\"Name\":\"High Voltage\",\"Sources\":[" + source + "," + source + "]}}");

        var parsed = Assert.Single(spells[6]);
        Assert.Equal(241u, parsed.Territory);
        Assert.Equal("(1st Boss) ADS", parsed.Info);
    }

    [Fact]
    public void NewestDataFileIsChosen()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            foreach (var version in new[] { "3.9.0.0", "3.10.0.0" })
            {
                var dir = Directory.CreateDirectory(Path.Combine(root, "installedPlugins", "BlueMageHelper", version));
                File.WriteAllText(Path.Combine(dir.FullName, "spells.json"), "{}");
            }

            Assert.Contains("3.10.0.0", SpellData.FindDataFile(root));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void BundledOverridesAreValid()
    {
        var overrides = Overrides.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "overrides.json")));
        Assert.Equal(50, overrides[5].HoldAtHpPercent);
        Assert.True(overrides[21].SelfDestructs);
    }

    [Fact]
    public void MapCoordinatesRoundTrip()
    {
        var world = MapMath.ToWorld(16f, 100, 0);
        Assert.Equal(16f, MapMath.ToMap(world, 100, 0), 3);
        // 等倍マップの中央はおよそ 21.5
        Assert.Equal(0f, MapMath.ToWorld(21.5f, 100, 0), 3);
    }
}

public class LearnTrackerTests
{
    private static readonly DateTime Start = new(2026, 1, 1);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(90);
    private readonly LearnTracker tracker = new();

    private Decision Decide(IReadOnlyList<Wanted> wanted, double hp = 100, bool engaged = true, int seconds = 0) =>
        tracker.Decide(1, wanted, hp, engaged, Start.AddSeconds(seconds), Timeout);

    [Fact]
    public void AttacksWhenNothingIsWanted() => Assert.Equal(Decision.Attack, Decide([]));

    [Fact]
    public void PullsThenHoldsUntilSeen()
    {
        Wanted[] wanted = [new(1)];
        Assert.Equal(Decision.Pull, Decide(wanted, engaged: false));
        Assert.Equal(Decision.Hold, Decide(wanted));
        tracker.MarkSeen(1, 1);
        Assert.Equal(Decision.Attack, Decide(wanted));
    }

    [Fact]
    public void HoldsUntilEverySpellIsSeen()
    {
        Wanted[] wanted = [new(33), new(34)];
        tracker.MarkSeen(1, 33);
        Assert.Equal(Decision.Hold, Decide(wanted));
        tracker.MarkSeen(1, 34);
        Assert.Equal(Decision.Attack, Decide(wanted));
    }

    [Fact]
    public void SeenIsTrackedPerEnemy()
    {
        tracker.MarkSeen(2, 1);
        Assert.Equal(Decision.Hold, Decide([new(1)]));
    }

    [Fact]
    public void GivesUpAfterTimeout()
    {
        Wanted[] wanted = [new(1)];
        Assert.Equal(Decision.Hold, Decide(wanted));
        Assert.Equal(Decision.Hold, Decide(wanted, seconds: 89));
        Assert.Equal(Decision.Attack, Decide(wanted, seconds: 90));
        Assert.True(tracker.GaveUp(1));
    }

    [Fact]
    public void DamagesDownToThresholdBeforeHolding()
    {
        Wanted[] wanted = [new(5, HoldAtHpPercent: 50)];
        Assert.Equal(Decision.Attack, Decide(wanted, hp: 80));
        Assert.Equal(Decision.Hold, Decide(wanted, hp: 50));
    }

    [Fact]
    public void NeverAttacksAfterSelfDestructIsSeen()
    {
        Wanted[] wanted = [new(21, SelfDestructs: true)];
        tracker.MarkSeen(1, 21);
        Assert.Equal(Decision.Hold, Decide(wanted));
    }
}
