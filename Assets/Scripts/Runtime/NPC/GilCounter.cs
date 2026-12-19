using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// AdventureGuild.gil: Gil hands over the prize of every reached monster slayer goal (the server gives them); with
/// nothing to give he sends the farmer away, then snores for the rest of the visit (talkedToGil).
/// </summary>
internal static class GilCounter
{
    private static bool talked, asking;

    internal static void Talk()
    {
        var online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        List<string> waiting = MonsterSlayerGoals.WaitingRewards(online?.Snapshot);
        if (waiting.Count > 0)
        {
            if (asking) return;
            asking = true;
            online.TakeGilRewards(error =>
            {
                asking = false;
                if (error != null) { NpcConversation.ShowNotice(error); return; }
                List<string> left = MonsterSlayerGoals.WaitingRewards(online.Snapshot);
                foreach (string reward in waiting)
                    if (!left.Contains(reward)) HudToast.ShowItem(online.ResolveItem(reward), 1);
                GameAudio.Play("coin");
                if (left.Count > 0) HudToast.ShowError("Túi đồ đã đầy.");
            });
            return;
        }
        string line = talked ? "...*khò khò*..." : "Khi nào có chiến công gì đáng khoe thì quay lại gặp ta, nhóc.";
        if (!talked && LocationManager.Instance != null)
        {
            talked = true;
            LocationManager.Instance.LocationChanged += Forget;
        }
        NpcConversation.ShowPages("Gil", new List<NpcDialoguePage> { new(line, 0) });
    }

    /// <summary>AdventureGuild.resetLocalState: awake again on the next visit.</summary>
    private static void Forget()
    {
        talked = false;
        if (LocationManager.Instance != null) LocationManager.Instance.LocationChanged -= Forget;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => talked = asking = false;
}
