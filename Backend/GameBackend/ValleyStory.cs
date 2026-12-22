using DailyEvents;

/// <summary>
/// Things of the valley that hang on code rather than on Data/Events (which is not in this repository): the villagers'
/// visits that teach a recipe (Event.skipEvent 19, 26, 900553 and 980558, Caroline's tea), Marnie's and Jodi's errands
/// (quests 21 and 22), the dark talisman and the goblin (quests 28 and 27), the Bouncer of the club and the Trash Bear.
/// The visits' hours, hearts and places are not in any file here: the values in <see cref="ValleyScenes"/> are ours.
/// </summary>
public static partial class GameStateEndpoints
{
    internal const string DarkTalismanScene = "dark_talisman", KrobusUnseal = "krobusUnseal", HasDarkTalisman = "hasDarkTalisman",
        WitchStatueGone = "witchStatueGone", HenchmanMet = "Henchman1", HenchmanGone = "henchmanGone", BouncerGone = "bouncerGone",
        CarolineTea = "CarolineTea";
    private const int CaveCarrot = 78, LargemouthBass = 136, VoidMayonnaise = 308;

    /// <summary>A visit or scene: where, from when until when, only in fair weather, what else it needs and what it leaves.</summary>
    private sealed record ValleyScene(string Location, int From, int Until, bool Fair, Func<StateDocument, bool> Ready,
        Func<StateDocument, GameDb, IItemCatalog, string?> Finish, string[] Met);

    private static bool Hearts(StateDocument doc, string npc, int hearts) =>
        doc.Progress.FriendshipPoints.GetValueOrDefault(npc) >= hearts * 250;

    private static readonly Dictionary<string, ValleyScene> ValleyScenes = new(StringComparer.Ordinal)
    {
        // Evelyn's cookies.
        ["19"] = new("JoshHouse", 900, 2000, false, doc => Hearts(doc, "Evelyn", 4),
            (doc, _, _) => { CookingOf(doc).LearnedRecipes.Add("Cookies"); return null; }, ["Evelyn"]),
        // Linus's bait.
        ["26"] = new("Mountain", 2000, 2400, false, doc => Hearts(doc, "Linus", 4), (doc, _, _) => Learn(doc, "Wild Bait"), ["Linus"]),
        // Evelyn's Garden Pot, once the greenhouse stands again; Gus's Mini-Jukebox.
        ["900553"] = new("Farm", 600, 1200, true, doc => doc.Progress.Milestones.RewardArrived("pantry", doc.GameDay),
            (doc, _, items) => Learn(doc, "Garden Pot") ?? GiveUnlessOwned(doc, items, "big_craftable_62"), ["Evelyn"]),
        ["980558"] = new("Farm", 600, 1200, true, doc => Hearts(doc, "Gus", 5),
            (doc, _, items) => Learn(doc, "Mini-Jukebox") ?? GiveUnlessOwned(doc, items, "big_craftable_209"), ["Gus"]),
        // Haley's photographs among Marnie's cows (Minigames/HaleyCowPictures).
        ["14"] = new("Forest", 1000, 1600, true, doc => Hearts(doc, "Haley", 8) && new FarmDate(doc.GameDay).Season != "winter",
            (_, _, _) => null, ["Haley"]),
        // Tea in Caroline's sunroom: the next day's letter teaches the Tea Sapling.
        ["caroline_tea"] = new("Sunroom", 900, 1700, false, doc => Hearts(doc, "Caroline", 2),
            (doc, _, _) => { doc.Progress.Milestones.MailForTomorrow(CarolineTea, doc.GameDay); return null; }, ["Caroline"]),
        // Quest 21: Marnie asks for a Cave Carrot, and is glad when it comes into her shop.
        ["marnie_carrot"] = new("Farm", 600, 1200, true, doc => Hearts(doc, "Marnie", 3), (doc, _, _) => Begins(doc, StoryQuests.MarniesRequest), ["Marnie"]),
        ["marnie_carrot_given"] = new("AnimalShop", 900, 1900, false, doc => Asks(doc, StoryQuests.MarniesRequest), (doc, db, _) =>
        {
            if (!TakeOne(doc, CaveCarrot)) return "Bạn không mang Cave Carrot.";
            StoryQuests.Complete(doc.Progress, StoryQuests.MarniesRequest, doc.GameDay);
            AdjustFriendship(doc, db, "Marnie", 100);
            return null;
        }, ["Marnie"]),
        // Quest 22: dinner at Jodi's at seven, with a Largemouth Bass.
        ["jodi_dinner"] = new("Farm", 600, 1200, true, doc => Hearts(doc, "Jodi", 4), (doc, _, _) => Begins(doc, StoryQuests.FishCasserole), ["Jodi"]),
        ["jodi_dinner_served"] = new("SamHouse", 1900, 2100, false, doc => Asks(doc, StoryQuests.FishCasserole), (doc, _, _) =>
        {
            if (!TakeOne(doc, LargemouthBass)) return "Bạn không mang cá vược miệng rộng.";
            StoryQuests.Complete(doc.Progress, StoryQuests.FishCasserole, doc.GameDay);
            return null;
        }, ["Jodi", "Vincent"]),
        // Quest 28: the Wizard's magic ink, once the center is whole again (or Joja's projects are).
        [DarkTalismanScene] = new("Railroad", 600, 2600, false, doc => (doc.Progress.Milestones.Rooms.Count >= BundleAreas.Length ||
                AllJojaProjectsDone(doc)) && !doc.Progress.Milestones.Seen.Contains(MagicInkFlag),
            (doc, _, _) => Begins(doc, StoryQuests.DarkTalisman), ["Wizard"])
    };

