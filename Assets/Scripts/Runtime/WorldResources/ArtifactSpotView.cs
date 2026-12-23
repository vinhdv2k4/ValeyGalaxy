using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a hoe finds on a map: the artifact spots (Object 590, worms wiggling out of the ground) the server
/// keeps there, and off the farm the tiles hoed today, which are soil until the next morning. The hoe
/// landing there asks the server; what comes up falls on the ground.
/// </summary>
internal sealed class ArtifactSpotView : MonoBehaviour
{
    private sealed class Spot
    {
        internal SpriteRenderer Renderer;
        internal Vector3 Center;
        internal float ShakenUntil;
    }

    private static readonly List<ArtifactSpotView> Views = new();
    private static Sprite[] frames;

    private GameLocation location;
    private readonly Dictionary<Vector2Int, Spot> shown = new();
    private readonly Dictionary<Vector2Int, SpriteRenderer> hoed = new();
    private int shownDay = -1, shownVersion = -1;
    private float pendingTicks;

    internal static void Attach(GameLocation map)
    {
        if (map == null || !map.IsOutdoors || map.GetComponent<ArtifactSpotView>() != null) return;
        map.gameObject.AddComponent<ArtifactSpotView>().location = map;
    }

    private void OnEnable() => Views.Add(this);
    private void OnDisable() => Views.Remove(this);

    /// <summary>The artifact spots on <paramref name="map"/> now (the Tracker's arrows).</summary>
    internal static IEnumerable<Vector2Int> ShownTiles(GameLocation map)
    {
        foreach (var view in Views)
        {
            if (view.location != map) continue;
            foreach (Vector2Int tile in view.shown.Keys) yield return tile;
        }
    }

    private static OnlineGameState Online => LocationManager.LocalFarmerComponent<OnlineGameState>();

    private void Update()
    {
        var snapshot = Online?.Snapshot;
        if (snapshot == null || LocationManager.Instance?.CurrentLocation != location) return;
        if (snapshot.gameDay != shownDay || snapshot.version != shownVersion)
        {
            shownDay = snapshot.gameDay;
            shownVersion = snapshot.version;
            ShowSpots(snapshot);
            ShowHoed(snapshot);
        }
        Wiggle();
    }

    /// <summary>
    /// Object.draw of 590: Cursors (368, 32), four frames of 100 ms, then the first for 800; updateWhenCurrentLocation
    /// shakes it for 100 ms at 1% a tick.
    /// </summary>
    private void Wiggle()
    {
        if (shown.Count == 0) return;
        int ms = (int)(Time.timeAsDouble * 1000.0 % 1200.0);
        Sprite frame = frames[ms <= 400 ? ms % 400 / 100 : 0];
        pendingTicks = Mathf.Min(pendingTicks + Time.deltaTime * 60f, 10f);
        int ticks = (int)pendingTicks;
        pendingTicks -= ticks;
        foreach (Spot spot in shown.Values)
        {
            for (int i = 0; i < ticks; i++)
                if (UnityEngine.Random.value < 0.01f) spot.ShakenUntil = Time.time + 0.1f;
            spot.Renderer.sprite = frame;
            spot.Renderer.transform.position = spot.Center + (Time.time < spot.ShakenUntil
                ? new Vector3(UnityEngine.Random.Range(-1, 2), UnityEngine.Random.Range(-1, 2)) / 64f : Vector3.zero);
        }
    }

    private void ShowSpots(OnlineGameSnapshot snapshot)
    {
        if (frames == null)
        {
            Texture2D cursors = StardewUiAtlas.Cursors;
            if (cursors == null) return;
            frames = new Sprite[4];
            for (int i = 0; i < 4; i++) frames[i] = AtlasSprites.FromTop(cursors, 368 + i * 16, 32, 16, 16, new Vector2(0.5f, 0.5f));
        }
        var keep = new HashSet<Vector2Int>();
        foreach (var spot in snapshot.artifactSpots ?? Array.Empty<OnlineArtifactSpot>())
        {
            if (spot.location != location.LocationName) continue;
            var tile = new Vector2Int(spot.x, spot.y);
            keep.Add(tile);
            if (shown.ContainsKey(tile)) continue;
            Vector3 center = location.TileCenter(spot.x, spot.y);
            SpriteRenderer renderer = Create("Artifact spot", center);
            renderer.flipX = UnityEngine.Random.value < 0.5f;
            // isPassable: sorted by its top edge, under whoever walks over it.
            renderer.sortingOrder = WorldSortOrder.GetOrder(center.y + 0.5f);
            shown[tile] = new Spot { Renderer = renderer, Center = center };
        }
        foreach (var tile in new List<Vector2Int>(shown.Keys))
        {
            if (keep.Contains(tile)) continue;
            Destroy(shown[tile].Renderer.gameObject);
            shown.Remove(tile);
        }
    }

