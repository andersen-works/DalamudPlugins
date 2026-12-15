using MsqToGc.Shared;

namespace MsqToGc.Tests;

public class SellTests
{
    private sealed class Shop : IShop
    {
        public List<SellItem> Items { get; } = [new(0, 0, 10, 1, "斧"), new(0, 1, 20, 5, "魚")];
        public HashSet<uint> Unsellable { get; } = [];
        public HashSet<uint> NoResponse { get; } = [];
        public bool InVendorTerritory { get; set; } = true;
        public bool NearVendor { get; set; }
        public bool Walking { get; private set; }
        public void WalkToVendor() { Walking = true; NearVendor = true; }
        public void StopWalking() => Walking = false;
        public bool ShopOpen { get; set; }
        public void TalkToVendor() => ShopOpen = true;
        public void CloseShop() => ShopOpen = false;
        public IReadOnlyList<SellItem> Sellable() => Items.ToList();
        public void OpenItemMenu(SellItem item) { }
        public SellMenu ChooseSell(SellItem item)
        {
            if (Unsellable.Contains(item.ItemId)) return SellMenu.NotSellable;
            if (!NoResponse.Contains(item.ItemId))
            {
                Items.Remove(item);
                Gil += 100;
            }
            return SellMenu.Chosen;
        }
        public void ConfirmSale() { }
        public long Gil { get; private set; }
    }

    private sealed class Actions(Shop shop) : IRunnerActions
    {
        public List<string> Events { get; } = [];
        public bool StartQuest(int questId, bool single) => true;
        public void StopQuesting() { }
        public void StopDutyRunner() { }
        public void ReloadNavmesh() { }
        public void StartLeveling() { }
        public void EndLeveling() { }
        public void Emit(string kind, string text) => Events.Add(kind + " " + text);
        public IShop? Shop => shop;
    }

    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static GameSnapshot Snap => new()
    {
        Level = 20, Total = 41, NextQuestId = 681, NextQuestLevel = 20, NextQuestAccepted = true, Questing = true,
    };

    private static GameSnapshot Done => Snap with { TargetComplete = true, Questing = false };

    private static (RunnerMachine, Actions, Shop) Started(bool sell = true)
    {
        var shop = new Shop();
        var actions = new Actions(shop);
        var machine = new RunnerMachine(actions, new RunnerOptions { SellOnComplete = sell });
        machine.RequestStart();
        machine.CompletePreCheck([], T0);
        return (machine, actions, shop);
    }

    private static void Run(RunnerMachine m, int from = 10, int to = 200)
    {
        for (var t = from; t < to && m.State == RunState.Selling; t++) m.Tick(Done, Policy.Standalone, T0.AddSeconds(t));
    }

    [Fact]
    public void SellsEverythingAfterFinishingTheQuests()
    {
        var (m, a, shop) = Started();
        m.Tick(Snap, Policy.Standalone, T0.AddSeconds(1));
        m.Tick(Done, Policy.Standalone, T0.AddSeconds(2));
        Assert.Equal(RunState.Selling, m.State);

        Run(m);
        Assert.Equal(RunState.Completed, m.State);
        Assert.Empty(shop.Items);
        Assert.False(shop.ShopOpen);
        Assert.Equal(2, a.Events.Count(e => e.StartsWith("sell 売却: ")));
    }

    [Fact]
    public void DoesNotSellWhenAlreadyCompleteAtStart()
    {
        var (m, _, shop) = Started();
        m.Tick(Done, Policy.Standalone, T0.AddSeconds(1));
        Assert.Equal(RunState.Completed, m.State);
        Assert.Equal(2, shop.Items.Count);
    }

    [Fact]
    public void DoesNotSellWhenTurnedOff()
    {
        var (m, _, shop) = Started(sell: false);
        m.Tick(Snap, Policy.Standalone, T0.AddSeconds(1));
        m.Tick(Done, Policy.Standalone, T0.AddSeconds(2));
        Assert.Equal(RunState.Completed, m.State);
        Assert.Equal(2, shop.Items.Count);
    }

    [Fact]
    public void LeavesItemsThatCannotBeSold()
    {
        var (m, a, shop) = Started();
        shop.Unsellable.Add(10);
        shop.NoResponse.Add(20);
        m.Tick(Snap, Policy.Standalone, T0.AddSeconds(1));
        m.Tick(Done, Policy.Standalone, T0.AddSeconds(2));
        Run(m);
        Assert.Equal(RunState.Completed, m.State);
        Assert.Equal(2, shop.Items.Count);
        Assert.Equal(2, a.Events.Count(e => e.StartsWith("warning ")));
    }

    [Fact]
    public void FailsOutsideTheVendorArea()
    {
        var (m, _, shop) = Started();
        shop.InVendorTerritory = false;
        m.Tick(Snap, Policy.Standalone, T0.AddSeconds(1));
        m.Tick(Done, Policy.Standalone, T0.AddSeconds(2));
        Run(m);
        Assert.Equal(RunState.Failed, m.State);
        Assert.Contains("上甲板層", m.LastError);
    }

    [Fact]
    public void PauseStaysPausedAndResumeContinuesSelling()
    {
        var (m, _, shop) = Started();
        m.Tick(Snap, Policy.Standalone, T0.AddSeconds(1));
        m.Tick(Done, Policy.Standalone, T0.AddSeconds(2));
        m.Pause();
        m.Tick(Done, Policy.Standalone, T0.AddSeconds(3));
        Assert.Equal(RunState.Paused, m.State);

        m.Resume(T0.AddSeconds(4));
        Run(m);
        Assert.Equal(RunState.Completed, m.State);
        Assert.Empty(shop.Items);
    }

    [Fact]
    public void StopEndsTheSale()
    {
        var (m, _, shop) = Started();
        m.Tick(Snap, Policy.Standalone, T0.AddSeconds(1));
        m.Tick(Done, Policy.Standalone, T0.AddSeconds(2));
        m.Stop(T0.AddSeconds(3));
        m.Tick(Done, Policy.Standalone, T0.AddSeconds(4));
        Assert.Equal(RunState.Idle, m.State);
        Assert.Equal(2, shop.Items.Count);
    }

    [Fact]
    public void ManualSaleNeedsTheTargetQuest()
    {
        var shop = new Shop();
        var m = new RunnerMachine(new Actions(shop), new RunnerOptions());
        Assert.NotNull(m.RequestSell(Snap, T0));
        Assert.Equal(RunState.Idle, m.State);

        Assert.Null(m.RequestSell(Done, T0));
        Run(m);
        Assert.Equal(RunState.Completed, m.State);
        Assert.Empty(shop.Items);
    }
}
