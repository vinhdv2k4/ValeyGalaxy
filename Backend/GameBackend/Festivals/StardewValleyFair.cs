using DailyEvents;

/// <summary>
/// The Stardew Valley Fair's star tokens (Farmer.festivalScore at "fall16"): bought for 50g each,
/// won at the wheel, the strength test, the fishing game and the grange display, and spent at
/// the star token shop (Data/Shops "Festival_StardewValleyFair_StarTokens", with the Rarecrow).
/// Tokens only last for the fair day.
/// </summary>
public static partial class GameStateEndpoints
{
    public const string FairShop = "Festival:fair";
    private const int StarTokenPrice = 50, FairGamePrice = 50;
    private const int MaxStrengthWinsPerFair = 200, MaxFishingScore = 1200, MaxSlingshotScore = 1000;

    private static string StarTokenKey(int gameDay) => "fair/tokens/" + gameDay;

    private static int StarTokens(StateDocument doc) =>
        doc.Progress.FestivalScores.GetValueOrDefault(StarTokenKey(doc.GameDay));

    private static void AddStarTokens(StateDocument doc, int amount)
    {
        string key = StarTokenKey(doc.GameDay);
        doc.Progress.FestivalScores[key] = Math.Clamp(doc.Progress.FestivalScores.GetValueOrDefault(key) + amount, 0, 9999);
    }

    /// <summary>The fair's booths, for a farmer who has entered the fair today. Null means "not a fair action".</summary>
    private static string? FairAction(StateDocument doc, DailyEventDefinition entry, DailyEventRequest input,
        string visitKey, IItemCatalog items, out bool handled)
    {
        handled = input.Action is "tokens_buy" or "wheel" or "strength" or "fishing_start" or "fishing_game" or
            "slingshot_start" or "slingshot_game" or "fortune" or "grange_add" or "grange_take" or "grange_prize";
        if (!handled) return null;
        var date = new FarmDate(doc.GameDay);
        if (entry.activity != "grange" || !entry.IsDue(date) || !doc.Progress.DailyEvents.ContainsKey(visitKey) ||
            input.Location != entry.map)
            return "Hãy vào Hội chợ để chơi.";
        switch (input.Action)
        {
            case "tokens_buy": // Event.buyStarTokens: 50g a token.
                if (input.X is < 1 or > 999) return "Số token không hợp lệ.";
                long cost = (long)input.X * StarTokenPrice;
                if (doc.Money < cost) return "Bạn không đủ tiền.";
                doc.Spend(cost, MoneyReason.EventPurchase);
                AddStarTokens(doc, input.X);
                return null;
            case "wheel":
                if (input.X < 1 || input.X > StarTokens(doc)) return "Số token đặt cược không hợp lệ.";
                if (input.Npc is not ("green" or "orange")) return "Hãy chọn màu xanh hoặc cam.";
                string landed = SpinWheel(input.Npc == "green", 0, FairRandom()) ? "green" : "orange";
                AddStarTokens(doc, landed == input.Npc ? input.X : -input.X);
                doc.Progress.FestivalScores["fair/wheel/" + doc.GameDay] = landed == "green" ? 1 : 2;
                return null;
            case "strength": // StrengthGame: stopping the meter at 99 or more wins one token.
                string strengthKey = "fair/strength/" + doc.GameDay;
                if (input.X <= 0) return null;
                if (doc.Progress.FestivalScores.GetValueOrDefault(strengthKey) >= MaxStrengthWinsPerFair)
                    return "Máy đo sức mạnh đã hết giải hôm nay.";
                doc.Progress.FestivalScores[strengthKey] = doc.Progress.FestivalScores.GetValueOrDefault(strengthKey) + 1;
                AddStarTokens(doc, 1);
                return null;
            case "fishing_start" or "slingshot_start":
                return StartFairGame(doc, input.Action == "fishing_start" ? "fishing" : "slingshot");
            case "fishing_game": // FishingGame: (score + 5) / 10 * 6 tokens for 10 or more points, twice that.
                if (FinishFairGame(doc, "fishing", input.X, out int fished) is string badCatch) return badCatch;
                if (fished >= 10) AddStarTokens(doc, (fished + 5) / 10 * 6 * 2);
                return null;
            case "grange_add" or "grange_take":
                return ChangeGrangeDisplay(doc, entry, input, items);
            case "grange_prize":
                return TakeGrangePrize(doc, entry);
            case "fortune": // The fortune teller: 100g, one reading a year ("fortuneTeller" + year).
                string fortuneKey = "fair/fortune/" + date.Year;
                if (doc.Progress.DailyEvents.ContainsKey(fortuneKey)) return "Ta đã xem vận mệnh cho con rồi... đi đi.";
                if (doc.Money < 100) return "Con không đủ tiền trả công cho ta... Tiếc thật.";
                doc.Spend(100, MoneyReason.EventPurchase);
                doc.Progress.DailyEvents[fortuneKey] = doc.GameDay;
                return null;
            case "slingshot_game": // TargetGame: 40+ points pay (score * 2 - 30) / 10 * 2.5 * 2 tokens.
                if (FinishFairGame(doc, "slingshot", input.X, out int shot) is string badShot) return badShot;
                if (shot >= 40)
                {
                    int won = (int)((shot * 2 - 30) / 10 * 2.5) * 2;
                    AddStarTokens(doc, won > 280 ? 500 : won);
                }
                return null;
        }
        return null;
    }

