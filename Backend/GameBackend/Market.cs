/// <summary>What the bag's stacks fetch today. SeasonPercent is 0 for goods whose price never moves.</summary>
/// <param name="Price">For one of them.</param>
/// <param name="StackPrice">For each when the whole stack is sold at once.</param>
/// <param name="SupplyDrop">Percent the price is down because the farmer sold much of it lately.</param>
public sealed record BagPrice(int Slot, int Price, int StackPrice, int SeasonPercent, double SupplyDrop);

/// <summary>
/// Prices of what the farm grows and its animals give: a little more out of season, and less the more of one thing a
/// farmer has sold lately, coming back night by night. Each farmer has a market of their own, as each lives in a season of
/// their own. The numbers are in balance.json ("market").
/// </summary>
internal static class Market
{
    private static MarketBalance Rules => Balance.Table.Market;

    /// <summary>The percent taken off after <paramref name="sold"/> gold's worth.</summary>
    internal static double Drop(double sold) =>
        Math.Clamp((sold - Rules.FreeGold) / Rules.GoldPerPercent, 0, Rules.LargestDropPercent);

    /// <summary>
    /// The mean percent taken off a sale: each piece sells a little lower than the one before, so one big sale and many
    /// small ones come to the same.
    /// </summary>
    internal static double MeanDrop(double sold, double worth) =>
        worth <= 0 ? Drop(sold) : Math.Max(0, (Area(sold + worth) - Area(sold)) / worth);

    private static double Area(double sold)
    {
        double over = Math.Max(0, sold - Rules.FreeGold), steep = Rules.GoldPerPercent * Rules.LargestDropPercent;
        double sloping = Math.Min(over, steep);
        return sloping * sloping / (2.0 * Rules.GoldPerPercent) + (over - sloping) * Rules.LargestDropPercent;
    }

    internal static double Percent(int seasonPercent, double drop) =>
        Math.Clamp(seasonPercent * (100 - drop) / 100, Rules.MinPercent, Rules.MaxPercent);

    /// <summary>What is left of the goods sold after a night (0: forgotten).</summary>
    internal static double AfterNight(double sold)
    {
        // Past the largest drop more goods change nothing, so they do not delay the recovery either.
        double most = Rules.FreeGold + (double)Rules.GoldPerPercent * Rules.LargestDropPercent;
        double left = Math.Min(sold, most) * (100 - Rules.RecoveryPercentPerDay) / 100;
        return left < 1 ? 0 : left;
    }
}

public static partial class GameStateEndpoints
{
    private static readonly Lazy<HashSet<int>> RanchProduce = new(() => RanchStock.Value.Animals
        .SelectMany(animal => new[] { animal.Produce, animal.Deluxe, animal.AltProduce, animal.AltDeluxe })
        .Where(id => id != null).Select(id => ShippingRules.IndexOf(id!)).Where(index => index >= 0).ToHashSet());

    /// <summary>The good's index and today's season percent, or null when its price never moves (fish, ores, made goods).</summary>
    private static (int Index, int SeasonPercent)? MarketGood(StateDocument doc, string itemId)
    {
        int index = ShippingRules.IndexOf(itemId);
        // "object_348#object_258" is wine, not grapes.
        if (index < 0 || itemId.Contains('#') || !GameObjectData.TryGet(index, out var info)) return null;
        var rules = Balance.Table.Market;
        string season = new DailyEvents.FarmDate(doc.GameDay).Season;
        if (RanchProduce.Value.Contains(index)) return (index, season == "winter" ? rules.AnimalWinterPercent : 100);
        string[]? seasons = CropSeasons(RecipeIngredients.BaseId(itemId));
        if (seasons == null && info.Category is not (-75 or -79 or -80)) return null;
        return (index, seasons is { Length: > 0 } && !seasons.Contains(season) ? rules.OutOfSeasonPercent : 100);
    }

    /// <summary>The unquality'd worth the market counts goods in, so stars and professions do not fill it sooner.</summary>
    private static double MarketWorth(int index, int amount) =>
        GameObjectData.TryGet(index, out var info) ? (double)Math.Max(0, info.Price) * amount : 0;

    /// <summary>What each of <paramref name="amount"/> sold together brings today.</summary>
    private static int MarketPrice(StateDocument doc, ItemDefinition item, int amount, IItemCatalog catalog)
    {
        int price = SalePrice(doc, item, catalog);
        if (price <= 0 || MarketGood(doc, item.Id) is not { } good) return price;
        double drop = Market.MeanDrop(doc.Progress.MarketSold.GetValueOrDefault(good.Index), MarketWorth(good.Index, amount));
        return Math.Max(1, (int)(price * Market.Percent(good.SeasonPercent, drop) / 100 + 1e-6));
    }

    /// <summary>Counts goods sold, or taken back with a negative amount.</summary>
    private static void CountMarketSale(StateDocument doc, string itemId, int amount)
    {
        if (MarketGood(doc, itemId) is not { } good) return;
        double sold = doc.Progress.MarketSold.GetValueOrDefault(good.Index) + MarketWorth(good.Index, amount);
        if (sold > 0) doc.Progress.MarketSold[good.Index] = sold;
        else doc.Progress.MarketSold.Remove(good.Index);
    }

    private static void MarketNight(StateDocument doc)
    {
        foreach (var (index, sold) in doc.Progress.MarketSold.ToArray())
        {
            double left = Market.AfterNight(sold);
            if (left > 0) doc.Progress.MarketSold[index] = left;
            else doc.Progress.MarketSold.Remove(index);
        }
    }

    private static BagPrice[] BagPrices(StateDocument doc, IItemCatalog catalog) => doc.Inventory
        .Select(stack => !catalog.TryGet(stack.ItemId, out var item) || !item.CanShip ? null
            : MarketGood(doc, stack.ItemId) is { } good
                ? new BagPrice(stack.Slot, MarketPrice(doc, item, 1, catalog), MarketPrice(doc, item, stack.Amount, catalog),
                    good.SeasonPercent, Math.Round(Market.Drop(doc.Progress.MarketSold.GetValueOrDefault(good.Index)), 1))
                : new BagPrice(stack.Slot, SalePrice(doc, item, catalog), SalePrice(doc, item, catalog), 0, 0))
        .OfType<BagPrice>().ToArray();
}
