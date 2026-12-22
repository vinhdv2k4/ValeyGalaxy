using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The places quests and special orders happen at: the orders' board in Town (Town.MakeMapModifications), the drop boxes
/// (GameLocation.performAction "DropBox"), the Lost and Found box (ManorHouse.CheckLostAndFound), Mr. Qi's hunt and the
/// arrivals GoSomewhereQuest waits for. The texts of Strings/Locations are not in this repository: ours stand in.
/// </summary>
internal static class QuestPlaces
{
    // Tiles (61-63, 93) of Town, one row of the board on Buildings and one on Front.
    private const int BoardX = 61, BoardY = 93, BoardTile = 2045, BoardTopTile = 2013;
    private const string CheckedBoardKey = "checkedBulletinOnce";

    /// <summary>A drop box of a map: its order's name for it and the tiles that open it.</summary>
    private static readonly (string Map, string Box, Vector2Int[] Tiles)[] Boxes =
    {
        // During the Night Market the barrel stands at (36, 32).
        ("ArchaeologyHouse", "GuntherBox", new Vector2Int[] { new(6, 9) }), ("Beach", "WillyBarrel", new Vector2Int[] { new(37, 33) }),
        ("BeachNightMarket", "WillyBarrel", new Vector2Int[] { new(36, 32) }),
        ("JoshHouse", "EvelynKitchen", new Vector2Int[] { new(3, 16) }), ("Railroad", "Dumpster", new Vector2Int[] { new(28, 36), new(29, 36) }),
        ("Saloon", "GusFridge", new Vector2Int[] { new(18, 16) }), ("ScienceHouse", "RobinWood", new Vector2Int[] { new(10, 19), new(11, 19) }),
        ("SeedShop", "PierreBox", new Vector2Int[] { new(18, 28), new(19, 28) }), ("Trailer", "PamKitchen", new Vector2Int[] { new(10, 6) })
    };

    private static readonly Vector2Int LostAndFound = new(4, 5);

    /// <summary>One of Mr. Qi's places: what is said before, on giving the thing, and the note that is read there ever after.</summary>
    private sealed class QiPlace
    {
        internal readonly string Id, Map, Flag, Needs, Sound, Before, Given, Note;
        internal readonly Vector2Int[] Tiles;
        internal readonly int Item;

        internal QiPlace(string id, string map, Vector2Int[] tiles, int item, string flag, string needs, string sound = "",
            string before = "", string given = "", string note = "")
        {
            (Id, Map, Tiles, Item, Flag, Needs) = (id, map, tiles, item, flag, needs);
            (Sound, Before, Given, Note) = (sound, before, given, note);
        }
    }

    private static readonly QiPlace[] QiPlaces =
    {
        new("tunnel", "Tunnel", new Vector2Int[] { new(17, 5), new(17, 6) }, 787, "TH_Tunnel", "", "openBox",
            "Một chiếc két khóa kín gắn vào tường. Có một khe trống, trông như chỗ lắp pin.",
            "Bạn lắp cục pin vào. Chiếc két kêu lách cách rồi mở ra.",
            "\"Khá lắm. Giờ hãy để một vỏ sò cầu vồng vào chiếc hộp ở sân ga. -Ngài Qi\""),
        new("railroad", "Railroad", new Vector2Int[] { new(45, 40) }, 394, "TH_Railroad", "TH_Tunnel", "Ship",
            "Một chiếc hộp cũ nằm bên sân ga. Bên trong trống không.",
            "Bạn đặt vỏ sò cầu vồng vào hộp. Dưới đáy hộp có một mẩu giấy.",
            "\"Tốt. Tiếp theo, hãy đặt 10 củ dền vào tủ lạnh của Thị trưởng Lewis. -Ngài Qi\""),
        new("fridge", "ManorHouse", new Vector2Int[] { new(9, 4) }, 284, "TH_MayorFridge", "TH_Railroad", "coin",
            "Tủ lạnh của Thị trưởng Lewis. Tốt nhất là đừng lục lọi.",
            "Bạn xếp 10 củ dền vào tủ lạnh. Phía sau có một mẩu giấy.",
            "\"Tuyệt vời. Giờ hãy cho con rồng cát bữa ăn cuối cùng. -Ngài Qi\""),
        new("dragon", "Desert", new Vector2Int[] { new(9, 36), new(10, 36) }, 768, "TH_SandDragon", "TH_MayorFridge", "eat",
            "Bộ xương của một con thú khổng lồ, nửa vùi trong cát.",
            "Bạn đặt tinh chất mặt trời vào hốc mắt. Nó tan vào trong bóng tối.",
            "\"Ngươi sắp đến đích rồi. Hãy xem đống gỗ bên cạnh nhà ngươi. -Ngài Qi\""),
        new("lumber", "Farm", new Vector2Int[] { new(67, 15) }, -1, "TH_LumberPile", "TH_SandDragon")
    };

