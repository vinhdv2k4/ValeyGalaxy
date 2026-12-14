using System;

/// <summary>Fish Pond requests (see FishPondView).</summary>
public sealed partial class OnlineGameState
{
    /// <summary>
    /// "add", "collect", "give", "sign", "unsign", "netting" or "empty" on a pond; the bag slot and item are
    /// the one in hand when the action uses it.
    /// </summary>
    internal void FishPondAction(string action, string buildingId, int slot, string itemId, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.FishPondAction(action, buildingId, slot, itemId, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    /// <summary>Willy's FullCrabPond line was heard: the server hands over his Pearl.</summary>
    internal void HearWillyCrabLine(Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        Snapshot.fullCrabPondPending = false;
        StartCoroutine(api.FishPondAction("willy", "", -1, null, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    /// <summary>FishingRod in a pond: the hooked fish leaves the pond; the snapshot comes back with it.</summary>
    internal void FishInPond(string buildingId, Action<StartupApiClient.FishPondCatch, string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke(null, "Bạn cần đăng nhập."); return; }
        StartCoroutine(api.FishInPond(buildingId, (result, error) =>
        {
            if (error == null && result?.snapshot != null) ApplyResult(result.snapshot, null);
            done?.Invoke(result, error);
        }));
    }
}

/// <summary>GameSnapshot.FishPonds: one Fish Pond's fish, requests and bucket.</summary>
[Serializable]
public sealed class OnlineFishPond
{
    public string id, fish, output, neededItem, sign;
    public int population, maxOccupants, lastUnlockedGate, daysSinceSpawn, spawnTime, outputAmount, neededCount,
        seedOffset, nettingStyle;
    public bool hasSpawnedFish, hasCompletedRequest, hasUnresolvedNeeds;
    public int[] waterColor;
}
