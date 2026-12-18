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
            RefreshNpcFriendships();
            // At 8 hearts the villager hands grandpa's keepsake over once they finish talking.
            if (!string.IsNullOrEmpty(snapshot?.keepsakeOffer?.npc))
                StartCoroutine(GrandpaStory.PresentOffer(this, snapshot.keepsakeOffer));
        }));
    }

    /// <summary>The Night Without a Moon: the server applies the ending and its rewards.</summary>
    internal void ChooseGrandpaEnding(string choice, Action<OnlineGameSnapshot, string> done) =>
        SendQuest(callback => api.ChooseGrandpaEnding(choice, callback), done);

    /// <summary>
    /// A mine monster died (GameLocation.damageMonster): the server counts it for the slay quests and the
    /// slayer goals, gives the Combat experience and rolls monsterDrop; <paramref name="dropped"/> gets
    /// what went into the bag. Returns false when there is no server to ask (offline).
    /// </summary>
    internal bool ReportMonsterKill(string kind, int floor, int tileX, int tileY, bool special, int color,
        Action<OnlineArtifactDig[]> dropped, bool held = false)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null || floor < 1) return false;
        StartCoroutine(ReportMonsterKillRoutine(kind, floor, MineManager.FloorVisit, tileX, tileY, special, color, held, dropped));
        return true;
    }

    private System.Collections.IEnumerator ReportMonsterKillRoutine(string kind, int floor, int visit, int tileX, int tileY, bool special,
        int color, bool held, Action<OnlineArtifactDig[]> dropped)
    {
        // The server checks the farmer is near where it died against the last presence sync.
        yield return PushPresence();
        var before = Snapshot?.monstersKilled;
        yield return api.ReportMonsterKill(kind, floor, visit, tileX, tileY, special, color, held, (snapshot, error) =>
        {
            if (!string.IsNullOrEmpty(error)) return;
            ApplyResult(snapshot, null);
            dropped?.Invoke(snapshot?.mineFinds ?? Array.Empty<OnlineArtifactDig>());
            MonsterSlayerGoals.AnnounceCompleted(before, snapshot?.monstersKilled);
        });
    }
}