    private static string? Learn(StateDocument doc, string recipe)
    {
        doc.Progress.LearnedShopRecipes.Add(recipe);
        return null;
    }

    private static string? Begins(StateDocument doc, int quest)
    {
        StoryQuests.Begin(doc.Progress, quest, doc.GameDay);
        return null;
    }

    private static bool Asks(StateDocument doc, int quest) =>
        doc.Progress.StoryQuests is { } state && StoryQuests.Open(state, quest) != null;

    /// <summary>Event.skipEvent: hasItemWithNameThatContains, else addItemByMenuIfNecessary (on the ground with a full bag).</summary>
    private static string? GiveUnlessOwned(StateDocument doc, IItemCatalog items, string id)
    {
        if (doc.Inventory.Any(stack => stack.ItemId == id) || !items.TryGet(id, out var item)) return null;
        return PutInto(doc.Inventory, doc.BagSize, item.Id, 1, item.MaxStack) == 0 &&
            !DropHeldItem(doc, new StackEntry { Slot = -1, ItemId = item.Id, Amount = 1 }) ? GameErrors.BagFull : null;
    }

    private static bool TakeOne(StateDocument doc, int index)
    {
        var stack = doc.Inventory.Find(stack => ShippingRules.IndexOf(stack.ItemId) == index && stack.Amount > 0);
        if (stack == null) return false;
        if (--stack.Amount == 0) doc.Inventory.Remove(stack);
        return true;
    }

    /// <summary>A scene of the table ended: its place, its hours and its conditions once more, then what it leaves behind.</summary>
    private static string? FinishValleyScene(StateDocument doc, MilestoneRequest input, GameDb db, IItemCatalog items, bool wetWeather)
    {
        var scene = ValleyScenes[input.Id!];
        if (input.Location != scene.Location || input.Time < scene.From || input.Time >= scene.Until || scene.Fair && wetWeather || !scene.Ready(doc))
            return "Chưa đủ điều kiện hoàn thành cắt cảnh.";
        if (scene.Finish(doc, db, items) is string error) return error;
        foreach (string npc in scene.Met) Meet(doc, npc);
        return null;
    }

    // ── Dark talisman, goblin, club door ─────────────────────────────────────────────────────

