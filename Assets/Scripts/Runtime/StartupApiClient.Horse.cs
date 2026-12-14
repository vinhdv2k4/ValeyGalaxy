using System;
using System.Collections;

/// <summary>The Stable's horse: naming, mounting, getting off and its hat (see HorseWorld, HorseRider).</summary>
public sealed partial class StartupApiClient
{
    internal IEnumerator NameHorse(string name, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/horse/name", new HorseNameBody { requestId = Guid.NewGuid().ToString(), name = name }, done);

    internal IEnumerator MountHorse(Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/horse/mount", new HorseBody { requestId = Guid.NewGuid().ToString() }, done);

    internal IEnumerator DismountHorse(string location, float x, float y, int facing, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/horse/dismount", new HorseDismountBody
            { requestId = Guid.NewGuid().ToString(), location = location, x = x, y = y, facing = facing }, done);

    internal IEnumerator HatHorse(int slot, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/horse/hat", new HorseHatBody { requestId = Guid.NewGuid().ToString(), slot = slot }, done);

    internal IEnumerator FluteHorse(string location, int tileX, int tileY, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/horse/flute", new HorseFluteBody
            { requestId = Guid.NewGuid().ToString(), location = location, tileX = tileX, tileY = tileY }, done);

    [Serializable] private sealed class HorseFluteBody { public string requestId, location; public int tileX, tileY; }
    [Serializable] private sealed class HorseBody { public string requestId; }
    [Serializable] private sealed class HorseNameBody { public string requestId, name; }
    [Serializable] private sealed class HorseDismountBody { public string requestId, location; public float x, y; public int facing; }
    [Serializable] private sealed class HorseHatBody { public string requestId; public int slot; }
}
