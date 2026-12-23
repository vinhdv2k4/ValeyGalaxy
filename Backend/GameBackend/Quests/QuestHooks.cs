/// <summary>
/// What every game request does to the quests: the things a farmer got, caught and killed in it are counted once here
/// (Utility.checkItemFirstInventoryAdd, Farmer.caughtFish, GameLocation.monsterDrop call the quests and the special
/// orders from many places in the original), then the story quests move on.
/// </summary>
public static partial class GameStateEndpoints
{
    /// <summary>The farmer's things before a request, to see what is new after it.</summary>
    private sealed record QuestMark(Dictionary<string, long> Owned, Dictionary<string, int> Fish, Dictionary<string, int> Kills);

    private static QuestMark MarkQuests(StateDocument doc) => new(OwnedItems(doc),
        new(doc.Progress.FishCaught), new(doc.Progress.MonstersKilled, StringComparer.Ordinal));

    /// <summary>
    /// Everything that has been in the bag once (Item.HasBeenInInventory) wherever it is now: moving it about, dropping
    /// it, selling it and buying it back or taking it out of a drop box is no new item.
    /// </summary>
    private static Dictionary<string, long> OwnedItems(StateDocument doc)
    {
        var owned = new Dictionary<string, long>(StringComparer.Ordinal);
        void Note(string id, long amount)
        {
            if (!string.IsNullOrEmpty(id) && amount > 0) owned[id] = owned.GetValueOrDefault(id) + amount;
        }
        void NoteAll(IEnumerable<StackEntry>? stacks)
        {
            foreach (var stack in stacks ?? []) if (stack != null) Note(stack.ItemId, stack.Amount);
        }
        var progress = doc.Progress;
        NoteAll(doc.Inventory);
        foreach (var chest in doc.Chests) NoteAll(chest.Slots);
        if (progress.HeldItem is { } held) Note(held.ItemId, held.Amount);
        foreach (var entry in doc.Shipping) Note(entry.ItemId, entry.Amount);
        foreach (var drop in progress.FruitTreeDrops) Note(drop.ItemId, Math.Min(drop.Held, drop.Amount));
        foreach (var item in progress.ShopVisit?.Items ?? []) Note(item.ItemId, item.Amount);
        NoteAll(progress.ItemsLostLastDeath);
        if (progress.RecoveredItem is { } recovered) Note(recovered.ItemId, recovered.Amount);
        if (progress.SlingshotAmmo is { } ammo) Note(ammo.ItemId, ammo.Amount);
        foreach (var hopper in progress.MillHoppers?.Values ?? Enumerable.Empty<List<StackEntry>>()) NoteAll(hopper);
        NoteAll(progress.SpecialOrders?.Returned);
        NoteAll(progress.GrangeDisplay);
        foreach (var order in progress.SpecialOrders?.Active ?? []) NoteAll(order.Donated);
        return owned;
    }

