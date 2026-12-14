using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Mill (Buildings/Mill.cs), the Well (Building.CanRefillWateringCan) and the Junimo Hut
/// (Buildings/JunimoHut.cs, Characters/JunimoHarvester.cs) on the farm. They are drawn by
/// FarmRanchView like every farm building; this adds their art, the Mill's turning sails and output
/// bubble, the hut's bag and night light, the Junimos, and the action button on them.
/// </summary>
internal static class FarmMillJunimoView
{
    internal const string MillKind = "Mill", WellKind = "Well", JunimoHutKind = "JunimoHut";
    internal static readonly HashSet<string> MilledItems = new(StringComparer.Ordinal)
        { "object_245", "object_246", "object_423" };
    private static readonly HashSet<string> MillInputs = new(StringComparer.Ordinal)
        { "object_262", "object_271", "object_284" };
    private static bool requestPending;
    // A request cut off by a scene change (back to the title) never answers: start each scene unblocked.
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPendingOnSceneLoad() =>
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => requestPending = false;

    private static Texture2D Art(string kind) => FarmRanchAssets.Art(FarmRanchAssets.Plan(kind, 1)?.name);

    private static int SeasonIndex => FarmDayClock.Instance != null ? Mathf.Clamp(FarmDayClock.Instance.SeasonIndex, 0, 3) : 0;

    /// <summary>
    /// Mill.baseSourceRect (0, 0, 64, 128) without the sails sheet; JunimoHut.getSourceRectForMenu, by season.
    /// Null for other kinds (the Well is its whole texture).
    /// </summary>
    internal static Sprite BuildingSprite(string kind)
    {
        Texture2D art = kind is MillKind or JunimoHutKind ? Art(kind) : null;
        if (art == null) return null;
        return kind == MillKind
            ? AtlasSprites.FromTop(art, 0, 0, 64, 128, Vector2.zero)
            : AtlasSprites.FromTop(art, SeasonIndex * 48, 0, 48, 64, Vector2.zero);
    }

    /// <summary>Robin's blueprint viewer: the building at 4x like drawInMenu, sails turning on the Mill.</summary>
    internal static bool TryDrawInMenu(string kind, Rect box)
    {
        RectInt source = kind switch
        {
            MillKind => new RectInt(0, 0, 64, 128),
            WellKind => new RectInt(0, 0, 48, 80),
            JunimoHutKind => new RectInt(0, 0, 48, 64),
            _ => default
        };
        Texture2D art = source.width > 0 ? Art(kind) : null;
        if (art == null) return false;
        if (Event.current.type != EventType.Repaint) return true;
        float scale = Mathf.Min(4f, box.width / source.width, box.height / source.height);
        var size = new Vector2(source.width, source.height) * scale;
        var at = box.center - size * 0.5f;
        Draw(art, source, new Rect(at, size));
        if (kind == MillKind)
            Draw(art, SailFrame(), new Rect(at + new Vector2(8f, 1f) * scale, new Vector2(32f, 32f) * scale));
        return true;

        static void Draw(Texture2D texture, RectInt src, Rect rect) =>
            GUI.DrawTextureWithTexCoords(rect, texture, new Rect((float)src.x / texture.width,
                (float)(texture.height - src.y - src.height) / texture.height,
                (float)src.width / texture.width, (float)src.height / texture.height));
    }

    /// <summary>Mill.draw: nine 32x32 sail frames, 89 ms each, laid out five to a row from x = 64.</summary>
    internal static RectInt SailFrame()
    {
        int frame = (int)(Time.time * 1000f) % 800 / 89 * 32;
        return new RectInt(64 + frame % 160, frame / 160 * 32, 32, 32);
    }

    /// <summary>Building.CanRefillWateringCan: any tile of a finished Well.</summary>
    internal static bool IsWellTile(int x, int row)
    {
        foreach (OnlineRanchHome home in FarmRanchView.Homes)
            if (home.kind == WellKind && home.level >= 1 && home.Contains(x, row)) return true;
        return false;
    }

    /// <summary>Adds the sails, bubbles and Junimos to the farm's buildings (called on every redraw).</summary>
    internal static void Decorate(GameLocation map, Transform display, IReadOnlyList<OnlineRanchHome> homes)
    {
        foreach (OnlineRanchHome home in homes)
        {
            if (home.level < 1 || home.kind is not (MillKind or JunimoHutKind)) continue;
            var go = new GameObject(home.kind + " Decor");
            go.transform.SetParent(display, false);
            if (home.kind == MillKind) go.AddComponent<MillDecor>().Setup(map, home);
            else go.AddComponent<JunimoHutDecor>().Setup(map, home);
        }
    }

