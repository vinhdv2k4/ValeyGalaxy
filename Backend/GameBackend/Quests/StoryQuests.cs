/// <summary>A Data/Quests entry in Farmer.questLog.</summary>
public sealed class StoryQuestEntry
{
    public int Id { get; set; }
    /// <summary>The day it joined the journal.</summary>
    public int Day { get; set; }
    /// <summary>Slimes killed, parsnips picked: the count so far.</summary>
    public int Progress { get; set; }
    /// <summary>How many of the thing had been crafted before the quest: only one made with the quest open counts.</summary>
    public int CraftedBefore { get; set; }
    public bool Completed { get; set; }
    /// <summary>Quest.moneyReward: gold waiting to be collected from the journal.</summary>
    public int MoneyReward { get; set; }
}

/// <summary>The story quests of one farmer. Null on saves from before them.</summary>
public sealed class StoryQuestState
{
    public List<StoryQuestEntry> Log { get; set; } = new();
    /// <summary>Every quest ever taken: none is given twice.</summary>
    public HashSet<int> Taken { get; set; } = new();
    /// <summary>Letter and museum quests cancelled in the journal.</summary>
    public HashSet<string> Dropped { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Quest and special-order letters opened (their flags are in Milestones.Seen from the day they were sent).</summary>
    public HashSet<string> LettersRead { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Data/Quests as far as this game has the places and events: how each quest starts, what ends it, the quests
/// that follow and the gold (Quest.getQuestFromId, Quest.questComplete). The letters' own quests (100-125) are in the
/// event calendar, 23 and 24 in Museum.cs.
/// </summary>
public static class StoryQuests
{
    /// <summary>Data/Quests: gold, the next quests, whether the journal can cancel it, and the count its objective asks for.</summary>
    public sealed record Info(int Gold = 0, int[]? Next = null, bool CanCancel = true, int Total = 1);

    public const int MeetTheWizard = 1, GettingStarted = 6, RaisingAnimals = 7, Advancement = 8, Introductions = 9, ForgingAhead = 11,
        Smelting = 12, ToTheBeach = 13, ExploreTheMine = 14, SlayTenSlimes = 15, EnterTheGuild = 16, DeeperInTheMine = 17,
        ToTheBottom = 18, TheSkullKey = 19, QisChallenge = 20, MarniesRequest = 21, FishCasserole = 22, WinFriends = 25, RatProblem = 26,
        GoblinProblem = 27, DarkTalisman = 28, StrangeNote = 29,
        CrypticNote = 30, NecklaceForAbigail = 128, NecklaceForCaroline = 129;

    public static readonly IReadOnlyDictionary<int, Info> All = new Dictionary<int, Info>
    {
        [MeetTheWizard] = new(CanCancel: false),
        [2] = new(CanCancel: false), [3] = new(CanCancel: false), [4] = new(CanCancel: false), [5] = new(CanCancel: false),
        // ItemHarvestQuest without a number in the data: one parsnip.
        [GettingStarted] = new(100, [RaisingAnimals, Advancement]),
        [RaisingAnimals] = new(100),
        [Advancement] = new(100),
        [Introductions] = new(Next: [WinFriends], Total: 28),
        [ForgingAhead] = new(Next: [Smelting]),
        [Smelting] = new(),
        [ToTheBeach] = new(),
        [ExploreTheMine] = new(Next: [DeeperInTheMine], CanCancel: false),
        [SlayTenSlimes] = new(Next: [EnterTheGuild], CanCancel: false, Total: 10),
        [EnterTheGuild] = new(CanCancel: false),
        [DeeperInTheMine] = new(Next: [ToTheBottom], CanCancel: false),
        [ToTheBottom] = new(CanCancel: false),
        [TheSkullKey] = new(CanCancel: false),
        [QisChallenge] = new(CanCancel: false),
        [MarniesRequest] = new(),
        [FishCasserole] = new(),
        [WinFriends] = new(100),
        [RatProblem] = new(),
        [GoblinProblem] = new(),
        [DarkTalisman] = new(CanCancel: false),
        [StrangeNote] = new(),
        [CrypticNote] = new(),
        [NecklaceForAbigail] = new(CanCancel: false),
        [NecklaceForCaroline] = new(CanCancel: false)
    };

    /// <summary>
    /// SocializeQuest.loadQuestInfo: every villager whose home region is "Town" (Data/NPCDispositions) but Kent, Sandy,
    /// Dwarf, Marlon, the Wizard, Krobus and Leo. Lewis and Robin have already introduced themselves.
    /// </summary>
    public static readonly string[] Townspeople =
    {
        "Abigail", "Alex", "Caroline", "Clint", "Demetrius", "Elliott", "Emily", "Evelyn", "George", "Gus", "Haley", "Harvey",
        "Jas", "Jodi", "Leah", "Lewis", "Linus", "Marnie", "Maru", "Pam", "Penny", "Pierre", "Robin", "Sam", "Sebastian",
        "Shane", "Vincent", "Willy"
    };

    public static int Greeted(PlayerProgress progress) => Townspeople.Count(name =>
        name is "Lewis" or "Robin" || progress.MetNpcs.Contains(name) || progress.FriendshipPoints.ContainsKey(name));

    public static StoryQuestEntry? Open(StoryQuestState state, int id) => state.Log.Find(quest => quest.Id == id && !quest.Completed);

    /// <summary>Farmer.addQuest: a quest already in the journal, or ended before, is not added again.</summary>
    public static StoryQuestEntry? Begin(PlayerProgress progress, int id, int day)
    {
        var state = progress.StoryQuests ??= new();
        if (!All.ContainsKey(id) || !state.Taken.Add(id)) return null;
        var quest = new StoryQuestEntry
        {
            Id = id, Day = day,
            CraftedBefore = CraftedRecipe(id) is string recipe ? progress.CraftCounts.GetValueOrDefault(recipe) : 0
        };
        state.Log.Add(quest);
        return quest;
    }

    /// <summary>CraftingQuest.indexToCraft (BC 8 and BC 13) as the recipe that makes it.</summary>
    public static string? CraftedRecipe(int id) => id switch { Advancement => "Scarecrow", ForgingAhead => "Furnace", _ => null };

    /// <summary>
    /// Quest.questComplete: the next quests join the journal; the gold waits in it, and a quest without gold leaves.
    /// (Stats.QuestsCompleted counts only the daily quests and those of type 7, fishing: none of these.)
    /// </summary>
    public static bool Complete(PlayerProgress progress, int id, int day)
    {
        var state = progress.StoryQuests ??= new();
        if (Open(state, id) is not { } quest) return false;
        var info = All[id];
        quest.Completed = true;
        foreach (int next in info.Next ?? []) Begin(progress, next, day);
        quest.MoneyReward = info.Gold;
        if (quest.MoneyReward <= 0) state.Log.Remove(quest);
        return true;
    }

    /// <summary>Farmer.removeQuest: the quest goes without being completed.</summary>
    public static void Remove(PlayerProgress progress, int id) => progress.StoryQuests?.Log.RemoveAll(quest => quest.Id == id);

    /// <summary>MonsterQuest 15 and ItemHarvestQuest 6: the count goes up to what is asked for.</summary>
    public static bool Count(PlayerProgress progress, int id, int amount, int day)
    {
        if (progress.StoryQuests == null || Open(progress.StoryQuests, id) is not { } quest || amount <= 0) return false;
        quest.Progress = Math.Min(All[id].Total, quest.Progress + amount);
        return quest.Progress >= All[id].Total && Complete(progress, id, day);
    }
}
