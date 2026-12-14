using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// The Mountain's two Community Center rewards:
/// <list type="bullet">
/// <item>Crafts Room: the rubble east of the lake is cleared and the bridge to the quarry is laid
/// (Mountain.ApplyMapOverride("Mountain-BridgeFixed", rect 92,24 8x10)).</item>
/// <item>Fish Tank: the glittering boulder in the stream's cave mouth, left of the mine, is
/// shattered (drawn from Cursors 439,1385 at tile 47,3 until then).</item>
/// </list>
/// The bridge patch below is Maps/Mountain-BridgeFixed.tbin, cell by cell (-1 is an empty cell).
/// </summary>
internal sealed class MountainShortcuts : MonoBehaviour
{
    internal const string CraftsRoom = "crafts", FishTankRoom = "fish";
    private const int PatchX = 92, PatchY = 24, PatchWidth = 8, PatchHeight = 10;
    private static readonly string[] PatchLayers = { "Back", "Buildings", "Front" };
    private static readonly int[][] Patch =
    {
        // Back
        new[]
        {
            1623, 1624, 1572, 1573, 1622, 1623, 1624, 1597,
            1624, 1672, 1572, 1573, 1572, 1573, 1672, 1672,
            1778, 1779, 1785, 1786, 1787, 1788, 1784, 1785,
            1803, 1804, 1810, 1811, 1812, 1813, 1809, 1810,
            1672, 1672, 1672, 1572,  217, 1573, 1672, 1672,
            1672, 1672, 1622, 1623, 1574, 1573, 1672, 1672,
            1672, 1622, 1623, 1624, 1572, 1573, 1672, 1672,
             352, 1572, 1573, 1672, 1572, 1573, 1672, 1672,
             377,  175, 1573, 1672, 1597, 1598, 1599, 1672,
             326,  327, 1672, 1672, 1672, 1597, 1598, 1599,
        },
        // Buildings
        new[]
        {
              -1,   -1,   -1,   -1,   -1,   -1,   -1,   -1,
            1753, 1754, 1760, 1761, 1762, 1763, 1759, 1760,
              -1,   -1,   -1,   -1,   -1,   -1,   -1,   -1,
              -1,   -1,   -1,   -1,   -1,   -1,   -1,   -1,
            1828, 1829, 1835, 1836, 1837, 1838, 1834, 1835,
            1853,   -1,   -1,   -1,   -1,   -1, 1699,   -1,
             389,   -1,   -1,   -1,   -1,   -1, 1698, 1723,
              -1, 1863, 1863, 1863, 1863, 1863, 1863, 1863,
              -1,  232, 1863, 1863, 1863, 1863, 1863, 1863,
              -1,   -1,  294, 1863, 1863, 1863, 1863, 1863,
        },
        // Front
        new[]
        {
            1728, 1729, 1735, 1736, 1737, 1738, 1734, 1735,
              -1,   -1,   -1,   -1,   -1,   -1,   -1,   -1,
              -1,   -1,   -1,   -1,   -1,   -1,   -1,   -1,
            1878, 1879, 1880, 1881, 1882, 1883, 1884, 1885,
              -1,   -1,   -1,   -1,   -1,   -1,   -1,   -1,
              -1,   -1,   -1,   -1,   -1,   -1,   -1,   -1,
              -1,   -1,   -1,   -1,   -1,   -1,   -1,   -1,
              -1,  389,   -1,   -1,   -1,   -1,   -1,   -1,
              -1,   -1,  389,   -1,   -1,   -1,   -1,   -1,
              -1,   -1,   -1,   -1,   -1,   -1,   -1,   -1,
        },
    };

    private static readonly RectInt BoulderSource = new(439, 1385, 39, 48);
    // Mountain.boulderPosition: (47, 3) tiles less (4, 3) source pixels.
    private static readonly Vector2 BoulderTopLeft = new(47f - 4f / 16f, 3f - 3f / 16f);

    private GameLocation location;
    private bool bridgeApplied;
    private GameObject boulder;
    private bool boulderWinter;

    private static bool IsWinter()
    {
        int day = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot?.gameDay ?? 1;
        return new DailyEvents.FarmDate(day).Season == "winter";
    }

