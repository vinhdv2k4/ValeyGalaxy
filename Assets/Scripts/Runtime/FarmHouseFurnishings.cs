using UnityEngine;

/// <summary>Starter furniture for the standard farm house.</summary>
public sealed class FarmHouseFurnishings : MonoBehaviour
{
    [SerializeField] private Texture2D furnitureSheet;

    private readonly struct FurniturePlacement
    {
        public readonly int Id;
        public readonly int X;
        public readonly int Y;
        public readonly int SourceWidth;
        public readonly int SourceHeight;
        public readonly int FootprintWidth;
        public readonly int FootprintHeight;
        public readonly bool BlocksMovement;
        public readonly bool BelowCharacters;

        public FurniturePlacement(int id, int x, int y, int sourceWidth, int sourceHeight,
            int footprintWidth, int footprintHeight, bool blocksMovement = true,
            bool belowCharacters = false)
        {
            Id = id;
            X = x;
            Y = y;
            SourceWidth = sourceWidth;
            SourceHeight = sourceHeight;
            FootprintWidth = footprintWidth;
            FootprintHeight = footprintHeight;
            BlocksMovement = blocksMovement;
            BelowCharacters = belowCharacters;
        }
    }

    private static readonly FurniturePlacement[] StandardFurniture =
    {
        new(2048, 9, 8, 2, 4, 2, 3),     // Single bed
        new(1120, 5, 4, 2, 3, 2, 2),     // Oak table
        new(1364, 5, 4, 1, 1, 1, 1, false), // Bowl on the table
        new(1376, 1, 10, 1, 2, 1, 1),    // House plant
        new(0, 4, 4, 1, 2, 1, 1),        // Oak chair
        new(1466, 1, 4, 2, 3, 2, 2),    // Budget TV
        new(1614, 3, 1, 1, 2, 1, 1, false, true), // Window
        new(1618, 6, 8, 3, 2, 3, 2, false, true), // Rug
        new(1602, 5, 1, 1, 2, 1, 2, false, true), // Painting
        new(1792, 8, 4, 2, 5, 2, 1)     // Brick fireplace
    };

    // Default bed position for each house level.
    private static readonly FurniturePlacement UpgradedBed = new(2052, 21, 3, 3, 4, 3, 3);

    // FarmHouse.moveObjectsForHouseUpgrade(1): shiftObjects(6, 0).
    internal const int UpgradeShiftX = 6;

    // FarmHouse2's DefaultBedPosition (42, 22) and first DefaultChildBedPosition (37, 14).
    private static readonly FurniturePlacement SecondUpgradeBed = new(2052, 42, 22, 3, 4, 3, 3);
    private static readonly FurniturePlacement ChildBed = new(2076, 37, 14, 2, 4, 2, 3);

    private static FurniturePlacement Shifted(FurniturePlacement p, int dx, int dy = 0) =>
        new(p.Id, p.X + dx, p.Y + dy, p.SourceWidth, p.SourceHeight, p.FootprintWidth, p.FootprintHeight,
            p.BlocksMovement, p.BelowCharacters);

    /// <summary>
    /// FarmHouse.moveObjectsForHouseUpgrade(2) for a piece standing at (x, y) in FarmHouse1. The 1.5
    /// code shifts by (3, 9); this project's FarmHouse2 has the same rooms 15 right and 10 down, so
    /// the shift is (18, 19). What lands on the top wall strip (1.5: x 10-13, y 10-11) goes back by
    /// (-3, -9), and the eight moveFurniture spots from the old bedroom go to the upper room.
    /// </summary>
    internal static Vector2Int SecondUpgradeTile(int x, int y)
    {
        int sx = x + 3, sy = y + 9;
        if (sx is >= 10 and <= 13 && sy is >= 10 and <= 11) { sx -= 3; sy -= 9; }
        else
        {
            (int fromX, int fromY, int toX, int toY)[] moves =
            {
                (27, 13, 1, 4), (28, 13, 2, 4), (29, 13, 3, 4), (28, 14, 7, 4),
                (29, 14, 8, 4), (27, 14, 4, 4), (28, 15, 5, 4), (29, 16, 6, 4)
            };
            foreach (var move in moves)
                if (move.fromX == sx && move.fromY == sy) { sx = move.toX; sy = move.toY; break; }
        }
        return new Vector2Int(sx + 15, sy + 10);
    }

