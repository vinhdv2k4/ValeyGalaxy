using System.Text.Json;

/// <summary>
/// One opening of a shop menu (ShopMenu.buyBackItems): what was sold since it opened stays on sale at the price
/// paid for it, until the menu closes. A new visit id, another shop or another day starts an empty list.
/// </summary>
public sealed class ShopVisit
{
    public string Id { get; set; } = "";
    public string Shop { get; set; } = "";
    public int Day { get; set; }
    public List<BuyBackItem> Items { get; set; } = new();
}

/// <summary>A sold stack; <see cref="Resell"/> of it also waits for tomorrow's shelf (buyBackItemsToResellTomorrow).</summary>
public sealed class BuyBackItem
{
    public string ItemId { get; set; } = "";
    public int Amount { get; set; }
    public int Price { get; set; }
    public int Resell { get; set; }
    /// <summary>How many of them counted for the season (SeasonRanking.cs).</summary>
    public int HomeGrown { get; set; }
}

/// <summary>What ShopMenu does with a sale, and Gil's rewards and the goods they unlock at the Adventurer's Guild.</summary>
public static partial class GameStateEndpoints
{
    /// <summary>
    /// Game1.uniqueIDForThisGame: one number for the whole world, so every farmer finds the same daily stock on the
    /// same day (Robin, Sandy, Krobus, the travelling cart and the dish of the day).
    /// </summary>
    internal const int WorldGameId = 265_319_482;
    private const int ShopWorldSeed = WorldGameId / 2;

    // ---- Selling and buying back ----------------------------------------------------------------

    private static ShopVisit? OpenVisit(StateDocument doc, string shop, string? visit) =>
        !string.IsNullOrEmpty(visit) && doc.Progress.ShopVisit is { } open && open.Id == visit && open.Shop == shop &&
        open.Day == doc.GameDay ? open : null;

    /// <summary>
    /// ShopMenu.receiveLeftClick / receiveRightClick after the gold is paid: the stack joins the buy-back list
    /// (AddBuybackItem) and an edible object sold to Pierre or Willy waits for tomorrow's shelf. A left click always
    /// puts it there; a right click (one item) only when the stack already waits, or one time in 25.
    /// </summary>
    private static void AfterSale(StateDocument doc, SellRequest input, ItemDefinition item, int unitPrice, int homeGrown, IItemCatalog catalog)
    {
        string shop = input.Shop!;
        BuyBackItem? last = null;
        if (!string.IsNullOrEmpty(input.Visit) && input.Visit.Length <= 64)
        {
            var visit = OpenVisit(doc, shop, input.Visit) ??
                (doc.Progress.ShopVisit = new ShopVisit { Id = input.Visit, Shop = shop, Day = doc.GameDay });
            for (int left = input.Amount; left > 0;)
            {
                last = visit.Items.Find(entry => entry.ItemId == item.Id && entry.Price == unitPrice && entry.Amount < item.MaxStack);
                if (last == null) visit.Items.Add(last = new BuyBackItem { ItemId = item.Id, Price = unitPrice });
                int added = Math.Min(left, item.MaxStack - last.Amount);
                last.Amount += added;
                int own = Math.Min(added, homeGrown);
                last.HomeGrown += own;
                homeGrown -= own;
                left -= added;
            }
        }
        bool waits = last is { Resell: > 0 };
        if (input.Single && !waits && Random.Shared.NextDouble() >= 0.04) return;
        if (PutOnShelf(doc, shop, item.Id, input.Amount, unitPrice, catalog) && last != null) last.Resell += input.Amount;
    }