    internal static void Attach(GameLocation location)
    {
        if (location == null || location.ContentMapName != "Mountain" || location.GetComponent<MountainShortcuts>() != null)
            return;
        location.gameObject.AddComponent<MountainShortcuts>().location = location;
    }

    private void Update()
    {
        // Each repair shows once the Junimos' scene for it has played.
        if (!bridgeApplied && CommunityRewardScenes.IsRevealed(CommunityRewardScenes.Bridge)) ApplyBridge();
        bool boulderStands = !CommunityRewardScenes.IsRevealed(CommunityRewardScenes.Boulder);
        // The boulder is snow-capped in winter: re-dress it when the season turns.
        if (boulder != null && boulderStands && IsWinter() != boulderWinter)
        {
            Destroy(boulder);
            boulder = null;
        }
        if (boulderStands && boulder == null) PlaceBoulder();
        else if (!boulderStands && boulder != null)
        {
            Destroy(boulder);
            boulder = null;
        }
    }

    private Tilemap Layer(string name) => location.transform.Find(name)?.GetComponent<Tilemap>();

    private static Vector3Int Cell(int x, int y) => new(x, -y, 0);

    private void ApplyBridge()
    {
        bridgeApplied = true;
        for (int layer = 0; layer < PatchLayers.Length; layer++)
        {
            Tilemap tilemap = Layer(PatchLayers[layer]);
            TileBase reference = OutdoorsTile(tilemap);
            if (tilemap == null || reference == null) continue;
            for (int y = 0; y < PatchHeight; y++)
            for (int x = 0; x < PatchWidth; x++)
            {
                int index = Patch[layer][y * PatchWidth + x];
                tilemap.SetTile(Cell(PatchX + x, PatchY + y), index < 0 ? null : MapLightingData.TileFromSameSheet(reference, index));
            }
        }

        // StardewMapBuilder's rule: a cell is solid under a Buildings tile (none of these is Passable
        // or a Shadow), and the patch's Back tiles carry no Passable property.
        Tilemap collision = Layer("MapCollision");
        if (collision == null) return;
        TileBase solid = AnyTile(collision);
        for (int y = 0; y < PatchHeight; y++)
        for (int x = 0; x < PatchWidth; x++)
        {
            bool blocked = Patch[1][y * PatchWidth + x] >= 0;
            collision.SetTile(Cell(PatchX + x, PatchY + y), blocked ? solid : null);
        }
        collision.GetComponent<TilemapCollider2D>()?.ProcessTilemapChanges();
        collision.GetComponent<CompositeCollider2D>()?.GenerateGeometry();
    }

    /// <summary>A tile of the outdoors sheet to cut the patch's tiles from (the same texture, season included).</summary>
    private static TileBase OutdoorsTile(Tilemap tilemap)
    {
        if (tilemap == null) return null;
        for (int y = PatchY; y < PatchY + PatchHeight; y++)
        for (int x = PatchX; x < PatchX + PatchWidth; x++)
            if (IsOutdoors(tilemap.GetTile(Cell(x, y)))) return tilemap.GetTile(Cell(x, y));
        foreach (Vector3Int cell in tilemap.cellBounds.allPositionsWithin)
            if (IsOutdoors(tilemap.GetTile(cell))) return tilemap.GetTile(cell);
        return null;
    }

    private static bool IsOutdoors(TileBase tile) =>
        tile is Tile { sprite: { texture: { } texture } } &&
        texture.name.EndsWith("outdoorsTileSheet", System.StringComparison.OrdinalIgnoreCase);

    private static TileBase AnyTile(Tilemap tilemap)
    {
        foreach (Vector3Int cell in tilemap.cellBounds.allPositionsWithin)
            if (tilemap.GetTile(cell) is TileBase tile) return tile;
        return null;
    }

