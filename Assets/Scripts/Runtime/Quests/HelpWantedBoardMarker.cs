using UnityEngine;

/// <summary>
/// What bobs over the boards and boxes of quests, above everything in the world: Town.draw's bubble over the Help Wanted
/// board until it was opened once and the "!" while the day's quest can be taken (Game1.CanAcceptDailyQuest), the "!" of the
/// special orders' board while none was taken this week, and GameLocation.drawAboveAlwaysFrontLayer's arrow over a drop box.
/// </summary>
internal sealed class HelpWantedBoardMarker : MonoBehaviour
{
    private static readonly Rect Exclamation = new(395, 497, 3, 8);
    private OnlineGameState online;

    private void OnGUI()
    {
        GUI.depth = HudCanvas.BarsDepth + 2; // part of the world: under the HUD and the fade
        if (Event.current.type != EventType.Repaint || GameUi.IsMenuOrInventoryOpen || HudCanvas.IsEventUp) return;
        var map = LocationManager.Instance?.CurrentLocation;
        if (map == null) return;
        if (online == null) online = FindFirstObjectByType<OnlineGameState>();
        var snapshot = online != null ? online.Snapshot : null;
        if (snapshot == null || Camera.main == null) return;

        // Math.Round(Math.Sin(ms / 250), 2) * 4 px of bob, and a slight swell as it rises.
        float bob = 4f * Mathf.Round(Mathf.Sin(Time.time * 4f) * 100f) / 100f;
        if (map.LocationName == "Town")
        {
            if (!QuestPlaces.HasCheckedBoard(snapshot))
            {
                var faint = new Color(1f, 1f, 1f, 0.75f);
                Draw(map, StardewUiAtlas.Cursors, new Vector2(2616f, 3472f + bob), new Rect(141, 465, 20, 24), Vector2.zero, 4f, faint);
                Draw(map, StardewUiAtlas.Cursors, new Vector2(2656f, 3512f + bob), new Rect(175, 425, 12, 12), new Vector2(6f, 6f), 4f, faint);
            }
            var origin = new Vector2(1f, 4f);
            if (QuestJournalSource.TodaysPosting(snapshot) != null)
                Draw(map, StardewUiAtlas.Cursors, new Vector2(2692f, 3528f + bob), Exclamation, origin, 4f + Mathf.Max(0f, 0.25f - bob / 16f), Color.white);
            if (snapshot.orders is { unlocked: true, accepted: false })
                Draw(map, StardewUiAtlas.Cursors, new Vector2(3997.6f, 5908.8f + bob), Exclamation, origin, 4f + Mathf.Max(0f, 0.25f - bob / 8f), Color.white);
        }
        if (QuestPlaces.MarkedBox(map, snapshot) is Vector2Int box && FarmRanchAssets.Instance != null)
            Draw(map, FarmRanchAssets.Instance.cursors2, new Vector2(box.x * 64f + 28f, box.y * 64f + bob), new Rect(114, 53, 6, 10), new Vector2(1f, 4f), 4f, Color.white);
    }

    /// <summary>SpriteBatch.Draw at a place of the map in the original's pixels (64 a tile).</summary>
    private static void Draw(GameLocation map, Texture2D sheet, Vector2 at, Rect source, Vector2 origin, float scale, Color color)
    {
        int x = (int)at.x / 64, y = (int)at.y / 64;
        Vector3 anchor = map.TileCenter(x, y) + new Vector3(-0.5f + (at.x - x * 64f) / 64f, 0.5f - (at.y - y * 64f) / 64f, 0f);
        Camera camera = Camera.main;
        Vector3 screen = camera.WorldToScreenPoint(anchor);
        if (screen.z < 0f) return;
        float unit = (camera.WorldToScreenPoint(anchor + Vector3.right) - screen).x / 64f * scale;
        StardewUiAtlas.DrawSheet(sheet, new Rect(screen.x - origin.x * unit, Screen.height - screen.y - origin.y * unit,
            source.width * unit, source.height * unit), source, color);
    }
}