    /// <summary>ShopMenu.BuyBuybackItem: the sale is undone, earnings and tomorrow's shelf included.</summary>
    private static string? BuyBack(StateDocument doc, BuyRequest input, IItemCatalog catalog)
    {
        var visit = OpenVisit(doc, input.Shop!, input.Visit);
        var entry = visit?.Items.Find(e => e.ItemId == input.ItemId && e.Amount >= input.Amount) ??
            visit?.Items.Find(e => e.ItemId == input.ItemId);
        if (entry == null || !catalog.TryGet(entry.ItemId, out var item)) return "Cửa hàng không bán món này.";
        if (input.Amount < 1) return "Món hàng hoặc số lượng không hợp lệ.";
        if (input.Amount > entry.Amount) return $"Chỉ còn {entry.Amount} món.";
        long cost = (long)entry.Price * input.Amount;
        if (doc.Money < cost) return "Bạn không đủ tiền.";
        if (!CanAdd(doc.Inventory, item.Id, input.Amount, item.MaxStack, doc.BagSize)) return "Túi đồ đã đầy.";
        Add(doc.Inventory, item.Id, input.Amount, item.MaxStack, doc.BagSize);
        doc.Spend(cost, MoneyReason.BuyBack);
        Unearn(doc, cost);
        CountMarketSale(doc, item.Id, -input.Amount);
        int own = Math.Min(input.Amount, entry.HomeGrown);
        if (own > 0)
        {
            entry.HomeGrown -= own;
            AddSeasonRevenue(doc, -(long)own * entry.Price);
            CountHomeGrown(doc, item.Id, own);
        }
        int unshelved = Math.Min(input.Amount, entry.Resell);
        if (unshelved > 0)
        {
            entry.Resell -= unshelved;
            var waiting = Shelf(doc).Find(s => s.Shop == visit!.Shop && s.ItemId == item.Id && !s.OnShelf && s.SoldDay == doc.GameDay);
            if (waiting != null && (waiting.Amount -= unshelved) <= 0) Shelf(doc).Remove(waiting);
        }
        entry.Amount -= input.Amount;
        if (entry.Amount == 0) visit!.Items.Remove(entry);
        return null;
    }

    // ---- Weapon prices --------------------------------------------------------------------------

    private sealed record WeaponStatsEntry(int MinDamage, int MaxDamage, int Speed, int Precision, int Defense, int Type,
        float CritChance, float CritMultiplier);

