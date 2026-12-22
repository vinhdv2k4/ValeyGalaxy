using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The tiles a tool will reach: while a hoe or can charges, Tool.draw's green tiles (Cursors 194, 388, 16x16 at
/// 4x); with Left Shift held and the farmer still, Farmer.draw's red frame (Cursors tile 29, 448, 128, 64x64)
/// around the one tile the tool in hand would hit.
/// </summary>
internal sealed class ToolTileMarkers : MonoBehaviour
{
    // Over the soil and its fertilizer (LayerPaths + 1..3), under every object: the original's depth 0.01.
    private const int ChargeOrder = WorldSortOrder.LayerPaths + 5;
    private static ToolTileMarkers instance;
    private readonly List<SpriteRenderer> tiles = new();
    private SpriteRenderer frame;
    private List<Vector2Int> charged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;
        var host = new GameObject("ToolTileMarkers");
        instance = host.AddComponent<ToolTileMarkers>();
        DontDestroyOnLoad(host);
    }

    /// <summary>The tiles of the charge so far (Farmer.toolPower above 0); null when the tool is let go.</summary>
    internal static void ShowCharge(List<Vector2Int> area)
    {
        if (instance != null) instance.charged = area;
    }

    private void LateUpdate()
    {
        GameLocation map = LocationManager.Instance?.CurrentLocation;
        // A charge cut short (a farmer gone with their scene) leaves nothing behind.
        if (LocationManager.Instance?.LocalFarmer?.IsMovementEnabled != false) charged = null;
        int count = charged != null && map != null ? charged.Count : 0;
        while (tiles.Count < count)
            tiles.Add(Renderer(AtlasSprites.FromTop(StardewUiAtlas.Cursors, 194, 388, 16, 16, Vector2.zero), ChargeOrder));
        for (int i = 0; i < tiles.Count; i++)
        {
            tiles[i].enabled = i < count;
            if (i < count) tiles[i].transform.position = Corner(map, charged[i]);
        }

        bool marked = TryGetHitTile(map, out Vector2Int hit);
        if (frame == null)
        {
            if (!marked) return;
            frame = Renderer(AtlasSprites.FromTop(StardewUiAtlas.Cursors, 448, 128, 64, 64, Vector2.zero, 64f), 0);
        }
        frame.enabled = marked;
        if (!marked) return;
        Vector3 corner = Corner(map, hit);
        frame.transform.position = corner;
        // layerDepth is the top of the tile.
        frame.sortingOrder = WorldSortOrder.GetOrder(corner.y + 1f);
    }

    private static bool TryGetHitTile(GameLocation map, out Vector2Int tile)
    {
        tile = default;
        CharacterMotor farmer = LocationManager.Instance?.LocalFarmer;
        if (map == null || farmer == null || (Keyboard.current?.leftShiftKey.isPressed != true && !GameOptions.Is(GameOptions.ToolHitAlways)) || HudCanvas.IsEventUp ||
            GameUi.IsMenuOrInventoryOpen ||
            GameOptions.Is(GameOptions.ToolHitStill) && farmer.Movement.sqrMagnitude > 0.0001f) return false;
        // Tool.doesShowTileLocationMarker: not for rods, weapons and slingshots.
        InventorySlot held = farmer.GetComponent<PlayerInventory>()?.SelectedItem;
        if (held?.kind is not (PlayerItemKind.Hoe or PlayerItemKind.WateringCan or PlayerItemKind.Axe or PlayerItemKind.Pickaxe or
            PlayerItemKind.Shears or PlayerItemKind.MilkPail or PlayerItemKind.Pan)) return false;
        Vector2? pointer = Mouse.current != null && Camera.main != null
            ? Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue()) : null;
        return farmer.GetComponent<PlayerFarmingInteractor>()?.TryGetToolTile(farmer.Facing, pointer,
            held.kind == PlayerItemKind.WateringCan, out tile) == true;
    }

    private static Vector3 Corner(GameLocation map, Vector2Int tile) =>
        map.TileCenter(tile.x, tile.y) + new Vector3(-0.5f, -0.5f, 0f);

    private SpriteRenderer Renderer(Sprite sprite, int order)
    {
        var renderer = new GameObject("Tile").AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(transform, false);
        renderer.sprite = sprite;
        renderer.sortingOrder = order;
        return renderer;
    }
}
