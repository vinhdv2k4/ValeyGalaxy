using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Town.MakeMapModifications: what the farmer's works change about Pelican Town. The Community Center repaired (each Town
/// tile above index 1200 in (47, 11)-(58, 20) moves 12 tiles along the sheet, with the clock's hands over it) or behind
/// Joja's front; JojaMart closed and broken, its door cracked open by lightning; the movie theater in the place of either;
/// Pam's house; the shortcuts. Undone again when the progress is reset (admin testing).
/// </summary>
internal sealed class TownCommunityCenterFacade : MonoBehaviour
{
    private static readonly string[] Layers = { "Back", "Buildings", "Front", "AlwaysFront" };
    // Town: clockCenter (3392, 1056); Cursors hourHandSource, minuteHandSource and clockNub.
    private static readonly Vector2 ClockCenterPixels = new(3392f, 1056f);
    private static readonly string[] RoomIds = { "pantry", "crafts", "fish", "boiler", "vault", "bulletin" };
    // Town.ccFacadePosition / ccFacadePositionBottom and Cursors jojaFacadeTop, jojaFacadeBottom, jojaFacadeWinterOverlay.
    private static readonly Vector2 JojaTopPixels = new(3044f, 940f), JojaBottomPixels = new(3044f, 1140f);
    private static readonly RectInt TheaterInCenter = new(46, 10, 15, 16), TheaterInMart = new(84, 41, 27, 15);
    private static readonly Vector2Int JojaTheaterOffset = new(-43, -31);
    private static readonly Vector2Int[] TheaterLights =
    {
        new(91, 46), new(96, 47), new(100, 47), new(96, 45), new(100, 45), new(97, 43), new(99, 43), new(98, 49), new(92, 49),
        new(94, 49), new(98, 51), new(92, 51), new(94, 51)
    };

    /// <summary>What stands in the town now.</summary>
    [Flags]
    private enum Works { None = 0, Center = 1, Joja = 2, ClosedMart = 4, OpenDoor = 8, Theater = 16, JojaTheater = 32, PamHouse = 64, Shortcuts = 128 }

    private GameLocation location;
    private MapOverride map;
    private Works shown;
    private Transform hourHand, minuteHand;
    private GameObject clock, jojaFacade, theater;
    private SpriteRenderer snow;
    private readonly List<UnityEngine.Rendering.Universal.Light2D> theaterLights = new();
    private float nextCheck;

    internal static void Attach(GameLocation map)
    {
        if (map == null || map.LocationName != "Town" || map.GetComponent<TownCommunityCenterFacade>() != null) return;
        var facade = map.gameObject.AddComponent<TownCommunityCenterFacade>();
        facade.location = map;
        facade.map = new MapOverride(map);
    }

    private void OnEnable() => nextCheck = 0f;

    private void Update()
    {
        if (Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + 0.5f;
            Works now = Current();
            if (now != shown) Show(now);
            if (snow != null) snow.enabled = SeasonalTextures.CurrentSeason == 3;
        }
        if (clock != null) UpdateClock();
        foreach (var light in theaterLights) light.intensity = WorldLightingController.AmbientDarkness;
    }

    private static OnlineGameSnapshot Snapshot => LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot;

    private static Works Current()
    {
        var snapshot = Snapshot;
        var mail = snapshot?.milestones;
        if (mail == null) return Works.None;
        Works works = Works.None;
        bool joja = mail.HasReceived("JojaMember");
        if (joja || IsComplete(snapshot)) works |= Works.Center;
        if (joja) works |= Works.Joja;
        if (mail.HasReceived("ccMovieTheater") && !CommunityRewardScenes.IsHeld(CommunityRewardScenes.Theater))
            works |= mail.HasReceived("ccMovieTheaterJoja") ? Works.JojaTheater : Works.Theater;
        else if (mail.HasSeen("community_opening"))
        {
            works |= Works.ClosedMart;
            if (mail.HasReceived("abandonedJojaMartAccessible") && !CommunityRewardScenes.IsHeld(CommunityRewardScenes.Lightning))
                works |= Works.OpenDoor;
        }
        if (mail.HasReceived("pamHouseUpgrade")) works |= Works.PamHouse;
        if (mail.HasReceived("communityUpgradeShortcuts")) works |= Works.Shortcuts;
        return works;
    }

    /// <summary>All six rooms are restored.</summary>
    internal static bool IsComplete(OnlineGameSnapshot snapshot)
    {
        if (snapshot == null) return false;
        if (snapshot.milestones?.HasSeen("community_opening") == true) return true;
        int done = 0;
        foreach (string id in RoomIds)
        {
            bool restored = false;
            foreach (var room in snapshot.milestones?.rooms ?? Array.Empty<OnlineBundleRoom>())
                if (room != null && room.done && room.id == id) restored = true;
            if (restored) done++;
        }
        if (done == RoomIds.Length) return true;
        done = 0;
        foreach (var room in snapshot.bundles?.areas ?? Array.Empty<OnlineBundleArea>())
            if (room != null && room.complete) done++;
        return done >= RoomIds.Length;
    }