    internal static OnlineGameState LocalOnline =>
        LocationManager.Instance?.LocalFarmer != null ? LocationManager.Instance.LocalFarmer.GetComponent<OnlineGameState>() : null;

    internal static OnlineChest ChestOf(OnlineGameSnapshot snapshot, string buildingId)
    {
        if (snapshot?.chests == null) return null;
        foreach (OnlineChest chest in snapshot.chests)
            if (chest != null && chest.id == buildingId) return chest;
        return null;
    }

    /// <summary>
    /// Mill.doAction: the held grain goes into the hopper at (X+1, Y+1); the box at (X+3, Y+1) opens the
    /// output chest. JunimoHut.doAction: any tile of the hut opens its chest.
    /// </summary>
    internal static bool TryInteract(GameLocation map, Vector2Int tile, Vector2 standing, PlayerInventory inventory,
        OnlineGameState online)
    {
        foreach (OnlineRanchHome home in FarmRanchView.Homes)
        {
            if (home.level < 1 || !home.Contains(tile.x, tile.y)) continue;
            if (home.kind is not (MillKind or JunimoHutKind)) continue;
            if ((map.TileCenter(tile.x, tile.y) - (Vector3)standing).sqrMagnitude > 2.2f * 2.2f) return false;
            if (home.kind == MillKind && tile.y == home.y + 1 && tile.x == home.x + 1)
            {
                LoadMill(home, inventory, online);
                return true;
            }
            if (home.kind == MillKind && !(tile.y == home.y + 1 && tile.x == home.x + 3)) return false;
            if (requestPending) return true;
            requestPending = true;
            // Utility.CollectSingleItemOrShowChestMenu: a box holding one stack hands it straight over.
            OnlineChest box = home.kind == MillKind ? ChestOf(online.Snapshot, home.id) : null;
            if (box?.slots != null && box.slots.Length == 1 && box.slots[0] != null)
            {
                online.ChestAction("quick-move", home.id, true, box.slots[0].slot, 0, error =>
                {
                    requestPending = false;
                    if (error != null) NpcConversation.ShowNotice(error);
                    else GameAudio.Play("coin");
                });
                return true;
            }
            online.OpenBuildingChest(home.id, error =>
            {
                requestPending = false;
                if (error != null) NpcConversation.ShowNotice(error);
            });
            return true;
        }
        return false;
    }

    private static void LoadMill(OnlineRanchHome mill, PlayerInventory inventory, OnlineGameState online)
    {
        int slot = inventory.SelectedIndex;
        OnlineStack held = null;
        foreach (OnlineStack stack in online.Snapshot?.inventory ?? Array.Empty<OnlineStack>())
            if (stack != null && stack.slot == slot && stack.amount > 0) held = stack;
        if (held == null) return;
        if (!MillInputs.Contains(ItemQuality.BaseId(held.itemId)))
        {
            // Strings\Buildings:CantMill
            NpcConversation.ShowNotice("Chỉ xay được lúa mì, củ cải đường và lúa chưa xay.");
            return;
        }
        if (requestPending) return;
        requestPending = true;
        online.LoadMill(mill.id, slot, held.itemId, error =>
        {
            requestPending = false;
            if (error != null) { NpcConversation.ShowNotice(error); return; }
            GameAudio.Play("Ship");
            MillDecor.LoadedToday(mill.id);
        });
    }

    /// <summary>
    /// ItemGrabMenu special button 1 (junimo toggle), on the hut chest menu's right edge above the
    /// chest's other buttons: Cursors (108, 491) while harvesting, (124, 491) when off; "drumkit6".
    /// </summary>
    internal static void DrawJunimoToggle(OnlineChest chest, Rect rect, OnlineGameState online)
    {
        if (chest == null || chest.location != JunimoHutKind || online == null) return;
        bool off = false;
        foreach (OnlineRanchHome home in FarmRanchView.Homes)
            if (home.id == chest.id) off = home.noHarvest;
        bool hover = rect.Contains(Event.current.mousePosition);
        StardewUiAtlas.DrawCursorsSprite(hover ? new Rect(rect.center - rect.size * 0.5125f, rect.size * 1.025f) : rect,
            new Rect(off ? 124 : 108, 491, 16, 16));
        if (!GUI.Button(rect, GUIContent.none, GUIStyle.none) || requestPending) return;
        GameAudio.Play("drumkit6");
        requestPending = true;
        online.ToggleJunimoHarvest(chest.id, error =>
        {
            requestPending = false;
            if (error != null) NpcConversation.ShowNotice(error);
        });
    }

