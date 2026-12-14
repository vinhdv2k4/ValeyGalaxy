using System.Collections.Concurrent;
using DailyEvents;

/// <summary>
/// Server rules of the festival main events that were only a line of text before: the Luau soup
/// (Event.governorTaste), the fair's grange (Event.judgeGrange and the judging prizes) and the
/// Festival of Ice contest (Event "iceFishing": 120 s, Event.iceFishingWinner, awardFestivalPrize).
/// </summary>
public static partial class GameStateEndpoints
{
    // Villagers whose homeRegion is the Town (2): improveFriendshipWithEveryoneInRegion(who, n, 2).
    private static readonly string[] TownRegion =
    [
        "Abigail", "Alex", "Caroline", "Clint", "Demetrius", "Elliott", "Emily", "Evelyn", "George", "Gus", "Haley",
        "Harvey", "Jas", "Jodi", "Kent", "Leah", "Lewis", "Linus", "Marnie", "Maru", "Pam", "Penny", "Pierre",
        "Robin", "Sam", "Sebastian", "Shane", "Vincent", "Willy"
    ];

    private static int ItemQuality(string id) =>
        id.LastIndexOf('@') is int at && at > 0 && int.TryParse(id.AsSpan(at + 1), out int quality) ? quality : 0;

    private static bool IsMayorShorts(string id) => id.Split('@')[0] is "object_789" or "object_71";

    /// <summary>
    /// Event.addItemToLuauSoup + governorTaste: the ingredient (Utility.highlightLuauSoupItems: any
    /// object that is not inedible-only or a cooked dish, or the Mayor's shorts) is scored 0-4, or 6
    /// for the shorts; 4 and 3 raise friendship with everyone in town by 120 / 60, 1 lowers it by 50
    /// and 0 by 100. The shorts go back to the farmer's bag.
    /// </summary>
    private static string? AddToLuauSoup(StateDocument doc, DailyEventDefinition entry, DailyEventRequest input,
        IItemCatalog items, GameDb? db)
    {
        var stack = doc.Inventory.Find(slot => slot.Slot == input.Slot && slot.Amount > 0);
        if (stack == null || !items.TryGet(stack.ItemId, out var item)) return "Hãy chọn một nguyên liệu trong túi.";
        bool shorts = IsMayorShorts(stack.ItemId);
        int index = GameObjectData.IndexOf(item);
        if (!shorts && (index < 0 || !GameObjectData.TryGet(index, out var info) || info.Edibility == -300 ||
                        info.Category == -7 || stack.ItemId.StartsWith("big_craftable_", StringComparison.Ordinal)))
            return "Món này không bỏ vào nồi súp được.";
        int score = 6;
        if (!shorts)
        {
            GameObjectData.TryGet(index, out var data);
            int quality = ItemQuality(stack.ItemId), price = data!.Price, edibility = data.Edibility;
            int delta = 0;
            score = 5;
            if (quality >= 2 && price >= 160 || quality == 1 && price >= 300 && edibility > 10) { score = 4; delta = 120; }
            else if (edibility >= 20 || price >= 100 || price >= 70 && quality >= 1) { score = 3; delta = 60; }
            else if (price > 20 && edibility >= 10 || price >= 40 && edibility >= 5) score = 2;
            else if (edibility >= 0) { score = 1; delta = -50; }
            if (edibility > -300 && edibility < 0) { score = 0; delta = -100; }
            if (--stack.Amount == 0) doc.Inventory.Remove(stack);
            if (delta != 0 && db != null)
                foreach (string npc in TownRegion)
                    if (doc.Progress.FriendshipPoints.ContainsKey(npc)) AdjustFriendship(doc, db, npc, delta);
        }
        doc.Progress.FestivalScores[entry.Key(new FarmDate(doc.GameDay))] = score;
        return null;
    }

