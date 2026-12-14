using UnityEngine;

/// <summary>
/// The farm's greenhouse (Data/Buildings "Greenhouse", placed at tile 25,10 with a 7x6 footprint):
/// a ruin until the Community Center's Pantry is restored, then the glass house whose door at
/// (28, 15) leads inside (Greenhouse 10, 23; its exit returns to the farm at 28, 16).
/// </summary>
public sealed class FarmGreenhouse : MonoBehaviour
{
    internal const string PantryRoom = "pantry";
    private const int TileX = 25, TileY = 10, Width = 7, Height = 6;
    private const int DoorX = 28, DoorY = 15;
    // Buildings/Greenhouse.png: the ruin on top, the repaired house below, 112x160 each.
    private static readonly RectInt RuinSource = new(0, 0, 112, 160);
    private static readonly RectInt RepairedSource = new(0, 160, 112, 160);

    private SpriteRenderer spriteRenderer;
    private BoxCollider2D doorBlocker;
    private LocationWarp door;
    private GameLocation farm;
    private bool? shownRepaired;

    public static void Attach(GameLocation location)
    {
        if (location == null || location.LocationName != "Farm" ||
            location.GetComponentInChildren<FarmGreenhouse>(true) != null) return;
        var go = new GameObject("Greenhouse");
        go.transform.SetParent(location.transform, false);
        // Map row Y is Unity cell (x, -Y): the footprint's bottom row (15) ends at y = -15.
        go.transform.localPosition = new Vector3(TileX, -(TileY + Height - 1), 0f);
        go.AddComponent<FarmGreenhouse>().farm = location;
    }

    private void Awake()
    {
        spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
        spriteRenderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y);
        // Solid walls: the five back rows, and the front row either side of the door.
        AddWall(new Vector2(Width * 0.5f, 1f + (Height - 1) * 0.5f), new Vector2(Width, Height - 1));
        int doorColumn = DoorX - TileX;
        AddWall(new Vector2(doorColumn * 0.5f, 0.5f), new Vector2(doorColumn, 1f));
        AddWall(new Vector2(doorColumn + 1 + (Width - doorColumn - 1) * 0.5f, 0.5f), new Vector2(Width - doorColumn - 1, 1f));
        doorBlocker = AddWall(new Vector2(doorColumn + 0.5f, 0.5f), Vector2.one);
    }

    private BoxCollider2D AddWall(Vector2 offset, Vector2 size)
    {
        var wall = gameObject.AddComponent<BoxCollider2D>();
        wall.offset = offset;
        wall.size = size;
        return wall;
    }

    private void Update()
    {
        // Rebuilt by the Junimos' scene the first time the farmer is home after the Pantry.
        bool repaired = CommunityRewardScenes.IsRevealed(CommunityRewardScenes.Greenhouse);
        if (shownRepaired == repaired) return;
        shownRepaired = repaired;
        var texture = Resources.Load<Texture2D>("Startup/Greenhouse");
        spriteRenderer.sprite = texture == null ? null
            : AtlasSprites.FromTop(texture, repaired ? RepairedSource : RuinSource, Vector2.zero, 16f);
        // The ruin is closed; the repaired door is walked into like the farmhouse door.
        doorBlocker.enabled = !repaired;
        if (repaired && door == null && farm != null)
        {
            door = new LocationWarp(DoorX, DoorY, "Greenhouse", 10, 23) { isDoor = true };
            farm.AddWarp(door);
        }
        else if (!repaired && door != null && farm != null)
        {
            farm.RemoveWarp(door);
            door = null;
        }
    }

    /// <summary>The action button at the ruined door says what it needs.</summary>
    internal static bool TryUse(GameLocation location, Vector3 standing)
    {
        if (location == null || location.LocationName != "Farm" ||
            CommunityRewardScenes.IsRevealed(CommunityRewardScenes.Greenhouse)) return false;
        var doorStep = new Vector2(DoorX + 0.5f, 0.5f - (DoorY + 1));
        if (((Vector2)standing - doorStep).sqrMagnitude > 1.5f * 1.5f) return false;
        NpcConversation.ShowNotice("Nhà kính đã đổ nát. Có lẽ cần hoàn thành Nhà Kho (Pantry) trong Nhà văn hóa để sửa lại.");
        return true;
    }
}
