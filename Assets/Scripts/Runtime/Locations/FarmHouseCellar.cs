using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// FarmHouse.setMapForUpgradeLevel(3): AddCellarTiles applies the FarmHouse_Cellar map override
/// (the stairs below the kitchen) and createCellarWarps turns its "Warp Cellar 3 2" / "Warp Cellar 4 2"
/// touch actions into warps down to the Cellar.
/// </summary>
internal static class FarmHouseCellar
{
    // GameLocation.ApplyMapOverride walks the override's layers in order.
    private static readonly string[] Layers = { "Back", "Buildings", "Front", "AlwaysFront" };
    private const string AppliedMarker = "CellarOverride";

    internal static void Attach(GameLocation house)
    {
        if (house == null || house.LocationName != "FarmHouse" || FarmHouseLevels.MapLevel(house) < 2 ||
            FarmHouseLevels.CurrentLevel() < 3 || house.transform.Find(AppliedMarker) != null) return;
        GameObject overlay = LocationManager.Instance?.FindMapPrefab("FarmHouse_Cellar");
        if (overlay == null)
        {
            Debug.LogWarning("[FarmHouse] FarmHouse_Cellar map override is missing.");
            return;
        }
        new GameObject(AppliedMarker).transform.SetParent(house.transform, false);
        ApplyOverride(house.transform, overlay.transform);
        // Cellar.tbin warps back to FarmHouse 19 34 and 20 34.
        house.AddWarp(new LocationWarp(19, 35, "Cellar", 3, 2));
        house.AddWarp(new LocationWarp(20, 35, "Cellar", 4, 2));
        house.EnsureWarpTriggers();
    }

    /// <summary>
    /// ApplyMapOverride: at each cell where a layer of the override has a tile, that layer and every
    /// later one are copied over, empty cells included (so the stairs replace the bottom wall).
    /// </summary>
    private static void ApplyOverride(Transform house, Transform overlay)
    {
        var sources = new Tilemap[Layers.Length];
        var targets = new Tilemap[Layers.Length];
        var bounds = new BoundsInt();
        bool any = false;
        for (int i = 0; i < Layers.Length; i++)
        {
            sources[i] = overlay.Find(Layers[i])?.GetComponent<Tilemap>();
            targets[i] = house.Find(Layers[i])?.GetComponent<Tilemap>();
            if (sources[i] == null) continue;
            BoundsInt b = sources[i].cellBounds;
            if (b.size.x <= 0 || b.size.y <= 0) continue;
            if (!any) { bounds = b; any = true; continue; }
            bounds.SetMinMax(Vector3Int.Min(bounds.min, b.min), Vector3Int.Max(bounds.max, b.max));
        }
        if (!any) return;
        Tilemap sourceCollision = overlay.Find("MapCollision")?.GetComponent<Tilemap>();
        Tilemap collision = house.Find("MapCollision")?.GetComponent<Tilemap>();
        bool collisionChanged = false;
        foreach (Vector3Int cell in bounds.allPositionsWithin)
        {
            bool copying = false;
            for (int i = 0; i < Layers.Length; i++)
            {
                if (sources[i] == null) continue;
                TileBase tile = sources[i].GetTile(cell);
                if (!copying && tile == null) continue;
                copying = true;
                if (targets[i] == null) continue;
                targets[i].SetTile(cell, tile);
                if (tile == null) continue;
                targets[i].SetTileFlags(cell, TileFlags.None);
                targets[i].SetTransformMatrix(cell, sources[i].GetTransformMatrix(cell));
                targets[i].SetColor(cell, sources[i].GetColor(cell));
            }
            if (!copying || collision == null || sourceCollision == null) continue;
            collision.SetTile(cell, sourceCollision.GetTile(cell));
            collisionChanged = true;
        }
        if (!collisionChanged) return;
        collision.GetComponent<TilemapCollider2D>()?.ProcessTilemapChanges();
        collision.GetComponent<CompositeCollider2D>()?.GenerateGeometry();
    }
}
