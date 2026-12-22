using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// The museum's displays (LibraryMuseum.museumPieces): every donated piece lies on one of the museum tables, the
/// Buildings tiles 1072-1074 and 1237-1238, where the server says it is. The action button on a piece tells what
/// it is; MuseumMenu puts them there.
/// </summary>
internal sealed class MuseumDisplay : MonoBehaviour
{
    private const string MapName = "ArchaeologyHouse";
    private static readonly HashSet<int> TableTiles = new() { 1072, 1073, 1074, 1237, 1238 };

    private GameLocation location;
    private readonly HashSet<Vector2Int> tables = new();
    private readonly Dictionary<int, GameObject> shown = new();
    private readonly Dictionary<Vector2Int, int> pieceAt = new();
    private OnlineMuseumPlacement[] shownFor;
    private int lifted = -1;

    internal static void Attach(GameLocation location)
    {
        if (location == null || location.ContentMapName != MapName || location.GetComponent<MuseumDisplay>() != null) return;
        location.gameObject.AddComponent<MuseumDisplay>().location = location;
    }

    private static OnlineGameState Online => LocationManager.LocalFarmerComponent<OnlineGameState>();

    /// <summary>The display of the museum the farmer is in, or null.</summary>
    internal static MuseumDisplay Here()
    {
        var location = LocationManager.Instance?.CurrentLocation;
        return location != null && location.ContentMapName == MapName ? location.GetComponent<MuseumDisplay>() : null;
    }

    internal GameLocation Map => location;
    internal IEnumerable<Vector2Int> Tables => tables;
    internal int PieceAt(Vector2Int tile) => pieceAt.TryGetValue(tile, out int piece) && piece != lifted ? piece : -1;

    /// <summary>isTileSuitableForMuseumPiece: a table with nothing on it.</summary>
    internal bool IsFree(Vector2Int tile) => tables.Contains(tile) && PieceAt(tile) < 0;

    /// <summary>The piece on the menu's cursor (-1: none) is off its table; the server keeps its place until it has another.</summary>
    internal int Lifted
    {
        set
        {
            lifted = value;
            foreach (var (piece, picture) in shown)
                if (picture != null) picture.SetActive(piece != lifted);
        }
    }

    private void Start()
    {
        var buildings = location.transform.Find("Buildings")?.GetComponent<Tilemap>();
        if (buildings == null) return;
        foreach (Vector3Int cell in buildings.cellBounds.allPositionsWithin)
            if (buildings.GetSprite(cell) is Sprite sprite && TableTiles.Contains(TileSpriteIndex.Get(sprite)))
                tables.Add(new Vector2Int(cell.x, -cell.y));
    }

    private void Update()
    {
        Refresh();
        ShowBooks();
        MeetGunther();
    }

    /// <summary>A milestone of the museum: something the server notes once.</summary>
    internal static void Tell(OnlineGameState online, string id) => online.ActOnMilestone(new StartupApiClient.MilestoneAction
    {
        action = "complete", id = id, day = online.Snapshot.gameDay, time = FarmDayClock.Instance?.TimeOfDay ?? 600, location = MapName
    }, error =>
    {
        if (!string.IsNullOrEmpty(error)) Debug.LogWarning("Museum: " + error);
    });

    private bool met;

    /// <summary>Event 0: coming in with something to donate, the quest to find Gunther becomes the one to donate it.</summary>
    private void MeetGunther()
    {
        if (LocationManager.Instance?.CurrentLocation != location || LocationManager.Instance.IsWarping) { met = false; return; }
        var online = Online;
        if (met || online?.Snapshot?.milestones == null) return;
        var snapshot = online.Snapshot;
        if (snapshot.museumDonations?.Length > 0 || snapshot.museumQuest?.quest == "quest24" || !snapshot.milestones.HasSeen("artifactFound") ||
            !MuseumCounter.HasDonation(snapshot, LocationManager.LocalFarmerComponent<PlayerInventory>())) return;
        met = true;
        Tell(online, "museum_quest");
    }

    private readonly Dictionary<Vector2Int, Transform> books = new();
    private OnlineGameSnapshot booksFor;

