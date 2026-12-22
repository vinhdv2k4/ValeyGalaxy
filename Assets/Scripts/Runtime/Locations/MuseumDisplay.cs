using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;

/// <summary>
/// The museum's displays (LibraryMuseum.museumPieces): every donated piece stands on one of the
/// museum tables, the Buildings tiles 1072-1074 and 1237-1238, where the server says it stands.
/// The action button on a piece tells what it is. "Rearrange" (the tile left of the counter, or
/// asking Gunther) lets the farmer look over the tables and move pieces: click a piece, then click
/// a table; a piece already there swaps places.
/// </summary>
internal sealed class MuseumDisplay : MonoBehaviour
{
    private const string MapName = "ArchaeologyHouse";
    private static readonly HashSet<int> TableTiles = new() { 1072, 1073, 1074, 1237, 1238 };
    private static readonly Vector2Int RearrangeTile = new(2, 9);
    // Where the view starts when rearranging: the middle of the exhibition rooms.
    private static readonly Vector2Int ExhibitionCenter = new(37, 10);
    private const float Raise = 0.25f, PanSpeed = 9f;

    private GameLocation location;
    private readonly HashSet<Vector2Int> tables = new();
    private readonly Dictionary<int, SpriteRenderer> shown = new();
    private readonly Dictionary<int, Vector2Int> placeOf = new();
    private OnlineMuseumPlacement[] shownFor;

    private static MuseumDisplay arranging;
    private Transform view;
    private SpriteRenderer cursor;
    private int picked = -1;
    private bool busy;
    private string arrangeNotice;

    internal static bool IsArranging => arranging != null;

    internal static void Attach(GameLocation location)
    {
        if (location == null || location.ContentMapName != MapName || location.GetComponent<MuseumDisplay>() != null) return;
        location.gameObject.AddComponent<MuseumDisplay>().location = location;
    }