    private static readonly Lazy<Dictionary<string, WeaponStatsEntry>> WeaponStats = new(() =>
        JsonSerializer.Deserialize<Dictionary<string, WeaponStatsEntry>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "WeaponStats.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? new());

    /// <summary>
    /// MeleeWeapon.salePrice / 2, salePrice being getItemLevel() * 100: every blade, dagger and club sells.
    /// Slingshots (32-34) and scythes (47, 53) are tools and do not.
    /// </summary>
    private static int WeaponResalePrice(string itemId)
    {
        string key = itemId["weapon_".Length..];
        if (key is "32" or "33" or "34" or "47" or "53" || !WeaponStats.Value.TryGetValue(key, out var weapon)) return 0;
        float level = (int)((weapon.MaxDamage + weapon.MinDamage) / 2 *
            (1.0 + 0.03 * (Math.Max(0, weapon.Speed) + (weapon.Type == 1 ? 15 : 0))));
        level += (int)(weapon.Precision / 2 + weapon.Defense + (weapon.CritChance - 0.02) * 200.0 +
            (weapon.CritMultiplier - 3.0) * 6.0);
        if (key == "2") level += 20f;
        return (int)((level + weapon.Defense * 2) / 7.0 + 1.0) * 100 / 2;
    }

    // ---- Gil and the guild's stock --------------------------------------------------------------

    /// <summary>AdventureGuild.gil: kills needed, the reward, its mail flag and the price once Marlon sells it too.</summary>
    private sealed record SlayerReward(string ItemId, string Flag, int Price, int Target, params string[] Monsters);

    // In the order Utility.getAdventureShopStock lists them.
    private static readonly SlayerReward[] SlayerRewards =
    [
        new("object_520", "Gil_Slime Charmer Ring", 25000, 1000, "Green Slime", "Frost Jelly", "Sludge", "Tiger Slime"),
        new("object_523", "Gil_Savage Ring", 25000, 150, "Shadow Guy", "Shadow Shaman", "Shadow Brute", "Shadow Sniper"),
        new("object_526", "Gil_Burglar's Ring", 20000, 500, "Dust Spirit"),
        new("object_522", "Gil_Vampire Ring", 15000, 200, "Bat", "Frost Bat", "Lava Bat", "Iridium Bat"),
        new("object_810", "Gil_Crabshell Ring", 15000, 60, "Rock Crab", "Lava Crab", "Iridium Crab"),
        new("object_811", "Gil_Napalm Ring", 30000, 250, "Serpent", "Royal Serpent"),
        new("hat_8", "Gil_Skeleton Mask", 20000, 50, "Skeleton", "Skeleton Mage"),
        new("hat_27", "Gil_Hard Hat", 20000, 30, "Duggy", "Magma Duggy"),
        new("hat_60", "Gil_Arcane Hat", 20000, 100, "Mummy"),
        new("hat_50", "Gil_Knight's Helmet", 20000, 50, "Pepper Rex"),
        new("weapon_13", "Gil_Insect Head", 10000, 125, "Grub", "Fly", "Bug")
    ];

    // Galaxy Sword, Dagger and Hammer, sold once the farmer found the sword (mail "galaxySword").
    private static readonly (string Id, int Price)[] GalaxyWeapons =
        [("weapon_4", 50000), ("weapon_23", 35000), ("weapon_29", 75000)];

    /// <summary>Utility.getAdventureShopStock.</summary>
    private static Dictionary<string, int> GuildShopStock(StateDocument doc, IItemCatalog catalog)
    {
        var stock = new Dictionary<string, int>(StringComparer.Ordinal);
        var seen = doc.Progress.Milestones.Seen;
        void Sell(string id, int price)
        {
            if (catalog.TryGet(id, out _)) stock.TryAdd(id, price);
        }
        bool galaxy = seen.Contains(GalaxySwordFlag);
        // craftingRecipes.ContainsKey("Explosive Ammo"): known once the level's screen was shown.
        int combatLevel = RecipeSkillLevel(doc, 4);
        foreach (var offer in GuildStock.Value.Offers)
        {
            // The Galaxy weapons come after the blades and before the boots.
            if (galaxy && !offer.ItemId.StartsWith("weapon_", StringComparison.Ordinal))
            {
                galaxy = false;
                foreach (var (id, price) in GalaxyWeapons) Sell(id, price);
            }
            if (doc.DeepestMineFloor >= offer.Floor && combatLevel >= offer.CombatLevel) Sell(offer.ItemId, offer.Price);
        }
        foreach (var reward in SlayerRewards)
            if (seen.Contains(reward.Flag)) Sell(reward.ItemId, reward.Price);
        return stock;
    }

    private static void MapGuild(WebApplication app) =>
        app.MapPost("/api/game/guild/gil", async (HttpRequest request, BackpackRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => TakeGilRewards(doc, catalog)));

    /// <summary>AdventureGuild.gil and onRewardCollected: each reached goal's prize, once; what does not fit waits with Gil.</summary>
    private static string? TakeGilRewards(StateDocument doc, IItemCatalog catalog)
    {
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "AdventureGuild", 11, 12, 3f)) return "Hãy lại gần Gil hơn.";
        var seen = doc.Progress.Milestones.Seen;
        bool any = false, given = false;
        foreach (var reward in SlayerRewards)
        {
            if (seen.Contains(reward.Flag) || !catalog.TryGet(reward.ItemId, out var item) ||
                reward.Monsters.Sum(name => doc.Progress.MonstersKilled.GetValueOrDefault(name)) < reward.Target) continue;
            any = true;
            if (!CanAdd(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize)) continue;
            Add(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize);
            seen.Add(reward.Flag);
            given = true;
        }
        return given ? null : any ? "Túi đồ đã đầy." : "Gil chưa có gì cho bạn.";
    }
}
