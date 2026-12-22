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
    /// for the shorts. The town only makes up its mind when the Governor tastes it (<see cref="TasteLuauSoup"/>).
    /// The shorts go back to the farmer's bag.
    /// </summary>
    private static string? AddToLuauSoup(StateDocument doc, DailyEventDefinition entry, DailyEventRequest input,
        IItemCatalog items)
    {
        var stack = doc.Inventory.Find(slot => slot.Slot == input.Slot && slot.Amount > 0);
        if (stack == null || !items.TryGet(stack.ItemId, out var item)) return "Hãy chọn một nguyên liệu trong túi.";
        bool shorts = IsMayorShorts(stack.ItemId);
        int index = GameObjectData.IndexOf(item);
        if (!shorts && (index < 0 || !GameObjectData.TryGet(index, out var info) || info.Edibility == -300 ||
                        info.Category == -7 || stack.ItemId.StartsWith("big_craftable_", StringComparison.Ordinal)))
            return "Món này không bỏ vào nồi súp được.";
        int score = 6, town = 0;
        if (!shorts)
        {
            GameObjectData.TryGet(index, out var data);
            int quality = ItemQuality(stack.ItemId), price = data!.Price, edibility = data.Edibility;
            score = 5;
            if (quality >= 2 && price >= 160 || quality == 1 && price >= 300 && edibility > 10) score = 4;
            else if (edibility >= 20 || price >= 100 || price >= 70 && quality >= 1) score = 3;
            else if (price > 20 && edibility >= 10 || price >= 40 && edibility >= 5) score = 2;
            else if (edibility >= 0) score = 1;
            town = score switch { 4 => 120, 3 => 60, 1 => -50, _ => 0 };
            // A good price does not make poison good: 100 less, on top of what the price was worth.
            if (edibility > -300 && edibility < 0) (score, town) = (0, town - 100);
            if (--stack.Amount == 0) doc.Inventory.Remove(stack);
        }
        string key = entry.Key(new FarmDate(doc.GameDay));
        doc.Progress.FestivalScores[key] = score;
        doc.Progress.FestivalScores[key + "/town"] = town;
        return null;
    }

    /// <summary>
    /// Event.governorTaste, when the Governor tastes the soup: a 4 raises friendship with everyone in town by 120, a 3 by 60,
    /// a 1 lowers it by 50 and a 0 by 100 (AddToLuauSoup's "/town"). Without an ingredient (5) or with the shorts (6) nobody minds. Once a year.
    /// </summary>
    private static string? TasteLuauSoup(StateDocument doc, DailyEventDefinition entry, GameDb? db)
    {
        string key = entry.Key(new FarmDate(doc.GameDay));
        if (!doc.Progress.DailyEvents.TryAdd(key + "/tasted", doc.GameDay)) return null;
        int delta = doc.Progress.FestivalScores.GetValueOrDefault(key + "/town");
        if (delta != 0 && db != null)
            foreach (string npc in TownRegion)
                if (doc.Progress.FriendshipPoints.ContainsKey(npc)) AdjustFriendship(doc, db, npc, delta);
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