    /// <summary>
    /// NPC.checkAction (Krobus with quest 28, the Henchman), the chest of the bug lair (31, 5), the statue before the
    /// witch's cave (Railroad.checkAction, tile 287) and the Bouncer who is shown the club card.
    /// </summary>
    private static string? TakeStoryStep(StateDocument doc, StoryStepRequest input)
    {
        var seen = doc.Progress.Milestones.Seen;
        const string near = "Hãy lại gần hơn.", nothing = "Không có gì xảy ra.";
        switch (input.Step)
        {
            case "krobus":
                if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Sewer", 31, 17, 4f)) return near;
                if (!Asks(doc, StoryQuests.DarkTalisman)) return nothing;
                StoryQuests.Remove(doc.Progress, StoryQuests.DarkTalisman);
                seen.Add(KrobusUnseal);
                return null;
            case "talisman":
                if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "BugLand", 31, 5, 3f)) return near;
                if (!seen.Contains(KrobusUnseal)) return nothing;
                seen.Add(HasDarkTalisman);
                return null;
            case "statue":
                if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Railroad", 54, 35, 3f)) return near;
                if (!seen.Contains(HasDarkTalisman)) return nothing;
                seen.Add(WitchStatueGone);
                return null;
            case "goblin" or "goblin_gift":
                if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "WitchSwamp", 20, 29, 3f)) return near;
                if (seen.Contains(HenchmanGone)) return null;
                if (input.Step == "goblin")
                {
                    if (seen.Add(HenchmanMet)) StoryQuests.Begin(doc.Progress, StoryQuests.GoblinProblem, doc.GameDay);
                    return null;
                }
                var held = doc.Inventory.Find(stack => stack.Slot == input.Slot && stack.Amount > 0);
                if (held == null || ShippingRules.IndexOf(held.ItemId) != VoidMayonnaise) return "Hắn không thèm món đó.";
                if (--held.Amount == 0) doc.Inventory.Remove(held);
                StoryQuests.Remove(doc.Progress, StoryQuests.GoblinProblem);
                seen.Add(HenchmanGone);
                return null;
            case "bouncer":
                if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "SandyHouse", 17, 3, 3f)) return near;
                if (!seen.Contains("hasClubCard")) return "Bạn không có thẻ câu lạc bộ.";
                seen.Add(BouncerGone);
                return null;
            default:
                return "Hành động không hợp lệ.";
        }
    }

    /// <summary>A save that already holds the magic ink has the talisman, the statue and the goblin behind it.</summary>
    private static void AdoptDarkTalisman(StateDocument doc)
    {
        var seen = doc.Progress.Milestones.Seen;
        if (!seen.Contains(MagicInkFlag) || seen.Contains(HenchmanGone)) return;
        foreach (string flag in new[] { DarkTalismanScene, KrobusUnseal, HasDarkTalisman, WitchStatueGone, HenchmanMet, HenchmanGone }) seen.Add(flag);
        StoryQuests.Remove(doc.Progress, StoryQuests.DarkTalisman);
        StoryQuests.Remove(doc.Progress, StoryQuests.GoblinProblem);
    }

    // ── The Trash Bear ───────────────────────────────────────────────────────────────────────

    /// <summary>TrashBear: "trashBear1", "trashBear2", "trashBear3" and "trashBearDone" as a count; 4 cleans up the town.</summary>
    internal const int TrashBearDone = 4;
    private const int TrashBearX = 102, TrashBearY = 95;

    /// <summary>Forest.resetSharedState: from the third year, on a dry day without a festival, until he has had his four things.</summary>
    private static bool TrashBearHere(StateDocument doc)
    {
        var date = new FarmDate(doc.GameDay);
        return date.Year > 2 && (doc.Progress.Secrets?.TrashBear ?? 0) < TrashBearDone &&
            !FarmWeather.IsRain(WeatherForDay(doc.UserId, doc.GameDay)) &&
            !EventCalendar.Value.On(date).Any(entry => entry.kind == "festival" && entry.id != "night_market" && entry.IsDue(date));
    }

    /// <summary>TrashBear.updateItemWanted: two things of the season (Utility.getRandomPureSeasonalItem), then two dishes.</summary>
    internal static int TrashBearWants(int seed, string season, int given)
    {
        int addition = 777111 + given;
        if (given > 1) return CookingRecipeBook.Every[new Random(seed + addition).Next(CookingRecipeBook.Every.Count)].Output;
        int[] goods = season switch
        {
            "spring" => [16, 18, 20, 22, 129, 131, 132, 136, 137, 142, 143, 145, 147, 148, 152],
            "summer" => [128, 130, 131, 132, 136, 138, 142, 144, 145, 146, 149, 150, 155, 396, 398, 402],
            "fall" => [404, 406, 408, 410, 129, 131, 132, 136, 137, 139, 140, 142, 143, 148, 150, 154, 155],
            _ => [412, 414, 416, 418, 130, 131, 132, 136, 140, 141, 143, 144, 146, 147, 150, 151, 154]
        };
        return goods[new Random(seed + addition).Next(goods.Length)];
    }

    private static int TrashBearWants(StateDocument doc) => TrashBearWants(QuestJournal.SeedFor(doc.UserId),
        new FarmDate(doc.GameDay).Season, doc.Progress.Secrets?.TrashBear ?? 0);

    /// <summary>The bag id of what he wants today, or "" when he is not in the forest.</summary>
    private static string TrashBearItem(StateDocument doc, IItemCatalog items) =>
        TrashBearHere(doc) ? OrderItemId(TrashBearWants(doc), items) : "";

    private static string? FeedTrashBear(StateDocument doc, int slot)
    {
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Forest", TrashBearX, TrashBearY, 3.5f)) return "Hãy lại gần con gấu hơn.";
        if (!TrashBearHere(doc)) return "Con gấu không ở đây.";
        var held = doc.Inventory.Find(stack => stack.Slot == slot && stack.Amount > 0);
        if (held == null || held.ItemId.StartsWith("big_craftable_", StringComparison.Ordinal) ||
            ShippingRules.IndexOf(held.ItemId) != TrashBearWants(doc)) return "Con gấu không muốn món này.";
        if (--held.Amount == 0) doc.Inventory.Remove(held);
        Secrets(doc).TrashBear++;
        return null;
    }

    private static void MapValleyStory(WebApplication app)
    {
        app.MapPost("/api/game/story-step", async (HttpRequest request, StoryStepRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => TakeStoryStep(doc, input)));
        app.MapPost("/api/game/secrets/trash-bear", async (HttpRequest request, SecretItemRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => FeedTrashBear(doc, input.Slot)));
    }
}

/// <summary>"krobus", "talisman", "statue", "goblin", "goblin_gift" (with the held slot) or "bouncer".</summary>
public sealed record StoryStepRequest(Guid RequestId, string? Step, int Slot = -1);
