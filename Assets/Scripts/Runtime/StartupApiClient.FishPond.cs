using System;
using System.Collections;
using UnityEngine;

/// <summary>Fish Pond requests (FishPondView): stocking, the bucket, requests, sign, netting, emptying and fishing.</summary>
public sealed partial class StartupApiClient
{
    internal IEnumerator FishPondAction(string action, string buildingId, int slot, string itemId,
        Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/fishpond/" + action, new FishPondBody
            { requestId = Guid.NewGuid().ToString(), buildingId = buildingId, slot = slot, itemId = itemId }, done);

    /// <summary>The bobber in a pond hooks one of its fish (or pulls out an item at once).</summary>
    internal IEnumerator FishInPond(string buildingId, Action<FishPondCatch, string> done) =>
        Send("POST", "/api/game/fishpond/fish", new FishPondBody
            { requestId = Guid.NewGuid().ToString(), buildingId = buildingId, slot = -1 }, (json, error) =>
            done(error == null ? JsonUtility.FromJson<FishPondCatch>(json) : null, error));

    [Serializable] private sealed class FishPondBody { public string requestId, buildingId, itemId; public int slot; }

    [Serializable] public sealed class FishPondCatch
    {
        public OnlineGameSnapshot snapshot;
        public string attemptId, fishItemId;
        public int size;
        public bool pulled, treasure;
    }
}
