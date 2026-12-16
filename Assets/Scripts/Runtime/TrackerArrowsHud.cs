using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The Tracker profession (17): Game1.drawHUD, outdoors only, draws an arrow (Cursors 412,495 5x4 at 4x,
/// origin 2,2) at the screen's edge toward each spawned forage object and artifact spot (590) more than a
/// tile off the screen; at a corner the arrow turns another 45 degrees. Utility.makeSafe keeps it on screen.
/// </summary>
public sealed class TrackerArrowsHud : MonoBehaviour
{
    private const int Tracker = 17;
    private const float Scale = 4f;
    private static readonly Rect ArrowSource = new(412, 495, 5, 4);
    private readonly List<Vector2Int> tiles = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<TrackerArrowsHud>() != null) return;
        var host = new GameObject("TrackerArrowsHud");
        host.AddComponent<TrackerArrowsHud>();
        DontDestroyOnLoad(host);
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || SceneManager.GetActiveScene().name != "GamePlay" ||
            StartupSession.IsOpening || FullInventoryMenuUI.IsOpen) return;
        var manager = LocationManager.Instance;
        var map = manager?.CurrentLocation;
        var stats = manager?.LocalFarmer != null ? manager.LocalFarmer.GetComponent<NetworkCharacterStats>() : null;
        Camera camera = Camera.main;
        if (map == null || !map.IsOutdoors || stats == null || !stats.HasProfession(Tracker) || camera == null) return;

        tiles.Clear();
        tiles.AddRange(ForageView.ShownTiles(map));
        tiles.AddRange(ArtifactSpotView.ShownTiles(map));
        foreach (var tile in tiles) DrawArrow(camera, map, tile);
    }

    private static void DrawArrow(Camera camera, GameLocation map, Vector2Int tile)
    {
        // Screen pixels of the tile's centre and of one tile (64 px in the original).
        Vector3 world = map.TileCenter(tile.x, tile.y);
        Vector3 a = camera.WorldToScreenPoint(world), b = camera.WorldToScreenPoint(world + Vector3.right);
        if (a.z < 0f) return;
        float size = Mathf.Abs(b.x - a.x);
        if (size <= 0f) return;
        float width = Screen.width, height = Screen.height;
        Vector2 center = new(a.x, height - a.y);
        // Utility.isOnScreen(tile * 64 + 32, 64): within a tile of the screen draws nothing.
        if (center.x > -size && center.x < width + size && center.y > -size && center.y < height + size) return;

        Vector2 corner = center - new Vector2(size, size) * 0.5f;
        Vector2 at;
        float rotation = 0f;
        if (corner.x > width - size) { at.x = width - 8f; rotation = 90f; }
        else if (corner.x < 0f) { at.x = 8f; rotation = -90f; }
        else at.x = corner.x;
        if (corner.y > height - size) { at.y = height - 8f; rotation = 180f; }
        else at.y = corner.y >= 0f ? corner.y : 8f;
        if (at.x == 8f && at.y == 8f) rotation += 45f;
        if (at.x == 8f && at.y == height - 8f) rotation += 45f;
        if (at.x == width - 8f && at.y == 8f) rotation -= 45f;
        if (at.x == width - 8f && at.y == height - 8f) rotation -= 45f;

        Vector2 drawn = new(ArrowSource.width * Scale, ArrowSource.height * Scale);
        at.x = Mathf.Clamp(at.x, 0f, width - drawn.x);
        at.y = Mathf.Clamp(at.y, 0f, height - drawn.y);
        Matrix4x4 previous = GUI.matrix;
        GUIUtility.RotateAroundPivot(rotation, at);
        StardewUiAtlas.DrawCursorsSprite(new Rect(at.x - 2f * Scale, at.y - 2f * Scale, drawn.x, drawn.y), ArrowSource);
        GUI.matrix = previous;
    }
}
