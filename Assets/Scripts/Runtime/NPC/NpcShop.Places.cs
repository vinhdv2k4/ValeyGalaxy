using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The shops that are a place rather than a counter (1.5): the Town's ice cream stand, the Forest's
/// traveling cart and Hat Mouse, the desert trader, Krobus in the Sewer (and the Sewer's ways in and
/// out) and the Dwarf in the mine.
/// </summary>
public sealed partial class NpcShop
{
    private const string TravelerShopName = "Traveler", HatMouseShopName = "HatMouse",
        DesertTraderShopName = "DesertTrader", IceCreamShopName = "IceCream";

    private static readonly Vector2Int[] TownSewerGrate = { new(34, 95), new(35, 95), new(34, 96), new(35, 96) };

    /// <summary>Forest.checkAction / Desert.checkAction / Sewer.checkAction and the Town's tile actions.</summary>
    private static bool TryOpenPlace(string location, Vector2? pointer, Vector3 player, Vector2 facing,
        PlayerInventory playerInventory)
    {
        var snapshot = playerInventory?.GetComponent<OnlineGameState>()?.Snapshot;
        var clock = FarmDayClock.Instance;
        int time = clock != null ? clock.TimeOfDay : 600;
        bool Hit(int x, int y) => HitActionTile(pointer, player, facing, x, y);
        // NPC.checkAction: Krobus and the Dwarf take the object in hand before they open their shop.
        bool GiveTo() => playerInventory != null && NpcGifts.TryGive(pointer, player, facing,
            playerInventory.GetComponent<CharacterMotor>(), playerInventory, playerInventory.GetComponent<OnlineGameState>());
        switch (location)
        {
            case "Town":
                // IceCreamStand: sold while someone stands one to three tiles behind it.
                if (Hit(88, 92))
                {
                    if (!SomeoneAt(new Vector2Int(88, 91), new Vector2Int(88, 90), new Vector2Int(88, 89))) return false;
                    return Open(IceCreamShopName, null, playerInventory, false);
                }
                foreach (Vector2Int grate in TownSewerGrate)
                    if (Hit(grate.x, grate.y)) return EnterSewer(playerInventory, 16, 11, Vector2.down, "stairsdown");
                return false;
            case "Forest":
                if (Hit(94, 99)) return EnterSewer(playerInventory, 3, 48, Vector2.up, "openChest");
                if (Hit(34, 95))
                {
                    if (snapshot?.achievements is { Length: > 0 }) return Open(HatMouseShopName, null, playerInventory, false);
                    NpcConversation.ShowNotice("Một ngôi nhà bỏ hoang. Hình như có thứ gì đó đang sống bên trong...");
                    return true;
                }
                if (ShopPlacesView.TravelingMerchantDay(clock) && time < 2000)
                {
                    if (Hit(27, 11)) return Open(TravelerShopName, null, playerInventory, false);
                    if (Hit(23, 11)) { GameAudio.Play("pig"); return true; }
                }
                return false;
            case "Desert":
                for (int x = 34; x <= 38; x++)
                    if (Hit(x, 24))
                    {
                        LocationManager.Instance?.LocalFarmer?.FaceTowards(Vector2.up);
                        PlaceAmbience.PetCamel();
                        return true;
                    }
                if (!Hit(41, 24) && !Hit(42, 24)) return false;
                if (ShopPlacesView.DesertTraderHere(clock)) return Open(DesertTraderShopName, null, playerInventory, false);
                NpcConversation.ShowNotice("Người buôn đã đi vắng. Có lẽ ít hôm nữa sẽ quay lại.");
                return true;
            case "Sewer":
                if (Hit(16, 10))
                {
                    GameAudio.Play("stairsdown");
                    LocationManager.Instance?.WarpFarmer("Town", 35, 97, Vector2.down);
                    return true;
                }
                if (ShopPlacesView.ResidentAt(pointer, player, facing) != "Krobus") return false;
                if (GiveTo()) return true;
                return NpcGifts.Greet("Krobus", playerInventory?.GetComponent<OnlineGameState>()) ||
                    Open("Krobus", null, playerInventory, false);
            case "Mine":
                if (ShopPlacesView.ResidentAt(pointer, player, facing) != "Dwarf") return false;
                if (GiveTo()) return true;
                if (NpcGifts.Greet("Dwarf", playerInventory?.GetComponent<OnlineGameState>())) return true;
                // NPC.checkAction: the Dwarf trades once his language is understood (the Dwarvish translation guide).
                return snapshot?.milestones?.HasSeen("canUnderstandDwarves") != true ||
                    Open("Dwarf", null, playerInventory, false);
        }
        return false;
    }

