using System.Collections.Generic;
using DailyEvents;
using UnityEngine;

/// <summary>
/// The day's artifact spots on a map (Object 590: worms wiggling out of the ground): the spots
/// come from the shared ForageSpawns generator, less those already dug today. The hoe landing on
/// one asks the server to dig it up; what it gives depends on the map (an artifact, a lost book,
/// clay or seeds).
/// </summary>
internal sealed class ArtifactSpotView : MonoBehaviour
{
    private static Dictionary<string, (int X, int Y)[]> tiles;
    private static readonly List<ArtifactSpotView> Views = new();

    private GameLocation location;
    private readonly Dictionary<Vector2Int, SpriteRenderer> shown = new();
    private int shownDay = -1, shownVersion = -1;
    private bool digging;

    internal static void Attach(GameLocation map)
    {
        if (map == null || ForageSpawns.ArtifactsOf(map.LocationName).Length == 0 ||
            map.GetComponent<ArtifactSpotView>() != null) return;
        map.gameObject.AddComponent<ArtifactSpotView>().location = map;
    }

    private void OnEnable() => Views.Add(this);
    private void OnDisable() => Views.Remove(this);

    /// <summary>The artifact spots (object 590) on <paramref name="map"/> now (the Tracker's arrows).</summary>
    internal static IEnumerable<Vector2Int> ShownTiles(GameLocation map)
    {
        foreach (var view in Views)
        {
            if (view.location != map) continue;
            foreach (var pair in view.shown)
                if (pair.Value != null) yield return pair.Key;
        }
    }

    private static Dictionary<string, (int X, int Y)[]> Tiles
    {
        get
        {
            if (tiles != null) return tiles;
            var text = Resources.Load<TextAsset>("Data/ForageTiles");
            tiles = text != null ? ForageSpawns.ParseTiles(text.text) : new Dictionary<string, (int X, int Y)[]>();
            return tiles;
        }
    }

    private static OnlineGameState Online => LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();

    private void Update()
    {
        var snapshot = Online?.Snapshot;
        if (snapshot == null || LocationManager.Instance?.CurrentLocation != location) return;
        if (snapshot.gameDay != shownDay || snapshot.version != shownVersion)
        {
            shownDay = snapshot.gameDay;
            shownVersion = snapshot.version;
            Rebuild(snapshot);
        }
        // The worms wiggle: the sprite flips back and forth.
        bool flip = Mathf.FloorToInt(Time.time * 3f) % 2 == 0;
        foreach (var renderer in shown.Values)
            if (renderer != null) renderer.flipX = flip;
    }

    private void Rebuild(OnlineGameSnapshot snapshot)
    {
        var dug = new HashSet<string>(snapshot.artifactSpotsDug ?? System.Array.Empty<string>());
        var keep = new HashSet<Vector2Int>();
        foreach (var (x, y) in ForageSpawns.ArtifactSpotsForDay(Tiles, location.LocationName, snapshot.gameDay))
        {
            if (dug.Contains($"{snapshot.gameDay}/{location.LocationName}/{x}/{y}")) continue;
            var tile = new Vector2Int(x, y);
            Vector3 center = location.TileCenter(x, y);
            if (Blocked(center)) continue;
            keep.Add(tile);
            if (shown.TryGetValue(tile, out var existing) && existing != null) continue;
            shown[tile] = CreateVisual(center);
        }
        foreach (var tile in new List<Vector2Int>(shown.Keys))
        {
            if (keep.Contains(tile)) continue;
            if (shown[tile] != null) Destroy(shown[tile].gameObject);
            shown.Remove(tile);
        }
    }

    private static bool Blocked(Vector3 center)
    {
        foreach (var hit in Physics2D.OverlapBoxAll(center, Vector2.one * 0.6f, 0f))
            if (!hit.isTrigger && hit.GetComponentInParent<CharacterMotor>() == null &&
                hit.GetComponentInParent<NpcActor>() == null) return true;
        return false;
    }

    private SpriteRenderer CreateVisual(Vector3 center)
    {
        var visual = new GameObject("Artifact spot");
        visual.transform.SetParent(transform, false);
        visual.transform.position = center;
        var renderer = visual.AddComponent<SpriteRenderer>();
        Sprite icon = Online?.ResolveItem("object_590")?.GetIcon();
        if (icon != null)
        {
            renderer.sprite = icon;
            float size = Mathf.Max(icon.bounds.size.x, icon.bounds.size.y);
            if (size > 0f) visual.transform.localScale = Vector3.one / size;
        }
        renderer.sortingOrder = WorldSortOrder.GetOrder(center.y - 0.3f);
        return renderer;
    }

    /// <summary>The hoe lands on the tile in front of the farmer: dig the spot there, if any.</summary>
    internal static bool TryDig(Vector3 standing, Vector2 facing)
    {
        var current = LocationManager.Instance?.CurrentLocation;
        Vector2Int target = NpcPathfinder.WorldToTile((Vector2)standing + (facing.sqrMagnitude > 0.001f ? facing.normalized : Vector2.down));
        foreach (var view in Views)
        {
            if (view.location != current || view.digging || !view.shown.TryGetValue(target, out var spot) || spot == null)
                continue;
            view.Dig(target);
            return true;
        }
        return false;
    }

    private void Dig(Vector2Int tile)
    {
        var online = Online;
        if (online == null) return;
        digging = true;
        GameAudio.Play("hoeHit");
        online.DigArtifactSpot(location.LocationName, tile.x, tile.y, (found, error) =>
        {
            digging = false;
            if (!string.IsNullOrEmpty(error))
            {
                NpcConversation.ShowNotice(error);
                return;
            }
            if (shown.TryGetValue(tile, out var spot) && spot != null) Destroy(spot.gameObject);
            shown.Remove(tile);
            // A lost book is announced as it reaches the library; anything else pops up like a pickup.
            if (found == null || found.itemId == "object_102") return;
            var item = online.ResolveItem(found.itemId);
            bool artifact = MuseumPieces.IndexOf(found.itemId) >= 0;
            GameAudio.Play(artifact ? "newArtifact" : "dirtyHit");
            if (item != null) HudToast.ShowItem(item, Mathf.Max(1, found.amount));
        });
    }
}
