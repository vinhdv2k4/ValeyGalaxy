using System.Collections.Generic;
using DailyEvents;
using UnityEngine;

/// <summary>MapPage: the valley at four pixels to one, the farmers' heads on it and the name of the place under it.</summary>
public sealed partial class GameMenuPagesUI
{
    private const string Hidden = "???", LonelyStone = "Tảng đá cô đơn", FarmPoint = "Farm";

    /// <summary>MapPage.points in the original order (the first under the mouse is named): our maps, the place, and the lines under its name.</summary>
    private static readonly (string Maps, Rect At, string Name, string Lines)[] MapPoints =
    {
        ("Desert Club SandyHouse SkullCave", new Rect(0, 0, 292, 152), "Sa mạc Calico", null),
        (FarmPoint, new Rect(324, 252, 188, 132), null, null),
        ("Backwoods", new Rect(360, 96, 188, 132), "Rừng sau núi", null),
        ("BusStop", new Rect(516, 224, 76, 100), "Trạm xe buýt", null),
        ("WizardHouse WizardHouseBasement", new Rect(196, 352, 36, 76), "Tháp Pháp sư", null),
        ("AnimalShop", new Rect(420, 392, 76, 40), "Trang trại của Marnie", "Mở cửa 9:00 - 16:00 hầu hết các ngày"),
        ("LeahHouse", new Rect(452, 436, 32, 24), "Nhà gỗ của Leah", null),
        ("SamHouse", new Rect(612, 396, 36, 52), "Số 1 Đường Liễu", "Nhà của Jodi, Kent, Sam và Vincent"),
        ("HaleyHouse", new Rect(652, 408, 40, 36), "Số 2 Đường Liễu", "Nhà của Emily và Haley"),
        ("", new Rect(672, 340, 44, 60), "Quảng trường thị trấn", null),
        ("Hospital HarveyRoom", new Rect(680, 304, 16, 32), "Phòng khám của Harvey", "Mở cửa 9:00 - 15:00"),
        ("SeedShop", new Rect(696, 296, 28, 40), "Cửa hàng tạp hóa Pierre", "Nhà của Pierre, Caroline và Abigail\nMở cửa 9:00 - 17:00"),
        ("Blacksmith", new Rect(852, 388, 80, 36), "Lò rèn", "Mở cửa 9:00 - 16:00"),
        ("Saloon", new Rect(716, 352, 28, 40), "Quán rượu Stardrop", "Mở cửa 12:00 - 24:00"),
        ("ManorHouse", new Rect(768, 388, 44, 56), "Dinh thự Thị trưởng", null),
        ("ArchaeologyHouse", new Rect(892, 416, 32, 28), "Thư viện và Bảo tàng", "Mở cửa 8:00 - 18:00"),
        ("ElliottHouse", new Rect(824, 564, 28, 20), "Nhà gỗ của Elliott", null),
        ("Sewer", new Rect(696, 448, 24, 20), "Cống ngầm", null),
        ("", new Rect(724, 424, 40, 32), "Nghĩa trang", null),
        ("Trailer", new Rect(780, 360, 24, 20), "Nhà lưu động", null),
        ("JoshHouse", new Rect(748, 316, 36, 36), "Số 1 Đường Bờ Sông", "Nhà của George, Evelyn và Alex"),
        ("ScienceHouse SebastianRoom", new Rect(732, 148, 48, 32), "Tiệm thợ mộc", "Nhà của Robin, Demetrius, Sebastian và Maru\nMở cửa 9:00 - 17:00"),
        ("Tent", new Rect(784, 128, 12, 16), "Lều", null),
        ("Mine MineLobby", new Rect(880, 96, 16, 24), "Hầm mỏ", null),
        ("AdventureGuild", new Rect(900, 108, 32, 36), "Hội Thám hiểm", "Mở cửa 14:00 - 22:00"),
        ("", new Rect(968, 116, 88, 76), "Mỏ đá", null),
        ("JojaMart", new Rect(872, 280, 52, 52), "JojaMart", "Mở cửa 9:00 - 23:00"),
        ("FishShop", new Rect(844, 608, 36, 40), "Tiệm cá", "Mở cửa 9:00 - 17:00"),
        ("BathHouse_Entry BathHouse_MensLocker BathHouse_WomensLocker BathHouse_Pool", new Rect(576, 60, 48, 36), "Spa", "Mở cửa cả ngày"),
        ("Woods", new Rect(0, 272, 196, 176), "Khu rừng bí mật", null),
        ("", new Rect(260, 572, 20, 20), "Ngôi nhà đổ nát", null),
        ("CommunityCenter", new Rect(692, 204, 44, 36), "Trung tâm Cộng đồng", null),
        ("", new Rect(380, 596, 24, 32), "Ống cống", null),
        ("Railroad WitchWarpCave", new Rect(644, 64, 16, 8), "Đường ray", null),
        ("", new Rect(728, 652, 28, 28), LonelyStone, null)
    };