    // Event "starTokenShop": Object(178, 100) and Object(770, 24) are stacks of Hay and Mixed Seeds.
    private static readonly Dictionary<string, int> StarTokenBundles = new(StringComparer.Ordinal)
    {
        [ObjectItemIds.ForIndex(178)] = 100, [ObjectItemIds.ForIndex(770)] = 24
    };

    private static string StarTokenBoughtKey(StateDocument doc, string itemId) => $"fair/bought/{doc.GameDay}/{itemId}";

    /// <summary>
    /// The star token shop (Event "starTokenShop"): fixed prizes, the Stardrop until bought, and one
    /// pick of five; every prize is stocked once per fair (int[] { price, 1 }).
    /// </summary>
    private static Dictionary<string, int> FairTokenShopStock(StateDocument doc)
    {
        var stock = new Dictionary<string, int>
        {
            ["furniture_1307"] = 100, ["hat_19"] = 500, ["big_craftable_110"] = 800, ["furniture_2488"] = 500
        };
        if (!doc.Progress.DailyEvents.ContainsKey("fair/stardrop")) stock[ObjectItemIds.ForIndex(434)] = 2000;
        // new Random(uniqueIDForThisGame + year * 17 + 19).Next(5): one of five prizes for the year's fair.
        (int Index, int Price)[] picks = [(253, 400), (215, 250), (888, 1000), (178, 500), (770, 1000)];
        var pick = picks[(int)((uint)HashCode.Combine(doc.UserId, new FarmDate(doc.GameDay).Year) % (uint)picks.Length)];
        stock[ObjectItemIds.ForIndex(pick.Index)] = pick.Price;
        foreach (string id in stock.Keys.ToArray())
            if (doc.Progress.DailyEvents.ContainsKey(StarTokenBoughtKey(doc, id))) stock.Remove(id);
        return stock;
    }

    /// <summary>ShopMenu with currency 1 (star tokens) at the fair.</summary>
    private static string? BuyWithStarTokens(StateDocument doc, BuyRequest input, IItemCatalog catalog)
    {
        var entry = EventCalendar.Value.Find("fair");
        if (entry == null || !entry.IsDue(new FarmDate(doc.GameDay)) ||
            !WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, entry.map))
            return "Hãy vào Hội chợ để đổi token.";
        if (!catalog.TryGet(input.ItemId ?? "", out var item) ||
            !FairTokenShopStock(doc).TryGetValue(item.Id, out int price))
            return "Cửa hàng này không bán món này.";
        if (input.Amount != 1) return "Mỗi món chỉ còn 1 phần.";
        if (StarTokens(doc) < price) return "Bạn không đủ Star Token.";
        int amount = StarTokenBundles.GetValueOrDefault(item.Id, 1);
        if (item.Id == StardropId)
        {
            // Object.actionWhenPurchased: eaten on the spot ("CF_Fair").
            if (doc.Progress.StardropsEaten >= MaxStardropsEaten)
                return "Bạn đã ăn đủ Stardrop, năng lượng không thể tăng thêm.";
            doc.Progress.StardropsEaten++;
        }
        else if (!CanAdd(doc.Inventory, item.Id, amount, item.MaxStack, doc.BagSize)) return GameErrors.BagFull;
        else Add(doc.Inventory, item.Id, amount, item.MaxStack, doc.BagSize);
        AddStarTokens(doc, -price);
        doc.Progress.DailyEvents[StarTokenBoughtKey(doc, item.Id)] = doc.GameDay;
        if (item.Id == ObjectItemIds.ForIndex(434)) doc.Progress.DailyEvents["fair/stardrop"] = doc.GameDay;
        return null;
    }
}