    /// <summary>HoeDirt.draw off the farm: dark on the Mountain, snowy in winter but for the Desert; each tile joins its neighbours.</summary>
    private void ShowHoed(OnlineGameSnapshot snapshot)
    {
        string prefix = $"{snapshot.gameDay}/{location.LocationName}/";
        var keep = new HashSet<Vector2Int>();
        foreach (string key in snapshot.groundHoed ?? Array.Empty<string>())
        {
            if (!key.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string[] at = key.Substring(prefix.Length).Split('/');
            if (at.Length == 2 && int.TryParse(at[0], out int x) && int.TryParse(at[1], out int y)) keep.Add(new Vector2Int(x, y));
        }
        foreach (var tile in new List<Vector2Int>(hoed.Keys))
        {
            if (keep.Contains(tile)) continue;
            Destroy(hoed[tile].gameObject);
            hoed.Remove(tile);
        }
        if (keep.Count == 0) return;
        bool snow = FruitTreeView.SeasonFor(location) == 3 && location.LocationName != "Desert";
        Texture2D sheet = location.LocationName == "Mountain" ? SeasonalTextures.Find("hoeDirtDark")
            : snow ? SeasonalTextures.Find("hoeDirtSnow") : LocationManager.LocalFarmerComponent<PlayerFarmingInteractor>()?.HoeDirtAtlas;
        if (sheet == null) return;
        foreach (Vector2Int tile in keep)
        {
            if (!hoed.TryGetValue(tile, out SpriteRenderer soil))
            {
                hoed[tile] = soil = Create("Hoed ground", location.TileCenter(tile.x, tile.y));
                soil.sortingOrder = WorldSortOrder.LayerPaths + 1;
            }
            soil.sprite = MineManager.HoeDirtSprite(sheet, keep.Contains(tile + Vector2Int.down), keep.Contains(tile + Vector2Int.right),
                keep.Contains(tile + Vector2Int.up), keep.Contains(tile + Vector2Int.left));
        }
    }

    private SpriteRenderer Create(string what, Vector3 center)
    {
        var visual = new GameObject(what);
        visual.transform.SetParent(transform, false);
        visual.transform.position = center;
        return visual.AddComponent<SpriteRenderer>();
    }

    /// <summary>
    /// Hoe.DoFunction off the farm: the swing's tiles are hoed on the server, once a day each, and an artifact spot
    /// there is dug up. The ground of the Farm is the farming tools' own; the server finds its spots as it is tilled.
    /// </summary>
    internal static void TryHoe(PlayerFarmingInteractor farming, Vector2 facing, int power)
    {
        var map = LocationManager.Instance?.CurrentLocation;
        if (map == null || farming == null || LandSlots.IsFarmland(map.LocationName) || map.GetComponent<ArtifactSpotView>() is not { } view ||
            !farming.TryGetToolTile(facing, farming.PointerTarget, false, out Vector2Int first)) return;
        var tiles = ToolArea.TilesAffected(first, power, ToolArea.FacingDirection(facing)).FindAll(view.CanHoe);
        if (tiles.Count == 0 || Online is not { } online) return;
        GameAudio.Play("hoeHit");
        foreach (Vector2Int tile in tiles)
            SheetAnimationEffect.DirtKick(map.TileCenter(tile.x, tile.y), tiles.Count > 2 ? Vector2Int.Distance(tiles[0], tile) * 0.03f : 0f);
        online.HoeGround(map.LocationName, power, tiles, error =>
        {
            if (error != null) NpcConversation.ShowNotice(error);
        });
    }

    private bool CanHoe(Vector2Int tile)
    {
        if (shown.ContainsKey(tile)) return true;
        if (hoed.ContainsKey(tile) || Ground?.CanHoe(tile.x, tile.y) != true) return false;
        // isTileOccupied: nothing may stand on it.
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(location.TileCenter(tile.x, tile.y), Vector2.one * 0.6f, 0f))
            if (!hit.isTrigger && hit.GetComponentInParent<CharacterMotor>() == null) return false;
        return true;
    }

    private static Dictionary<string, DailyEvents.ForageSpawns.DigMap> digMaps;

    private DailyEvents.ForageSpawns.DigMap Ground
    {
        get
        {
            digMaps ??= DailyEvents.ForageSpawns.ParseDigTiles(Resources.Load<TextAsset>("Data/DigTiles")?.text ?? "");
            return digMaps.TryGetValue(location.LocationName, out var map) ? map : null;
        }
    }
}
