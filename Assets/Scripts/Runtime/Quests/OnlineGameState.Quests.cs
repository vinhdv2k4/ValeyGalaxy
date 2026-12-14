using System;

/// <summary>Quest log requests: the server decides, the snapshot it sends back is applied.</summary>
public sealed partial class OnlineGameState
{
    private void SendQuest(Func<Action<OnlineGameSnapshot, string>, System.Collections.IEnumerator> request,
        Action<OnlineGameSnapshot, string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke(null, "Bạn chưa đăng nhập."); return; }
        StartCoroutine(request((snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done?.Invoke(snapshot, error);
        }));
    }

    internal void AcceptQuest(Action<OnlineGameSnapshot, string> done) => SendQuest(api.AcceptQuest, done);

    internal void TurnInQuest(string npc, int slot, Action<OnlineGameSnapshot, string> done) =>
        SendQuest(callback => api.TurnInQuest(npc, slot, callback), done);

    internal void ClaimQuest(string key, Action<OnlineGameSnapshot, string> done) =>
        SendQuest(callback => api.ClaimQuest(key, callback), done);

    internal void CancelQuest(string key, Action<OnlineGameSnapshot, string> done) =>
        SendQuest(callback => api.CancelQuest(key, callback), done);

    internal void MarkQuestsViewed(string[] keys) =>
        SendQuest(callback => api.MarkQuestsViewed(keys, callback), null);

    /// <summary>Talking to a villager: met for good, +20 friendship the first time each day.</summary>
    internal void RecordTalk(string npc)
    {
        if (api == null || Snapshot == null || string.IsNullOrEmpty(npc)) return;
        StartCoroutine(api.RecordTalk(npc, (snapshot, error) =>
        {
            if (!string.IsNullOrEmpty(error)) return;
            ApplyResult(snapshot, null);
            // At 8 hearts the villager hands grandpa's keepsake over once they finish talking.
            if (!string.IsNullOrEmpty(snapshot?.keepsakeOffer?.npc))
                StartCoroutine(GrandpaStory.PresentOffer(this, snapshot.keepsakeOffer));
        }));
    }

    /// <summary>The Night Without a Moon: the server applies the ending and its rewards.</summary>
    internal void ChooseGrandpaEnding(string choice, Action<OnlineGameSnapshot, string> done) =>
        SendQuest(callback => api.ChooseGrandpaEnding(choice, callback), done);

    /// <summary>A mine monster died: slay quests count it (GameLocation.damageMonster).</summary>
    internal void ReportMonsterKill(string kind, int floor)
    {
        if (api == null || Snapshot == null || floor < 1) return;
        StartCoroutine(api.ReportMonsterKill(kind, floor, (snapshot, error) =>
        {
            if (string.IsNullOrEmpty(error)) ApplyResult(snapshot, null);
        }));
    }
}
