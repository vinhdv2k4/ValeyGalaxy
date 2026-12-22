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

/// <summary>A quest a letter or a story event gave (Data/Quests 100-114 and 31).</summary>
internal sealed class StoryQuest : IJournalQuest
{
    private readonly DailyEventDefinition entry;
    private readonly bool viewed;
    private readonly int reward;

    internal StoryQuest(DailyEventDefinition entry, bool viewed, int reward)
    {
        this.entry = entry;
        this.viewed = viewed;
        this.reward = reward;
    }

    public string Key => entry.id;
    public string Title => entry.title;
    public string Description => (entry.summary.Length > 0 ? entry.summary : entry.body).Replace('^', '\n');
    public string Objective => entry.objective;
    public bool IsTimed => false;
    public int DaysLeft => 0;
    public bool ShowNew => !viewed && reward == 0;
    public bool ShowComplete => reward > 0;
    public int MoneyReward => reward;
    public bool CanCancel => false;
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
    public bool CanCancel => false;
}

/// <summary>
/// Farmer.questLog as this game keeps it: letter quests from the calendar and Help Wanted ones, newest
/// first as QuestLog.paginateQuests reads the log from its end.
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
        var date = new FarmDate(snapshot.gameDay);
        foreach (var entry in DailyEventAssets.Calendar.Events)
        {
            string key = entry.Key(date);
            bool started = status.CompletedOn(key) > 0;
            if (entry.kind == "mail" && entry.quest.Length > 0 && started)
            {
                rewards.TryGetValue(entry.id, out int gold);
                if (status.CompletedOn(key + "/delivered") == 0 || gold > 0)
                {
                    quests.Add(new StoryQuest(entry, viewed.Contains(entry.id), gold));
                    startedOn.Add(status.CompletedOn(key));
                }
            }
            // Quest 31, "A Winter Mystery": open until the magnifying glass is found.
            else if (entry.id == "winter_shadow" && started && status.CompletedOn("magnifying_glass") == 0)
            {
                quests.Add(new StoryQuest(entry, viewed.Contains(entry.id), 0));
                startedOn.Add(status.CompletedOn(key));
            }
        }
        if (snapshot.museumQuest is { } museum && !string.IsNullOrEmpty(museum.quest))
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
        return Enumerable.Range(0, quests.Count)
            .OrderByDescending(i => startedOn[i]).ThenByDescending(i => i)
            .Select(i => quests[i]).ToList();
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
