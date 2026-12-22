using System;
using System.Linq;
using UnityEngine;

/// <summary>Whether what the farmer holds can go down on the tile under the mouse (Object.drawPlacementBounds).</summary>
internal enum PlacementHint
{
    /// <summary>Not a placeable thing: no tile is drawn.</summary>
    None,
    /// <summary>Something here takes the item (Utility.isThereAnObjectHereWhichAcceptsThisItem): no tile either.</summary>
    Accepted,
    Allowed,
    Refused
}

internal sealed partial class PlacedObjectsView
{
    /// <summary>
    /// Object.isPlaceable and Utility.playerCanPlaceItemHere for the things this game can put down, with the
    /// same rules their clicks follow. <paramref name="ghost"/>: the object itself shows on the tile too.
    /// </summary>
    internal static PlacementHint HintAt(Vector2 pointer, Vector2 standing, PlayerInventory inventory,
        out Vector2Int tile, out bool ghost)
    {
        tile = default;
        ghost = false;
        GameLocation map = LocationManager.Instance?.CurrentLocation;
        var online = inventory != null ? inventory.GetComponent<OnlineGameState>() : null;
        InventorySlot selected = inventory != null ? inventory.SelectedItem : null;
        string held = selected?.amount > 0 ? selected.itemData?.itemId : null;
        if (map == null || online?.Snapshot == null || held == null) return PlacementHint.None;
        lastSnapshot = online.Snapshot;
        Vector2Int at = tile = TargetTile(map, pointer, standing, Vector2.zero);
        bool near = InReach(map, at, standing);

        OnlinePlacedObject placed = In(map.LocationName)
            .FirstOrDefault(item => item.x == at.x && item.y == at.y && ArtisanData.FloorIndex(item.itemId) < 0);
        if (placed != null && TakesHeld(online, placed, selected, inventory)) return PlacementHint.Accepted;

        bool sapling = FruitTreeView.IsSapling(held), fertilizer = Fertilizers.Contains(held);
        bool bomb = Bombs.ContainsKey(held), staircase = held == "big_craftable_71";
        // Seeds (-74) and fertilizers (-19) show only the tile.
        if (selected.kind == PlayerItemKind.Seeds || fertilizer)
        {
            if (!near || !OnlineGameState.IsCropMap(map.LocationName) || placed != null) return PlacementHint.Refused;
            CropPlot plot = PlotAt(map, at);
            bool open = plot != null && plot.IsTilled && (fertilizer ? !plot.IsFertilized : !plot.IsPlanted && !UnderFeet(plot, selected, inventory));
            return open ? PlacementHint.Allowed : PlacementHint.Refused;
        }
        if (sapling)
            return near && FruitTreeView.CanPlant(map, at) ? PlacementHint.Allowed : PlacementHint.Refused;
        if (!bomb && !staircase && held != ChestId && !IsPlaceable(selected.itemData)) return PlacementHint.None;

        ghost = true;
        bool allowed;
        if (ArtisanData.IsTapper(held))
            allowed = near && placed == null && map.LocationName == "Farm" && TreeAt(map, at)?.IsMature == true;
        else if (held == ChestId) allowed = online.CanPlaceChest(at);
        else
            allowed = near && CanPlace(map, at, ArtisanData.FloorIndex(held) >= 0 || held == CookoutKitId) &&
                (!staircase || int.TryParse(map.LocationName, out _) && MineManager.TakesStaircase(MineManager.CurrentFloor));
        return allowed ? PlacementHint.Allowed : PlacementHint.Refused;
    }

    // Object.performObjectDropInAction with probe true, for the machines MachineRules knows.
    private static bool TakesHeld(OnlineGameState online, OnlinePlacedObject placed, InventorySlot selected, PlayerInventory inventory)
    {
        int machine = CraftableIndex(placed.itemId);
        if (!string.IsNullOrEmpty(placed.output) || !string.IsNullOrEmpty(placed.variant) || !MachineRules.TakesItems(machine)) return false;
        MachineInput input = InputOf(selected, inventory);
        return input.Index >= 0 && MachineRules.Check(machine, input, out _) == MachineRefusal.None;
    }

    private static CropPlot PlotAt(GameLocation map, Vector2Int tile)
    {
        foreach (Collider2D hit in Physics2D.OverlapPointAll(map.TileCenter(tile.x, tile.y)))
            if (hit.GetComponentInParent<CropPlot>() is CropPlot plot) return plot;
        return null;
    }