    /// <summary>Cursors (144, 447) over every shelf with a note not read yet, 16 px up and down in 4 s.</summary>
    private void ShowBooks()
    {
        var snapshot = Online?.Snapshot;
        if (snapshot != null && !ReferenceEquals(snapshot, booksFor))
        {
            booksFor = snapshot;
            var unread = new HashSet<Vector2Int>(LibraryBooks.Unread(snapshot));
            foreach (Vector2Int shelf in new List<Vector2Int>(books.Keys))
            {
                if (unread.Contains(shelf)) continue;
                Destroy(books[shelf].gameObject);
                books.Remove(shelf);
            }
            foreach (Vector2Int shelf in unread)
            {
                if (books.ContainsKey(shelf)) continue;
                var icon = new GameObject("Unread book").AddComponent<SpriteRenderer>();
                icon.transform.SetParent(transform, false);
                icon.sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors, 144, 447, 15, 15, new Vector2(0.5f, 0.5f));
                icon.sortingOrder = WorldSortOrder.LayerFront + 50;
                books[shelf] = icon.transform;
            }
        }
        // The top left corner is 112 px over the shelf's tile.
        float bob = 16f * Mathf.Sin(2f * Mathf.PI * (Time.time % 4f) / 4f);
        foreach (var (shelf, icon) in books)
            icon.position = location.TileCenter(shelf.x, shelf.y) + new Vector3(-2f, 32f + 82f - bob, 0f) / 64f;
    }

    /// <summary>Puts every piece on the table the server placed it on.</summary>
    internal void Refresh()
    {
        var placements = Online?.Snapshot?.museumPlacements;
        if (placements == null || ReferenceEquals(placements, shownFor)) return;
        shownFor = placements;
        pieceAt.Clear();
        var keep = new HashSet<int>();
        foreach (var placement in placements)
        {
            if (placement == null) continue;
            keep.Add(placement.piece);
            if (!shown.TryGetValue(placement.piece, out var picture) || picture == null)
                shown[placement.piece] = picture = Create(placement.piece);
            pieceAt[new Vector2Int(placement.x, placement.y)] = placement.piece;
            Vector3 center = location.TileCenter(placement.x, placement.y);
            picture.transform.position = center;
            // LibraryMuseum.draw: sorted by the tile's top edge, the shadow 2 px behind.
            int order = WorldSortOrder.GetOrder(center.y + 0.5f);
            foreach (var renderer in picture.GetComponentsInChildren<SpriteRenderer>(true))
                renderer.sortingOrder = renderer.gameObject == picture ? order : order - 1;
        }
        foreach (int piece in new List<int>(shown.Keys))
        {
            if (keep.Contains(piece)) continue;
            if (shown[piece] != null) Destroy(shown[piece]);
            shown.Remove(piece);
        }
    }

    private GameObject Create(int piece)
    {
        var go = new GameObject("Museum piece " + piece);
        go.transform.SetParent(transform, false);
        var renderer = go.AddComponent<SpriteRenderer>();
        Sprite icon = Online?.ResolveItem("object_" + piece)?.GetIcon();
        renderer.sprite = icon;
        float size = icon == null ? 1f : Mathf.Max(icon.bounds.size.x, icon.bounds.size.y);
        go.transform.localScale = Vector3.one / Mathf.Max(0.01f, size);
        // shadowTexture at 4x about (32, 52) of the tile.
        Texture2D texture = Resources.Load<NpcCatalog>("NpcCatalog")?.shadowTexture;
        if (texture == null) return go;
        var shadow = new GameObject("Shadow").AddComponent<SpriteRenderer>();
        shadow.sprite = AtlasSprites.FromTop(texture, 0, 0, texture.width, texture.height, new Vector2(0.5f, 0.5f), 16f);
        shadow.transform.SetParent(go.transform, false);
        shadow.transform.localScale = Vector3.one * Mathf.Max(0.01f, size);
        shadow.transform.localPosition = new Vector3(0f, -0.3125f, 0f) * size;
        return go;
    }

    /// <summary>LibraryMuseum.checkAction: a piece on the tile, or on the one above it, tells what it is.</summary>
    internal static bool TryInspect(Vector2? pointer, Vector3 standing, Vector2 facing)
    {
        var display = Here();
        if (display == null) return false;
        Vector2 target = pointer ?? (Vector2)standing + (facing.sqrMagnitude > 0.001f ? facing.normalized : Vector2.up);
        Vector3 local = display.location.transform.InverseTransformPoint(target);
        var tile = new Vector2Int(Mathf.FloorToInt(local.x), -Mathf.FloorToInt(local.y));
        if (((Vector2)standing - (Vector2)display.location.TileCenter(tile.x, tile.y)).sqrMagnitude > 2.2f * 2.2f) return false;
        int piece = display.PieceAt(tile);
        if (piece < 0) piece = display.PieceAt(tile + Vector2Int.down);
        if (piece < 0) return false;
        var item = Online?.ResolveItem("object_" + piece);
        if (item == null) return false;
        NpcConversation.ShowNotice($" - {item.displayName} - \n{item.description}");
        return true;
    }
}
