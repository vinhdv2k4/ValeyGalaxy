using UnityEngine;

/// <summary>
/// Mountain.railroadAreaBlocked: the rocks (Cursors 640, 1453, green in spring at 640, 2176; 64 x 80) that close the way up to
/// the railroad, tiles (8, 0) to (11, 4), until the earthquake.
/// </summary>
internal sealed class RailroadRubble : MonoBehaviour
{
    private SpriteRenderer rocks;
    private BoxCollider2D footprint;
    private int openingDay, shownSeason = -1;

    internal static void Attach(GameLocation mountain)
    {
        if (StardewUiAtlas.Cursors == null || mountain.transform.Find("Railroad rubble") != null) return;
        var root = new GameObject("Railroad rubble");
        root.transform.SetParent(mountain.transform, false);
        root.transform.position = WorldSprite.Corner(mountain) + new Vector3(8f, 0f, 0f);
        var rubble = root.AddComponent<RailroadRubble>();
        rubble.openingDay = DailyEventAssets.Calendar.Find("earthquake").day;
        rubble.rocks = root.AddComponent<SpriteRenderer>();
        // layerDepth 0.0193: pixel 193, so all of it lies behind a farmer below it.
        rubble.rocks.sortingOrder = WorldSortOrder.GetOrder(WorldSprite.Corner(mountain).y - 193f / 64f);
        rubble.footprint = root.AddComponent<BoxCollider2D>();
        rubble.footprint.size = new Vector2(4f, 5f);
        rubble.footprint.offset = new Vector2(2f, -2.5f);
        rubble.Update();
    }

    private void Update()
    {
        FarmDayClock clock = FarmDayClock.Instance;
        bool blocked = clock != null && clock.Day < openingDay;
        if (rocks.enabled != blocked) rocks.enabled = footprint.enabled = blocked;
        if (!blocked || clock.SeasonIndex == shownSeason) return;
        shownSeason = clock.SeasonIndex;
        rocks.sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors, 640, shownSeason == 0 ? 2176 : 1453, 64, 80, Vector2.up);
    }
}
