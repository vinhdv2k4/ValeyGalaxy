using System;

/// <summary>A DescriptionElement from the server: a QuestStrings key and its arguments.</summary>
[Serializable]
public sealed class OnlineQuestText
{
    public string key;
    public string[] args;
}

/// <summary>A Help Wanted quest (delivery, fishing, monster or resource) on the board or in the journal.</summary>
[Serializable]
public sealed class OnlineDailyQuest
{
    public string id;
    public string kind;
    public string target;
    public string itemId;
    public string monster;
    public int number, progress, reward, moneyReward, daysLeft, acceptedDay;
    public bool completed, showNew;
    public OnlineQuestText[] description;
    public OnlineQuestText[] targetMessage;

    // JsonUtility fills an absent object with defaults, so an empty posting has no kind.
    public bool Exists => !string.IsNullOrEmpty(kind);
}

[Serializable]
public sealed class OnlineLetterQuestReward
{
    public string id;
    public int gold;
}

/// <summary>Today's posting (if not taken), the journal, and the letter quests already looked at.</summary>
[Serializable]
public sealed class OnlineQuestLog
{
    public OnlineDailyQuest offer;
    public OnlineDailyQuest[] log;
    public string[] viewed;
    public OnlineLetterQuestReward[] letterRewards;
    public OnlineStoryQuest[] story;
    /// <summary>Letter and museum quests cancelled in the journal.</summary>
    public string[] dropped;
    /// <summary>Data/mail keys of the quest and order letters in the mailbox.</summary>
    public string[] letters;
    /// <summary>The TV's fishing channel (Pam's letter "pamNewChannel"), four fish a page.</summary>
    public OnlineFishShowEntry[] fishingShow;
}

[Serializable]
public sealed class OnlineFishShowEntry
{
    public string itemId, weather;
    public int from, to;
    public string[] places;
}

/// <summary>A Data/Quests entry in the journal; its texts are Quest_{id}_... in QuestStrings.</summary>
[Serializable]
public sealed class OnlineStoryQuest
{
    public int id, day, progress, total, moneyReward;
    public string key;
    public bool completed, canCancel;
}

[Serializable]
public sealed class OnlineOrderObjective
{
    public string goal, box, npc;
    public int count, max;
    public bool Complete => count >= max;
}

/// <summary>A special order on the board or in the journal; its texts are Order_{key}_... in QuestStrings.</summary>
[Serializable]
public sealed class OnlineSpecialOrder
{
    public string id, key, requester, item;
    public int choice, money, daysLeft, acceptedDay, boxSlots;
    public bool complete;
    public OnlineOrderObjective[] objectives;
    public OnlineStack[] donated;

    /// <summary>The thing, fish or monster rolled for it, as its texts name it.</summary>
    private string Wanted => string.IsNullOrEmpty(item) ? QuestTextRenderer.String($"OrderChoice_{key}_{choice}") : QuestTextRenderer.ItemName(item);
    public string Name => QuestTextRenderer.String($"Order_{key}_Name");
    public string Description => QuestTextRenderer.String($"Order_{key}_Text").Replace("{0}", Wanted);
    public string ObjectiveText(int index) => QuestTextRenderer.String($"Order_{key}_Objective{index}").Replace("{0}", Wanted);
}

/// <summary>The bag slots a drop box, or a villager who waits for an order's item, would take something from.</summary>
[Serializable]
public sealed class OnlineDropBoxItems
{
    public string box;
    public int[] slots;
}

[Serializable]
public sealed class OnlineSpecialOrders
{
    public bool unlocked, accepted, newReturned;
    public OnlineSpecialOrder[] offers, active;
    /// <summary>The Lost and Found box in the Mayor's manor.</summary>
    public OnlineStack[] returned;
    public OnlineDropBoxItems[] boxItems;
}

/// <summary>What the target says once a quest is turned in.</summary>
[Serializable]
public sealed class OnlineQuestTurnIn
{
    public string npc;
    public OnlineQuestText[] message;
}