    private static bool SomeoneAt(params Vector2Int[] tiles)
    {
        foreach (NpcActor actor in FindObjectsByType<NpcActor>(FindObjectsSortMode.None))
        {
            if (!actor.IsVisible) continue;
            Vector2Int at = NpcPathfinder.WorldToTile(actor.transform.position);
            if (Array.IndexOf(tiles, at) >= 0) return true;
        }
        return false;
    }

    /// <summary>
    /// EnterSewer (Town) and Forest tile 1394: the first use with the Rusty Key opens the grate
    /// ("openBox", Forest_OpenedSewer, mail "OpenedSewer"); after that it leads down.
    /// </summary>
    private static bool EnterSewer(PlayerInventory playerInventory, int x, int y, Vector2 facing, string sound)
    {
        var online = playerInventory?.GetComponent<OnlineGameState>();
        var milestones = online?.Snapshot?.milestones;
        bool opened = milestones?.HasSeen("OpenedSewer") == true;
        if (!opened && milestones?.HasSeen("rustyKey") == true)
        {
            online.OpenSewer(error =>
            {
                if (error != null) { NpcConversation.ShowNotice(error); return; }
                GameAudio.Play("openBox");
                NpcConversation.ShowNotice("Bạn đã mở nắp cống bằng chiếc chìa khóa gỉ.");
            });
            return true;
        }
        if (!opened)
        {
            NpcConversation.ShowNotice("Cửa đã khóa.");
            return true;
        }
        GameAudio.Play(sound);
        LocationManager.Instance?.WarpFarmer("Sewer", x, y, facing);
        return true;
    }
}

/// <summary>
/// Draws what those places show over their maps (Forest.draw, Desert.resetLocalState, the Sewer's
/// Krobus and the mine's Dwarf) and blocks the cart and the stall like their bounds in 1.5.
/// Positions are the original's pixels at zoom 4: 64 per tile.
/// </summary>
internal sealed class ShopPlacesView : MonoBehaviour
{
    // Game1.loadForNewGame: Krobus at (31, 17) in the Sewer and the Dwarf at pixel (2752, 384) = (43, 6) in the
    // Mine, both facing down with no schedule (neither has a Characters/schedules file).
    internal static readonly Vector2Int KrobusTile = new(31, 17), DwarfTile = new(43, 6);

    /// <summary>Krobus or the Dwarf when the farmer aims at one of them, else null.</summary>
    internal static string ResidentAt(Vector2? pointer, Vector3 player, Vector2 facing)
    {
        bool Hit(Vector2Int tile) => NpcShop.HitActionTile(pointer, player, facing, tile.x, tile.y) ||
            NpcShop.HitActionTile(pointer, player, facing, tile.x, tile.y - 1);
        return LocationManager.Instance?.CurrentLocation?.LocationName switch
        {
            "Sewer" when Hit(KrobusTile) => "Krobus",
            "Mine" when Hit(DwarfTile) => "Dwarf",
            _ => null
        };
    }

    /// <summary>The figure of Krobus or the Dwarf on the current map, for emotes.</summary>
    internal static Transform Resident(string name) =>
        instance == null ? null : instance.placed.Find(go => go != null && go.name == name)?.transform;

