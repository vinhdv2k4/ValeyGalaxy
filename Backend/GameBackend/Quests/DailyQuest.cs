/// <summary>
/// A DescriptionElement: a string key (Strings/StringsFromCSFiles) and its arguments. The client
/// holds the text, so the server keeps only the structure. An argument is a literal, or
/// "item:id", "npc:Name", "monster:Name", "farmer" or "text:key" (another element without arguments).
/// </summary>
public sealed record QuestText(string Key, string[] Args)
{
    public static QuestText Of(string key, params string[] args) => new(key, args);
    public static readonly QuestText Empty = new("", []);
    public static string Item(string itemId) => "item:" + itemId;
    public static string Npc(string name) => "npc:" + name;
    public static string Monster(string name) => "monster:" + name;
    public static string Text(string key) => "text:" + key;
    public const string Farmer = "farmer";
}

public static class QuestKinds
{
    public const string Delivery = "delivery", Fishing = "fishing", Monster = "monster", Resource = "resource";
}

/// <summary>
/// A Help Wanted quest (ItemDeliveryQuest, FishingQuest, SlayMonsterQuest, ResourceCollectionQuest)
/// as generated for the day, accepted from the billboard, and kept in the quest log.
/// </summary>
public sealed class DailyQuest
{
    public Guid Id { get; set; }
    public string Kind { get; set; } = "";
    public string Target { get; set; } = "";
    /// <summary>The item to deliver, the fish to catch, or the resource to gather.</summary>
    public string ItemId { get; set; } = "";
    /// <summary>The monster's Data/Monsters name for slay quests ("Green Slime").</summary>
    public string Monster { get; set; } = "";
    public int Number { get; set; } = 1;
    public int Progress { get; set; }
    /// <summary>The gold promised; paid into MoneyReward once the target is visited.</summary>
    public int Reward { get; set; }
    /// <summary>Quest.moneyReward: gold waiting to be collected from the journal.</summary>
    public int MoneyReward { get; set; }
    public int DaysLeft { get; set; }
    public int AcceptedDay { get; set; }
    public bool Completed { get; set; }
    public bool ShowNew { get; set; } = true;
    public List<QuestText> Description { get; set; } = new();
    public List<QuestText> TargetMessage { get; set; } = new();

    /// <summary>Whether the goal is met and only the visit to the target remains.</summary>
    public bool ReadyToTurnIn => !Completed && Kind != QuestKinds.Delivery && Progress >= Number;
}

/// <summary>Game1.questOfTheDay: the Help Wanted posting for one day, and whether it was taken.</summary>
public sealed class QuestBoardState
{
    public int Day { get; set; }
    public DailyQuest? Offer { get; set; }
    public bool Accepted { get; set; }
}