    private readonly MenuComponent mapClose = MenuComponent.CloseButton(0f, 0f, 0f);
    private readonly Dictionary<Vector2, int> mapHeads = new();

    private bool RailroadOpen => (Snapshot?.gameDay ?? 1) >= DailyEventAssets.Calendar.Find("earthquake").day;

    /// <summary>MapPage's mail flags: the bus, the quarry bridge, the landslide by the guild, the earthquake and the Secret Woods.</summary>
    private bool KnowsPlace(string name) => name switch
    {
        "Sa mạc Calico" => CommunityRewardScenes.RewardArrived("vault"),
        "Mỏ đá" => CommunityRewardScenes.RewardArrived("crafts"),
        "Hội Thám hiểm" => (Snapshot?.gameDay ?? 1) >= 5,
        "Spa" or "Đường ray" => RailroadOpen,
        "Khu rừng bí mật" => PlayerPrefs.GetInt(WoodsPref, 0) != 0,
        _ => true
    };

    private bool HasMail(string flag) => Snapshot?.milestones?.HasReceived(flag) == true;

    /// <summary>The places the farmer's works have changed: Pam's house, the closed JojaMart, the movie theater in either place.</summary>
    private (string Name, string Lines) PlaceNow(string name, string lines) => name switch
    {
        "Nhà lưu động" when HasMail("pamHouseUpgrade") => ("Nhà của Pam", "Nhà của Pam và Penny"),
        "JojaMart" when HasMail("ccMovieTheater") && !HasMail("ccMovieTheaterJoja") => ("Rạp chiếu phim", "Mở cửa 9:00 - 21:00"),
        "JojaMart" when Snapshot?.milestones?.HasSeen("community_opening") == true => ("JojaMart bỏ hoang", null),
        "Trung tâm Cộng đồng" when HasMail("ccMovieTheater") && HasMail("ccMovieTheaterJoja") => ("Rạp chiếu phim", "Mở cửa 9:00 - 21:00"),
        _ => (name, lines)
    };

    private static string WoodsPref => "BeenToWoods." + (StartupSession.Farmer?.name ?? "");

    /// <summary>Woods.resetLocalState: beenToWoods.</summary>
    internal static void NoteArrival(string location)
    {
        if (location != "Woods" || PlayerPrefs.GetInt(WoodsPref, 0) != 0) return;
        PlayerPrefs.SetInt(WoodsPref, 1);
        PlayerPrefs.Save();
    }

    /// <summary>MapPage.getPlayerMapPosition: where a farmer stands on the picture and the name of the place.</summary>
    private Vector2? MapPosition(string location, Vector2Int tile, out string name)
    {
        name = null;
        if (int.TryParse(location, out int floor)) location = MineManager.IsSkullCavern(floor) ? "SkullCave" : "Mine";
        if (location is "Backwoods" or "Tunnel")
        {
            name = "Rừng sau núi";
            return location == "Backwoods" ? new Rect(360, 96, 188, 132).center : new Vector2(436, 188);
        }
        foreach (var point in MapPoints)
        {
            if (point.Maps == FarmPoint || (" " + point.Maps + " ").IndexOf(" " + location + " ", System.StringComparison.Ordinal) < 0) continue;
            name = KnowsPlace(point.Name) ? PlaceNow(point.Name, null).Name : Hidden;
            return new Vector2((int)point.At.center.x, (int)point.At.center.y);
        }
        if (LandSlots.IsLand(location))
        {
            name = LandFields.Name(location);
            return new Vector2(384, 288);
        }
        switch (location)
        {
            case "Farm": case "FarmHouse": case "FarmCave": case "Greenhouse": case "Cellar":
            case "Barn": case "Coop": case "Shed": case "SlimeHutch": case "Cabin":
            case "Barn2": case "Barn3": case "Coop2": case "Coop3": case "Shed2":
                name = FarmTitle(profile == null ? null : profile.FarmName);
                return new Vector2(384, 288);
            case "Beach":
                name = "Bãi biển";
                return new Vector2(808, 564);
            case "Forest":
                name = "Rừng Cindersap";
                return tile.y > 51 ? new Vector2(280, 540) : tile.x < 58 ? new Vector2(252, 416) : new Vector2(436, 428);
            case "Mountain":
                name = "Núi";
                return tile.x < 38 ? new Vector2(740, 144) : tile.x < 96 ? new Vector2(880, 152) : new Vector2(1012, 160);
            case "Town":
                name = "Thị trấn Pelican";
                return tile.x > 84 && tile.y < 68 ? new Vector2(900, 324) : tile.x > 80 && tile.y >= 68 ? new Vector2(880, 432) :
                    tile.y <= 42 ? new Vector2(712, 256) : tile.y < 76 ? new Vector2(700, 352) : new Vector2(728, 436);
        }
        return null;
    }

