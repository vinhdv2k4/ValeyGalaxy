using System.Text.Json;

/// <summary>
/// Shops whose stock comes from the game's Data/Shops (data-shops.json): the festival booths and
/// Sandy's Oasis. Items carry an optional "DAY_OF_WEEK Monday" condition; other conditions were
/// left out when the file was exported.
/// </summary>
public static class DataShops
{
    private sealed record ShopFile(string Keeper, JsonElement[][] Items);

    private static readonly string[] Weekdays = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

    private static readonly Lazy<Dictionary<string, ShopFile>> Shops = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data-shops.json");
        return File.Exists(path)
            ? JsonSerializer.Deserialize<Dictionary<string, ShopFile>>(File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new()
            : new();
    });

    public const string RecipePrefix = "recipe_";

    // CraftingRecipes.json: output ("big_craftable_108", "object_746") to the recipe's name.
    private static readonly Lazy<Dictionary<string, string>> RecipeNames = new(() =>
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "CraftingRecipes.json");
        if (!File.Exists(path)) return names;
        foreach (var (name, recipe) in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new())
        {
            string[] fields = recipe.Split('/');
            if (fields.Length < 4) continue;
            string output = fields[2].Split(' ')[0];
            names.TryAdd(fields[3] == "true" ? "big_craftable_" + output : ObjectItemIds.ForIndex(output), name);
        }
        return names;
    });

    /// <summary>The crafting recipe a "recipe_" listing teaches, or null.</summary>
    public static string? RecipeName(string listingId) =>
        listingId.StartsWith(RecipePrefix, StringComparison.Ordinal) &&
        RecipeNames.Value.TryGetValue(listingId[RecipePrefix.Length..], out string? name) ? name : null;

    /// <summary>
    /// The shop's stock on <paramref name="gameDay"/>, as catalog items and prices. An entry whose
    /// fourth field is true is the item's recipe (ShopItemData.IsRecipe): listed as "recipe_" + id,
    /// and left out once <paramref name="knowsRecipe"/> says the farmer has learned it.
    /// </summary>
    public static Dictionary<string, int> Stock(string key, int gameDay, IItemCatalog catalog,
        Func<string, bool>? knowsRecipe = null)
    {
        var stock = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!Shops.Value.TryGetValue(key, out var shop)) return stock;
        string today = Weekdays[(Math.Max(1, gameDay) - 1) % 7];
        foreach (var entry in shop.Items)
        {
            if (entry.Length < 2 || entry[0].GetString() is not string qualified) continue;
            string condition = entry.Length > 2 ? entry[2].GetString() ?? "" : "";
            if (condition.StartsWith("DAY_OF_WEEK ", StringComparison.Ordinal) &&
                !condition[12..].Split(' ').Contains(today)) continue;
            string? id = CatalogId(qualified);
            if (id == null || !catalog.TryGet(id, out var item)) continue;
            if (entry.Length > 3 && entry[3].ValueKind == JsonValueKind.True)
            {
                string listing = RecipePrefix + item.Id;
                if (RecipeName(listing) is string recipe && knowsRecipe?.Invoke(recipe) != true && entry[1].GetInt32() > 0)
                    stock[listing] = entry[1].GetInt32();
                continue;
            }
            if (stock.ContainsKey(item.Id)) continue;
            int price = entry[1].GetInt32();
            // -1 means the item's own price: Object.salePrice, twice its value.
            if (price < 0 && GameObjectData.IndexOf(item) is int index && index >= 0 &&
                GameObjectData.TryGet(index, out var info))
                price = info.Price * 2;
            if (price > 0) stock[item.Id] = price;
        }
        return stock;
    }

    /// <summary>"(O)745", "(BC)36", "(F)1684", "(H)39", "(P)0", "(S)1000" to the catalog's ids.</summary>
    public static string? CatalogId(string qualified)
    {
        int close = qualified.IndexOf(')');
        if (!qualified.StartsWith('(') || close < 0) return null;
        string type = qualified[1..close], index = qualified[(close + 1)..];
        if (!int.TryParse(index, out _)) return null;
        return type switch
        {
            "O" => ObjectItemIds.ForIndex(index),
            "BC" => "big_craftable_" + index,
            "F" => "furniture_" + index,
            "H" => "hat_" + index,
            "P" => "pants_" + index,
            "S" => "shirt_" + index,
            _ => null
        };
    }
}

/// <summary>
/// Festival booths: shop name "Festival:" plus the calendar festival id. They only sell while that
/// festival is on and the farmer is on its map.
/// </summary>
public static class FestivalShops
{
    public const string Prefix = "Festival:";

    public static bool IsFestivalShop(string? shop) => shop?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    /// <summary>The calendar festival id; a booth suffix after '.' (night_market.magic) is dropped.</summary>
    public static string FestivalId(string shop) => shop[Prefix.Length..].Split('.')[0];

    /// <summary>The booth after the festival id ("magic" for "Festival:night_market.magic"), or "".</summary>
    public static string Booth(string shop)
    {
        string id = shop[Prefix.Length..];
        int dot = id.IndexOf('.');
        return dot < 0 ? "" : id[(dot + 1)..];
    }

    public static string? CatalogId(string qualified) => DataShops.CatalogId(qualified);
}

public static partial class GameStateEndpoints
{
    /// <summary>A festival booth sells only on its festival day, to a farmer at the festival.</summary>
    private static Dictionary<string, int> FestivalShopStock(StateDocument doc, string shop, IItemCatalog catalog)
    {
        var entry = EventCalendar.Value.Find(FestivalShops.FestivalId(shop));
        if (entry == null || entry.kind != "festival" || !entry.IsDue(new DailyEvents.FarmDate(doc.GameDay)) ||
            !WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, entry.map))
            return new Dictionary<string, int>();
        // The Night Market's magic boat and travelling merchant (BeachNightMarket.checkAction 70 / 399).
        string booth = FestivalShops.Booth(shop);
        if (entry.id == "night_market" && booth.Length > 0) return NightMarketStock(doc, booth, catalog);
        if (booth.Length > 0) return new Dictionary<string, int>();
        // The fair's booth sells for star tokens, not gold.
        return entry.id == "fair" ? FairTokenShopStock(doc)
            : DataShops.Stock(entry.id, doc.GameDay, catalog, recipe => KnowsCrafting(doc, recipe));
    }
}
