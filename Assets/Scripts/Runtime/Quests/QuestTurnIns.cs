using System.Linq;

/// <summary>
/// NPC.checkAction → Farmer.checkForQuestComplete: talking to a quest's target with the item in
/// hand, or with the goal met, turns the quest in; the target says its thanks and the journal
/// gets the reward (Quest.questComplete plays "questcomplete" and shows "Journal Updated").
/// </summary>
internal static class QuestTurnIns
{
    private static bool pending;
    // A request cut off by a scene change (back to the title) never answers: start each scene unblocked.
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPendingOnSceneLoad() =>
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => pending = false;

    /// <summary>Starts the turn-in when <paramref name="npc"/> is waiting for one; false otherwise.</summary>
    internal static bool TryTurnIn(OnlineGameState online, string npc, int slot, string heldItemId)
    {
        if (pending || online?.Snapshot?.quests?.log == null || string.IsNullOrEmpty(npc)) return false;
        var quest = online.Snapshot.quests.log.FirstOrDefault(entry => entry != null && entry.Exists &&
            !entry.completed && entry.target == npc &&
            // Any quality of the asked-for item counts (ItemDeliveryQuest compares the item index only).
            (entry.kind == "delivery" ? entry.itemId == ItemQuality.BaseId(heldItemId) : entry.progress >= entry.number));
        if (quest == null) return false;
        pending = true;
        online.TurnInQuest(npc, quest.kind == "delivery" ? slot : -1, (snapshot, error) =>
        {
            pending = false;
            if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
            var turnIn = snapshot?.questTurnIn;
            ShowCompletion(npc, QuestTextRenderer.Dialogue(turnIn?.message), quest.reward > 0);
        });
        return true;
    }

    /// <summary>The target's thanks in the dialogue box, then the journal sound and message.</summary>
    internal static void ShowCompletion(string npc, string dialogue, bool reward)
    {
        var farmer = StartupSession.Farmer;
        var pages = NpcDialogue.Parse(dialogue, farmer?.name ?? "farmer", farmer == null || farmer.gender != 1);
        if (pages.Count > 0) NpcConversation.ShowPages(npc, pages);
        GameAudio.Play("questcomplete");
        if (reward) HudToast.Show(QuestTextRenderer.String("Quest.cs.13636"), null);
    }
}
