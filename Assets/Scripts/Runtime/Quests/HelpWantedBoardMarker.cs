using UnityEngine;

/// <summary>
/// Town.drawAboveAlwaysFrontLayer: while the day's quest can be taken (Game1.CanAcceptDailyQuest),
/// a "!" bobs over the Help Wanted board at world pixel (2692, 3528), i.e. tile (42.06, 55.13).
/// </summary>
internal sealed class HelpWantedBoardMarker : MonoBehaviour
{
    private OnlineGameState online;

    private void OnGUI()
    {
        GUI.depth = HudCanvas.BarsDepth + 2; // part of the world: under the HUD and the fade
        if (Event.current.type != EventType.Repaint || GameUi.IsMenuOrInventoryOpen) return;
        var map = LocationManager.Instance?.CurrentLocation;
        if (map == null || map.LocationName != "Town") return;
        if (online == null) online = FindFirstObjectByType<OnlineGameState>();
        if (QuestJournalSource.TodaysPosting(online != null ? online.Snapshot : null) == null) return;
        Camera camera = Camera.main;
        if (camera == null) return;

        // Math.Round(Math.Sin(ms / 250), 2) * 4 px of bob, and a slight swell as it rises.
        float bob = 4f * Mathf.Round(Mathf.Sin(Time.time * 4f) * 100f) / 100f;
        float grow = 4f + Mathf.Max(0f, 0.25f - bob / 16f);
        // Tile (42, 55)'s top-left corner, then the original's pixel offset inside it (64 px a tile).
        Vector3 tileCenter = map.TileCenter(42, 55);
        Vector3 anchor = tileCenter + new Vector3(-0.5f + 4f / 64f, 0.5f - (8f + bob) / 64f, 0f);
        Vector3 screen = camera.WorldToScreenPoint(anchor);
        if (screen.z < 0f) return;
        float pixelsPerTile = (camera.WorldToScreenPoint(anchor + Vector3.right) - screen).x;
        float unit = pixelsPerTile / 64f;
        // Origin (1, 4) of the 3x8 source at the swelling scale.
        var rect = new Rect(screen.x - 1f * grow * unit, Screen.height - screen.y - 4f * grow * unit,
            3f * grow * unit, 8f * grow * unit);
        StardewUiAtlas.DrawCursorsSprite(rect, new Rect(395, 497, 3, 8));
    }
}
