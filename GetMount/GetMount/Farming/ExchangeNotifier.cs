using GetMount.Data;
using GetMount.Game;

namespace GetMount.Farming;

/// <summary>お気に入りの未所持マウントが交換できるようになったら知らせる。</summary>
public sealed class ExchangeNotifier
{
    private readonly MountCatalog catalog;
    private readonly ShopCostResolver shops;
    private readonly Configuration config;
    private readonly HashSet<uint> affordable = [];

    public ExchangeNotifier(MountCatalog catalog, ShopCostResolver shops, Configuration config)
    {
        this.catalog = catalog;
        this.shops = shops;
        this.config = config;
    }

    public void Reset() => affordable.Clear();

    public void Update()
    {
        foreach (var mount in catalog.Mounts)
        {
            if (!config.Favorites.Contains(mount.Id) || mount.ItemId is not { } itemId)
                continue;

            var canExchange = !GameState.IsMountOwned(mount.Id)
                              && GameState.ItemCount(itemId) == 0
                              && shops.OptionsFor(itemId).Any(o => o.IsAffordable(GameState.ItemCount));

            if (!canExchange)
                affordable.Remove(mount.Id);
            else if (affordable.Add(mount.Id))
                Plugin.Notify($"{mount.Name} と交換できます");
        }
    }
}