    private void DrawMap()
    {
        var art = new Vector2((int)(HudCanvas.Width / 2f - 600f), (int)(HudCanvas.Height / 2f - 360f));
        Vector2 menu = MenuCorner - new Vector2(0f, 64f);
        mouse = Event.current.mousePosition;
        mapClose.Bounds = new Rect(menu.x + Width + 128f - 36f, menu.y - 8f, 48f, 48f);
        if (mapClose.Clicked())
        {
            closeMenu?.Invoke();
            return;
        }
        string hover = null;
        foreach (var point in MapPoints)
        {
            if (!new Rect(art + point.At.position, point.At.size).Contains(mouse)) continue;
            string name = point.Name ?? FarmTitle(profile == null ? null : profile.FarmName);
            string lines = point.Maps == "FishShop" && (Snapshot?.gameDay ?? 1) < 2 ? "Đóng cửa" : point.Lines;
            bool known = KnowsPlace(name);
            (name, lines) = PlaceNow(name, lines);
            hover = !known ? Hidden : lines == null ? name : name + "\n" + lines;
            break;
        }
        if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
        {
            Event.current.Use();
            if (hover == LonelyStone) GameAudio.Play("stoneCrack");
            ChangeTab(previousNonMapPage);
            return;
        }
        if (Event.current.type != EventType.Repaint) return;

        StardewUiAtlas.DrawGameMenuFrame(new Rect(art.x - 32f, art.y - 32f, 1264f, 784f));
        StardewUiAtlas.DrawSheet(mapTexture, new Rect(art.x, art.y, 1200f, 720f), new Rect(0, 0, 300, 180));
        int farmType = StartupSession.Farmer?.farmType ?? 0;
        if (farmType is >= 1 and <= 6)
            StardewUiAtlas.DrawSheet(mapTexture, new Rect(art.x, art.y + 172f, 524f, 244f),
                new Rect((farmType - 1) % 2 * 131, 180 + (farmType - 1) / 2 * 61, 131, 61));
        // drawPamHouseUpgrade, drawMovieTheater and drawMovieTheaterJoja.
        if (HasMail("pamHouseUpgrade")) DrawWork(new Rect(780f, 348f, 32f, 32f), new Rect(263, 181, 8, 8));
        if (HasMail("ccMovieTheater")) DrawWork(new Rect(852f, 280f, 116f, 52f), new Rect(271, 181, 29, 13));
        if (HasMail("ccMovieTheaterJoja")) DrawWork(new Rect(684f, 192f, 52f, 52f), new Rect(276, 181, 13, 13));

        void DrawWork(Rect at, Rect source) => StardewUiAtlas.DrawSheet(mapTexture, new Rect(art + at.position, at.size), source);

        mapHeads.Clear();
        string place = LocationManager.Instance?.CurrentLocation?.LocationName ?? "";
        Vector2? here = MapPosition(place, profile?.PlayerMapTile ?? Vector2Int.zero, out string caption);
        DrawMapHead(farmer, here, art);
        // The other farmers known here are those on the same map.
        if (WorldMultiplayerManager.Instance != null)
            foreach (var other in WorldMultiplayerManager.Instance.Remotes.Farmers)
                DrawMapHead(other, MapPosition(place, NpcPathfinder.WorldToTile(other.transform.position), out _), art);

        float y = menu.y + Height + 48f;
        y -= Mathf.Max(0f, y + 80f - HudCanvas.Height);
        SpriteText.DrawScrollCentered(caption, menu.x + Width / 2f, (int)y);
        if (hover != null) GameText.DrawHoverText(hover, GameText.Face.Small, HudCanvas.Width, HudCanvas.Height);
        mapClose.Hover(mouse, ticks, 0.5f);
        mapClose.Draw();
    }

    /// <summary>drawMiniPortraits: farmers in one place stand two in a row, 48 px apart.</summary>
    private void DrawMapHead(PlayerAppearance who, Vector2? at, Vector2 art)
    {
        if (who == null || at == null) return;
        mapHeads.TryGetValue(at.Value, out int before);
        mapHeads[at.Value] = before + 1;
        FarmerPortrait.DrawMini(who, art + at.Value + new Vector2(48 * (before % 2) - 32f, 48 * (before / 2) - 32f), 4f);
    }
}
