using Lumina.Excel.Sheets;

namespace GetMount.Data;

/// <summary>交換ショップのデータから、アイテムを受け取るのに必要な通貨を逆引きする。</summary>
public sealed class ShopCostResolver
{
    // これより小さいIDはトームストーン等の仮番号で、実際のアイテムを指さない
    private const uint FirstRealCostItemId = 20;

    private Dictionary<uint, List<ExchangeOption>>? index;

    public IReadOnlyList<ExchangeOption> OptionsFor(uint itemId)
    {
        index ??= BuildIndex();
        return index.TryGetValue(itemId, out var options) ? options : [];
    }

    private static Dictionary<uint, List<ExchangeOption>> BuildIndex()
    {
        var result = new Dictionary<uint, List<ExchangeOption>>();
        var seen = new HashSet<string>();
        var items = Plugin.DataManager.GetExcelSheet<Item>();

        foreach (var shop in Plugin.DataManager.GetExcelSheet<SpecialShop>())
        {
            foreach (var entry in shop.Item)
            {
                var costs = new List<CurrencyCost>();
                var valid = true;
                foreach (var cost in entry.ItemCosts)
                {
                    var id = cost.ItemCost.RowId;
                    if (id == 0 || cost.CurrencyCost == 0)
                        continue;

                    if (id < FirstRealCostItemId || !items.TryGetRow(id, out var item))
                    {
                        valid = false;
                        break;
                    }

                    costs.Add(new CurrencyCost(id, item.Name.ExtractText(), (int)cost.CurrencyCost));
                }

                if (!valid || costs.Count == 0)
                    continue;

                foreach (var receive in entry.ReceiveItems)
                {
                    var received = receive.Item.RowId;
                    if (received == 0)
                        continue;

                    var key = $"{received}|{string.Join(',', costs.Select(c => $"{c.ItemId}x{c.Count}"))}";
                    if (!seen.Add(key))
                        continue;

                    if (!result.TryGetValue(received, out var list))
                        result[received] = list = [];
                    list.Add(new ExchangeOption(costs));
                }
            }
        }

        return result;
    }
}
