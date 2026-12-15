using MsqToGc.Coordinator;
using MsqToGc.Shared;

namespace MsqToGc.Tests;

public class FcTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("MANDRA-D", true)]
    [InlineData("My Free Co. 1", true)]
    [InlineData("", false)]
    [InlineData(" lead", false)]
    [InlineData("trail ", false)]
    [InlineData("two  spaces", false)]
    [InlineData("a__b", false)]
    [InlineData("a _b", false)]
    [InlineData("---", false)]
    [InlineData("日本語", false)]
    [InlineData("12345678901234567890X", false)]
    public void NameRules(string text, bool valid) =>
        Assert.Equal(valid, FcRules.ValidateText(text, FcRules.MaxName, "FC名") == null);

    [Fact]
    public void AbbreviationIsLimitedToFiveCharacters()
    {
        Assert.Null(FcRules.ValidateText("MNDRD", FcRules.MaxAbbreviation, "略称"));
        Assert.NotNull(FcRules.ValidateText("MANDRA", FcRules.MaxAbbreviation, "略称"));
    }

    private static FcSettings Valid() => new()
    {
        FounderId = "f", Name = "MANDRA-D", Abbreviation = "MNDRD", Signers = ["A One", "B Two", "C Three"],
    };

    [Fact]
    public void ValidatesTheWholeSetting()
    {
        Assert.Empty(FcRules.Validate(Valid(), "Mitsuba Tia"));

        var noFounder = Valid(); noFounder.FounderId = "";
        Assert.Contains(FcRules.Validate(noFounder, null), e => e.Contains("設立者"));

        var duplicate = Valid(); duplicate.Signers = ["A One", "a  one", "C Three"];
        Assert.Contains(FcRules.Validate(duplicate, "Mitsuba Tia"), e => e.Contains("同じ名前"));

        var self = Valid(); self.Signers = ["Mitsuba Tia", "B Two", "C Three"];
        Assert.Contains(FcRules.Validate(self, "Mitsuba Tia"), e => e.Contains("設立者自身"));

        var missing = Valid(); missing.Signers = ["A One", "", ""];
        Assert.Contains(FcRules.Validate(missing, "Mitsuba Tia"), e => e.Contains("3人分"));
    }

    [Fact]
    public void OnlyTheOtherWindowsLearnTheFounderName()
    {
        var s = new Scheduler(new Rules { GapEnabled = false, ProximityEnabled = false }, [], null, new FcSettings { FounderId = "f" });
        var founder = s.OnReport(new StatusReport { Id = "f", Name = "Mitsuba Tia" }, T0);
        var signer = s.OnReport(new StatusReport { Id = "s", Name = "Tiphane Larsonient" }, T0);
        Assert.Null(founder.FcFounder);
        Assert.Equal("Mitsuba Tia", signer.FcFounder);
    }

    [Fact]
    public void ViewShowsWhichSignersAreConnected()
    {
        var fc = Valid(); fc.Signers = ["Tiphane Larsonient", "Nobody Here", "C Three"];
        var s = new Scheduler(new Rules(), [], null, fc);
        s.OnReport(new StatusReport { Id = "f", Name = "Mitsuba Tia" }, T0);
        s.OnReport(new StatusReport { Id = "s", Name = "tiphane larsonient", State = RunState.Idle }, T0);
        var view = s.View(T0).Fc;
        Assert.True(view.Signers[0].Online);
        Assert.False(view.Signers[1].Online);
        Assert.Equal("Mitsuba Tia", view.FounderName);
    }

    [Fact]
    public void FcSettingsAreNormalized()
    {
        var s = new Scheduler(new Rules(), []);
        s.SetFc(new FcSettings { Name = " X ", Signers = [" a "] });
        Assert.Equal("X", s.Fc.Name);
        Assert.Equal(["a", "", ""], s.Fc.Signers);
    }
}