    private static GameLocation boardMap;
    private static bool busy;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        LocationManager.ArrivedBehindFade -= OnArrived;
        LocationManager.ArrivedBehindFade += OnArrived;
        SceneManager.sceneLoaded += (_, _) => { busy = false; boardMap = null; };
    }

    private static string MapOf(GameLocation map) => map.ContentMapName == "BeachNightMarket" ? map.ContentMapName : map.LocationName;

    private static OnlineGameState Online => LocationManager.LocalFarmerComponent<OnlineGameState>();

    /// <summary>Town.playerCheckedBoard: the Help Wanted board was opened once.</summary>
    internal static bool HasCheckedBoard(OnlineGameSnapshot snapshot) => Array.IndexOf(snapshot?.quests?.viewed ?? Array.Empty<string>(), CheckedBoardKey) >= 0;

    internal static void CheckBoard(OnlineGameState online)
    {
        if (online != null && !HasCheckedBoard(online.Snapshot)) online.MarkQuestsViewed(new[] { CheckedBoardKey });
    }

    private static void OnArrived(GameLocation map)
    {
        var online = Online;
        var snapshot = online != null ? online.Snapshot : null;
        if (map == null || snapshot == null) return;
        if (map.LocationName == "Town" && snapshot.orders?.unlocked == true) ShowBoard(map);
        // GoSomewhereQuest: "Meet The Wizard" and "Initiation".
        string ends = map.LocationName switch { "WizardHouse" => "story1", "AdventureGuild" => "story16", _ => null };
        if (ends != null && Array.Exists(snapshot.quests?.story ?? Array.Empty<OnlineStoryQuest>(), quest => quest.key == ends))
            online.ArriveForQuest(map.LocationName);
    }

    /// <summary>The bush on the board's place goes, and its six tiles are laid.</summary>
    private static void ShowBoard(GameLocation map)
    {
        if (boardMap == map) return;
        boardMap = map;
        foreach (var bush in map.GetComponentsInChildren<FarmBush>(true))
        {
            Vector2Int at = NpcPathfinder.WorldToTile(bush.transform.position);
            if (at.y == BoardY && at.x >= BoardX - 1 && at.x <= BoardX + 2) UnityEngine.Object.Destroy(bush.gameObject);
        }
        var board = new MapOverride(map);
        static bool IsTown(UnityEngine.Tilemaps.TileBase tile) =>
            tile is UnityEngine.Tilemaps.Tile { sprite: { } sprite } && sprite.texture.name.EndsWith("_town", StringComparison.Ordinal);
        for (int i = 0; i < 3; i++)
        {
            board.Set("Buildings", BoardX + i, BoardY, BoardTile + i, IsTown);
            board.Set("Front", BoardX + i, BoardY - 1, BoardTopTile + i, IsTown);
        }
        board.Refresh();
    }

    // ── Action button ────────────────────────────────────────────────────────────────────────

    internal static bool TryInteract(Vector2? pointer, CharacterMotor motor, PlayerInventory inventory)
    {
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        var online = inventory != null ? inventory.GetComponent<OnlineGameState>() : null;
        var snapshot = online != null ? online.Snapshot : null;
        if (map == null || motor == null || snapshot == null) return false;
        bool Hit(Vector2Int tile) => NpcShop.HitActionTile(pointer, motor.StandingPosition, motor.Facing, tile.x, tile.y);
        if (map.LocationName == "Town" && snapshot.orders?.unlocked == true &&
            (Hit(new(BoardX, BoardY)) || Hit(new(BoardX + 1, BoardY)) || Hit(new(BoardX + 2, BoardY))))
        {
            ShowBoard(map);
            SpecialOrdersBoardMenu.Open(online);
            return true;
        }
        foreach (var (location, box, tiles) in Boxes)
        {
            if (location != MapOf(map) || !Array.Exists(tiles, Hit) || DropBoxMenu.OrderOf(snapshot, box) == null) continue;
            DropBoxMenu.Open(online, box);
            return true;
        }
        if (map.LocationName == "ManorHouse" && Hit(LostAndFound))
        {
            CheckLostAndFound(online);
            return true;
        }
        foreach (QiPlace place in QiPlaces)
            if (place.Map == map.LocationName && Array.Exists(place.Tiles, Hit)) return VisitQiPlace(place, online, motor, inventory);
        return false;
    }

    private static void CheckLostAndFound(OnlineGameState online)
    {
        string text = online.Snapshot.orders?.unlocked == true
            ? "Hộp đồ thất lạc. Những món đã nộp cho đơn đặt hàng không hoàn thành sẽ được trả lại ở đây."
            : "Hộp đồ thất lạc.";
        if (online.Snapshot.orders?.returned is not { Length: > 0 }) { NpcConversation.ShowNotice(text); return; }
        NpcConversation.ShowChoices(text, new (string, Action)[]
        {
            ("Xem đồ được trả lại", () => DropBoxMenu.Open(online, null)),
            ("Hủy", () => { })
        });
    }

    /// <summary>performAction "TunnelSafe", "RailroadBox", "MayorFridge", "SandDragon" and "LumberPile".</summary>
    private static bool VisitQiPlace(QiPlace place, OnlineGameState online, CharacterMotor motor, PlayerInventory inventory)
    {
        if (busy) return true;
        var milestones = online.Snapshot.milestones;
        bool Seen(string flag) => milestones != null && milestones.HasSeen(flag);
        bool pile = place.Item < 0, done = Seen(place.Flag), ready = !done && (place.Needs.Length == 0 || Seen(place.Needs));
        if (pile && !ready) return false; // nothing to see there
        if (place.Id == "fridge") ready &= Carried(online, place.Item) >= 10;
        else if (!pile) ready &= ItemCatalogInfo.ObjectOf(inventory.SelectedItem?.itemData?.itemId).Index == place.Item;
        if (!ready)
        {
            NpcConversation.ShowNotice(done ? place.Note : place.Before);
            return true;
        }
        busy = true;
        online.TakeQiStep(place.Id, inventory.SelectedIndex, error =>
        {
            busy = false;
            if (error != null) { NpcConversation.ShowNotice(error); return; }
            if (pile)
            {
                // Farmer.addItemByMenuIfNecessaryElseHoldUp(new SpecialItem(2)).
                Sprite card = AtlasSprites.FromTop(StardewUiAtlas.Cursors, 161, 320, 16, 16, new Vector2(0.5f, 0.5f));
                motor.GetComponent<NetworkPlayerController>()?.PresentReward(card, "Bạn nhận được Thẻ câu lạc bộ!");
                return;
            }
            GameAudio.Play(place.Sound);
            if (place.Id == "tunnel") online.StartCoroutine(CreakLater());
            NpcConversation.ShowNotice(place.Given + "#" + place.Note);
        });
        return true;
    }

    private static System.Collections.IEnumerator CreakLater()
    {
        yield return new WaitForSecondsRealtime(0.5f);
        GameAudio.Play("doorCreakReverse");
    }

    private static int Carried(OnlineGameState online, int index)
    {
        int count = 0;
        foreach (var stack in online.Snapshot.inventory ?? Array.Empty<OnlineStack>())
            if (stack != null && ItemCatalogInfo.ObjectOf(stack.itemId).Index == index) count += stack.amount;
        return count;
    }

    // ── Marks ────────────────────────────────────────────────────────────────────────────────

    /// <summary>GameLocation.showDropboxIndicator and the Lost and Found's own: where the small arrow bobs in this map, if anywhere.</summary>
    internal static Vector2Int? MarkedBox(GameLocation location, OnlineGameSnapshot snapshot)
    {
        string map = MapOf(location);
        if (map == "ManorHouse" && snapshot.orders?.returned is { Length: > 0 }) return new Vector2Int(LostAndFound.x, LostAndFound.y - 1);
        foreach (var (place, box, tiles) in Boxes)
            if (place == map && DropBoxMenu.OrderOf(snapshot, box) != null) return tiles[0];
        return null;
    }
}