    private static void AfterQuestAction(StateDocument doc, QuestMark before, GameDb db)
    {
        var progress = doc.Progress;
        foreach (var (id, amount) in OwnedItems(doc))
        {
            long gained = amount - before.Owned.GetValueOrDefault(id);
            if (gained <= 0) continue;
            int index = ShippingRules.IndexOf(id), count = (int)Math.Min(gained, int.MaxValue);
            // Quest types 9 (ItemHarvestQuest) and 10 (ResourceCollectionQuest).
            if (index == 24) StoryQuests.Count(progress, StoryQuests.GettingStarted, count, doc.GameDay);
            if (index == 334) StoryQuests.Count(progress, StoryQuests.Smelting, count, doc.GameDay);
            QuestJournal.OnResourceCollected(progress, RecipeIngredients.BaseId(id), count);
            if (index == SpecialOrders.Cloth) progress.Milestones.MailForTomorrow(SpecialOrders.ClothFound, doc.GameDay);
            if (index == SpecialOrders.Ectoplasm && SpecialOrders.Running(progress, "Wizard") != null)
                progress.Milestones.MailForTomorrow(SpecialOrders.EctoplasmDrop, doc.GameDay);
            if (index == SpecialOrders.PrismaticJelly && SpecialOrders.Running(progress, "Wizard2") != null)
                progress.Milestones.MailForTomorrow(SpecialOrders.PrismaticJellyDrop, doc.GameDay);
            SpecialOrders.Count(progress, OrderGoal.Collect, id, gained);
        }
        foreach (var (fish, caught) in progress.FishCaught)
            SpecialOrders.Count(progress, OrderGoal.Fish, "fish_" + fish, caught - before.Fish.GetValueOrDefault(fish));
        foreach (var (name, killed) in progress.MonstersKilled)
        {
            int more = killed - before.Kills.GetValueOrDefault(name);
            if (more <= 0) continue;
            // SlayMonsterQuest compares by name: "Frost Jelly" and "Sludge" are no Green Slimes.
            if (name.Contains("Green Slime", StringComparison.Ordinal))
                StoryQuests.Count(progress, StoryQuests.SlayTenSlimes, more, doc.GameDay);
            SpecialOrders.Count(progress, OrderGoal.Slay, name, more);
        }
        GiveOrderRewards(doc, db);
        AdvanceStoryQuests(doc, db);
        SendNeighborPrizes(doc);
    }

    /// <summary>Stats.checkForQuestAchievements: the Mayor's letters with a prize, at 10 and 40 quests.</summary>
    private static void SendNeighborPrizes(StateDocument doc)
    {
        if (doc.Progress.HelpWantedCompleted >= 40) doc.Progress.Milestones.MailForTomorrow("quest35", doc.GameDay);
        if (doc.Progress.HelpWantedCompleted >= 10) doc.Progress.Milestones.MailForTomorrow("quest10", doc.GameDay);
    }

    /// <summary>
    /// The quests that begin or end with something the save already remembers, in the order the game comes to them.
    /// </summary>
    private static void AdvanceStoryQuests(StateDocument doc, GameDb? db)
    {
        var progress = doc.Progress;
        var milestones = progress.Milestones;
        int day = doc.GameDay;
        void Begin(int id) => StoryQuests.Begin(progress, id, day);
        bool End(int id) => StoryQuests.Complete(progress, id, day);

        // Game1.loadForNewGame: every new farmer starts with "Introductions".
        Begin(StoryQuests.Introductions);
        if (StoryQuests.Open(progress.StoryQuests!, StoryQuests.Introductions) != null &&
            StoryQuests.Greeted(progress) >= StoryQuests.Townspeople.Length && End(StoryQuests.Introductions) && db != null)
        {
            // SocializeQuest.checkIfComplete: everyone the farmer knows likes them 100 points better.
            foreach (string npc in progress.FriendshipPoints.Keys.Union(progress.MetNpcs, StringComparer.Ordinal).ToArray())
                if (progress.FriendshipPoints.GetValueOrDefault(npc) < 2729) AdjustFriendship(doc, db, npc, 100);
        }
        // Chest.checkForAction: the seeds left in the farmhouse.
        if (milestones.Seen.Contains("starter_gift")) Begin(StoryQuests.GettingStarted);
        if (progress.RanchHomes.Any(home => home.Kind == "Coop" && home.LevelOn(day) >= 1)) End(StoryQuests.RaisingAnimals);
        foreach (int crafting in new[] { StoryQuests.Advancement, StoryQuests.ForgingAhead })
            if (StoryQuests.Open(progress.StoryQuests!, crafting) is { } quest &&
                progress.CraftCounts.GetValueOrDefault(StoryQuests.CraftedRecipe(crafting)!) > quest.CraftedBefore) End(crafting);
        if (progress.DailyEvents.ContainsKey("spring_2_1")) Begin(StoryQuests.ToTheBeach);
        if (progress.DailyEvents.ContainsKey("willy_rod")) End(StoryQuests.ToTheBeach);
        if (milestones.Seen.Contains("furnace_blueprint")) Begin(StoryQuests.ForgingAhead);

        // The mine: Marlon's sword, MineShaft.addLevelChests on floors 5, 40 and 120, the Skull Key and its door.
        if (progress.DailyEvents.ContainsKey("marlon_sword")) Begin(StoryQuests.ExploreTheMine);
        if (doc.DeepestMineFloor >= 5)
        {
            End(StoryQuests.ExploreTheMine);
            milestones.MailForTomorrow(GuildQuestLetter, day);
        }
        if (doc.DeepestMineFloor >= 40) End(StoryQuests.DeeperInTheMine);
        if (doc.DeepestMineFloor >= 120) End(StoryQuests.ToTheBottom);
        if (progress.ClaimedMineChests.Contains(120)) Begin(StoryQuests.TheSkullKey);
        if (milestones.Seen.Contains("skull_door"))
        {
            End(StoryQuests.TheSkullKey);
            milestones.MailForTomorrow(SkullCaveLetter, day);
        }
        // MineShaft.CheckForQiChallengeCompletion.
        if (doc.DeepestMineFloor >= 145 && End(StoryQuests.QisChallenge)) milestones.MailForTomorrow(QiChallengeLetter, day);

        AdoptDarkTalisman(doc);
        // "Rat Problem" is dropped when the Junimo note is opened or the farmer joins Joja; the Wizard's letter
        // brings "Meet The Wizard", done on entering his tower.
        if (progress.DailyEvents.ContainsKey("community_center")) Begin(StoryQuests.RatProblem);
        if (progress.DailyEvents.ContainsKey("junimo_scroll") || IsJojaMember(doc)) StoryQuests.Remove(progress, StoryQuests.RatProblem);
        if (progress.DailyEvents.ContainsKey("wizardJunimoNote")) Begin(StoryQuests.MeetTheWizard);
        if (progress.DailyEvents.ContainsKey("junimo_language")) End(StoryQuests.MeetTheWizard);
    }

