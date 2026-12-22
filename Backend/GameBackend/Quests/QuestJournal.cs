/// <summary>
/// Farmer.questLog for Help Wanted quests: the day's posting, accepting it, counting progress
/// (Farmer.checkForQuestComplete), turning it in to the target, collecting the reward from the
/// journal, and the two days a daily quest lasts (Farmer.dayupdate).
/// </summary>
public static class QuestJournal
{
    public const int DaysToComplete = 2;
    public const int DeliveryFriendship = 150;

    /// <summary>Game1.questOfTheDay is chosen once each morning.</summary>
    public static void EnsureBoard(PlayerProgress progress, int gameDay, Func<QuestContext> context)
    {
        if (progress.QuestBoard.Day == gameDay) return;
        progress.QuestBoard = new QuestBoardState { Day = gameDay, Offer = DailyQuestGenerator.QuestOfTheDay(context()) };
    }

    public static bool CanAccept(PlayerProgress progress, int gameDay) =>
        progress.QuestBoard.Day == gameDay && progress.QuestBoard.Offer != null && !progress.QuestBoard.Accepted;

    /// <summary>Billboard.receiveLeftClick on "Accept Quest".</summary>
    public static string? Accept(PlayerProgress progress, int gameDay)
    {
        if (!CanAccept(progress, gameDay)) return "Hôm nay không có nhiệm vụ nào để nhận.";
        var quest = progress.QuestBoard.Offer!;
        quest.AcceptedDay = gameDay;
        quest.DaysLeft = DaysToComplete;
        quest.ShowNew = true;
        progress.QuestBoard.Accepted = true;
        progress.Quests.Add(quest);
        return null;
    }

    /// <summary>FishingQuest.checkIfComplete with a fish caught.</summary>
    public static void OnFishCaught(PlayerProgress progress, string fishId, int amount) =>
        Count(progress, QuestKinds.Fishing, quest => quest.ItemId == fishId, amount);

    /// <summary>ResourceCollectionQuest.checkIfComplete with a resource picked up.</summary>
    public static void OnResourceCollected(PlayerProgress progress, string itemId, int amount) =>
        Count(progress, QuestKinds.Resource, quest => quest.ItemId == itemId, amount);

    /// <summary>SlayMonsterQuest.checkIfComplete: the monster's name contains the quest's monster.</summary>
    public static void OnMonsterKilled(PlayerProgress progress, string monsterName) =>
        Count(progress, QuestKinds.Monster, quest => monsterName.Contains(quest.Monster, StringComparison.Ordinal), 1);

    private static void Count(PlayerProgress progress, string kind, Func<DailyQuest, bool> matches, int amount)
    {
        foreach (var quest in progress.Quests)
            if (quest.Kind == kind && !quest.Completed && quest.Progress < quest.Number && matches(quest))
                quest.Progress = Math.Min(quest.Number, quest.Progress + Math.Max(0, amount));
    }

    /// <summary>The active quest that talking to <paramref name="npc"/> would complete, if any.</summary>
    public static DailyQuest? TurnInFor(PlayerProgress progress, string npc, string? heldItemId) =>
        progress.Quests.FirstOrDefault(quest => !quest.Completed && quest.Target == npc &&
            // ItemDeliveryQuest.checkIfComplete compares ParentSheetIndex only: any quality of the item counts.
            (quest.Kind == QuestKinds.Delivery
                ? heldItemId != null && quest.ItemId == RecipeIngredients.BaseId(heldItemId)
                : quest.ReadyToTurnIn));

    /// <summary>Quest.questComplete: the reward waits in the journal; a quest without one leaves it.</summary>
    public static void Complete(PlayerProgress progress, DailyQuest quest)
    {
        quest.Completed = true;
        progress.HelpWantedCompleted++;
        quest.MoneyReward = quest.Reward;
        quest.ShowNew = false;
        if (quest.MoneyReward <= 0) progress.Quests.Remove(quest);
    }

    /// <summary>QuestLog: collecting the reward removes the quest (OnMoneyRewardClaimed).</summary>
    public static int Claim(PlayerProgress progress, Guid questId)
    {
        var quest = progress.Quests.Find(entry => entry.Id == questId);
        if (quest == null || !quest.Completed || quest.MoneyReward <= 0) return 0;
        int gold = quest.MoneyReward;
        progress.Quests.Remove(quest);
        return gold;
    }

    /// <summary>
    /// QuestLog's cancel button: daily quests can be dropped before they are finished. One taken today can be taken
    /// from the board again (acceptedDailyQuest is false once more; it is the same quest, so its count stays).
    /// </summary>
    public static string? Cancel(PlayerProgress progress, Guid questId, int gameDay)
    {
        var quest = progress.Quests.Find(entry => entry.Id == questId);
        if (quest == null || quest.Completed) return "Không thể hủy nhiệm vụ này.";
        progress.Quests.Remove(quest);
        if (quest.AcceptedDay != gameDay || progress.QuestBoard.Day != gameDay) return null;
        progress.QuestBoard.Offer = quest;
        progress.QuestBoard.Accepted = false;
        return null;
    }

    /// <summary>Quest.MarkAsViewed, for Help Wanted quests and the quests letters give.</summary>
    public static void MarkViewed(PlayerProgress progress, IEnumerable<string> keys)
    {
        foreach (string key in keys.Take(64))
        {
            if (Guid.TryParse(key, out Guid id))
            {
                var quest = progress.Quests.Find(entry => entry.Id == id);
                if (quest != null) quest.ShowNew = false;
            }
            else if (key.Length is > 0 and <= 64) progress.QuestsViewed.Add(key);
        }
    }

    /// <summary>Farmer.dayupdate: a daily quest still unfinished on its last day is gone.</summary>
    public static void EndDay(PlayerProgress progress)
    {
        foreach (var quest in progress.Quests.ToArray())
        {
            if (quest.Completed) continue;
            quest.DaysLeft--;
            if (quest.DaysLeft <= 0) progress.Quests.Remove(quest);
        }
    }

    /// <summary>The original's per-save seed (Game1.uniqueIDForThisGame), taken from the account.</summary>
    public static int SeedFor(Guid userId) => BitConverter.ToInt32(userId.ToByteArray(), 0) & 0x3FFFFFFF;
}
