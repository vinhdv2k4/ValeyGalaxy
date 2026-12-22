using System.Collections.Generic;
using System.Linq;
using DailyEvents;
using UnityEngine;

/// <summary>IQuest: one entry of the journal, whatever gave the quest.</summary>
internal interface IJournalQuest
{
    /// <summary>What the server is told when the quest is looked at, claimed or cancelled.</summary>
    string Key { get; }
    string Title { get; }
    string Description { get; }
    string Objective { get; }
    bool IsTimed { get; }
    int DaysLeft { get; }
    bool ShowNew { get; }
    /// <summary>ShouldDisplayAsComplete: the reward is waiting to be collected.</summary>
    bool ShowComplete { get; }
    int MoneyReward { get; }
    bool CanCancel { get; }
}

/// <summary>A Help Wanted quest (ItemDeliveryQuest, FishingQuest, SlayMonsterQuest, ResourceCollectionQuest).</summary>
internal sealed class HelpWantedQuest : IJournalQuest
{
    private readonly OnlineDailyQuest quest;
    internal HelpWantedQuest(OnlineDailyQuest quest) => this.quest = quest;

    public string Key => quest.id;
    public string Title => QuestTextRenderer.String(quest.kind switch
    {
        "fishing" => "FishingQuest.cs.13227",
        "monster" => "SlayMonsterQuest.cs.13696",
        "resource" => "ResourceCollectionQuest.cs.13640",
        _ => "ItemDeliveryQuest.cs.13285"
    });
    public string Description => QuestTextRenderer.Description(quest.description);
    public string Objective => ObjectiveOf(quest);
    public bool IsTimed => true;
    public int DaysLeft => quest.daysLeft;
    public bool ShowNew => quest.showNew && !quest.completed;
    public bool ShowComplete => quest.completed;
    public int MoneyReward => quest.moneyReward;
    public bool CanCancel => !quest.completed;

    /// <summary>Each quest type's reloadObjective, with the count so far.</summary>
    internal static string ObjectiveOf(OnlineDailyQuest quest)
    {
        string progress = quest.progress.ToString(), number = quest.number.ToString();
        bool done = quest.progress >= quest.number;
        string Talk(string key) => QuestTextRenderer.Render(key, new[] { quest.target });
        switch (quest.kind)
        {
            case "fishing":
                if (done) return Talk("ObjectiveReturnToNPC");
                if (quest.itemId == "fish_149") return QuestTextRenderer.Render("FishingQuest.cs.13243", new[] { progress, number });
                if (quest.itemId == "fish_151") return QuestTextRenderer.Render("FishingQuest.cs.13255", new[] { progress, number });
                return QuestTextRenderer.Render("FishingQuest.cs.13244", new[] { progress, number, "item:" + quest.itemId });
            case "monster":
                return done ? Talk("FishingQuest.cs.13277")
                    : QuestTextRenderer.Render("SlayMonsterQuest.cs.13770", new[] { progress, number, "monster:" + quest.monster });
            case "resource":
                return done ? Talk("FishingQuest.cs.13277")
                    : QuestTextRenderer.Render("ResourceCollectionQuest.cs.13691", new[] { progress, number, "item:" + quest.itemId });
            default:
                return QuestTextRenderer.Render("ItemDeliveryQuest.cs.13614", new[] { "npc:" + quest.target, "item:" + quest.itemId });
        }
    }
}

/// <summary>A quest of the story (Data/Quests 1-30, 128 and 129): the server keeps it.</summary>
internal sealed class StoryQuest : IJournalQuest
{
    private readonly OnlineStoryQuest quest;
    private readonly bool viewed;

    internal StoryQuest(OnlineStoryQuest quest, bool viewed)
    {
        this.quest = quest;
        this.viewed = viewed;
    }

    public string Key => quest.key;
    public string Title => QuestTextRenderer.String($"Quest_{quest.id}_Title");
    public string Description => QuestTextRenderer.String($"Quest_{quest.id}_Text");
    public string Objective => QuestTextRenderer.Render($"Quest_{quest.id}_Objective", new[] { quest.progress.ToString(), quest.total.ToString() });
    public bool IsTimed => false;
    public int DaysLeft => 0;
    public bool ShowNew => !viewed && !quest.completed;
    public bool ShowComplete => quest.completed;
    public int MoneyReward => quest.moneyReward;
    public bool CanCancel => quest.canCancel && !quest.completed;
}

/// <summary>SpecialOrder as an IQuest: always timed, never cancelled, and each objective with its count.</summary>
internal sealed class SpecialOrderQuest : IJournalQuest
{
    private readonly bool viewed;

    internal SpecialOrderQuest(OnlineSpecialOrder order, bool viewed)
    {
        Order = order;
        this.viewed = viewed;
    }

    internal OnlineSpecialOrder Order { get; }
    public string Key => Order.id;
    public string Title => Order.Name;
    public string Description => Order.Description;
    public string Objective => null;
    public bool IsTimed => true;
    public int DaysLeft => Order.daysLeft;
    public bool ShowNew => !viewed && !Order.complete;
    public bool ShowComplete => Order.complete;
    public int MoneyReward => Order.money;
    public bool CanCancel => false;
}

/// <summary>A quest a letter or a story event gave (Data/Quests 100-125 and 31).</summary>
internal sealed class LetterQuest : IJournalQuest
{
    private readonly DailyEventDefinition entry;
    private readonly bool viewed;
    private readonly int reward;

    internal LetterQuest(DailyEventDefinition entry, bool viewed, int reward)
    {
        this.entry = entry;
        this.viewed = viewed;
        this.reward = reward;
    }