    /// <summary>
    /// A save from before the story quests: those already behind the farmer are taken as done, without their gold; the
    /// others join the journal.
    /// </summary>
    private static void AdoptStoryQuests(StateDocument doc)
    {
        var progress = doc.Progress;
        if (progress.StoryQuests != null) return;
        progress.StoryQuests = new();
        bool newFarmer = doc.GameDay == 1;
        void Past(int id) => progress.StoryQuests!.Taken.Add(id);
        if (!newFarmer)
        {
            if (progress.BasicShipped.ContainsKey("24") || progress.RanchHomes.Count > 0 || doc.Inventory.Any(stack => ShippingRules.IndexOf(stack.ItemId) == 24))
            {
                Past(StoryQuests.GettingStarted);
                if (progress.RanchHomes.Any(home => home.Kind == "Coop")) Past(StoryQuests.RaisingAnimals);
                else StoryQuests.Begin(progress, StoryQuests.RaisingAnimals, doc.GameDay);
                if (progress.CraftCounts.ContainsKey("Scarecrow")) Past(StoryQuests.Advancement);
                else StoryQuests.Begin(progress, StoryQuests.Advancement, doc.GameDay);
            }
            if (StoryQuests.Greeted(progress) >= StoryQuests.Townspeople.Length)
            {
                Past(StoryQuests.Introductions);
                if (progress.GiftedItems.Count > 0) Past(StoryQuests.WinFriends);
                else StoryQuests.Begin(progress, StoryQuests.WinFriends, doc.GameDay);
            }
            if (progress.CraftCounts.ContainsKey("Furnace")) { Past(StoryQuests.ForgingAhead); Past(StoryQuests.Smelting); }
            if (progress.MonstersKilled.GetValueOrDefault("Green Slime") >= 10 && doc.DeepestMineFloor >= 5)
            {
                Past(StoryQuests.SlayTenSlimes);
                progress.Milestones.Seen.Add(GuildQuestLetter);
                progress.StoryQuests.LettersRead.Add(GuildQuestLetter);
                StoryQuests.Begin(progress, StoryQuests.EnterTheGuild, doc.GameDay);
            }
        }
        AdvanceStoryQuests(doc, null);
        if (!newFarmer) foreach (var quest in progress.StoryQuests.Log.Where(quest => quest.Completed).ToArray()) progress.StoryQuests.Log.Remove(quest);
    }