    private static OnlineGameState Online => LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();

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
        if (arranging == this) TickArranging();
    }

    // ----- The displays -----

    /// <summary>Puts every piece on the table the server placed it on.</summary>
    private void Refresh()
    {
        var placements = Online?.Snapshot?.museumPlacements;
        if (placements == null || ReferenceEquals(placements, shownFor)) return;
        shownFor = placements;
        var keep = new HashSet<int>();
        foreach (var placement in placements)
        {
            if (placement == null) continue;
            keep.Add(placement.piece);
            var tile = new Vector2Int(placement.x, placement.y);
            if (!shown.TryGetValue(placement.piece, out var renderer) || renderer == null)
                shown[placement.piece] = renderer = Create(placement.piece);
            placeOf[placement.piece] = tile;
            if (placement.piece != picked) Put(renderer, tile);
        }
        foreach (int piece in new List<int>(shown.Keys))
        {
            if (keep.Contains(piece)) continue;
            if (shown[piece] != null) Destroy(shown[piece].gameObject);
            shown.Remove(piece);
            placeOf.Remove(piece);
        }
    }

    private SpriteRenderer Create(int piece)
    {
        var go = new GameObject("Museum piece " + piece);
        go.transform.SetParent(transform, false);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = Online?.ResolveItem("object_" + piece)?.GetIcon();
        return renderer;
    }

    private void Put(SpriteRenderer renderer, Vector2Int tile)
    {
        Vector3 center = location.TileCenter(tile.x, tile.y);
        renderer.transform.position = center + Vector3.up * Raise;
        // Sorted by the table's front edge: above the table, in front of whoever stands behind it.
        renderer.sortingOrder = WorldSortOrder.GetOrder(center.y - 0.5f, 0f, 1);
        renderer.color = Color.white;
    }

    /// <summary>The action button on a displayed piece: its name and description.</summary>
    internal static bool TryInspect(Vector2? pointer, Vector3 standing, Vector2 facing)
    {
        var display = Here();
        if (display == null) return false;
        Vector2 target = Target(pointer, standing, facing);
        foreach (var (piece, renderer) in display.shown)
        {
            if (renderer == null) continue;
            Vector2 at = renderer.transform.position;
            if ((target - at).sqrMagnitude > 0.55f * 0.55f || ((Vector2)standing - at).sqrMagnitude > 2.2f * 2.2f) continue;
            var item = Online?.ResolveItem("object_" + piece);
            string name = item != null ? item.displayName : "Hiện vật #" + piece;
            string about = item != null && !string.IsNullOrWhiteSpace(item.description) ? "\n" + item.description : "";
            NpcConversation.ShowNotice(name + about);
            return true;
        }
        return false;
    }

    /// <summary>The "Rearrange" tile beside the counter.</summary>
    internal static bool TryRearrangeTile(Vector2? pointer, Vector3 standing, Vector2 facing)
    {
        var display = Here();
        if (display == null) return false;
        Vector2 tile = display.location.TileCenter(RearrangeTile.x, RearrangeTile.y);
        if (((Vector2)standing - tile).sqrMagnitude > 2f * 2f || (Target(pointer, standing, facing) - tile).sqrMagnitude > 0.6f * 0.6f)
            return false;
        StartArranging();
        return true;
    }

    private static MuseumDisplay Here()
    {
        var location = LocationManager.Instance?.CurrentLocation;
        return location != null && location.ContentMapName == MapName ? location.GetComponent<MuseumDisplay>() : null;
    }

    private static Vector2 Target(Vector2? pointer, Vector3 standing, Vector2 facing) =>
        pointer ?? (Vector2)standing + (facing.sqrMagnitude > 0.001f ? facing.normalized : Vector2.up);

    // ----- Rearranging -----

    /// <summary>Opens the rearranging view, when the museum holds something to move.</summary>
    internal static void StartArranging()
    {
        var display = Here();
        if (display == null || arranging != null) return;
        if (display.shown.Count == 0)
        {
            NpcConversation.ShowPages("Gunther", new List<NpcDialoguePage> { new("Bảo tàng chưa có hiện vật nào để sắp xếp cả.", 0) });
            return;
        }
        arranging = display;
        var farmer = LocationManager.Instance.LocalFarmer;
        farmer.SetMovement(Vector2.zero);
        farmer.IsMovementEnabled = false;
        display.view = new GameObject("Museum rearrange view").transform;
        display.view.position = display.location.TileCenter(ExhibitionCenter.x, ExhibitionCenter.y);
        LocationManager.Instance.SetCutsceneCameraTarget(display.view);
        LocationManager.Instance.SnapCutsceneCamera();
        var cursorObject = new GameObject("Museum rearrange cursor");
        display.cursor = cursorObject.AddComponent<SpriteRenderer>();
        display.cursor.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
        display.cursor.sortingOrder = WorldSortOrder.LayerFront + 50;
        display.picked = -1;
        display.arrangeNotice = null;
        GameAudio.Play("bigSelect");
        InputController.SuppressWorldUseAfterModal();
    }

    private void StopArranging()
    {
        if (arranging != this) return;
        arranging = null;
        if (picked >= 0 && shown.TryGetValue(picked, out var held) && placeOf.TryGetValue(picked, out var home)) Put(held, home);
        picked = -1;
        if (view != null) Destroy(view.gameObject);
        if (cursor != null) Destroy(cursor.gameObject);
        LocationManager.Instance?.SetCutsceneCameraTarget(null);
        LocationManager.Instance?.SnapCutsceneCamera();
        var farmer = LocationManager.Instance?.LocalFarmer;
        if (farmer != null) farmer.IsMovementEnabled = true;
        InputController.SuppressWorldUseAfterModal();
    }

    private void OnDisable() => StopArranging();

    private void TickArranging()
    {
        var keyboard = Keyboard.current;
        var mouse = Mouse.current;
        if (keyboard?.escapeKey.wasPressedThisFrame == true || LocationManager.Instance?.CurrentLocation != location)
        {
            StopArranging();
            return;
        }
        // The view pans with the movement keys.
        Vector2 pan = Vector2.zero;
        if (keyboard != null)
        {
            if (GameKeys.Held(GameKey.Up) || keyboard.upArrowKey.isPressed) pan.y += 1f;
            if (GameKeys.Held(GameKey.Down) || keyboard.downArrowKey.isPressed) pan.y -= 1f;
            if (GameKeys.Held(GameKey.Left) || keyboard.leftArrowKey.isPressed) pan.x -= 1f;
            if (GameKeys.Held(GameKey.Right) || keyboard.rightArrowKey.isPressed) pan.x += 1f;
        }
        if (view != null) view.position += (Vector3)(pan * PanSpeed * Time.unscaledDeltaTime);
        if (mouse == null || Camera.main == null) return;

        Vector2 world = Camera.main.ScreenToWorldPoint(mouse.position.ReadValue());
        var tile = new Vector2Int(Mathf.FloorToInt(world.x), -Mathf.FloorToInt(world.y));
        bool table = tables.Contains(tile);
        cursor.transform.position = location.TileCenter(tile.x, tile.y);
        cursor.color = table ? new Color(0.3f, 1f, 0.4f, 0.35f) : new Color(1f, 0.3f, 0.3f, 0.25f);
        if (picked >= 0 && shown.TryGetValue(picked, out var held) && held != null)
        {
            held.transform.position = (Vector3)world + Vector3.up * 0.2f;
            held.sortingOrder = WorldSortOrder.LayerFront + 60;
        }

        if (busy || NpcConversation.IsOpen) return;
        if (mouse.rightButton.wasPressedThisFrame && picked >= 0)
        {
            if (shown.TryGetValue(picked, out var dropped) && placeOf.TryGetValue(picked, out var home)) Put(dropped, home);
            picked = -1;
            GameAudio.Play("cancel");
            return;
        }
        if (!mouse.leftButton.wasPressedThisFrame) return;
        int there = PieceAt(tile);
        if (picked < 0)
        {
            if (there < 0) return;
            picked = there;
            arrangeNotice = null;
            GameAudio.Play("pickUpItem");
            return;
        }
        if (!table)
        {
            arrangeNotice = "Chỉ đặt được hiện vật lên bàn trưng bày.";
            GameAudio.Play("cancel");
            return;
        }
        int moving = picked;
        busy = true;
        Online?.ArrangeMuseum(moving, tile.x, tile.y, error =>
        {
            busy = false;
            if (this == null) return;
            if (!string.IsNullOrEmpty(error))
            {
                arrangeNotice = error;
                GameAudio.Play("cancel");
                return;
            }
            GameAudio.Play("stoneStep");
            picked = -1;
            shownFor = null; // place every piece again from the new layout
        });
    }

    private int PieceAt(Vector2Int tile)
    {
        foreach (var (piece, at) in placeOf)
            if (at == tile) return piece;
        return -1;
    }

    private void OnGUI()
    {
        if (arranging != this) return;
        GUI.depth = -40;
        var box = new Rect(Screen.width / 2f - 360f, 16f, 720f, string.IsNullOrEmpty(arrangeNotice) ? 64f : 96f);
        StardewUiAtlas.DrawStardewDialogueBox(box);
        GameText.Draw(new Rect(box.x + 20, box.y + 14, box.width - 40, 36),
            picked < 0 ? "Sắp xếp hiện vật: nhấp vào một món để nhấc lên" : "Nhấp vào bàn trưng bày để đặt (chuột phải: bỏ chọn)",
            GameText.Face.Small, centered: true);
        if (!string.IsNullOrEmpty(arrangeNotice))
            GameText.Draw(new Rect(box.x + 20, box.y + 46, box.width - 40, 32), arrangeNotice, GameText.Face.Small,
                new Color(0.7f, 0.1f, 0.1f), centered: true);
        GameText.Draw(new Rect(box.x, box.yMax + 4, box.width, 30), "WASD / mũi tên: di chuyển · Esc: xong",
            GameText.Face.Small, Color.white, centered: true);
    }
}