    /// <summary>
    /// Event.judgeGrange: 14, plus for each item quality + 1 and a point at a sell price of 20, 90, 200,
    /// 300 (below gold) and 400 (base quality), plus 5 per category group (at most 30), plus
    /// 9 - 2 x empty spots; the Mayor's shorts make it -666. Lewis's prize in star tokens: 1000 for
    /// 90+, 500 for 75+, 250 for 60+, 750 for the shorts, 50 otherwise.
    /// </summary>
    private static string? JudgeGrangeDisplay(StateDocument doc, DailyEventDefinition entry, int[]? slots, IItemCatalog items)
    {
        const string invalid = "Hãy chọn tối đa 9 ô chứa sản vật để trưng bày.";
        if (slots == null || slots.Length is < 1 or > 9 || slots.Distinct().Count() != slots.Length) return invalid;
        int score = 14;
        var groups = new HashSet<int>();
        bool shorts = false;
        foreach (int slot in slots)
        {
            var stack = doc.Inventory.Find(stack => stack.Slot == slot && stack.Amount > 0);
            if (stack == null || !items.TryGet(stack.ItemId, out var item) || item.IsTool ||
                stack.ItemId.StartsWith("big_craftable_", StringComparison.Ordinal) ||
                stack.ItemId.StartsWith("furniture_", StringComparison.Ordinal))
                return invalid;
            shorts |= IsMayorShorts(stack.ItemId);
            int quality = ItemQuality(stack.ItemId);
            score += quality + 1;
            int price = item.SellPrice;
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
        score += Math.Min(30, groups.Count * 5) + (9 - 2 * (9 - slots.Length));
        if (shorts) score = -666;
        doc.Progress.FestivalScores[entry.Key(new FarmDate(doc.GameDay))] = score;
        AwardGrangeTokens(doc, score);
        return null;
    }

    private const float IceFishingSeconds = 120f;
    private static readonly ConcurrentDictionary<Guid, (int Day, DateTime Started)> IceContests = new();
    private static readonly ConcurrentDictionary<Guid, (DateTime At, int Score)> IceScores = new();

    private static string? StartIceFishing(StateDocument doc)
    {
        IceContests[doc.UserId] = (doc.GameDay, DateTime.UtcNow);
        return null;
    }

    /// <summary>
    /// Event.iceFishingWinner: the most fish wins when it is at least 5 (ties all win). The first
    /// win brings the Sailor's Cap, a Dressed Spinner, a Barbed Hook and a Magnet; later wins 2000g.
    /// A two-minute contest cannot land more than one fish every few seconds.
    /// </summary>
    private static string? FinishIceFishing(StateDocument doc, DailyEventDefinition entry, int fish, IItemCatalog items)
    {
        if (!IceContests.TryRemove(doc.UserId, out var run) || run.Day != doc.GameDay)
            return "Cuộc thi câu cá chưa bắt đầu.";
        double elapsed = (DateTime.UtcNow - run.Started).TotalSeconds;
        if (elapsed < IceFishingSeconds - 5) return "Cuộc thi câu cá chưa kết thúc.";
        if (fish < 0 || fish > (int)(IceFishingSeconds / 3)) return "Số cá không hợp lệ.";
        var now = DateTime.UtcNow;
        foreach (var (user, old) in IceScores)
            if (now - old.At > TimeSpan.FromMinutes(5)) IceScores.TryRemove(user, out _);
        IceScores[doc.UserId] = (now, fish);
        int best = IceScores.Where(pair => pair.Key != doc.UserId && now - pair.Value.At < TimeSpan.FromMinutes(3))
            .Select(pair => pair.Value.Score).DefaultIfEmpty(0).Max();
        string key = entry.Key(new FarmDate(doc.GameDay));
        doc.Progress.FestivalScores[key] = fish;
        if (fish < 5 || fish < best) return null;
        doc.Progress.DailyEvents[key + "/won"] = doc.GameDay;
        const string firstWin = "ice_festival/prize";
        if (doc.Progress.DailyEvents.ContainsKey(firstWin))
        {
            doc.Money = Math.Min(MoneyLimit, doc.Money + 2000);
            return null;
        }
        foreach (string prize in new[] { "hat_17", ObjectItemIds.ForIndex(687), ObjectItemIds.ForIndex(691), ObjectItemIds.ForIndex(703) })
        {
            string? error = GrantEventItem(doc, items, prize);
            if (error != null) return error;
        }
        doc.Progress.DailyEvents[firstWin] = doc.GameDay;
        return null;
    }
}