    public string Key => entry.id;
    public string Title => entry.questTitle.Length > 0 ? entry.questTitle : entry.title;
    public string Description => (entry.summary.Length > 0 ? entry.summary : entry.body).Replace('^', '\n');
    public string Objective => entry.objective;
    public bool IsTimed => false;
    public int DaysLeft => 0;
    public bool ShowNew => !viewed && reward == 0;
    public bool ShowComplete => reward > 0;
    public int MoneyReward => reward;
    public bool CanCancel => reward == 0;
}

/// <summary>Data/Quests 23, "Archaeology", and 24: the first find is for Gunther, and a piece given to the museum pays 250g.</summary>
internal sealed class MuseumQuest : IJournalQuest
{
    private readonly bool donating, viewed;

    internal MuseumQuest(string key, bool viewed, int reward)
    {
        Key = key;
        donating = key == "quest24";
        this.viewed = viewed;
        MoneyReward = reward;
    }

    public string Key { get; }
    public string Title => donating ? "Quyên góp cho bảo tàng" : "Khảo cổ học";
    public string Description => donating
        ? "Gunther hỏi liệu bạn có thể quyên góp cho bảo tàng những cổ vật và khoáng vật mới tìm được không. Ông ấy nói sẽ đền đáp bằng những món đồ hiếm."
        : "Bạn đã tìm thấy một vật trông rất cổ xưa. Phải chăng đó là cổ vật từ thời xa xưa? Có lẽ Gunther, người phụ trách bảo tàng, sẽ có câu trả lời.";
    public string Objective => donating ? "Quyên góp một cổ vật hoặc khoáng vật cho bảo tàng." : "Đến gặp Gunther ở bảo tàng.";
    public bool IsTimed => false;
    public int DaysLeft => 0;
    public bool ShowNew => !viewed && MoneyReward == 0;
    public bool ShowComplete => MoneyReward > 0;
    public int MoneyReward { get; }
    public bool CanCancel => MoneyReward == 0;
}

/// <summary>
/// Farmer.questLog as this game keeps it: the special orders, then the quests of the story, letters and the Help Wanted
/// board, each newest first as QuestLog.paginateQuests reads both lists from their ends.
/// </summary>
internal static class QuestJournalSource
{
    internal static List<IJournalQuest> Build(OnlineGameSnapshot snapshot)
    {
        var quests = new List<IJournalQuest>();
        var status = snapshot?.dailyEvents;
        if (status == null) return quests;
        var startedOn = new List<int>(); // the day each quest joined the log, in log order
        var log = snapshot.quests;
        var viewed = new HashSet<string>(log?.viewed ?? new string[0]);
        var rewards = (log?.letterRewards ?? new OnlineLetterQuestReward[0])
            .Where(reward => !string.IsNullOrEmpty(reward.id)).ToDictionary(reward => reward.id, reward => reward.gold);
        var dropped = new HashSet<string>(log?.dropped ?? new string[0]);
        var date = new FarmDate(snapshot.gameDay);
        foreach (var quest in log?.story ?? new OnlineStoryQuest[0])
        {
            quests.Add(new StoryQuest(quest, viewed.Contains(quest.key)));
            startedOn.Add(quest.day);
        }
        foreach (var entry in DailyEventAssets.Calendar.Events)
        {
            string key = entry.Key(date);
            bool started = status.CompletedOn(key) > 0 && !dropped.Contains(entry.id);
            if (entry.kind == "mail" && entry.quest.Length > 0 && started)
            {
                rewards.TryGetValue(entry.id, out int gold);
                if (status.CompletedOn(key + "/delivered") == 0 || gold > 0)
                {
                    quests.Add(new LetterQuest(entry, viewed.Contains(entry.id), gold));
                    startedOn.Add(status.CompletedOn(key));
                }
            }
            // Quest 31, "A Winter Mystery": open until the magnifying glass is found.
            else if (entry.id == "winter_shadow" && started && status.CompletedOn("magnifying_glass") == 0)
            {
                quests.Add(new LetterQuest(entry, viewed.Contains(entry.id), 0));
                startedOn.Add(status.CompletedOn(key));
            }
        }
        if (snapshot.museumQuest is { } museum && !string.IsNullOrEmpty(museum.quest) && !dropped.Contains(museum.quest))
        {
            rewards.TryGetValue(museum.quest, out int gold);
            quests.Add(new MuseumQuest(museum.quest, viewed.Contains(museum.quest), gold));
            startedOn.Add(museum.day);
        }
        foreach (var quest in log?.log ?? new OnlineDailyQuest[0])
            if (quest != null && quest.Exists)
            {
                quests.Add(new HelpWantedQuest(quest));
                startedOn.Add(quest.acceptedDay);
            }
        // Newest first; on the same day the one added later comes first.
        return (snapshot.orders?.active ?? new OnlineSpecialOrder[0]).Reverse()
            .Select(order => (IJournalQuest)new SpecialOrderQuest(order, viewed.Contains(order.id)))
            .Concat(Enumerable.Range(0, quests.Count).OrderByDescending(i => startedOn[i]).ThenByDescending(i => i).Select(i => quests[i])).ToList();
    }

    /// <summary>Farmer.hasNewQuestActivity: something new or a reward waiting.</summary>
    internal static bool HasNewActivity(OnlineGameSnapshot snapshot) =>
        Build(snapshot).Any(quest => quest.ShowNew || quest.ShowComplete);

    /// <summary>Game1.CanAcceptDailyQuest.</summary>
    internal static OnlineDailyQuest TodaysPosting(OnlineGameSnapshot snapshot)
    {
        var offer = snapshot?.quests?.offer;
        return offer != null && offer.Exists && offer.description != null && offer.description.Length > 0 ? offer : null;
    }
}
