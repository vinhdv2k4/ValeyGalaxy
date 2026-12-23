using System.Text.Json;

// Progress that the current server can verify from its own transactions.
public sealed class PlayerProgress
{
    /// <summary>The save's version (SaveMigrations.cs); 0 in saves from before it.</summary>
    public int SaveVersion { get; set; }
    public bool LegacyHydrated { get; set; }
    /// <summary>When the last day ended, so a modified client cannot fast-forward days.</summary>
    public DateTime? LastDayAdvancedUtc { get; set; }
    /// <summary>The latest minute a machine request used, and its day (Machines.cs): the clock cannot be turned back.</summary>
    public int MachineClockDay { get; set; }
    public int MachineClockMinute { get; set; }
    public HashSet<int> Achievements { get; set; } = new();
    public Dictionary<string, int> FishCaught { get; set; } = new();
    /// <summary>Farmer.fishCaught[index][1]: the longest of each fish caught.</summary>
    public Dictionary<string, int> FishSizes { get; set; } = new();
    public HashSet<string> CraftedRecipes { get; set; } = new();
    /// <summary>Farmer.craftingRecipes' values: how many items each recipe has made (old saves: 1 for each crafted).</summary>
    public Dictionary<string, int> CraftCounts { get; set; } = new(StringComparer.Ordinal);
    /// <summary>CraftingPage.heldItem: the item on the cursor of an open crafting or cooking menu (Slot -1).</summary>
    public StackEntry? HeldItem { get; set; }
    public HashSet<string> LearnedShopRecipes { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> BasicShipped { get; set; } = new();
    /// <summary>
    /// Farm.lastItemShipped was taken back (or the bin was never used): nothing more can come out of the bin
    /// until something else is shipped.
    /// </summary>
    public bool LastShippedTaken { get; set; }
    public Dictionary<string, int> FriendshipPoints { get; set; } = new();
    public HashSet<int> ClaimedMineChests { get; set; } = new();
    public int HouseUpgradeDay { get; set; }
    /// <summary>House upgrades finished before the one due on HouseUpgradeDay (old saves: 0).</summary>
    public int HouseLevelBase { get; set; }
    public int TrashCanLevel { get; set; }
    /// <summary>Game1.stats.GeodesCracked: seeds Clint's geode treasure.</summary>
    public int GeodesCracked { get; set; }
    /// <summary>Stardrops eaten from the bag (the Fair's); the mine's floor-100 Stardrop is counted by its chest.</summary>
    public int StardropsEaten { get; set; }
    /// <summary>Crop fairy visits won on the leaderboard, each spent on a night with crops growing.</summary>
    public int FairyVisitsPending { get; set; }
    public FairyVisitRecord? LastFairyVisit { get; set; }
    /// <summary>The night's world-change event (a Community Center repair), shown before waking.</summary>
    public NightEventRecord? LastNightEvent { get; set; }
    /// <summary>Trash cans and random night events (Secrets.cs). Null on old saves.</summary>
    public SecretsState? Secrets { get; set; }
    /// <summary>Farmer.emoteFavorites: the eight emotes of the menu (FarmerEmotes.cs). Null until one is changed.</summary>
    public string[]? EmoteFavorites { get; set; }
    public Dictionary<int, List<int>> BundleDonations { get; set; } = new();
    public HashSet<int> BundlesComplete { get; set; } = new();
    public List<int> BundleRewardsPending { get; set; } = new();
    /// <summary>JunimoNoteMenu.partialDonationComponents: an ingredient of the open bundle not full yet.</summary>
    public BundlePartial? BundlePartial { get; set; }
    /// <summary>Town.daysUntilCommunityUpgrade as the day it is done; 0 with none ordered.</summary>
    public int CommunityUpgradeDay { get; set; }
    public ToolUpgradeOrder? ToolUpgrade { get; set; }
    public Dictionary<string, NaturalResourceState> NaturalResources { get; set; } = new();
    /// <summary>Debris Farm.spawnWeedsAndStones put on the farm (FarmDebris.cs).</summary>
    public List<FarmDebrisState> FarmDebris { get; set; } = new();
    /// <summary>The morning spreading weeds destroyed something on the farm ("Farm_WeedsDestruction").</summary>
    public int WeedsDestroyedDay { get; set; }
    /// <summary>The morning a fruit tree could not grow ("UI:FruitTree_Warning"), naming its fruit.</summary>
    public FruitTreeWarning? FruitTreeWarning { get; set; }
    /// <summary>The farm map's grass markers have been turned into FarmDebris grass (AdoptMarkerGrass).</summary>
    public bool MarkerGrassAdopted { get; set; }
    public Dictionary<int, FarmSoilTile> FarmSoil { get; set; } = new();
    /// <summary>Stats.DirtHoed: tiles tilled so far (seeds the clay roll, GameLocation.checkForBuriedItem).</summary>
    public int DirtHoed { get; set; }
    public Dictionary<string, RanchConstruction> RanchBuildings { get; set; } = new();
    public List<RanchBuilding> RanchHomes { get; set; } = new();
    public List<RanchProduct> RanchProducts { get; set; } = new();
    public int PiecesOfHay { get; set; }
    public List<PlacedObject> PlacedObjects { get; set; } = new();
    /// <summary>Fruit trees on the Farm and in the Greenhouse (FruitTrees.cs).</summary>
    public List<FruitTreeState> FruitTrees { get; set; } = new();
    /// <summary>Items lying under fruit trees until picked up or cleared overnight.</summary>
    public List<FruitTreeDrop> FruitTreeDrops { get; set; } = new();
    /// <summary>Recipes learned outside CookingRecipeBook's rules and dishes cooked (Cooking.cs).</summary>
    public CookingState? Cooking { get; set; }
    /// <summary>Giant crops, crows and scarecrow counts (GiantCropsCrows.cs).</summary>
    public FarmPestState FarmPests { get; set; } = new();
    /// <summary>What each Mill was loaded with today, milled overnight (MillJunimo.cs). Null on old saves.</summary>
    public Dictionary<Guid, List<StackEntry>>? MillHoppers { get; set; }
    /// <summary>The Stable's horse: name, where it stands, rider and hat (StableHorse.cs). Null before the first stable.</summary>
    public HorseState? Horse { get; set; }
    /// <summary>Trees a squirrel shook today, "Location:x:y" -> day (Tree.hasSeed is gone once shaken; CritterShakes.cs). Null on old saves.</summary>
    public Dictionary<string, int>? TreeSeedsShaken { get; set; }
    /// <summary>What has fallen off each car of the train of <see cref="TrainDropsDay"/> (RailroadTrain.cs). Null on old saves.</summary>
    public Dictionary<int, int>? TrainDrops { get; set; }
    public int TrainDropsDay { get; set; }
    /// <summary>Each Fish Pond's fish, requests and bucket, by building id (FishPonds.cs). Null on old saves.</summary>
    public Dictionary<Guid, FishPondState>? FishPonds { get; set; }
    /// <summary>The last fishing attempt hooked in a Fish Pond: not counted in the fish collection.</summary>
    public Guid? FishPondAttempt { get; set; }
    /// <summary>Mail flag "FullCrabPond": the day a Crab pond first held 10 crabs (Willy's line for 14 days).</summary>
    public int? FullCrabPondDay { get; set; }
    /// <summary>Willy has said his FullCrabPond line and handed over the Pearl.</summary>
    public bool FullCrabPondHeard { get; set; }
    /// <summary>Farmer.dialogueQuestionsAnswered: the "$r" ids chosen (GameStateEndpoints.Dialogue.cs).</summary>
    public HashSet<int> DialogueAnswers { get; set; } = new();
    /// <summary>Mail flags of lines said once: the "$1" ids and "Abigail_Introduction".</summary>
    public HashSet<string> DialogueHeard { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Farmer.activeDialogueEvents begun by an event, and the day they began.</summary>
    public Dictionary<string, int> DialogueTopics { get; set; } = new(StringComparer.Ordinal);
    /// <summary>What a line may do once a day ("Sandy/Sat/item"), and the day it did.</summary>
    public Dictionary<string, int> DialogueDays { get; set; } = new(StringComparer.Ordinal);
    public List<RanchAnimal> RanchAnimals { get; set; } = new();
    /// <summary>QuestionEvent(2): a barn animal gave birth overnight; the baby waits for its name.</summary>
    public RanchBirth? PendingBirth { get; set; }
    /// <summary>Things sold to Pierre and Willy that they put back on sale (Shops/TownShops.cs). Null on old saves.</summary>
    public List<ShopShelfItem>? ShopShelf { get; set; }
    /// <summary>The open shop menu's buy-back list (Shops/ShopCounter.cs).</summary>
    public ShopVisit? ShopVisit { get; set; }
    public Dictionary<string, int> DailyEvents { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> FestivalScores { get; set; } = new(StringComparer.Ordinal);
    /// <summary>FarmerTeam.grangeDisplay on the day of the fair (Festivals/GrangeDisplay.cs). Null on every other day.</summary>
    public List<StackEntry>? GrangeDisplay { get; set; }
    public MilestoneProgress Milestones { get; set; } = new();
    // Weather set by an admin account for testing, by game day (FarmWeather values).
    public Dictionary<int, int> WeatherOverrides { get; set; } = new();
    // Farm rent taken automatically overnight, shown to the farmer when they wake up on that day.
    public RentCharge? LastRentCharge { get; set; }
    /// <summary>The gold of the day that ended last, shown at the end of the night (DaySummary.cs).</summary>
    public DaySummary? LastDaySummary { get; set; }
    /// <summary>Gold's worth of each farm good sold lately, by object index (Market.cs).</summary>
    public Dictionary<int, double> MarketSold { get; set; } = new();
    /// <summary>Crops and animal products taken on the farm and not sold yet, by object index (SeasonRanking.cs).</summary>
    public Dictionary<int, int> HomeGrown { get; set; } = new();
    /// <summary>What they sold for in season <see cref="RevenueSeason"/>, counted from the farm's first spring (0).</summary>
    public long SeasonRevenue { get; set; }
    public int RevenueSeason { get; set; }
    public MineKnockout? LastMineKnockout { get; set; }
    /// <summary>Farmer.itemsLostLastDeath: the stacks lost at the last knockout, offered by Marlon's recovery.</summary>
    public List<StackEntry> ItemsLostLastDeath { get; set; } = new();
    /// <summary>Farmer.recoveredItem: bought back from Marlon, sent by mail ("MarlonRecovery") the next day.</summary>
    public RecoveredItem? RecoveredItem { get; set; }
    // LevelUpMenu professions, 0-29 (skill * 6 + choice).
    public HashSet<int> Professions { get; set; } = new();
    /// <summary>
    /// Farmer.newLevels: skill levels reached since the last level-up screens, in the order gained. The night
    /// shows one LevelUpMenu each (a profession choice at 5 and 10) and removes it; until then its combat
    /// health and its recipes wait.
    /// </summary>
    public List<PendingLevel> NewLevels { get; set; } = new();
    /// <summary>Unique weapons already fished out of treasure chests (Neptune's Glaive 14, Broken Trident 51).</summary>
    public HashSet<int> SpecialItemsFound { get; set; } = new();
    /// <summary>The farmer's rod tier, bait and tackle.</summary>
    public FishingRodState FishingRod { get; set; } = new();
    /// <summary>Túi đạn của chạc ná (Slingshot.attachments[0]), hoặc null khi chưa nạp.</summary>
    public StackEntry? SlingshotAmmo { get; set; }
    /// <summary>Rings, boots and hat being worn.</summary>
    public EquipmentState Equipment { get; set; } = new();
    /// <summary>Lost books found (the library holds 21).</summary>
    public int LostBooksFound { get; set; }
    /// <summary>Farmer.archaeologyFound: artifact object indices the farmer has found.</summary>
    public HashSet<int> ArtifactsFound { get; set; } = new();
    /// <summary>LibraryMuseum.museumPieces: object indices donated, in the order they were given.</summary>
    public List<int> MuseumDonations { get; set; } = new();
    /// <summary>Museum rewards already collected from Gunther (Data/MuseumRewards keys).</summary>
    public HashSet<string> MuseumRewardsClaimed { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Which museum table each donated piece stands on (piece to index into MuseumTables).</summary>
    public Dictionary<int, int> MuseumPlacements { get; set; } = new();
    /// <summary>Farmer.mineralsFound: mineral object indices the farmer has held.</summary>
    public HashSet<int> MineralsFound { get; set; } = new();
    /// <summary>How many of each museum piece were found, and how many the farmer keeps now (the two dictionaries behind the count).</summary>
    public Dictionary<int, int> PiecesFound { get; set; } = new();
    public Dictionary<int, int> PiecesKept { get; set; } = new();
    // Daily forage picked today: "day/location/x/y".
    public HashSet<string> ForagePicked { get; set; } = new(StringComparer.Ordinal);
    /// <summary>The artifact spots (Object 590) in the ground of every map (ArtifactSpots.cs), once ArtifactSpotsReady.</summary>
    public List<ArtifactSpot> ArtifactSpots { get; set; } = new();
    public bool ArtifactSpotsReady { get; set; }
    /// <summary>Ground hoed off the farm today: "day/location/x/y" (plain ground again the next morning).</summary>
    public HashSet<string> GroundHoed { get; set; } = new(StringComparer.Ordinal);
    /// <summary>
    /// MineShaft.permanentMineChanges' platformContainersLeft: the barrels on the 257 platforms of a floor,
    /// counted on its first visit ever and lowered as they break; kept with the save.
    /// </summary>
    public Dictionary<int, int> MinePlatformBarrels { get; set; } = new();
    /// <summary>Stats.specificMonstersKilled: the monsters killed by name (the slayer goals count them).</summary>
    public Dictionary<string, int> MonstersKilled { get; set; } = new(StringComparer.Ordinal);
    public PassOutCharge? LastPassOutCharge { get; set; }
    /// <summary>The unread letters of whoever found the farmer passed out (mail "passedOut1" to "passedOut4").</summary>
    public List<PassOutLetter> PassOutLetters { get; set; } = new();
    /// <summary>Stats.QuestsCompleted: Help Wanted quests and special orders finished.</summary>
    public int HelpWantedCompleted { get; set; }
    /// <summary>Help Wanted quests in the journal.</summary>
    public List<DailyQuest> Quests { get; set; } = new();
    /// <summary>Today's Help Wanted posting.</summary>
    public QuestBoardState QuestBoard { get; set; } = new();
    /// <summary>Letter quests the farmer has looked at in the journal (no longer shown as new).</summary>
    public HashSet<string> QuestsViewed { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Data/Quests' story quests (Quests/StoryQuests.cs). Null on old saves.</summary>
    public StoryQuestState? StoryQuests { get; set; }
    /// <summary>The special-orders board and the orders taken from it (Quests/SpecialOrders.cs). Null on old saves.</summary>
    public SpecialOrderState? SpecialOrders { get; set; }
    /// <summary>Gold a letter's quest promised, waiting in the journal's reward box.</summary>
    public Dictionary<string, int> LetterQuestRewards { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Farmer.friendshipData's keys: villagers met by talking to them, in the order met.</summary>
    public List<string> MetNpcs { get; set; } = new();
    /// <summary>The day each villager was last talked to (Friendship.TalkedToToday).</summary>
    public Dictionary<string, int> TalkedOn { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Farmer.giftedItems: the objects each villager's taste is known for, by index, in the profile's gift log.</summary>
    public Dictionary<string, HashSet<int>> GiftedItems { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Farmer.secretNotesSeen (SecretNotes.cs).</summary>
    public HashSet<int> SecretNotesSeen { get; set; } = new();
    /// <summary>Villagers who took the bouquet (FriendshipStatus.Dating).</summary>
    public HashSet<string> Dating { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Villagers who turned the Mermaid's Pendant down once (Friendship.ProposalRejected).</summary>
    public HashSet<string> ProposalsRejected { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Villagers who have handed over grandpa's keepsake (GrandpaSecret).</summary>
    public HashSet<string> GrandpaKeepsakes { get; set; } = new(StringComparer.Ordinal);
    /// <summary>The farmer's spouse, who keeps no keepsake. Null until a marriage system sets it.</summary>
    public string? Spouse { get; set; }
    /// <summary>"good" or "bad" once the final choice has been made.</summary>
    public string? GrandpaEnding { get; set; }

    public static PlayerProgress FromJson(string? json)
    {
        PlayerProgress progress;
        try { progress = JsonSerializer.Deserialize<PlayerProgress>(json ?? "{}") ?? new(); }
        catch (JsonException) { progress = new(); }
        progress.Achievements ??= new();
        progress.FishCaught ??= new();
        progress.FishSizes ??= new();
        progress.CraftedRecipes ??= new();
        progress.CraftCounts ??= new(StringComparer.Ordinal);
        foreach (string recipe in progress.CraftedRecipes) progress.CraftCounts.TryAdd(recipe, 1);
        progress.LearnedShopRecipes ??= new(StringComparer.Ordinal);
        progress.BasicShipped ??= new();
        progress.FriendshipPoints ??= new();
        progress.ClaimedMineChests ??= new();
        progress.NaturalResources ??= new();
        progress.FarmDebris ??= new();
        progress.FarmSoil ??= new();
        progress.RanchBuildings ??= new();
        progress.RanchAnimals ??= new();
        progress.RanchHomes ??= new();
        progress.RanchProducts ??= new();
        progress.PlacedObjects ??= new();
        progress.FruitTrees ??= new();
        progress.FruitTreeDrops ??= new();
        progress.BundleDonations ??= new();
        progress.BundlesComplete ??= new();
        progress.BundleRewardsPending ??= new();
        MigrateRanch(progress);
        progress.DailyEvents ??= new(StringComparer.Ordinal);
        progress.DialogueAnswers ??= new();
        progress.DialogueHeard ??= new(StringComparer.Ordinal);
        progress.DialogueTopics ??= new(StringComparer.Ordinal);
        progress.DialogueDays ??= new(StringComparer.Ordinal);
        progress.FestivalScores ??= new(StringComparer.Ordinal);
        progress.Milestones ??= new();
        progress.WeatherOverrides ??= new();
        progress.Quests ??= new();
        progress.QuestBoard ??= new();
        progress.QuestsViewed ??= new(StringComparer.Ordinal);
        progress.LetterQuestRewards ??= new(StringComparer.Ordinal);
        progress.MetNpcs ??= new();
        progress.TalkedOn ??= new(StringComparer.Ordinal);
        progress.GiftedItems ??= new(StringComparer.Ordinal);
        progress.SecretNotesSeen ??= new();
        progress.Dating ??= new(StringComparer.Ordinal);
        progress.ProposalsRejected ??= new(StringComparer.Ordinal);
        progress.GrandpaKeepsakes ??= new(StringComparer.Ordinal);
        progress.Professions ??= new();
        progress.NewLevels ??= new();
        progress.SpecialItemsFound ??= new();
        progress.FishingRod ??= new();
        progress.FishingRod.TakenOffWear ??= new();
        progress.Equipment ??= new();
        progress.ArtifactsFound ??= new();
        progress.MuseumDonations ??= new();
        progress.MuseumRewardsClaimed ??= new(StringComparer.Ordinal);
        progress.MuseumPlacements ??= new();
        progress.MineralsFound ??= new();
        progress.PiecesFound ??= new();
        progress.PiecesKept ??= new();
        progress.ForagePicked ??= new(StringComparer.Ordinal);
        progress.ArtifactSpots ??= new();
        progress.GroundHoed ??= new(StringComparer.Ordinal);
        progress.MinePlatformBarrels ??= new();
        progress.MonstersKilled ??= new(StringComparer.Ordinal);
        progress.FarmPests ??= new();
        progress.ItemsLostLastDeath ??= new();
        progress.Milestones.Seen ??= new(StringComparer.Ordinal);
        progress.Milestones.Rooms ??= new(StringComparer.Ordinal);
        progress.Milestones.RoomDays ??= new(StringComparer.Ordinal);
        progress.Milestones.MailDays ??= new(StringComparer.Ordinal);
        return progress;
    }

    private static readonly Guid LegacyCoop = new("00000000-0000-0000-0000-00000000c0b1");
    private static readonly Guid LegacyBarn = new("00000000-0000-0000-0000-00000000ba51");

    // Older saves kept one building per kind on a fixed plot.
    private static void MigrateRanch(PlayerProgress progress)
    {
        foreach (var (kind, old) in progress.RanchBuildings)
        {
            if (progress.RanchHomes.Any(home => home.Kind == kind)) continue;
            (int x, int y) = kind == "Barn" ? (69, 19) : (51, 18);
            progress.RanchHomes.Add(new(kind == "Barn" ? LegacyBarn : LegacyCoop, kind, x, y, old.Level, old.TargetLevel, old.ReadyDay));
        }
        progress.RanchBuildings.Clear();
        for (int i = 0; i < progress.RanchAnimals.Count; i++)
        {
            var animal = progress.RanchAnimals[i];
            if (animal.Home != Guid.Empty && progress.RanchHomes.Any(home => home.Id == animal.Home)) continue;
            var home = progress.RanchHomes.FirstOrDefault(home => home.Kind == animal.Kind);
            if (home != null) progress.RanchAnimals[i] = animal with { Home = home.Id };
        }
    }
}

/// <summary>A Farmer.newLevels entry: a skill (0-4) and the level reached.</summary>
public sealed record PendingLevel(int Skill, int Level);

/// <summary>A tool at Clint's. Once ReadyDay comes, his letter waits in the mailbox until MailRead.</summary>
public sealed record ToolUpgradeOrder(string ItemId, int ReadyDay, bool MailRead = false);

public static class GameProgression
{
    // Stats.checkForShippingAchievements: each of these crops must be shipped 15 times.
    private static readonly string[] PolycultureCrops =
    {
        "24", "188", "190", "192", "248", "250", "252", "254", "256", "258",
        "260", "262", "264", "266", "268", "270", "272", "274", "276", "278",
        "280", "282", "284", "300", "304", "398", "400", "433"
    };
    private static readonly HashSet<string> MonocultureCrops = new(PolycultureCrops)
    { "454", "591", "593", "595", "597" };

    /// <summary>Farmer.checkForLevelGain: experience needed for levels 1-10.</summary>
    private static readonly int[] LevelThresholds = { 100, 380, 770, 1300, 2150, 3300, 4800, 6900, 10000, 15000 };

    public static int LevelFromExperience(int xp)
    {
        int level = 0;
        foreach (int threshold in LevelThresholds)
            if (xp >= threshold) level++;
        return level;
    }

    /// <summary>The least experience that reaches <paramref name="level"/> (0 for level 0).</summary>
    public static int ExperienceForLevel(int level) =>
        level <= 0 ? 0 : LevelThresholds[Math.Min(level, LevelThresholds.Length) - 1];

    public static void AddExperience(int[] experience, int skill, int amount)
    {
        // Farmer.gainExperience ignores luck (index 5) and nonpositive awards.
        if (skill is < 0 or >= 5 || amount <= 0 || experience.Length <= skill) return;
        experience[skill] = (int)Math.Min(int.MaxValue, (long)experience[skill] + amount);
    }

    /// <summary>
    /// Farmer.gainExperience: adds the experience and, for each level it crosses, a newLevels entry
    /// (the level itself counts at once; the night's LevelUpMenu gives the rest).
    /// </summary>
    public static void AddExperience(int[] experience, List<PendingLevel> newLevels, int skill, int amount)
    {
        if (skill is < 0 or >= 5 || experience.Length <= skill) return;
        int before = LevelFromExperience(experience[skill]);
        AddExperience(experience, skill, amount);
        int after = LevelFromExperience(experience[skill]);
        for (int level = before + 1; level <= after; level++) newLevels.Add(new(skill, level));
    }

    /// <summary>
    /// LevelUpMenu.AddMissedProfessionChoices (run on load): a level 5 or 10 passed without its profession
    /// and not waiting in newLevels is asked again.
    /// </summary>
    public static void AddMissedProfessionChoices(int[] experience, PlayerProgress progress)
    {
        for (int skill = 0; skill < Math.Min(5, experience.Length); skill++)
        {
            int level = LevelFromExperience(experience[skill]), first = skill * 6;
            if (level >= 5 && !progress.NewLevels.Contains(new(skill, 5)) &&
                !progress.Professions.Contains(first) && !progress.Professions.Contains(first + 1))
                progress.NewLevels.Add(new(skill, 5));
            if (level >= 10 && !progress.NewLevels.Contains(new(skill, 10)) &&
                !Enumerable.Range(first + 2, 4).Any(progress.Professions.Contains))
                progress.NewLevels.Add(new(skill, 10));
        }
    }

    /// <summary>
    /// The skill level whose recipes are known: LevelUpMenu teaches a level's recipes on its night screen
    /// (AddMissedLevelRecipes: every level not in newLevels). No recipe asks for level 5 or 10, so the
    /// Statue of Uncertainty's re-asked 5 and 10 hide none.
    /// </summary>
    public static int RecipeSkillLevel(int[] experience, IReadOnlyList<PendingLevel> newLevels, int skill)
    {
        if (skill < 0 || skill >= experience.Length) return 0;
        int level = LevelFromExperience(experience[skill]);
        foreach (var pending in newLevels)
            if (pending.Skill == skill && pending.Level is not (5 or 10) && pending.Level <= level)
                level = Math.Min(level, pending.Level - 1);
        return level;
    }

    // Stats.checkForFishingAchievements: every "Fish" but the trash fish out (167-172) and the second family of
    // legendaries (898-902); 372 (Clam) is a shell in 1.5, a "Fish" only in the 1.6 data this project carries.
    private static readonly Lazy<string[]> CountedFish = new(() => GameObjectData.All
        .Where(pair => pair.Value.Type.Contains("Fish", StringComparison.Ordinal) && int.TryParse(pair.Key, out int index) &&
            index is not (>= 167 and <= 172 or >= 898 and <= 902 or 372))
        .Select(pair => pair.Key).ToArray());

    public static void Evaluate(PlayerProgress progress, long totalEarnings, int houseLevel = 0)
    {
        void Award(int id) => progress.Achievements.Add(id);
        if (totalEarnings >= 15_000) Award(0);
        if (totalEarnings >= 50_000) Award(1);
        if (totalEarnings >= 250_000) Award(2);
        if (totalEarnings >= 1_000_000) Award(3);
        if (totalEarnings >= 10_000_000) Award(4);

        int friends5 = progress.FriendshipPoints.Values.Count(points => points >= 1250);
        int friends10 = progress.FriendshipPoints.Values.Count(points => points >= 2500);
        if (friends5 >= 1) Award(6);
        if (friends5 >= 4) Award(11);
        if (friends5 >= 10) Award(12);
        if (friends5 >= 20) Award(13);
        if (friends10 >= 1) Award(7);
        if (friends10 >= 8) Award(9);

        // Stats.checkForCraftingAchievements: 15, 30 and all the recipes, the Wedding Ring aside.
        var recipes = CraftingRecipeBook.Every;
        int crafted = recipes.Count(recipe => recipe.Name != "Wedding Ring" && progress.CraftedRecipes.Contains(recipe.Name));
        if (crafted >= 15) Award(20);
        if (crafted >= 30) Award(21);
        if (recipes.Count > 1 && crafted >= recipes.Count - 1) Award(22);

        int species = CountedFish.Value.Count(progress.FishCaught.ContainsKey);
        if (species >= 10) Award(24);
        if (species >= 24) Award(25);
        if (species > 0 && species == CountedFish.Value.Length) Award(26);
        if (CountedFish.Value.Sum(id => progress.FishCaught.GetValueOrDefault(id)) >= 100) Award(27);

        // Stats.checkForArchaeologyAchievements, checkForBuildingUpgradeAchievements and checkForQuestAchievements.
        int donated = GameStateEndpoints.CountMuseum(progress).Total;
        if (donated >= GameStateEndpoints.MuseumPieces) Award(5);
        if (donated >= 40) Award(28);
        if (houseLevel >= 1) Award(18);
        if (houseLevel >= 2) Award(19);
        if (progress.HelpWantedCompleted >= 10) Award(29);
        if (progress.HelpWantedCompleted >= 40) Award(30);

        if (PolycultureCrops.All(id => progress.BasicShipped.GetValueOrDefault(id) >= 15)) Award(31);
        if (MonocultureCrops.Any(id => progress.BasicShipped.GetValueOrDefault(id) >= 300)) Award(32);
        if (ShippingRules.ShippedEverything(progress)) Award(34);
    }

    /// <summary>
    /// Farmer.caughtFish: counts the fish (two for a Wild Bait double) and keeps its longest size; true for a new
    /// record, which needs an earlier catch of the same fish to beat.
    /// </summary>
    public static bool RecordFish(PlayerProgress progress, string itemId, int amount = 1, int size = 0)
    {
        itemId = itemId.Split('@')[0];
        string id = itemId.StartsWith("fish_", StringComparison.Ordinal) ? itemId[5..] : itemId;
        // Farmer.caughtFish: rubbish (167-172) is not fish.
        if (int.TryParse(id.StartsWith("object_", StringComparison.Ordinal) ? id[7..] : id, out int index) &&
            index is >= 167 and <= 172) return false;
        bool known = progress.FishCaught.ContainsKey(id);
        progress.FishCaught[id] = progress.FishCaught.GetValueOrDefault(id) + amount;
        progress.FishSizes ??= new();
        int best = progress.FishSizes.GetValueOrDefault(id);
        if (size > best || !known) progress.FishSizes[id] = Math.Max(size, known ? best : size);
        return known && size > best;
    }

    /// <summary>
    /// Farmer.shippedBasic: counts what the shipping collection keeps, by its own item ("object_348#object_258@2"
    /// is a Wine).
    /// </summary>
    public static void RecordShipment(PlayerProgress progress, string itemId, int amount)
    {
        if (!ShippingRules.CountsForCollection(itemId)) return;
        itemId = itemId.Split('@', '#')[0];
        string id = itemId switch
        {
            "parsnip" => "24", "green_bean" => "188",
            "cauliflower" => "190", "potato" => "192",
            _ when itemId.StartsWith("object_", StringComparison.Ordinal) => itemId[7..],
            _ => itemId
        };
        progress.BasicShipped[id] = (int)Math.Min(int.MaxValue,
            (long)progress.BasicShipped.GetValueOrDefault(id) + amount);
    }
}