    private void PlaceBoulder()
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return;
        boulder = new GameObject("GlitteringBoulder");
        boulder.transform.SetParent(location.transform, false);
        // Map row Y spans Unity y [-Y, -Y + 1): the sprite's bottom-left corner sits 3 tiles below its top.
        float height = BoulderSource.height / 16f;
        boulder.transform.localPosition = new Vector3(BoulderTopLeft.x, 1f - BoulderTopLeft.y - height, 0f);
        var renderer = boulder.AddComponent<SpriteRenderer>();
        // The winter boulder sits right of the usual one in Cursors.
        boulderWinter = IsWinter();
        RectInt source = boulderWinter ? new RectInt(BoulderSource.x + BoulderSource.width, BoulderSource.y,
            BoulderSource.width, BoulderSource.height) : BoulderSource;
        renderer.sprite = AtlasSprites.FromTop(cursors, source, Vector2.zero, 16f);
        renderer.sortingOrder = WorldSortOrder.GetOrder(boulder.transform.position.y);
        var block = boulder.AddComponent<BoxCollider2D>();
        block.offset = new Vector2(BoulderSource.width / 32f, height * 0.35f);
        block.size = new Vector2(BoulderSource.width / 16f, height * 0.6f);
    }

    /// <summary>The boulder bursts: pieces of it fly out and fall, fading, as the scene's flash clears.</summary>
    internal static void ShatterBoulder(GameLocation location)
    {
        var shortcuts = location != null ? location.GetComponent<MountainShortcuts>() : null;
        if (shortcuts == null || shortcuts.boulder == null) return;
        Vector3 center = shortcuts.boulder.transform.position + new Vector3(BoulderSource.width / 32f, BoulderSource.height / 32f, 0f);
        Texture2D cursors = StardewUiAtlas.Cursors;
        for (int i = 0; cursors != null && i < 14; i++)
        {
            // A random 8x8 chip of the boulder's own sprite.
            var chip = new RectInt(BoulderSource.x + UnityEngine.Random.Range(4, BoulderSource.width - 12),
                BoulderSource.y + UnityEngine.Random.Range(4, BoulderSource.height - 12), 8, 8);
            var piece = new GameObject("Boulder piece");
            piece.transform.position = center + (Vector3)(UnityEngine.Random.insideUnitCircle * 0.6f);
            var renderer = piece.AddComponent<SpriteRenderer>();
            renderer.sprite = AtlasSprites.FromTop(cursors, chip, new Vector2(0.5f, 0.5f), 16f);
            renderer.sortingOrder = WorldSortOrder.LayerFront + 5;
            Vector2 velocity = new(UnityEngine.Random.Range(-3.5f, 3.5f), UnityEngine.Random.Range(2f, 5.5f));
            shortcuts.StartCoroutine(Fly(renderer, velocity));
        }
        Destroy(shortcuts.boulder);
        shortcuts.boulder = null;
    }

    private static System.Collections.IEnumerator Fly(SpriteRenderer piece, Vector2 velocity)
    {
        const float life = 1.1f;
        for (float t = 0f; t < life && piece != null; t += Time.unscaledDeltaTime)
        {
            velocity.y -= 12f * Time.unscaledDeltaTime;
            piece.transform.position += (Vector3)(velocity * Time.unscaledDeltaTime);
            piece.transform.Rotate(0f, 0f, 540f * Time.unscaledDeltaTime);
            piece.color = new Color(1f, 1f, 1f, 1f - t / life);
            yield return null;
        }
        if (piece != null) Destroy(piece.gameObject);
    }

    /// <summary>The action button at the boulder or the rubble says what would clear it.</summary>
    internal static bool TryUse(GameLocation location, Vector3 standing)
    {
        if (location == null || location.ContentMapName != "Mountain") return false;
        Vector2 at = standing;
        if (!CommunityRewardScenes.IsRevealed(CommunityRewardScenes.Boulder) && (at - new Vector2(48f, -3f)).sqrMagnitude <= 2.5f * 2.5f)
        {
            NpcConversation.ShowNotice("Một tảng đá lấp lánh chặn ngay cửa hang. Phải có một sức mạnh kỳ diệu mới phá được nó... (hoàn thành Bể Cá trong Nhà văn hóa).");
            return true;
        }
        if (!CommunityRewardScenes.IsRevealed(CommunityRewardScenes.Bridge) && at.x >= PatchX - 1.5f && at.x <= PatchX + PatchWidth + 1.5f &&
            at.y <= -PatchY + 1.5f && at.y >= -(PatchY + 5) - 1.5f)
        {
            NpcConversation.ShowNotice("Đất đá sạt lở chặn đường sang mỏ đá. Cần ai đó sửa lại cây cầu... (hoàn thành Phòng Thủ Công trong Nhà văn hóa).");
            return true;
        }
        return false;
    }
}
