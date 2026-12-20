using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Progress requests: friendship, daily events, milestones, professions, the mines and the overnight settlement.</summary>
public sealed partial class OnlineGameState
{
    private readonly Dictionary<string, StartupApiClient.NpcFriendshipRecord> npcFriendships = new(StringComparer.Ordinal);
    private bool shippingSettlementInProgress;
    private bool mineArrivalPending;
    private float nextMineArrivalAttempt;

    public int GetNpcFriendshipPoints(string npcName) =>
        GetNpcFriendship(npcName)?.points ?? 0;

    internal StartupApiClient.NpcFriendshipRecord GetNpcFriendship(string npcName) =>
        npcName == null ? null : npcFriendships.GetValueOrDefault(npcName);

    public void GiveNpcGift(string npcName, int slot, string itemId, Action<OnlineGiftReaction, string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke(null, "Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.GiveNpcGift(npcName, slot, itemId, (snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            if (string.IsNullOrEmpty(error)) RefreshNpcFriendships();
            done?.Invoke(string.IsNullOrEmpty(error) ? snapshot?.giftReaction : null, error);
        }));
    }

    private void RefreshNpcFriendships()
    {
        if (api == null || !api.IsSignedIn) return;
        StartCoroutine(api.LoadNpcFriendships((response, error) =>
        {
            if (!string.IsNullOrEmpty(error) || response?.friends == null) return;
            npcFriendships.Clear();
            foreach (var friend in response.friends)
                if (friend != null && !string.IsNullOrEmpty(friend.npcName))
                    npcFriendships[friend.npcName] = friend;
            FriendshipsVersion++;
        }));
    }

    private void OnDayStarted(int day) => RequestDaySettlement(day);

    /// <summary>Takes a letter about passing out, from the morning of <paramref name="day"/>, out of the mailbox.</summary>
    internal void ReadPassOutLetter(int day, Action<string> done) =>
        CoopRequest(api?.ReadPassOutLetter(day, Finish(done)), done);

    internal void RequestDaySettlement(int day)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null || Snapshot.gameDay >= day || shippingSettlementInProgress) return;
        StartCoroutine(SettleShippingDay(day));
    }

    private IEnumerator SettleShippingDay(int day)
    {
        shippingSettlementInProgress = true;
        for (int attempt = 0; attempt < 3 && api != null && api.IsSignedIn; attempt++)
        {
            OnlineGameSnapshot settled = null;
            string settleError = null;
            yield return api.AdvanceGameDay(day, (snapshot, error) =>
            {
                settled = snapshot;
                settleError = error;
            }, PassedOutAt);
            if (string.IsNullOrEmpty(settleError) && settled != null)
            {
                PassedOutAt = null;
                ApplyResult(settled, null);
                RefreshNpcFriendships();
                if (IsCropMap(LocationManager.Instance?.CurrentLocation?.LocationName))
                    RefreshFarmCrops();
                shippingSettlementInProgress = false;
                yield break;
            }
            OnlineGameSnapshot refreshed = null;
            yield return api.LoadGameState((snapshot, error) =>
            {
                if (string.IsNullOrEmpty(error)) refreshed = snapshot;
            });
            if (refreshed != null)
            {
                ApplyResult(refreshed, null);
                if (refreshed.gameDay >= day)
                {
                    shippingSettlementInProgress = false;
                    yield break;
                }
            }
            yield return new WaitForSecondsRealtime(5f);
        }
        shippingSettlementInProgress = false;
        if (FarmDayClock.Instance?.IsChangingDay != true)
            NpcConversation.ShowNotice("Chưa thể quyết toán thùng bán hàng; hãy kiểm tra kết nối.");
    }

    internal void ActOnDailyEvent(StartupApiClient.DailyEventAction action, Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.ActOnDailyEvent(action, (snapshot, error) =>
        {
            if (error == null || action.action != "cutscene") ApplyResult(snapshot, error);
            done(error);
        }));
    }

    /// <summary>Saves the profession picked at a skill's level 5 or 10.</summary>
    internal void ChooseProfession(int skill, int level, int profession, Action<string> done)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.ChooseProfession(skill, level, profession, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    /// <summary>Closes the night's level-up screen for (skill, level) on the server (Farmer.newLevels).</summary>
    internal void FinishLevelUp(int skill, int level, Action<string> done)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.FinishLevelUp(skill, level, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    /// <summary>Where the farmer passed out at 2 AM, sent with the next day's settlement.</summary>
    internal string PassedOutAt { get; set; }

    /// <summary>
    /// Settles a knockout on a mine floor. Calls back with the gold and items that were lost
    /// (worked out from the snapshots), or an error when the server refused it.
    /// </summary>
    internal void MineKnockout(int floor, Action<long, List<(string ItemId, int Amount)>, string> done)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null)
        {
            done(0, new List<(string, int)>(), "Bạn chưa đăng nhập.");
            return;
        }
        StartCoroutine(SettleKnockout(floor, done));
    }

    private IEnumerator SettleKnockout(int floor, Action<long, List<(string ItemId, int Amount)>, string> done)
    {
        var before = Snapshot;
        string lastError = null;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            // The server checks the farmer is still on that floor.
            yield return PushPresence();
            OnlineGameSnapshot result = null;
            string error = null;
            yield return api.MineKnockout(floor, (snapshot, failure) => { result = snapshot; error = failure; });
            if (error == null && result != null)
            {
                var lost = new List<(string, int)>();
                foreach (var stack in before.inventory ?? Array.Empty<OnlineStack>())
                {
                    if (stack == null || string.IsNullOrEmpty(stack.itemId)) continue;
                    bool kept = false;
                    foreach (var now in result.inventory ?? Array.Empty<OnlineStack>())
                        if (now != null && now.slot == stack.slot && now.itemId == stack.itemId) { kept = true; break; }
                    if (!kept) lost.Add((stack.itemId, stack.amount));
                }
                long gold = Math.Max(0, before.money - result.money);
                ApplyResult(result, null);
                done(gold, lost, null);
                yield break;
            }
            lastError = error;
        }
        done(0, new List<(string, int)>(), lastError);
    }

    internal void RecordMineArrival(int floor)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null || mineArrivalPending ||
            floor < 1 || !(floor <= 120 ? floor == Snapshot.deepestMineFloor + 1
                : MineManager.IsSkullCavern(floor) && floor > Snapshot.deepestMineFloor) ||
            Time.unscaledTime < nextMineArrivalAttempt) return;
        StartCoroutine(SaveMineArrival(floor));
    }

    private IEnumerator SaveMineArrival(int floor)
    {
        mineArrivalPending = true;
        string requestId = Guid.NewGuid().ToString();
        try
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                OnlineGameSnapshot saved = null;
                string error = null;
                yield return api.RecordMineArrival(floor, requestId,
                    (snapshot, failure) => { saved = snapshot; error = failure; });
                if (error == null && saved != null)
                {
                    if (floor % 5 == 0 && saved.deepestMineFloor > Snapshot.deepestMineFloor &&
                        MineManager.CurrentFloor == floor && MineManager.IsInMine)
                        GameAudio.Play("crystal");
                    ApplyResult(saved, null);
                    yield break;
                }
                if (!ApiErrorCodes.Is(error, ApiErrorCodes.PositionNotSynced) &&
                    !ApiErrorCodes.Is(error, ApiErrorCodes.StateChanged)) break;
                yield return new WaitForSecondsRealtime(0.4f);
            }
            nextMineArrivalAttempt = Time.unscaledTime + 2f;
        }
        finally { mineArrivalPending = false; }
    }

    /// <summary>
    /// A mine stone was broken on this floor visit: the server adds its Mining experience. A stone
    /// <paramref name="trampled"/> by a Dust Spirit (destroyObject with no farmer) is only marked gone.
    /// </summary>
    internal void BreakMineStone(int floor, int tileX, int tileY, int stoneIndex, bool bonus, bool trampled = false)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null || MineManager.FloorVisit == 0) return;
        StartCoroutine(BreakMineStoneRoutine(floor, MineManager.FloorVisit, tileX, tileY, stoneIndex, bonus, trampled));
    }

    private IEnumerator BreakMineStoneRoutine(int floor, int visit, int tileX, int tileY, int stoneIndex, bool bonus,
        bool trampled)
    {
        // The server checks the farmer is near the stone against the last presence sync.
        yield return PushPresence();
        yield return api.BreakMineStone(floor, visit, tileX, tileY, stoneIndex, bonus,
            (snapshot, error) => { if (error == null) ApplyResult(snapshot, null); }, trampled);
    }

    /// <summary>
    /// A mine barrel broken, a mine tile hoed or a floor item picked up (kind "barrel", "dig", "forage"):
    /// done gets what the server gave (already in the bag), or the error.
    /// </summary>
    internal void MineObject(string kind, int floor, int tileX, int tileY, string itemId,
        Action<OnlineArtifactDig[], string> done, bool platform = false)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null || MineManager.FloorVisit == 0)
        {
            done?.Invoke(null, "Bạn cần đăng nhập.");
            return;
        }
        StartCoroutine(MineObjectRoutine(kind, floor, MineManager.FloorVisit, tileX, tileY, itemId, platform, done));
    }

    /// <summary>The barrels left on a floor's platforms, or -1 before its first visit ever.</summary>
    internal int MinePlatformBarrelsLeft(int floor)
    {
        if (Snapshot?.minePlatformBarrels != null)
            foreach (var entry in Snapshot.minePlatformBarrels)
                if (entry != null && entry.floor == floor) return entry.left;
        return -1;
    }

    /// <summary>Records the platform barrels laid on a floor's first visit (permanentMineChanges).</summary>
    internal void RecordMinePlatforms(int floor, int count)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null) return;
        StartCoroutine(RecordMinePlatformsRoutine(floor, count));
    }

    private IEnumerator RecordMinePlatformsRoutine(int floor, int count)
    {
        yield return PushPresence();
        yield return api.RecordMinePlatforms(floor, count, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
        });
    }

    private IEnumerator MineObjectRoutine(string kind, int floor, int visit, int tileX, int tileY, string itemId,
        bool platform, Action<OnlineArtifactDig[], string> done)
    {
        // The server checks the farmer's reach against the last presence sync.
        yield return PushPresence();
        yield return api.MineObject(kind, floor, visit, tileX, tileY, itemId, platform, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error == null ? snapshot?.mineFinds ?? Array.Empty<OnlineArtifactDig>() : null, error);
        });
    }

    internal void ActOnMilestone(StartupApiClient.MilestoneAction action, Action<string> done) =>
        ActOnMilestone(action, (_, error) => done(error));

    internal void ActOnMilestone(StartupApiClient.MilestoneAction action, Action<OnlineGameSnapshot, string> done)
    {
        if (api == null || Snapshot == null) { done(null, "Bạn cần đăng nhập."); return; }
        StartCoroutine(api.ActOnMilestone(action, (snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            if (string.IsNullOrEmpty(error) && action.id == "pet_adoption") RefreshNpcFriendships();
            done(snapshot, error);
        }));
    }

    internal void ClaimMineTreasure(int floor, Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Hãy đăng nhập để nhận phần thưởng trong mỏ."); return; }
        StartCoroutine(api.ClaimMineTreasure(floor, (snapshot, error) =>
        {
            if (error == null && snapshot != null)
            {
                if (snapshot.version >= Snapshot.version) ApplyResult(snapshot, null);
            }
            else if (error == null) error = "Không nhận được phần thưởng trong mỏ.";
            done(error);
        }));
    }
}