    /// <summary>The changes are made anew on the untouched map, always in the original's order.</summary>
    private void Show(Works works)
    {
        shown = works;
        map.TakeBack();
        foreach (var part in new[] { clock, jojaFacade, theater })
            if (part != null) Destroy(part);
        clock = jojaFacade = theater = null;
        snow = null;
        theaterLights.Clear();

        if (works.HasFlag(Works.Center))
            for (int x = 47; x <= 58; x++)
                for (int y = 11; y <= 20; y++)
                    foreach (string layer in Layers) map.Shift(layer, x, y, 12, 1200, MapOverride.IsTown);
        if (works.HasFlag(Works.JojaTheater)) map.Apply("Town-TheaterCC", TheaterInCenter, TheaterInCenter.position);
        else if (works.HasFlag(Works.Theater)) map.Apply("Town-Theater", TheaterInMart, TheaterInMart.position);
        else if (works.HasFlag(Works.ClosedMart)) CloseMart(works.HasFlag(Works.OpenDoor));
        if (works.HasFlag(Works.PamHouse)) BuildPamHouse();
        if (works.HasFlag(Works.Shortcuts)) OpenShortcuts();
        map.Refresh();

        if (works.HasFlag(Works.Joja) && !works.HasFlag(Works.JojaTheater)) CreateJojaFacade();
        else if (works.HasFlag(Works.Center) && !works.HasFlag(Works.Joja)) CreateClock();
        if ((works & (Works.Theater | Works.JojaTheater)) != 0) LightTheater(works.HasFlag(Works.JojaTheater) ? JojaTheaterOffset : Vector2Int.zero);
    }

    /// <summary>showDestroyedJoja, and crackOpenAbandonedJojaMartDoor.</summary>
    private void CloseMart(bool doorOpen)
    {
        for (int x = 90; x <= 101; x++)
            for (int y = 42; y <= 51; y++)
            {
                if (x <= 96 && y >= 51) continue;
                foreach (string layer in Layers)
                    if (layer != "Front" || y != 50) map.Shift(layer, x, y, 20, 1200, MapOverride.IsTown);
            }
        if (!doorOpen) return;
        map.Set("Buildings", 95, 49, 2000, MapOverride.IsTown);
        map.Set("Buildings", 96, 49, 2001, MapOverride.IsTown);
        map.Set("Buildings", 95, 50, 2032, MapOverride.IsTown);
        map.Set("Buildings", 96, 50, 2033, MapOverride.IsTown);
    }

    /// <summary>showImprovedPamHouse.</summary>
    private void BuildPamHouse()
    {
        for (int x = 69; x < 77; x++)
        {
            for (int y = 66; y < 69; y++)
            {
                map.Shift("Buildings", x, y, 842, -1, MapOverride.IsTown);
                if (map.IndexAt("Buildings", x, y) == 1568) map.Set("Buildings", x, y, 1562, MapOverride.IsTown);
                if (y < 68) map.Shift("Front", x, y, 842, -1, MapOverride.IsTown);
            }
            for (int y = 60; y < 66; y++)
                if (map.IndexAt("AlwaysFront", x, y) < 0) map.Set("AlwaysFront", x, y, 1336 + x - 69 + (y - 60) * 32, MapOverride.IsTown);
        }
        map.Remove("Buildings", 63, 68);
        map.Remove("Buildings", 62, 72);
        map.Remove("Buildings", 74, 71);
    }

    /// <summary>showTownCommunityUpgradeShortcuts. (98, 0)-(99, 1) of our map have another tile of trees above the way.</summary>
    private void OpenShortcuts()
    {
        map.Remove("Buildings", 90, 2);
        map.Remove("Front", 90, 1);
        map.Remove("Buildings", 90, 1);
        map.Remove("Buildings", 90, 0);
        map.Set("Front", 89, 1, 360, MapOverride.IsOutdoors);
        map.Set("Buildings", 89, 2, 385, MapOverride.IsOutdoors);
        map.Set("Buildings", 89, 1, 436, MapOverride.IsOutdoors);
        map.Set("Buildings", 89, 0, 411, MapOverride.IsOutdoors);
        for (int y = 0; y < 4; y++)
        {
            map.Remove("Buildings", 98, y);
            map.Set("Back", 98, y, 588, MapOverride.IsOutdoors);
            map.Set("Buildings", 99, y, y % 2 == 0 ? 391 : 416, MapOverride.IsOutdoors);
            if (y >= 2) continue;
            map.Remove("AlwaysFront", 98, y);
            map.Remove("AlwaysFront", 99, y);
        }
        for (int x = 92; x < 95; x++)
        {
            map.Remove("Buildings", x, 104);
            map.Remove("Buildings", x, 105);
            if (x > 92) map.Remove("Buildings", x, 106);
            map.Remove("Front", x, 103);
        }
    }

