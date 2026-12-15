namespace MsqToGc.Shared;

/// <summary>持ち物の中の、NPCに売れる1枠。</summary>
public sealed record SellItem(int Container, int Slot, uint ItemId, int Quantity, string Name);

public enum SellMenu { NotReady, Chosen, NotSellable }

/// <summary>NPC売却に必要なゲーム操作。マーケットボード・リテイナー・トレードは扱わない。</summary>
public interface IShop
{
    bool InVendorTerritory { get; }
    bool NearVendor { get; }
    bool Walking { get; }
    void WalkToVendor();
    void StopWalking();
    bool ShopOpen { get; }
    void TalkToVendor();
    void CloseShop();
    /// <summary>持ち物（かばん）のうち売ってよいもの。装備中・アーマリー・ギアセット登録品は含まない。</summary>
    IReadOnlyList<SellItem> Sellable();
    void OpenItemMenu(SellItem item);
    /// <summary>開いたメニューの「売却する」を選ぶ。</summary>
    SellMenu ChooseSell(SellItem item);
    /// <summary>売却の確認が出ていれば「はい」と答える。</summary>
    void ConfirmSale();
    long Gil { get; }
}

public sealed record SellResult(bool Done, string? Error = null);

/// <summary>売り先まで歩き、店を開き、持ち物を1枠ずつ売る。</summary>
public sealed class SellRoutine(IShop shop, Action<string, string> emit)
{
    private static readonly TimeSpan WalkTimeout = TimeSpan.FromSeconds(180);
    private static readonly TimeSpan WalkRetry = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan TalkRetry = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan SaleTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(700);
    private const int MaxTalks = 5;
    private const int MaxTries = 3;

    private readonly HashSet<(int, int, uint)> skipped = [];
    private DateTimeOffset? walkingSince;
    private DateTimeOffset nextAction;
    private int talks;
    private bool opened;
    private SellItem? current;
    private DateTimeOffset currentSince;
    private bool chosen;
    private int tries;
    private long gilBefore;
    private long earned;

    public int Sold { get; private set; }

    /// <summary>途中でやめる。</summary>
    public void Interrupt()
    {
        shop.StopWalking();
        if (shop.ShopOpen) shop.CloseShop();
    }

    public SellResult Tick(DateTimeOffset now)
    {
        if (current != null) return TickSale(now);
        if (now < nextAction) return new(false);

        if (!shop.ShopOpen)
        {
            if (opened) return new(false, "売却の途中で店の画面が閉じました");
            return Approach(now);
        }
        opened = true;

        var next = shop.Sellable().FirstOrDefault(i => !skipped.Contains(Key(i)));
        if (next == null)
        {
            shop.CloseShop();
            var left = skipped.Count > 0 ? $"。売れなかったもの {skipped.Count} 件" : "";
            emit("sell", $"売却が終わりました: {Sold} 件、{earned:N0} ギル（所持 {shop.Gil:N0} ギル）{left}");
            return new(true);
        }
        current = next;
        tries = 0;
        gilBefore = shop.Gil;
        OpenMenu(now);
        return new(false);
    }

    private SellResult Approach(DateTimeOffset now)
    {
        if (!shop.InVendorTerritory)
            return new(false, "売り先は リムサ・ロミンサ：上甲板層 です。移動してから /msqgc sell を実行してください");

        walkingSince ??= now;
        if (!shop.NearVendor)
        {
            if (now - walkingSince > WalkTimeout)
            {
                shop.StopWalking();
                return new(false, "売り先のNPCまで歩けませんでした");
            }
            if (!shop.Walking)
            {
                shop.WalkToVendor();
                nextAction = now + WalkRetry;
            }
            return new(false);
        }

        shop.StopWalking();
        if (talks >= MaxTalks) return new(false, "売り先のNPCの店を開けませんでした");
        talks++;
        shop.TalkToVendor();
        nextAction = now + TalkRetry;
        return new(false);
    }

    private SellResult TickSale(DateTimeOffset now)
    {
        var item = current!;
        if (!shop.Sellable().Any(i => Key(i) == Key(item)))
        {
            var gil = shop.Gil - gilBefore;
            earned += gil;
            Sold++;
            emit("sell", $"売却: {item.Name} ×{item.Quantity}（{gil:N0} ギル）");
            Next(now);
            return new(false);
        }
        if (!shop.ShopOpen) return new(false, "売却の途中で店の画面が閉じました");

        if (!chosen)
        {
            var menu = shop.ChooseSell(item);
            if (menu == SellMenu.NotSellable)
            {
                Skip(item, now);
                return new(false);
            }
            chosen = menu == SellMenu.Chosen;
        }
        else shop.ConfirmSale();

        if (now - currentSince < SaleTimeout) return new(false);
        if (tries >= MaxTries) Skip(item, now);
        else OpenMenu(now);
        return new(false);
    }

    private void OpenMenu(DateTimeOffset now)
    {
        tries++;
        chosen = false;
        currentSince = now;
        shop.OpenItemMenu(current!);
    }

    private void Skip(SellItem item, DateTimeOffset now)
    {
        skipped.Add(Key(item));
        emit("warning", $"売れないので残します: {item.Name} ×{item.Quantity}");
        Next(now);
    }

    private void Next(DateTimeOffset now)
    {
        current = null;
        nextAction = now + Pause;
    }

    private static (int, int, uint) Key(SellItem i) => (i.Container, i.Slot, i.ItemId);
}
