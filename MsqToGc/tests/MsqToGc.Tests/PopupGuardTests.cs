using MsqToGc.Shared;
using Xunit;

namespace MsqToGc.Tests;

public class PopupGuardTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch;
    private static readonly DateTimeOffset Later = T0 + PopupGuard.Delay;

    private static PopupGuard Guard() => new(
        [PopupGuard.Pattern(["「エールポート」へ移動しますか？"])!],
        PopupGuard.Pattern([null, "ギルで購入します。よろしいですか？"]));

    private static PopupAction After(string prompt, bool purchasing)
    {
        var guard = Guard();
        Assert.Equal(PopupAction.None, guard.Update(prompt, purchasing, T0));
        return guard.Update(prompt, purchasing, Later);
    }

    [Fact]
    public void AcceptsTravelIgnoringLineBreaks() =>
        Assert.Equal(PopupAction.Accept, After("「エールポート」へ\n移動しますか？", false));

    [Fact]
    public void AcceptsPurchaseOnlyDuringPurchaseStep()
    {
        Assert.Equal(PopupAction.Accept, After("ブロンズソードを100ギルで購入します。よろしいですか？", true));
        Assert.Equal(PopupAction.Report, After("ブロンズソードを100ギルで購入します。よろしいですか？", false));
    }

    [Fact]
    public void ReportsUnknownPromptOnce()
    {
        Assert.Equal(PopupAction.Report, After("アイテムを破棄しますか？", true));
        var guard = Guard();
        guard.Update("？", false, T0);
        guard.Update("？", false, Later);
        Assert.Equal(PopupAction.None, guard.Update("？", false, Later + PopupGuard.Delay));
    }

    [Fact]
    public void RestartsWaitAfterPopupCloses()
    {
        var guard = Guard();
        guard.Update("「エールポート」へ移動しますか？", false, T0);
        guard.Update(null, false, T0);
        Assert.Equal(PopupAction.None, guard.Update("「エールポート」へ移動しますか？", false, Later));
    }

    private const string Request = "Mitsuba Tiaのカンパニー結成書に署名します。\nよろしいですか？";

    [Fact]
    public void SignsOnlyForTheRegisteredFounder()
    {
        var guard = Guard();
        guard.Update(Request, false, T0, "Mitsuba Tia");
        Assert.Equal(PopupAction.Accept, guard.Update(Request, false, Later, "mitsuba  tia"));

        var other = Guard();
        other.Update(Request, false, T0, "Someone Else");
        Assert.Equal(PopupAction.Report, other.Update(Request, false, Later, "Someone Else"));

        var none = Guard();
        none.Update(Request, false, T0);
        Assert.Equal(PopupAction.Report, none.Update(Request, false, Later));
    }

    [Fact]
    public void SignatureWorksWhileNotRunningButOthersDoNot()
    {
        var guard = Guard();
        guard.Update(Request, false, T0, "Mitsuba Tia", standard: false);
        Assert.Equal(PopupAction.Accept, guard.Update(Request, false, Later, "Mitsuba Tia", standard: false));

        var travel = Guard();
        travel.Update("「エールポート」へ移動しますか？", false, T0, null, standard: false);
        Assert.Equal(PopupAction.None, travel.Update("「エールポート」へ移動しますか？", false, Later, null, standard: false));
    }

    [Fact]
    public void RejectsWildcardOnlyPattern() => Assert.Null(PopupGuard.Pattern([null, " "]));
}