    /// <summary>World position of a point given in Stardew tile units (x right, y down) on the map.</summary>
    internal static Vector3 World(GameLocation map, float x, float y) =>
        map.TileCenter(0, 0) + new Vector3(x - 0.5f, 0.5f - y, 0f);

    internal static SpriteRenderer Piece(Transform parent, string name, Sprite sprite, Vector3 position, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = order;
        return renderer;
    }
}

/// <summary>Mill.draw: the turning sails, the flour bag while loaded today, the bubble over a full box.</summary>
internal sealed class MillDecor : MonoBehaviour
{
    private static readonly Dictionary<string, int> loadedOn = new(StringComparer.Ordinal);
    private static Texture2D springObjects;
    private GameLocation map;
    private OnlineRanchHome mill;
    private Texture2D art;
    private SpriteRenderer sails, bag, bubble, item;
    private Vector3 bubbleAt, itemAt;

    internal static void LoadedToday(string id) => loadedOn[id] = FarmDayClock.Instance?.Day ?? 0;

    internal void Setup(GameLocation location, OnlineRanchHome home)
    {
        map = location;
        mill = home;
        art = FarmRanchAssets.Art(FarmRanchAssets.Plan(home.kind, 1)?.name);
        if (art == null) return;
        // Building top-left in Stardew tiles: the 64x128 art stands on the 4x2 footprint.
        float left = home.x, top = home.y + home.height - 8f;
        int order = WorldSortOrder.GetOrder(FarmRanchView.FootprintOrigin(map, home.x, home.y, home.height).y);
        sails = FarmMillJunimoView.Piece(transform, "Sails", null,
            FarmMillJunimoView.World(map, left + 0.5f, top + 1f / 16f), order + 1);
        // hasLoadedToday: a little bag bobbing at the hopper (64 + frame * 21, 72, 21, 8).
        bag = FarmMillJunimoView.Piece(transform, "Loaded", null,
            FarmMillJunimoView.World(map, left + 52f / 64f, top + 276f / 64f), order + 1);
        Texture2D cursors = StardewUiAtlas.Cursors;
        bubbleAt = FarmMillJunimoView.World(map, home.x + 3f, home.y - 1.5f);
        itemAt = FarmMillJunimoView.World(map, home.x + 3f + 36f / 64f, home.y - 1f + 8f / 64f);
        bubble = FarmMillJunimoView.Piece(transform, "Bubble",
            cursors != null ? AtlasSprites.FromTop(cursors, 141, 465, 20, 24, Vector2.up) : null, bubbleAt, order + 50);
        bubble.color = new Color(1f, 1f, 1f, 0.75f);
        item = FarmMillJunimoView.Piece(transform, "Bubble Item", null, itemAt, order + 51);
        item.color = new Color(1f, 1f, 1f, 0.75f);
        Update();
    }

    private void Update()
    {
        if (art == null || sails == null) return;
        RectInt frame = FarmMillJunimoView.SailFrame();
        sails.sprite = AtlasSprites.FromTop(art, frame, Vector2.up);
        bool loaded = loadedOn.TryGetValue(mill.id, out int day) && day == (FarmDayClock.Instance?.Day ?? -1);
        bag.enabled = loaded;
        if (loaded)
            bag.sprite = AtlasSprites.FromTop(art, 64 + (int)(Time.time * 1000f) % 700 / 100 * 21, 72, 21, 8, Vector2.up);

        // The bubble shows the first item of the box when it is flour, sugar or rice.
        OnlineChest chest = FarmMillJunimoView.ChestOf(FarmMillJunimoView.LocalOnline?.Snapshot, mill.id);
        OnlineStack first = null;
        foreach (OnlineStack stack in chest?.slots ?? Array.Empty<OnlineStack>())
            if (stack != null && stack.amount > 0 && (first == null || stack.slot < first.slot)) first = stack;
        string id = first == null ? null : ItemQuality.BaseId(first.itemId);
        bool show = id != null && FarmMillJunimoView.MilledItems.Contains(id);
        bubble.enabled = item.enabled = show;
        if (!show) return;
        if (springObjects == null) springObjects = Resources.Load<Texture2D>("Maps/springobjects");
        Texture2D objects = springObjects;
        if (objects != null && int.TryParse(id.Replace("object_", ""), out int index))
            item.sprite = AtlasSprites.Cell(objects, index);
        Vector3 bob = new(0f, -(float)Math.Round(Math.Sin(Time.time * 1000f / 250f), 2) * 4f / 64f, 0f);
        bubble.transform.position = bubbleAt + bob;
        item.transform.position = itemAt + bob;
    }
}

