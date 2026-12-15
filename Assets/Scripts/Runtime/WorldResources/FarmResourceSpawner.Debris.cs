using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The farm's month-start debris from the server (Farm.spawnWeedsAndStones): weeds, stones, twigs,
/// grass and wild trees on free farm tiles. They are drawn with the same objects as the map's marker
/// debris and cleared through the same natural-resource request, which removes them for good.
/// </summary>
public sealed partial class FarmResourceSpawner
{
    private readonly Dictionary<Vector2Int, (string Signature, WorldResource Resource)> farmDebris = new();
    private Transform farmDebrisRoot;
    private GameLocation farmDebrisMap;

    private int weedsNoticeDay;

    internal void RestoreFarmDebris(GameLocation location, OnlineGameSnapshot snapshot)
    {
        // Strings\Locations:Farm_WeedsDestruction, a global message that morning.
        if (snapshot != null && snapshot.weedsDestroyedDay > 0 && snapshot.weedsDestroyedDay == snapshot.gameDay &&
            weedsNoticeDay != snapshot.gameDay)
        {
            weedsNoticeDay = snapshot.gameDay;
            HudToast.Show("Cỏ dại mọc lan đã phá hỏng thứ gì đó trên nông trại của bạn!", null);
        }
        if (location == null || snapshot?.farmDebris == null ||
            !location.LocationName.Equals("Farm", System.StringComparison.OrdinalIgnoreCase)) return;
        if (farmDebrisMap != location || farmDebrisRoot == null)
        {
            foreach (var entry in farmDebris.Values)
                if (entry.Resource != null) Destroy(entry.Resource.gameObject);
            farmDebris.Clear();
            farmDebrisMap = location;
            farmDebrisRoot = new GameObject("FarmDebris").transform;
            farmDebrisRoot.SetParent(location.transform, false);
        }
        int season = new DailyEvents.FarmDate(snapshot.gameDay).SeasonIndex;
        var wanted = new Dictionary<Vector2Int, OnlineFarmDebris>();
        foreach (var debris in snapshot.farmDebris)
            if (debris != null) wanted[new Vector2Int(debris.x, debris.y)] = debris;

        foreach (var tile in new List<Vector2Int>(farmDebris.Keys))
        {
            var current = farmDebris[tile];
            if (wanted.TryGetValue(tile, out var keep) && Signature(keep, season) == current.Signature) continue;
            if (current.Resource != null) Destroy(current.Resource.gameObject);
            farmDebris.Remove(tile);
        }
        foreach (var (tile, debris) in wanted)
        {
            if (farmDebris.ContainsKey(tile)) continue;
            var resource = SpawnDebris(location, debris, season);
            if (resource == null) continue;
            BindDebris(location, resource, debris);
            farmDebris[tile] = (Signature(debris, season), resource);
        }
    }

    private static string Signature(OnlineFarmDebris debris, int season) =>
        $"{debris.kind}/{debris.index}/{(debris.kind is "tree" or "grass" ? Mathf.Min(debris.stage, 5) : 0)}/{debris.stump}/" +
        (debris.kind == "grass" ? season : 0);

    private WorldResource SpawnDebris(GameLocation location, OnlineFarmDebris debris, int season)
    {
        Vector3 position = location.TileCenter(debris.x, debris.y);
        var random = new System.Random(debris.x * 1000 + debris.y);
        switch (debris.kind)
        {
            case "weed":
            {
                if (objectSheet == null) return null;
                var go = new GameObject("Weed");
                go.transform.SetParent(farmDebrisRoot, true);
                go.transform.position = position;
                var weed = go.AddComponent<FarmWeed>();
                weed.Setup(CreateObjectSprite(debris.index), fiberItem, mixedSeedItem, debris.index);
                return weed;
            }
            case "stone":
            {
                if (objectSheet == null) return null;
                var go = new GameObject("Rock");
                go.transform.SetParent(farmDebrisRoot, true);
                go.transform.position = position;
                var rock = go.AddComponent<FarmRock>();
                rock.Setup(CreateObjectSprite(debris.index), stoneItem);
                return rock;
            }
            case "twig":
            {
                if (objectSheet == null) return null;
                var go = new GameObject("Twig");
                go.transform.SetParent(farmDebrisRoot, true);
                go.transform.position = position;
                var twig = go.AddComponent<FarmTwig>();
                twig.Setup(CreateObjectSprite(debris.index), woodItem);
                return twig;
            }
            case "grass":
                return SpawnGrass(farmDebrisRoot, position, random, season, debris.stage);
            case "meteorite":
            {
                // ResourceClump 622: a 2x2 rock from springobjects, its tile the top-left one.
                if (objectSheet == null) return null;
                var go = new GameObject("Meteorite");
                go.transform.SetParent(farmDebrisRoot, true);
                go.transform.position = position + new Vector3(0.5f, -0.5f, 0f);
                var clump = go.AddComponent<FarmResourceClump>();
                clump.Setup(622, CreateObjectSprite(622, 32), null, stoneItem);
                return clump;
            }
            case "tree":
            {
                var type = (FarmTree.TreeType)Mathf.Clamp(debris.index, 1, 3);
                Texture2D sheet = type switch
                {
                    FarmTree.TreeType.Maple => mapleSheet,
                    FarmTree.TreeType.Oak => oakSheet != null ? oakSheet : mapleSheet,
                    _ => pineSheet != null ? pineSheet : mapleSheet
                };
                if (sheet == null) return null;
                if (debris.stage >= 5 || debris.stump)
                    return SpawnTree(farmDebrisRoot, position, type, sheet,
                        debris.stump ? VegetationStage.Stump : VegetationStage.Mature);
                // Tree.draw below stage 5: seed (32, 128), sprout (0, 128), sapling (16, 128), bush (0, 96, 16x32).
                RectInt source = debris.stage switch
                {
                    0 => new RectInt(32, 128, 16, 16), 1 => new RectInt(0, 128, 16, 16),
                    2 => new RectInt(16, 128, 16, 16), _ => new RectInt(0, 96, 16, 32)
                };
                var go = new GameObject("Tree");
                go.transform.SetParent(farmDebrisRoot, true);
                go.transform.position = position;
                var tree = go.AddComponent<FarmTree>();
                tree.SetupSapling(type, AtlasSprites.FromTop(sheet, source,
                    new Vector2(0.5f, source.height > 16 ? 0.25f : 0.5f)), debris.stage);
                return tree;
            }
        }
        return null;
    }

    private static void BindDebris(GameLocation location, WorldResource resource, OnlineFarmDebris debris)
    {
        resource.BindNaturalRemoval(location, (user, stump, done) =>
        {
            var online = user != null ? user.GetComponent<OnlineGameState>() : null;
            if (online == null) done(true);
            else online.ClearNaturalResource(location.LocationName, debris.x, debris.y, debris.kind, stump, done);
        });
    }
}
