using System;
using System.Collections;

/// <summary>The Mill's hopper, farm building chests (Mill output box, Junimo Hut) and the Junimos' trips.</summary>
public sealed partial class StartupApiClient
{
    internal IEnumerator LoadMill(string buildingId, int slot, string itemId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/mill/load", new MillLoadBody
            { requestId = Guid.NewGuid().ToString(), buildingId = buildingId, slot = slot, itemId = itemId }, done);

    internal IEnumerator OpenBuildingChest(string buildingId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/buildings/chest", new FarmBuildingBody
            { requestId = Guid.NewGuid().ToString(), buildingId = buildingId }, done);

    internal IEnumerator ToggleJunimoHarvest(string buildingId, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/junimo/toggle", new FarmBuildingBody
            { requestId = Guid.NewGuid().ToString(), buildingId = buildingId }, done);

    // A Junimo names the crop it stands on; JsonUtility has no nullable ints, hence two body shapes.
    internal IEnumerator JunimoHarvest(string buildingId, int? tileX, int? tileY, Action<OnlineGameSnapshot, string> done) =>
        tileX.HasValue && tileY.HasValue
            ? SendState("/api/game/junimo/harvest", new JunimoTileBody
                { requestId = Guid.NewGuid().ToString(), buildingId = buildingId, tileX = tileX.Value, tileY = tileY.Value }, done)
            : SendState("/api/game/junimo/harvest", new FarmBuildingBody
                { requestId = Guid.NewGuid().ToString(), buildingId = buildingId }, done);

    [Serializable] private sealed class MillLoadBody { public string requestId, buildingId, itemId; public int slot; }
    [Serializable] private sealed class FarmBuildingBody { public string requestId, buildingId; }
    [Serializable] private sealed class JunimoTileBody { public string requestId, buildingId; public int tileX, tileY; }
}