    // HoeDirt.canPlantThisSeedHere: a trellis crop is not sown where the farmer stands.
    private static bool UnderFeet(CropPlot plot, InventorySlot seed, PlayerInventory inventory) =>
        (DailyEventAssets.Calendar.FindCrop(seed.itemData.itemId)?.raised ?? seed.itemData.cropDefinition?.raised ?? false) &&
        inventory.GetComponent<PlayerFarmingInteractor>()?.StandsOn(plot) == true;

    /// <summary>The picture Object.draw gives a thing about to be placed, its bottom left corner on the tile's.</summary>
    internal static Sprite GhostSprite(ItemData item)
    {
        if (item?.itemId == null || !item.itemId.StartsWith("big_craftable_", StringComparison.Ordinal)) return item?.GetIcon();
        Texture2D craftables = Resources.Load<NpcCatalog>("NpcCatalog")?.craftablesAtlas;
        int index = CraftableIndex(item.itemId);
        return craftables == null || index < 0 ? item.GetIcon()
            : AtlasSprites.FromTop(craftables, index % 8 * 16, index / 8 * 32, 16, 32, Vector2.zero, 16f, false);
    }
}

/// <summary>
/// Object.drawPlacementBounds: the green or red tile (Cursors 194 or 210, 388, 16x16) under the mouse while
/// something placeable is in hand, and the thing itself at half strength on top. Drawn with the cursor, so
/// over the whole world.
/// </summary>
internal sealed class PlacementBounds
{
    private const int Order = 32001;
    private SpriteRenderer tile, ghost, shadow;
    private Sprite allowed, refused;
    // The original draws it after the lighting, so night does not darken it.
    private static Material unlit;

    internal void Hide()
    {
        if (tile != null && tile.gameObject.activeSelf) tile.gameObject.SetActive(false);
    }

    internal void Show(GameLocation map, Vector2Int at, bool canPlace, ItemData item, bool withGhost)
    {
        if (tile == null && !Create()) return;
        tile.gameObject.SetActive(true);
        tile.sprite = canPlace ? allowed : refused;
        Vector3 corner = map.TileCenter(at.x, at.y) + new Vector3(-0.5f, -0.5f, 0f);
        tile.transform.position = corner;

        Sprite picture = withGhost ? PlacedObjectsView.GhostSprite(item) : null;
        ghost.enabled = picture != null;
        bool small = picture != null && picture.rect.height <= 16f;
        shadow.enabled = small && shadow.sprite != null;
        if (picture == null) return;
        ghost.sprite = picture;
        // 16 px of the sheet are one tile, whatever the icon's own scale and pivot.
        float scale = picture.pixelsPerUnit / 16f;
        ghost.transform.localScale = new Vector3(scale, scale, 1f);
        ghost.transform.position = corner - picture.bounds.min * scale;
        // Object.draw: the shadow's (6, 3) at 55 px down the tile.
        if (small) shadow.transform.position = corner + new Vector3(0.5f, 1f - 55f / 64f, 0f);
    }

    private bool Create()
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return false;
        allowed = AtlasSprites.FromTop(cursors, 194, 388, 16, 16, Vector2.zero);
        refused = AtlasSprites.FromTop(cursors, 210, 388, 16, 16, Vector2.zero);
        tile = Renderer("PlacementBounds", null, Order, 1f);
        UnityEngine.Object.DontDestroyOnLoad(tile.gameObject);
        shadow = Renderer("Shadow", tile.transform, Order + 1, 0.5f);
        ghost = Renderer("Ghost", tile.transform, Order + 2, 0.5f);
        Texture2D shade = Resources.Load<NpcCatalog>("NpcCatalog")?.shadowTexture;
        if (shade != null)
            shadow.sprite = AtlasSprites.FromTop(shade, 0, 0, shade.width, shade.height,
                new Vector2(shade.width / 2 / (float)shade.width, 1f - shade.height / 2 / (float)shade.height));
        return true;
    }

    private static SpriteRenderer Renderer(string name, Transform parent, int order, float alpha)
    {
        var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(parent, false);
        renderer.sortingOrder = order;
        if (unlit == null)
            unlit = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default"));
        renderer.sharedMaterial = unlit;
        renderer.color = new Color(1f, 1f, 1f, alpha);
        return renderer;
    }
}
