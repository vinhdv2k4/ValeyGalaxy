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
}

/// <summary>What the target says once a quest is turned in.</summary>
[Serializable]
public sealed class OnlineQuestTurnIn
{
    public string npc;
    public OnlineQuestText[] message;
}