    private static ShopPlacesView instance;
    private LocationManager locations;
    private FarmDayClock clock;
    private readonly List<GameObject> placed = new();
    private string shownKey;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;
        var host = new GameObject("Shop Places");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<ShopPlacesView>();
    }

    /// <summary>Forest.DayUpdate: the cart comes when dayOfMonth % 7 % 5 == 0 (Fridays and Sundays).</summary>
    internal static bool TravelingMerchantDay(FarmDayClock clock) =>
        clock != null && clock.Date.DayOfSeason % 7 % 5 == 0;

    /// <summary>Desert.isTravelingDeserteMerchantHere: away on winter 15-17.</summary>
    internal static bool DesertTraderHere(FarmDayClock clock) =>
        clock == null || clock.Date.SeasonIndex != 3 || clock.Date.DayOfSeason < 15 || clock.Date.DayOfSeason > 17;

    private void Update()
    {
        var manager = LocationManager.Instance;
        if (manager != locations)
        {
            if (locations != null) locations.LocationChanged -= Refresh;
            locations = manager;
            if (locations != null) locations.LocationChanged += Refresh;
            Refresh();
        }
        var currentClock = FarmDayClock.Instance;
        if (currentClock != clock)
        {
            if (clock != null) clock.TimeTick -= Refresh;
            clock = currentClock;
            if (clock != null) clock.TimeTick += Refresh;
            Refresh();
        }
    }

    private void OnDestroy()
    {
        if (locations != null) locations.LocationChanged -= Refresh;
        if (clock != null) clock.TimeTick -= Refresh;
        if (instance == this) instance = null;
    }

    private void Refresh()
    {
        GameLocation map = locations != null ? locations.CurrentLocation : null;
        string name = map != null ? map.LocationName : null;
        var online = FindFirstObjectByType<OnlineGameState>();
        bool hatter = online?.Snapshot?.achievements is { Length: > 0 };
        int day = clock != null ? clock.Day : 0;
        // Only rebuild when what is shown changes.
        string key = $"{(map != null ? map.GetInstanceID() : 0)}/{name}/{day}/{hatter}";
        if (key == shownKey && placed.TrueForAll(go => go != null)) return;
        shownKey = key;
        foreach (var go in placed) if (go != null) Destroy(go);
        placed.Clear();
        if (map == null) return;

        Texture2D cursors = StardewUiAtlas.Cursors;
        var catalog = Resources.Load<MapDoorCatalog>("MapDoorCatalog");
        switch (name)
        {
            case "Forest":
                if (TravelingMerchantDay(clock))
                {
                    Place(map, "Traveling cart", cursors, new RectInt(142, 1382, 109, 70), 1536, 512, 792);
                    Place(map, "Cart pig", cursors, new RectInt(112, 1424, 30, 24), 1472, 672, 795);
                    Place(map, "Cart step", cursors, new RectInt(142, 1424, 16, 3), 1536, 728, 797);
                    Place(map, "Cart flag", cursors, new RectInt(71, 1966, 18, 18), 1544, 600, 789);
                    Place(map, "Cart flag", cursors, new RectInt(167, 1966, 18, 18), 1472, 608, 789);
                    Block(map, new RectInt(1472, 640, 492, 116));
                    Block(map, new RectInt(1652, 744, 76, 48));
                    Block(map, new RectInt(1812, 744, 104, 48));
                }
                if (hatter) Place(map, "Hat Mouse", cursors, new RectInt(600, 1957, 64, 32), 2056, 6016, 6016 + 128);
                break;
            case "Desert":
            {
                Texture2D sheet = catalog?.SceneSheet("temporary_sprites_1");
                Place(map, "Desert trader stall", sheet, new RectInt(0, 513, 208, 101), 2112, 1192, 1192 + 404);
                if (DesertTraderHere(clock))
                    Place(map, "Desert trader", sheet, new RectInt(0, 614, 20, 26), 2652, 1416, 1192 + 405);
                Block(map, new RectInt(2112, 1280, 836, 280));
                break;
            }
            case "Sewer":
                PlaceCharacter(map, "Krobus", catalog?.SceneSheet("Krobus"), KrobusTile);
                break;
            case "Mine":
                PlaceCharacter(map, "Dwarf", catalog?.SceneSheet("Dwarf"), DwarfTile);
                break;
        }
    }

    private static Vector3 Pixel(GameLocation map, float x, float y) =>
        map.transform.TransformPoint(new Vector3(x / 64f, 1f - y / 64f, 0f));

    private void Place(GameLocation map, string name, Texture2D texture, RectInt source, float px, float py, float bottom)
    {
        if (texture == null) return;
        var go = new GameObject(name);
        go.transform.SetParent(map.transform, true);
        go.transform.position = Pixel(map, px, py);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = AtlasSprites.FromTop(texture, source, new Vector2(0f, 1f));
        renderer.sortingOrder = WorldSortOrder.GetOrder(1f - bottom / 64f);
        placed.Add(go);
    }

    /// <summary>An NPC that never walks: the first frame (16x24) standing on its tile, solid like a villager.</summary>
    private void PlaceCharacter(GameLocation map, string name, Texture2D sheet, Vector2Int tile)
    {
        if (sheet == null) return;
        float top = tile.y * 64 + 64 - 96;
        Place(map, name, sheet, new RectInt(0, 0, 16, 24), tile.x * 64, top, tile.y * 64 + 64);
        Block(map, new RectInt(tile.x * 64 + 8, tile.y * 64 + 16, 48, 48));
    }

    /// <summary>The original's collision rectangle (pixels at zoom 4) as a solid box.</summary>
    private void Block(GameLocation map, RectInt bounds)
    {
        var go = new GameObject("Shop bounds");
        go.transform.SetParent(map.transform, true);
        Vector3 center = Pixel(map, bounds.x + bounds.width / 2f, bounds.y + bounds.height / 2f);
        go.transform.position = center;
        var box = go.AddComponent<BoxCollider2D>();
        box.size = new Vector2(bounds.width / 64f, bounds.height / 64f);
        placed.Add(go);
    }
}
