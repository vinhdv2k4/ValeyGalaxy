using System.Collections;
using UnityEngine;

/// <summary>
/// The small lives of the places, each from its own resetLocalState, performTenMinuteUpdate and UpdateWhenCurrentLocation:
/// smoke from the chimneys and the Wizard's cauldron, the steam of the mended minecarts, Clint's machine, the travelling
/// merchants, and the visitors of dark nights.
/// </summary>
internal sealed class PlaceAmbience : MonoBehaviour
{
    private static readonly RectInt Puff = new(372, 1956, 10, 10);
    private const int Forever = 99999;

    private static PlaceAmbience instance;
    private LocationManager locations;
    private FarmDayClock clock;
    private GameLocation map;
    private OnlineGameState online;
    private string place;
    private float smokeMs, beachTicks;
    private bool lampsLit;
    private WorldSprite camel, shutter;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        var host = new GameObject("Place Ambience");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<PlaceAmbience>();
    }

    private static Texture2D Cursors => StardewUiAtlas.Cursors;
    private static Texture2D Scene(string sheet) => Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.SceneSheet(sheet);

    /// <summary>The sorting order of a layerDepth, given as the map pixel (a ten-thousandth of it).</summary>
    private int Depth(float pixel) => WorldSortOrder.GetOrder(WorldSprite.Corner(map).y - pixel / 64f);

    private void Update()
    {
        var manager = LocationManager.Instance;
        if (manager != locations)
        {
            if (locations != null) locations.LocationChanged -= Arrive;
            locations = manager;
            if (locations != null) locations.LocationChanged += Arrive;
            Arrive();
        }
        if (FarmDayClock.Instance != clock)
        {
            if (clock != null) clock.TimeTick -= TenMinutes;
            clock = FarmDayClock.Instance;
            if (clock != null) clock.TimeTick += TenMinutes;
        }
        if (map == null || clock == null) return;
        float elapsed = Time.deltaTime * 1000f;
        switch (place)
        {
            case "Farm":
                if (Smokes(elapsed) && FarmFireplace.HouseFireLit)
                {
                    smokeMs = 500f;
                    // Two tiles right of the farmhouse's door (64, 15), and by the size of the house.
                    int side = (online?.Snapshot?.houseLevel ?? 0) >= 2 ? 9 : -5;
                    Smoke(new Vector2(66 * 64 + 4 * side, 15 * 64 - 420), Color.gray, 2f, 0.02f);
                }
                break;
            case "WizardHouse":
                if (Smokes(elapsed))
                {
                    smokeMs = 100f;
                    var bubble = Smoke(new Vector2(3 * 64 + Random.Range(-32, 64), 20 * 64 + Random.Range(0, 16)),
                        Color.green, 3f, 0.01f);
                    if (bubble == null) break;
                    bubble.Acceleration.x = -0.002f;
                    bubble.SortingOrder = Depth(1440 - Random.Range(0, 100));
                }
                break;
            case "Forest": Forest(elapsed); break;
            case "Desert":
                if (TraderHere && Smokes(elapsed))
                {
                    smokeMs = 500f;
                    var steam = Smoke(new Vector2(670f, 308f) * 4f, new Color(1f, 222f / 255f, 198f / 255f), 3f, 0.01f);
                    if (steam == null) break;
                    steam.Alpha = 0.05f;
                    steam.AlphaFade = -0.01f;
                    steam.AlphaFadeFade = -0.00008f;
                }
                break;
            case "Beach":
                // Beach.UpdateWhenCurrentLocation: once in a million ticks something shows itself out at sea.
                if (AmbientCritters.CritterWorld.EventRunning()) break;
                for (beachTicks += elapsed * 0.06f; beachTicks >= 1f; beachTicks--)
                    if (Random.value < 0.000001f) StartCoroutine(SeaMonster(map));
                break;
        }
    }

    /// <summary>Desert.checkAction by the camel (34-38, 24).</summary>
    internal static void PetCamel()
    {
        GameAudio.Play("camel");
        instance?.Stall(new RectInt(208, 591, 65, 49), 536f, 340f, 200f, 3);
    }

    private bool Smokes(float elapsed) => (smokeMs -= elapsed) <= 0f;

    private bool TraderHere => ShopPlacesView.DesertTraderHere(clock);

    private void OnDestroy()
    {
        if (locations != null) locations.LocationChanged -= Arrive;
        if (clock != null) clock.TimeTick -= TenMinutes;
    }

    // ── Arriving ─────────────────────────────────────────────────────────────────────────────

    private void Arrive()
    {
        map = locations != null ? locations.CurrentLocation : null;
        place = map != null ? map.LocationName : null;
        smokeMs = beachTicks = 0f;
        lampsLit = false;
        camel = shutter = null;
        StopAllCoroutines();
        if (map == null) return;
        var farmer = locations.LocalFarmer;
        online = farmer != null ? farmer.GetComponent<OnlineGameState>() : FindFirstObjectByType<OnlineGameState>();
        FarmDayClock now = FarmDayClock.Instance;
        // What an earlier visit left hangs on the map, which stays loaded.
        foreach (Transform child in map.transform)
            if (child.name == Name) Destroy(child.gameObject);

        bool dark = WorldLightingController.IsDarkOut(now);
        bool visitors = dark && online != null && online.HasFoundSecret("Capsule_Broken") && Random.value < 0.01f;
        switch (place)
        {
            case "Town":
                Steam(6856f, 5008f);
                if (now == null) break;
                TownFigure(now);
                WinterTracks();
                ClintMachine(now);
                if (!visitors) break;
                Visitor(3f, 59f, false, 3f, 80f, 3840f, 384f, 0f);
                Visitor(58f, 108f, false, 3f, 80f, 3840f, 4800f, 0f);
                Visitor(20f, 92.5f, false, 3f, 80f, 3840f, 1664f, 1000f);
                Visitor(75f, 1f, true, -4f, 60f, 64f, 4352f, 0f);
                break;
            case "BusStop":
                Steam(392f, 144f);
                if (visitors && farmer != null && WorldSprite.FarmerPosition(map, farmer).y / 64f > 16f)
                    Visitor(12f, 6.5f, true, -3f, 80f, 448f, float.NaN, Random.Range(0, 1500));
                break;
            case "Mountain":
                Steam(8072f, 656f);
                break;
            case "Desert":
                Lamps(now);
                break;
        }
    }

    private const string Name = "Ambience";

    private WorldSprite Add(Texture2D sheet, RectInt source, Vector2 position)
    {
        var sprite = WorldSprite.Add(map, sheet, source, position);
        if (sprite != null) sprite.name = Name;
        return sprite;
    }

    private WorldSprite Smoke(Vector2 position, Color color, float scale, float growth)
    {
        var smoke = Add(Cursors, Puff, position);
        if (smoke == null) return null;
        smoke.Tint = color;
        smoke.Alpha = 0.75f;
        smoke.AlphaFade = 0.002f;
        smoke.Motion = new Vector2(0f, -0.5f);
        smoke.Acceleration = new Vector2(0.002f, 0f);
        smoke.FrameMs = Forever;
        smoke.Scale = scale;
        smoke.ScaleChange = growth;
        smoke.RotationChange = Random.Range(-5, 6) * Mathf.PI / 256f;
        return smoke;
    }

    /// <summary>minecartSteam: row 27 of the animations, once the boiler room is mended.</summary>
    private void Steam(float x, float y)
    {
        if (!Minecarts.IsRestored(Minecarts.BoilerRoom)) return;
        var steam = WorldSprite.AddRow(map, 27, new Vector2(x, y));
        if (steam == null) return;
        steam.name = Name;
        steam.Loops = 999999;
        steam.FrameMs = 60f;
        steam.Flipped = true;
        steam.SortingOrder = Depth(y + 64f);
    }

    /// <summary>Town.resetLocalState: after the bear has cleaned the valley up, one dry day in five he sits by the river.</summary>
    private void TownFigure(FarmDayClock now)
    {
        if ((online?.Snapshot?.trashBear ?? 0) < 4 || AmbientCritters.CritterWorld.EventRunning() || now.IsRainingToday ||
            new System.Random(now.Day * 7919 + 777111).NextDouble() >= 0.2) return;
        var figure = Add(Cursors, new RectInt(348, 1916, 12, 20), new Vector2(53 * 64 + 12, 67 * 64 + 8));
        if (figure == null) return;
        figure.FrameMs = 999f;
        figure.Loops = 999999;
    }

    /// <summary>The steps in the snow from where the shadow fled (event 520702) to his bush, until the glass is found.</summary>
    private static readonly Vector2[] Tracks =
    {
        new(14.5f, 52.75f), new(13.5f, 53f), new(15.5f, 53f), new(16f, 52.25f), new(17f, 52f), new(17f, 51f), new(18f, 51f),
        new(18f, 50f), new(21.75f, 39.5f), new(21f, 39f), new(21.75f, 38.25f), new(22.5f, 37.5f), new(21.75f, 36.75f),
        new(23f, 36f), new(22.25f, 35.25f), new(23.5f, 34.6f), new(23.5f, 33.6f), new(24.25f, 32.6f), new(26.75f, 26.75f),
        new(27.5f, 26f), new(30f, 23f), new(31f, 22f), new(30.5f, 21f), new(31f, 20f), new(30f, 19f), new(29f, 18f),
        new(29.1f, 17f), new(30f, 17.7f), new(31.5f, 18.2f), new(30.5f, 16.8f)
    };

    private void WinterTracks()
    {
        var events = online?.Snapshot?.dailyEvents;
        if (events == null || clock == null && FarmDayClock.Instance == null || FarmDayClock.Instance.SeasonIndex != 3 ||
            events.CompletedOn("winter_shadow") <= 0 || events.CompletedOn("magnifying_glass") > 0) return;
        foreach (Vector2 at in Tracks)
        {
            var track = Add(Cursors, new RectInt(247, 407, 6, 6), at * 64f);
            if (track == null) return;
            track.FrameMs = 2000f;
            track.Loops = 10000;
            track.Scale = 3f + Random.value;
            // layerDepth 1E-06: on the ground, under everything that stands.
            track.SortingOrder = WorldSortOrder.LayerBuildings + 1;
        }
    }

    /// <summary>Those who came out of the capsule, running by once in a hundred dark nights.</summary>
    private void Visitor(float x, float y, bool flipped, float speed, float frameMs, float depth, float stop, float delayMs)
    {
        var visitor = Add(Scene("temporary_sprites_1"), new RectInt(448, 546, 16, 25), new Vector2(x, y) * 64f);
        if (visitor == null) return;
        visitor.Flipped = flipped;
        visitor.Motion = new Vector2(speed, 0f);
        visitor.Frames = 4;
        visitor.FrameMs = frameMs;
        visitor.Loops = 200;
        visitor.StopX = stop;
        visitor.DelayMs = delayMs;
        visitor.SortingOrder = Depth(depth);
    }

    // ── Every ten minutes ────────────────────────────────────────────────────────────────────

    private void TenMinutes()
    {
        if (map == null || clock == null || locations == null || locations.CurrentLocation != map) return;
        switch (place)
        {
            case "Town":
                ClintMachine(clock);
                break;
            case "Forest" when ShopPlacesView.TravelingMerchantDay(clock) && Random.value < 0.4f:
                CartSprite(new RectInt(57, 1430, 4, 12), 1792f, 656f, 50f, 10, true, 2);
                if (Random.value < 0.66f) CartSprite(new RectInt(89, 1445, 6, 3), 1764f, 664f, 50f, 3, true, 3);
                break;
            case "Desert":
                if (TraderHere)
                {
                    if (Random.value < 0.33f)
                    {
                        var turns = Stall(new RectInt(40, 614, 20, 26), 663f, 354f, 100f, 4);
                        if (turns != null) { turns.Frames = 6; turns.PingPong = true; }
                    }
                    else Stall(new RectInt(20, 614, 20, 26), 663f, 354f, Random.Range(100, 800), 3);
                    if (camel == null)
                    {
                        camel = Stall(new RectInt(208, 591, 65, 49), 536f, 340f, Random.Range(100, 1200), 3);
                        if (camel != null) camel.DelayMs = Random.Range(0, 1000);
                    }
                }
                Lamps(clock);
                break;
        }
    }

    /// <summary>Town.addClintMachineGraphics: by day the machine behind the smithy shakes, smokes and blows sparks along its pipe.</summary>
    private void ClintMachine(FarmDayClock now)
    {
        if (now.TimeOfDay >= WorldLightingController.StartingDarkTime(now.SeasonIndex)) return;
        float step = now.SecondsPerGameMinute * 10f;
        float left = (step - Mathf.Repeat(now.SecondsIntoDay, step)) * 1000f;
        var machine = Add(Cursors, new RectInt(302, 1946, 15, 16), new Vector2(100 * 64 + 36, 79 * 64 + 24));
        if (machine == null) return;
        machine.FrameMs = left;
        machine.Shake = 1f;
        machine.SortingOrder = Depth(5188f);
        for (int i = 0; i < 10; i++) Puffs(new Vector2(101 * 64 + 16, 78 * 64 + 16), i * (int)(left / 16f));
        RectInt spark = now.SeasonIndex == 2 ? new(304, 256, 5, 18) : new(643, 1305, 5, 18);
        for (int run = 0; run < Random.Range(1, 4); run++)
        {
            for (int i = 0; i < 16; i++)
            {
                var along = Add(Cursors, spark, new Vector2(100 * 64 + (-5 - i * 4) * 4, 78 * 64));
                along.FrameMs = 50f;
                along.Frames = 4;
                along.DelayMs = run * 1500 + 100 * i;
            }
            Puffs(new Vector2(100 * 64 - 280, 78 * 64 - 24), run * 1500 + 1600);
        }
    }

    private void Puffs(Vector2 at, float delayMs)
    {
        var smoke = Smoke(at, Color.gray, 2f, 0.02f);
        if (smoke != null) smoke.DelayMs = delayMs;
    }

    // ── The merchants ────────────────────────────────────────────────────────────────────────

    private void Forest(float elapsed)
    {
        bool cart = ShopPlacesView.TravelingMerchantDay(clock);
        if (clock.TimeOfDay >= 2000)
        {
            // The cart's window is dark once it has closed.
            if (!cart || shutter != null) return;
            shutter = Add(Texture2D.whiteTexture, new RectInt(0, 0, 4, 4), new Vector2(1744f, 640f));
            if (shutter == null) return;
            shutter.Tint = Color.black;
            shutter.Scale = 16f;
            shutter.FrameMs = 999999f;
            shutter.Loops = 999;
            shutter.SortingOrder = CartOrder + 4;
            return;
        }
        if (cart)
        {
            float ticks = elapsed * 0.06f;
            if (Random.value < 0.001f * ticks)
                CartSprite(new RectInt(99, 1423, 13, 19), 1472f, 668f, Random.Range(500, 1500), 1, false, 2);
            if (Random.value < 0.001f * ticks) CartSprite(new RectInt(51, 1444, 5, 5), 1500f, 744f, 500f, 1, false, 2);
            if (Random.value < 0.003f * ticks) CartSprite(new RectInt(89, 1445, 6, 3), 1764f, 664f, 50f, 3, true, 2);
        }
        if (!Smokes(elapsed)) return;
        smokeMs = cart ? 500f : Random.Range(200, 2000);
        // The merchant's stove pipe, or Marnie's chimney on the other days.
        Smoke(cart ? new Vector2(1868f, 524f) : new Vector2(5592f, 608f), Color.gray, 3f, 0.01f);
        if (!cart) return;
        var lid = Add(Cursors, new RectInt(225, 1388, 7, 5), new Vector2(1868f, 536f));
        if (lid == null) return;
        lid.FrameMs = 400f;
        lid.Scale = 4.3f;
        lid.ScaleChange = -0.015f;
    }

    /// <summary>ShopPlacesView's cart lies at pixel 792.</summary>
    private int CartOrder => WorldSortOrder.GetOrder(1f - 792 / 64f);

    private void CartSprite(RectInt source, float x, float y, float ms, int frames, bool pingPong, int over)
    {
        var sprite = Add(Cursors, source, new Vector2(x, y));
        if (sprite == null) return;
        sprite.FrameMs = ms;
        sprite.Frames = frames;
        sprite.PingPong = pingPong;
        sprite.SortingOrder = CartOrder + over;
    }

    /// <summary>A piece over the desert trader's stall (ShopPlacesView: pixel 1596).</summary>
    private WorldSprite Stall(RectInt source, float x, float y, float ms, int over)
    {
        var sprite = Add(Scene("temporary_sprites_1"), source, new Vector2(x, y) * 4f);
        if (sprite == null) return null;
        sprite.FrameMs = ms;
        sprite.SortingOrder = WorldSortOrder.GetOrder(1f - 1596 / 64f) + over;
        return sprite;
    }

    /// <summary>Desert.lightMerchantLamps: three lamps from the middle of dusk (getModeratelyDarkTime).</summary>
    private void Lamps(FarmDayClock now)
    {
        if (lampsLit || now == null || now.TimeOfDay < WorldLightingController.StartingDarkTime(now.SeasonIndex) + 100) return;
        lampsLit = true;
        foreach (Vector2 at in new[] { new Vector2(545f, 309f), new Vector2(644f, 360f), new Vector2(717f, 309f) })
        {
            var lamp = Stall(new RectInt(181, 633, 7, 6), at.x, at.y, Forever, 5);
            if (lamp == null) return;
            lamp.Loops = 9999;
            lamp.LightRadius = 1f;
            lamp.LightColor = Color.black;
        }
    }

    // ── The sea ──────────────────────────────────────────────────────────────────────────────

    /// <summary>SeaMonsterTemporarySprite: it rises where the water reaches the map's end, looks about, and sinks out of the map.</summary>
    private IEnumerator SeaMonster(GameLocation beach)
    {
        Texture2D sheet = Scene("SeaMonster");
        var at = new Vector2Int(Random.Range(15, 47), Random.Range(29, 42));
        BoundsInt bounds = beach.GetComponentInChildren<UnityEngine.Tilemaps.Tilemap>().cellBounds;
        int rows = -bounds.yMin + 1;
        for (int y = at.y; y < rows; y++)
            for (int x = at.x - 1; x <= at.x + 1; x++)
                if (beach.WaterMask == null || !beach.WaterMask.Contains(x, y)) yield break;
        if (sheet == null) yield break;
        GameAudio.Play("pullItemFromWater");
        var body = new GameObject(Name).AddComponent<SpriteRenderer>();
        body.transform.SetParent(beach.transform, false);
        Vector3 corner = WorldSprite.Corner(beach) + new Vector3(at.x, -at.y);
        body.transform.position = corner;
        int loops = Random.Range(0, 7), frame = 0;
        float down = 0f;
        for (float timer = 0f; corner.y - down > WorldSprite.Corner(beach).y - rows; timer += Time.deltaTime)
        {
            if (timer > 0.25f)
            {
                timer = 0f;
                if (++frame >= 4) { frame = 2; loops--; }
            }
            if (loops <= 0) down += Time.deltaTime * 120f / 64f;
            body.sprite = AtlasSprites.FromTop(sheet, frame * 16, 0, 16, 16, new Vector2(0f, 1f));
            body.transform.position = corner + Vector3.down * down;
            body.sortingOrder = WorldSortOrder.GetOrder(corner.y - down - 0.5f);
            yield return null;
        }
        Destroy(body.gameObject);
    }
}