    /// <summary>GoSomewhereQuest: entering the Wizard's tower or the Adventurer's Guild ends its quest.</summary>
    private static string? ArriveForQuest(StateDocument doc, string? location)
    {
        if (string.IsNullOrEmpty(location) || !WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, location)) return GameErrors.PositionNotSynced;
        if (location == "WizardHouse") StoryQuests.Complete(doc.Progress, StoryQuests.MeetTheWizard, doc.GameDay);
        if (location == "AdventureGuild") StoryQuests.Complete(doc.Progress, StoryQuests.EnterTheGuild, doc.GameDay);
        return null;
    }

    // ── Mr. Qi's scavenger hunt ──────────────────────────────────────────────────────────────

    /// <summary>
    /// GameLocation.performAction "TunnelSafe", "RailroadBox", ManorHouse "MayorFridge", "SandDragon" and "LumberPile": the
    /// place, the thing it asks for (object index and how many), the mail flag it sets and the one it needs, the
    /// quest it ends and the one it begins.
    /// </summary>
    private sealed record QiStep(string Id, string Location, int X, int Y, int Item, int Amount, string Flag, string Needs, int Ends, int Begins);

    private static readonly QiStep[] QiSteps =
    [
        new("tunnel", "Tunnel", 17, 6, 787, 1, "TH_Tunnel", "", 0, 2),
        new("railroad", "Railroad", 45, 40, 394, 1, "TH_Railroad", "TH_Tunnel", 2, 3),
        new("fridge", "ManorHouse", 9, 4, 284, 10, "TH_MayorFridge", "TH_Railroad", 3, 4),
        new("dragon", "Desert", 10, 36, 768, 1, "TH_SandDragon", "TH_MayorFridge", 4, 5),
        new("lumber", "Farm", 67, 15, -1, 0, "TH_LumberPile", "TH_SandDragon", 5, 0)
    ];

    private static string? TakeQiStep(StateDocument doc, string? id, int slot)
    {
        var step = Array.Find(QiSteps, step => step.Id == id);
        if (step == null) return "Hành động không hợp lệ.";
        var seen = doc.Progress.Milestones.Seen;
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, step.Location, step.X, step.Y, 4f)) return "Hãy lại gần hơn.";
        if (seen.Contains(step.Flag)) return null;
        if (step.Needs.Length > 0 && !seen.Contains(step.Needs)) return "Không có gì ở đây cả.";
        if (step.Item >= 0)
        {
            // The thing is in the farmer's hand, any quality; the ten beets only have to be in the bag.
            var held = doc.Inventory.Find(stack => stack.Slot == slot && stack.Amount > 0);
            if (step.Amount == 1 && (held == null || ShippingRules.IndexOf(held.ItemId) != step.Item)) return "Bạn không cầm đúng thứ cần đặt vào đây.";
            var stacks = doc.Inventory.Where(stack => ShippingRules.IndexOf(stack.ItemId) == step.Item)
                .OrderByDescending(stack => stack.Slot == slot).ThenBy(stack => stack.Slot).ToArray();
            if (stacks.Sum(stack => stack.Amount) < step.Amount) return $"Cần {step.Amount} cái.";
            int left = step.Amount;
            foreach (var stack in stacks)
            {
                int taken = Math.Min(left, stack.Amount);
                stack.Amount -= taken;
                left -= taken;
                if (stack.Amount == 0) doc.Inventory.Remove(stack);
                if (left == 0) break;
            }
        }
        seen.Add(step.Flag);
        // Farmer.hasClubCard: SpecialItem(2), no object in the bag.
        if (step.Id == "lumber") seen.Add("hasClubCard");
        StoryQuests.Remove(doc.Progress, step.Ends);
        if (step.Begins > 0) StoryQuests.Begin(doc.Progress, step.Begins, doc.GameDay);
        return null;
    }

    // ── Letters of quests and orders ─────────────────────────────────────────────────────────

    private const string GuildQuestLetter = "guildQuest", SkullCaveLetter = "skullCave", QiChallengeLetter = "QiChallengeComplete";

    /// <summary>Data/mail "%item": what opening the letter gives: gold, a quest, a recipe or one of these things.</summary>
    private sealed record LetterGift(int Gold = 0, int Quest = 0, string Recipe = "", (string Item, int Amount)[]? Items = null);

    private static readonly Dictionary<string, LetterGift> QuestLetters = new(StringComparer.Ordinal)
    {
        [GuildQuestLetter] = new(Quest: StoryQuests.SlayTenSlimes),
        [SkullCaveLetter] = new(Quest: StoryQuests.QisChallenge),
        [QiChallengeLetter] = new(10_000),
        ["quest10"] = new(500), ["quest35"] = new(2500),
        ["willyBugWadCutscene"] = new(Recipe: "Quality Bobber"), ["pamNewChannel"] = new(),
        ["MSB_Pierre"] = new(Items: [("big_craftable_248", 1)]), ["MSB_Lewis"] = new(Items: [("big_craftable_248", 1)]),
        ["emilyStones"] = new(Items: [("big_craftable_247", 1)]), ["georgeGifts"] = new(Items: [("big_craftable_246", 1)]),
        ["gusGiantOmelet"] = new(Items: [("big_craftable_216", 1)]),
        ["DemetriusReward"] = new(Recipe: "Farm Computer"), ["WizardReward"] = new(Recipe: "Monster Musk"),
        ["WizardReward2"] = new(Recipe: "Mini-Obelisk"), ["ClintReward"] = new(Recipe: "Geode Crusher"),
        ["ClintReward2"] = new(Items: [("object_286", 10), ("object_287", 5), ("object_231", 3)]),
        [CarolineTea] = new(Recipe: "Tea Sapling"),
        ["linusTrashCleanup"] = new(Recipe: "Fiber Seeds"), ["robinResource"] = new(Recipe: "Stone Chest"),
        [SpecialOrders.GuntherBones] = new(Recipe: "Bone Mill")
    };

    /// <summary>The letters of quests and special orders waiting in the mailbox.</summary>
    private static string[] WaitingQuestLetters(StateDocument doc) => QuestLetters.Keys.Where(id =>
        doc.Progress.Milestones.MailReceived(id, doc.GameDay) && doc.Progress.StoryQuests?.LettersRead.Contains(id) != true).ToArray();

    /// <summary>LetterViewerMenu: opening the letter; its gift is taken with it, so a full bag leaves it closed.</summary>
    private static string? ReadQuestLetter(StateDocument doc, string? id, IItemCatalog items)
    {
        if (id == null || !WaitingQuestLetters(doc).Contains(id)) return "Không có thư.";
        var gift = QuestLetters[id];
        if (gift.Items is { Length: > 0 })
        {
            // "%item id" with several choices takes one of them at random.
            var (item, amount) = gift.Items[new Random(HashCode.Combine(QuestJournal.SeedFor(doc.UserId), doc.GameDay)).Next(gift.Items.Length)];
            if (GrantEventItem(doc, items, item, amount) is string error) return error;
            doc.LetterGift = new StackEntry { ItemId = item, Amount = amount };
        }
        if (gift.Gold > 0)
        {
            if (doc.Money > MoneyLimit - gift.Gold) return "Đã đạt giới hạn tiền.";
            doc.Gain(gift.Gold, MoneyReason.Letter);
            Earn(doc, gift.Gold);
        }
        if (gift.Recipe.Length > 0) doc.Progress.LearnedShopRecipes.Add(gift.Recipe);
        if (gift.Quest > 0) StoryQuests.Begin(doc.Progress, gift.Quest, doc.GameDay);
        doc.Progress.StoryQuests!.LettersRead.Add(id);
        return null;
    }
}
