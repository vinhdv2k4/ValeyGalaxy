using System;
using System.Collections;

/// <summary>Coop and barn equipment: incubators, hatching, the Auto-Grabber and the Feed Hopper.</summary>
public sealed partial class StartupApiClient
{
    internal IEnumerator Incubate(string objectId, string itemId, int minute, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/incubate", new IncubateBody
            { requestId = Guid.NewGuid().ToString(), objectId = objectId, itemId = itemId, minute = minute }, done);

    internal IEnumerator Hatch(string objectId, string name, int minute, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/hatch", new HatchBody
            { requestId = Guid.NewGuid().ToString(), objectId = objectId, name = name, minute = minute }, done);

    internal IEnumerator FillHopper(string buildingId, int amount, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/hopper-fill", new HopperFillBody
            { requestId = Guid.NewGuid().ToString(), buildingId = buildingId, amount = amount }, done);

    internal IEnumerator OpenAutoGrabber(string objectId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/ranch/grabber", new GrabberBody { requestId = Guid.NewGuid().ToString(), objectId = objectId }, done);

    [Serializable] private sealed class IncubateBody { public string requestId, objectId, itemId; public int minute; }
    [Serializable] private sealed class HatchBody { public string requestId, objectId, name; public int minute; }
    [Serializable] private sealed class HopperFillBody { public string requestId, buildingId; public int amount; }
    [Serializable] private sealed class GrabberBody { public string requestId, objectId; }
}