    private static FurniturePlacement SecondUpgrade(FurniturePlacement level1)
    {
        Vector2Int tile = SecondUpgradeTile(level1.X, level1.Y);
        return Shifted(level1, tile.x - level1.X, tile.y - level1.Y);
    }

    private static FurniturePlacement Bed(GameLocation house) => FarmHouseLevels.MapLevel(house) switch
    {
        1 => UpgradedBed,
        2 => SecondUpgradeBed,
        _ => StandardFurniture[0]
    };

    internal static Vector2Int BedSpot(GameLocation house)
    {
        var bed = Bed(house);
        return new Vector2Int(bed.X + 1, bed.Y + 1);
    }

    internal static bool IsBedRow(GameLocation house, Vector2 world)
    {
        if (house?.LocationName != "FarmHouse") return false;
        var bed = Bed(house);
        var tile = NpcPathfinder.WorldToTile(world);
        return tile.y == bed.Y + 1 && tile.x >= bed.X && tile.x < bed.X + bed.FootprintWidth;
    }

    private SpriteRenderer windowRenderer, windowGlow;
    private Sprite windowDay, windowNight;

    private void Awake() => BuildIfNeeded();

    private void Update()
    {
        if (windowRenderer == null || windowNight == null) return;
        var clock = FarmDayClock.Instance;
        bool night = WorldLightingController.IsDarkOut(clock) || clock != null && clock.IsRainingToday;
        Sprite wanted = night ? windowNight : windowDay;
        if (windowRenderer.sprite != wanted) windowRenderer.sprite = wanted;
        // Furniture.AddLightGlow / RemoveLightGlow go with the day and night pictures.
        if (windowGlow != null && windowGlow.enabled == night) windowGlow.enabled = !night;
    }

    private void BuildIfNeeded()
    {
        if (furnitureSheet == null) furnitureSheet = Resources.Load<NpcCatalog>("NpcCatalog")?.furnitureAtlas;
        if (furnitureSheet == null || transform.Find("StarterFurniture") != null) return;
        var root = new GameObject("StarterFurniture");
        root.transform.SetParent(transform, false);
        if (GetComponent<GameLocation>()?.ContentMapName == "FarmHouse2")
        {
            // setMapForUpgradeLevel(2): a child bed at DefaultChildBedPosition, and the double bed,
            // still at FarmHouse1's default spot (24, 12 after the 1.5 shift), moves to the new
            // DefaultBedPosition. Level 3 keeps the same rooms (previousUpgradeLevel 2: no bed move).
            CreateFurniture(root.transform, SecondUpgradeBed);
            CreateFurniture(root.transform, ChildBed);
            for (int i = 1; i < StandardFurniture.Length; i++)
                CreateFurniture(root.transform, SecondUpgrade(Shifted(StandardFurniture[i], UpgradeShiftX)));
            return;
        }
        if (GetComponent<GameLocation>()?.ContentMapName == "FarmHouse1")
        {
            // FarmHouse.setMapForUpgradeLevel: the single bed becomes the double bed at the map's
            // DefaultBedPosition, and moveObjectsForHouseUpgrade(1) shifts every other piece of
            // furniture 6 tiles right, where the first upgrade moved the old room.
            CreateFurniture(root.transform, UpgradedBed);
            for (int i = 1; i < StandardFurniture.Length; i++)
                CreateFurniture(root.transform, Shifted(StandardFurniture[i], UpgradeShiftX));
            return;
        }
        foreach (FurniturePlacement placement in StandardFurniture)
            CreateFurniture(root.transform, placement);
    }

