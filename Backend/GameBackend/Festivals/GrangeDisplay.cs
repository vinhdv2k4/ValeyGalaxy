using DailyEvents;

/// <summary>
/// The farmer's stand at the Stardew Valley Fair (FarmerTeam.grangeDisplay): nine places with one thing each, put there
/// from the StorageContainer menu at the stand (tiles 37-39, 59). Lewis judges what lies there, hands over the star
/// tokens when he is talked to afterwards, and what is still there at night goes to the Lost and Found.
/// </summary>
public static partial class GameStateEndpoints
{
    private const int GrangePlaces = 9, GrangeX = 38, GrangeY = 59;

    /// <summary>"grange_add" (Slot; X the place, or -1 for the first free one) and "grange_take" (X).</summary>
    private static string? ChangeGrangeDisplay(StateDocument doc, DailyEventDefinition entry, DailyEventRequest input, IItemCatalog items)
    {
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, entry.map, GrangeX, GrangeY, 4f)) return "Hãy lại gần quầy trưng bày.";
        var display = doc.Progress.GrangeDisplay ??= new();
        if (input.Action == "grange_take")
        {
            if (!display.Any(stack => stack.Slot == input.X)) return "Ô này không có gì.";
            return TakeFromBox(doc, display, input.X, 1, items);
        }
        var held = doc.Inventory.Find(stack => stack.Slot == input.Slot && stack.Amount > 0);
        if (held == null || !items.TryGet(held.ItemId, out var item) || !IsSmallObject(held.ItemId, item)) return "Món này không trưng bày được.";
        int place = input.X;
        if (place < 0) place = Enumerable.Range(0, GrangePlaces).FirstOrDefault(i => display.All(stack => stack.Slot != i), GrangePlaces);
        if (place >= GrangePlaces || display.Any(stack => stack.Slot == place)) return "Chỗ này đã có đồ rồi.";
        display.Add(new StackEntry { Slot = place, ItemId = held.ItemId, Amount = 1 });
        if (--held.Amount == 0) doc.Inventory.Remove(held);
        return null;
    }

    /// <summary>Utility.highlightSmallObjects: an Object that is no big craftable (furniture, hats and tools are not Objects).</summary>
    private static bool IsSmallObject(string id, ItemDefinition item) => !item.IsTool && item.Category != "Weapon" &&
        GameObjectData.IndexOf(item) >= 0 && !id.StartsWith("big_craftable_", StringComparison.Ordinal) &&
        !id.StartsWith("furniture_", StringComparison.Ordinal) && !id.StartsWith("hat_", StringComparison.Ordinal);

    /// <summary>
    /// Event.judgeGrange: 14, plus for each item quality + 1 and a point at a sell price (Object.sellToStorePrice, with the
    /// farmer's professions) of 20, 90, 200, 300 (below gold) and 400 (base quality), plus 5 per category group (at most 30),
    /// plus 9 - 2 x empty spots; the Mayor's shorts make it -666.
    /// </summary>
    private static string? JudgeGrangeDisplay(StateDocument doc, DailyEventDefinition entry, IItemCatalog items)
    {
        int score = 14, filled = 0;
        var groups = new HashSet<int>();
        bool shorts = false;
        foreach (var stack in doc.Progress.GrangeDisplay ?? [])
        {
            if (!items.TryGet(stack.ItemId, out var item)) continue;
            filled++;
            shorts |= IsMayorShorts(stack.ItemId);
            int quality = ItemQuality(stack.ItemId), price = SalePrice(doc, item, items);
            score += quality + 1;
            if (price >= 20) score++;
            if (price >= 90) score++;
            if (price >= 200) score++;
            if (price >= 300 && quality < 2) score++;
            if (price >= 400 && quality < 1) score++;
            int index = GameObjectData.IndexOf(item);
            int category = index >= 0 && GameObjectData.TryGet(index, out var info) ? info.Category : 0;
            int group = category switch
            {
                -81 or -80 or -27 => -81, -79 => -79, -75 => -75, -26 => -26,
                -18 or -14 or -6 or -5 => -5, -12 or -2 => -12, -7 => -7, -4 => -4, _ => 0
            };
            if (group != 0) groups.Add(group);
        }
        score += Math.Min(30, groups.Count * 5) + (9 - 2 * (GrangePlaces - filled));
        doc.Progress.FestivalScores[entry.Key(new FarmDate(doc.GameDay))] = shorts ? -666 : score;
        return null;
    }

    /// <summary>
    /// Event.checkAction with the judged grange: talking to Lewis brings 1000 star tokens for 90+, 500 for 75+, 250 for 60+,
    /// 750 for the Mayor's shorts (-666), 50 otherwise. Once.
    /// </summary>
    private static string? TakeGrangePrize(StateDocument doc, DailyEventDefinition entry)
    {
        string key = entry.Key(new FarmDate(doc.GameDay));
        if (!doc.Progress.DailyEvents.ContainsKey(key) || !doc.Progress.FestivalScores.TryGetValue(key, out int score))
            return "Gian hàng của bạn chưa được chấm điểm.";
        if (!doc.Progress.DailyEvents.TryAdd(key + "/prize", doc.GameDay)) return null;
        AddStarTokens(doc, score == -666 ? 750 : score >= 90 ? 1000 : score >= 75 ? 500 : score >= 60 ? 250 : 50);
        return null;
    }

    /// <summary>FarmerTeam.NewDay: what was left on the stand waits in the Lost and Found box from today.</summary>
    private static void GrangeMorning(StateDocument doc, int day)
    {
        if (doc.Progress.GrangeDisplay is not { } display) return;
        doc.Progress.GrangeDisplay = null;
        if (display.Count == 0) return;
        var state = OrdersOf(doc);
        foreach (var stack in display.OrderBy(stack => stack.Slot))
            state.Returned.Add(new StackEntry { ItemId = stack.ItemId, Amount = stack.Amount });
        for (int i = 0; i < state.Returned.Count; i++) state.Returned[i].Slot = i;
        state.ReturnedDay = day;
    }
}
