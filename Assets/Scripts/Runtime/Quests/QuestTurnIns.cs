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
            ShowCompletion(npc, QuestTextRenderer.Dialogue(turnIn?.message), quest.reward > 0, online);
        });
        return true;
    }

    /// <summary>
    /// DeliverObjective.OnItemDelivered: a special order's item given to its villager. What they say (Strings/SpecialOrderStrings)
    /// is not in this repository: a line of ours stands in.
    /// </summary>
    internal static bool TryDeliverForOrder(OnlineGameState online, string npc, int slot)
    {
        var wanted = online == null ? null : online.Snapshot?.orders?.boxItems?.FirstOrDefault(entry => entry.box == npc && entry.slots.Contains(slot));
        if (pending || wanted == null) return false;
        pending = true;
        online.DeliverForOrder(npc, slot, (_, error) =>
        {
            pending = false;
            if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
            NpcTalk.Say(npc, null, npc == "Wizard" ? "Yes... this is what I was looking for. You have my gratitude, @." : "Oh, it's perfect! Thank you, @.$h", online);
        });
        return true;
    }

    /// <summary>
    /// SecretLostItemQuest (128 and 129): Caroline's necklace in the bag goes to whichever of the two is spoken to first.
    /// </summary>
    internal static bool TryReturnNecklace(OnlineGameState online, string npc)
    {
        if (pending || npc is not ("Abigail" or "Caroline") || online?.Snapshot?.milestones?.HasSeen("carolinesNecklace") != true ||
            online.Snapshot.inventory?.Any(stack => stack != null && stack.itemId == "object_191" && stack.amount > 0) != true) return false;
        pending = true;
        online.ReturnNecklace(npc, (_, error) =>
        {
            pending = false;
            if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
            ShowCompletion(npc, npc == "Abigail"
                ? "That necklace! Where did you find it?$7#$b#Well, thanks for bringing it to me, @. My mom will never know...$h"
                : "What's this? My old necklace?$s#$b#That's strange, I didn't even notice it was missing... Well, thanks for bringing it back, @.$h",
                false, online);
        });
        return true;
    }

    /// <summary>The target's thanks in the dialogue box, then the journal sound and message.</summary>
    internal static void ShowCompletion(string npc, string dialogue, bool reward, OnlineGameState online = null)
    {
        if (!string.IsNullOrWhiteSpace(dialogue)) NpcTalk.Say(npc, null, dialogue, online);
        GameAudio.Play("questcomplete");
        if (reward) HudToast.ShowTyped(QuestTextRenderer.String("Quest.cs.13636"), HudToast.Quest);
    }
}