    private void CreateFurniture(Transform parent, FurniturePlacement placement)
    {
        const int cell = 16;
        int atlasColumns = furnitureSheet.width / cell;
        int sourceX = placement.Id % atlasColumns * cell;
        int sourceY = furnitureSheet.height -
            (placement.Id / atlasColumns + placement.SourceHeight) * cell;
        int pixelWidth = placement.SourceWidth * cell;
        int pixelHeight = placement.SourceHeight * cell;
        if (sourceY < 0 || sourceX + pixelWidth > furnitureSheet.width)
        {
            Debug.LogWarning($"[FarmHouse] Furniture {placement.Id} is outside the atlas.");
            return;
        }

        Sprite sprite = AtlasSprites.Get(furnitureSheet,
            new Rect(sourceX, sourceY, pixelWidth, pixelHeight), Vector2.zero);
        var furniture = new GameObject($"Furniture_{placement.Id}");
        furniture.transform.SetParent(parent, false);
        furniture.transform.localPosition = new Vector3(placement.X,
            -(placement.Y + placement.FootprintHeight), 0f);
        bool isBed = placement.Id is 2048 or 2052 or 2076;
        if (isBed) furniture.transform.localPosition += Vector3.up;
        if (placement.Id == 1364)
            furniture.transform.localPosition += new Vector3(0.5f, 0.25f, 0f);
        var renderer = furniture.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = placement.Id == 1364
            ? WorldSortOrder.GetOrder(-6f) + 1
            : placement.BelowCharacters
            ? WorldSortOrder.LayerBuildings + 1
            : WorldSortOrder.GetOrder(-(placement.Y + placement.FootprintHeight) + 0.125f);

        if (placement.Id == 1466 || placement.Id == 1468 || placement.Id == 2326 || placement.Id == 1680)
        {
            furniture.AddComponent<InteractableTV>();
        }

        // Brick fireplace: lit and put out with the action button.
        if (placement.Id == 1792)
            furniture.AddComponent<FarmFireplace>().Setup(parent, placement.X, placement.Y,
                placement.FootprintWidth, renderer.sortingOrder);

        // The window furniture uses the next atlas rectangle (the dark window) after dark and
        // while raining.
        if (placement.Id == 1614 && sourceX + pixelWidth * 2 <= furnitureSheet.width)
        {
            windowRenderer = renderer;
            // lightGlowPosition: (32, 64) into the bounding box.
            windowGlow = WindowGlow.Create(parent, Vector3.zero, Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.litWorldMaterial);
            if (windowGlow != null) windowGlow.transform.localPosition = new Vector3(placement.X + 0.5f, -(placement.Y + 1f), 0f);
            windowDay = sprite;
            windowNight = AtlasSprites.Get(furnitureSheet,
                new Rect(sourceX + pixelWidth, sourceY, pixelWidth, pixelHeight), Vector2.zero);
        }

        if (!placement.BlocksMovement) return;
        if (isBed)
        {
            // The blanket uses the next atlas rectangle.
            if (sourceX + pixelWidth * 2 <= furnitureSheet.width)
            {
                renderer.sortingOrder = WorldSortOrder.GetOrder(1f - placement.Y);
                var front = new GameObject("Bed front");
                front.transform.SetParent(furniture.transform, false);
                var cover = front.AddComponent<SpriteRenderer>();
                cover.sprite = AtlasSprites.Get(furnitureSheet,
                    new Rect(sourceX + pixelWidth, sourceY, pixelWidth, pixelHeight), Vector2.zero);
                cover.sortingOrder = WorldSortOrder.GetOrder(furniture.transform.position.y + 1f / 64f);
            }
            // BedFurniture.IntersectsForCollision leaves the middle (Sleep) row passable.
            AddBedCollider(0.5f);
            AddBedCollider(2.5f);
            return;
        }
        var collider = furniture.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(placement.FootprintWidth, placement.FootprintHeight);
        collider.offset = collider.size * 0.5f;

        void AddBedCollider(float y)
        {
            var strip = furniture.AddComponent<BoxCollider2D>();
            strip.size = new Vector2(placement.FootprintWidth, 1f);
            strip.offset = new Vector2(placement.FootprintWidth * 0.5f, y);
        }
    }
}