    /// <summary>
    /// Town.checkAction at the closed mart: the boards over its door, or the way in once lightning has cracked it; and the
    /// movie theater's doors.
    /// </summary>
    internal static bool TryUse(GameLocation location, LocationWarp door)
    {
        if (location == null || door.targetName is not ("JojaMart" or "CommunityCenter") ||
            !location.TryGetComponent(out TownCommunityCenterFacade facade)) return false;
        bool mart = door.targetName == "JojaMart";
        if (facade.shown.HasFlag(mart ? Works.Theater : Works.JojaTheater))
        {
            NpcConversation.ShowNotice("Rạp chiếu phim chưa có suất chiếu nào.");
            return true;
        }
        if (!mart || !facade.shown.HasFlag(Works.ClosedMart)) return false;
        if (facade.shown.HasFlag(Works.OpenDoor))
        {
            GameAudio.Play("stairsdown");
            LocationManager.Instance.WarpFarmer(AbandonedMartRoom.Map, 9, 13, LocationManager.Instance.LocalFarmer.Facing);
        }
        else NpcConversation.ShowNotice("JojaMart đã đóng cửa vĩnh viễn.");
        return true;
    }

    private void CreateJojaFacade()
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return;
        jojaFacade = new GameObject("Joja warehouse facade");
        jojaFacade.transform.SetParent(transform, false);
        // Top half is drawn above everything (drawAboveAlwaysFrontLayer); the bottom sorts at y 1280 px.
        FacadePart("Top", cursors, new RectInt(424, 1275, 174, 50), JojaTopPixels, WorldSortOrder.LayerAlwaysFront + 30);
        Vector3 bottomEdge = PixelToWorld(new Vector2(0f, 1280f));
        FacadePart("Bottom", cursors, new RectInt(424, 1325, 174, 51), JojaBottomPixels, WorldSortOrder.GetOrder(bottomEdge.y));
        snow = FacadePart("Snow", cursors, new RectInt(66, 1678, 174, 25), JojaTopPixels, WorldSortOrder.LayerAlwaysFront + 31);
        snow.enabled = SeasonalTextures.CurrentSeason == 3;
    }

    private SpriteRenderer FacadePart(string name, Texture2D cursors, RectInt source, Vector2 topLeftPixels, int order)
    {
        var part = new GameObject(name);
        part.transform.SetParent(jojaFacade.transform, false);
        part.transform.position = PixelToWorld(topLeftPixels);
        var renderer = part.AddComponent<SpriteRenderer>();
        renderer.sprite = AtlasSprites.FromTop(cursors, source, Vector2.up);
        renderer.sortingOrder = order;
        return renderer;
    }

    private Vector3 PixelToWorld(Vector2 pixels) =>
        location.TileCenter(0, 0) + new Vector3(pixels.x / 64f - 0.5f, 0.5f - pixels.y / 64f, 0f);

    /// <summary>LightSource(4, the tile's corner, 1).</summary>
    private void LightTheater(Vector2Int offset)
    {
        theater = new GameObject("Movie theater lights");
        theater.transform.SetParent(transform, false);
        foreach (Vector2Int at in TheaterLights)
        {
            var light = WorldLightingController.CreateFurnitureLight(theater.transform, "Theater light", Color.white, MapLightingData.LightRadius(4));
            light.transform.position = PixelToWorld((Vector2)(at + offset) * 64f);
            theaterLights.Add(light);
        }
    }

    private void CreateClock()
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return;
        clock = new GameObject("Community Center clock");
        clock.transform.SetParent(transform, false);
        clock.transform.position = PixelToWorld(ClockCenterPixels);
        // Origins (2.5, 8), (2.5, 12) and (2, 2) in source pixels, measured from the top-left.
        hourHand = Hand("Hour hand", cursors, new RectInt(369, 399, 5, 9), new Vector2(2.5f / 5f, 1f - 8f / 9f), 1);
        minuteHand = Hand("Minute hand", cursors, new RectInt(363, 395, 5, 13), new Vector2(0.5f, 1f - 12f / 13f), 2);
        Hand("Clock nub", cursors, new RectInt(375, 404, 4, 4), new Vector2(0.5f, 0.5f), 3);
        UpdateClock();
    }

    private Transform Hand(string name, Texture2D cursors, RectInt source, Vector2 pivot, int order)
    {
        var hand = new GameObject(name);
        hand.transform.SetParent(clock.transform, false);
        var renderer = hand.AddComponent<SpriteRenderer>();
        renderer.sprite = AtlasSprites.FromTop(cursors, source, pivot);
        renderer.sortingOrder = WorldSortOrder.LayerAlwaysFront + 40 + order;
        return hand.transform;
    }

    private void UpdateClock()
    {
        var clockTime = FarmDayClock.Instance;
        if (clockTime == null) return;
        int time = clockTime.TimeOfDay;
        // Town.drawAboveAlwaysFrontLayer, clockwise on screen; gameTimeInterval / 7000 is the part of the ten minutes gone.
        float part = Mathf.Repeat(clockTime.DayProgress * 120f, 1f);
        float hour = 360f * (time % 1200) / 1200f + part / 23f * Mathf.Rad2Deg;
        float minute = 360f * (time % 1000 % 100 % 60) / 60f + part * 1.02f * Mathf.Rad2Deg;
        hourHand.localRotation = Quaternion.Euler(0f, 0f, -hour);
        minuteHand.localRotation = Quaternion.Euler(0f, 0f, -minute);
    }
}
