using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

/// <summary>
/// Game1's lighting: outdoorLight and ambientLight (UpdateGameClock, GameLocation._updateAmbientLighting,
/// setUpLocationSpecificFlair and each location's own), the lights of the map, the mine and the farmers, and the
/// window glows. Every colour here is the original's: what the lightmap takes OFF the screen (see WorldLightSource).
/// </summary>
[DefaultExecutionOrder(100)]
public sealed partial class WorldLightingController : MonoBehaviour
{
    // Game1.eveningColor, and winter's (setGraphicsForSeason).
    private static readonly Color32 Evening = new(255, 255, 0, 255), WinterEvening = new(245, 225, 170, 255);
    private static readonly Color32 RainAmbient = new(255, 200, 80, 255);
    private static readonly Color32 IndoorNight = new(180, 180, 0, 255);
    private static readonly Color32 IndoorDefault = new(100, 120, 30, 255);
    private static readonly Color32 WoodsAmbient = new(150, 120, 50, 255);
    // Game1.draw: OrangeRed * 0.45 drawn with lightingBlend over an outdoor scene in the rain (its square comes off).
    private static readonly Color RainTint = new(0.45f * 0.45f, 0.45f * 69f / 255f * (0.45f * 69f / 255f), 0f, 0f);
    // The art's brightest colours: the mines' stone is far darker than the valley.
    private const float ValleyBrightest = 0.9f, MineBrightest = 0.6f;
    private const int SconceMask = 4;
    private static readonly int[] DefaultSortingLayer = { 0 };

    private readonly Dictionary<GameLocation, List<MapLightingData.TileSwap>> tileSwaps = new();
    private readonly Dictionary<GameLocation, GameObject> windowGlows = new();
    private readonly List<WorldLightSource> mapLights = new();
    private readonly List<Renderer> renderers = new();
    private List<MapLightingData.TileSwap> activeSwaps;
    private MapLightingData.MapEntry mapLighting;
    private GameObject activeGlows;
    private bool? mapNightApplied, townNightApplied;
    private static WorldLightingController instance;
    private LocationManager manager;
    private GameLocation location;
    private TownLightingData townLighting;
    private FarmDayClock clock;
    private CharacterMotor farmer;
    private PlayerInventory inventory;
    private OnlineGameState farmerState;
    private NetworkCharacterStats farmerStats;
    private Light2D globalLight;
    private Material worldMaterial;
    private int floor, mineDay, worldId, usedMapLights;
    private int? cutsceneOutdoorTime;
    private Color? cutsceneAmbient;
    private bool outdoors, mine, desert, woods, darkArt;
    // Game1.ambientLight indoors is set on arrival and stays until the farmer leaves; null is Color.White (no darkness).
    private Color? indoorAmbient;
    private Color mineColor;
    private int litObjects;
    private float nextMaterialPass;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureController()
    {
        if (instance != null) return;
        var host = new GameObject("World Lighting Controller");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<WorldLightingController>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(this);
            return;
        }
        instance = this;
        worldMaterial = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.litWorldMaterial;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    internal static void SetCutsceneOutdoorTime(int? time)
    {
        if (instance != null) instance.cutsceneOutdoorTime = time;
    }

    /// <summary>Game1.ambientLight set by a scene itself (WitchEvent, a location's own update): the colour taken off the picture.</summary>
    internal static void SetCutsceneAmbient(Color? taken)
    {
        if (instance != null) instance.cutsceneAmbient = taken;
    }

    // Map entry can create pooled lights and read assets. The per-frame part only works with cached
    // objects and value types.
    private void LateUpdate()
    {
        var activeManager = LocationManager.Instance;
        if (!ReferenceEquals(activeManager, manager))
            BindWorld(activeManager);
        if (manager == null) return;

        CharacterMotor activeFarmer = manager.LocalFarmer;
        if (farmer != activeFarmer)
        {
            farmer = activeFarmer;
            inventory = farmer != null ? farmer.GetComponent<PlayerInventory>() : null;
            farmerState = farmer != null ? farmer.GetComponent<OnlineGameState>() : null;
            farmerStats = farmer != null ? farmer.GetComponent<NetworkCharacterStats>() : null;
            ApplyWorldMaterial(farmer);
        }

        GameLocation activeLocation = manager.CurrentLocation;
        int day = clock != null ? clock.Day : 1;
        if (activeLocation != location || (floor > 0 && mineDay != day))
            EnterLocation(activeLocation, day);
        if (globalLight == null || location == null) return;

        // Sprites made since then start with Unity's default, which no light touches.
        if (Time.unscaledTime >= nextMaterialPass && location.transform.hierarchyCount != litObjects)
        {
            nextMaterialPass = Time.unscaledTime + 0.25f;
            litObjects = location.transform.hierarchyCount;
            ApplyWorldMaterial(location, defaultsOnly: true);
        }

        UpdateFarmerLights();
        bool raining = ValleyRain(), dark = IsDarkOut(clock);
        UpdateNightTiles(raining, dark);
        Draw(raining, dark);
    }

    private bool ValleyRain() => WorldRainView.CutsceneRain ?? (clock != null && clock.IsRainingToday);

    /// <summary>Game1._draw's lightmap: the ambient over the whole screen, then the lights.</summary>
    private void Draw(bool raining, bool dark)
    {
        bool wet = raining && outdoors && !desert && location.LocationName != "Summit";
        Color? ambient = Ambient(raining, out float mapLightAlpha);
        float scale = 1f;
        if (farmerStats != null && farmerStats.HasBuff(26))
        {
            // The Darkness debuff: half way to white (0.75 grey from daylight), and the lights a third as strong.
            Color taken = ambient ?? new Color(0.5f, 0.5f, 0.5f);
            ambient = new Color((taken.r + 1f) * 0.5f, (taken.g + 1f) * 0.5f, (taken.b + 1f) * 0.5f);
            scale = 0.33f;
        }
        bool lighting = ambient.HasValue;
        Color kept = Color.white;
        Color rain = lighting && wet ? RainTint : Color.clear;
        float brightest = darkArt ? MineBrightest : ValleyBrightest;
        if (lighting)
        {
            Color taken = ambient.Value;
            kept = new Color(WorldLightSource.Kept(taken.r * taken.r + rain.r, brightest),
                WorldLightSource.Kept(taken.g * taken.g + rain.g, brightest),
                WorldLightSource.Kept(taken.b * taken.b + rain.b, brightest), 1f);
        }
        // The global light's colour reaches the light texture as it is (linear); a sprite light's is converted.
        Color global = QualitySettings.activeColorSpace == ColorSpace.Linear ? kept.linear : kept;
        if (globalLight.intensity != 1f) globalLight.intensity = 1f;
        if (globalLight.color != global) globalLight.color = global;
        WorldLightSource.Refresh(lighting, raining || dark, scale, kept, rain, brightest, mapLightAlpha);
    }

    /// <summary>
    /// The colour the lightmap is filled with, or null when nothing is darkened (Game1.drawLighting false).
    /// </summary>
    private Color? Ambient(bool raining, out float mapLightAlpha)
    {
        mapLightAlpha = 1f;
        if (cutsceneAmbient.HasValue) return cutsceneAmbient.Value;
        if (mine) return mineColor;
        if (!outdoors) return indoorAmbient;
        if (location.LocationName == "Summit") return Color.black;

        int time = cutsceneOutdoorTime ?? clock?.TimeOfDay ?? 600, season = clock?.SeasonIndex ?? 0;
        float interval = 0f;
        if (!cutsceneOutdoorTime.HasValue && clock != null)
        {
            float ticks = clock.DayProgress * 120f;
            interval = ticks - Mathf.Floor(ticks);
        }
        float strength = OutdoorStrength(time, season, interval, raining);
        // Desert.resetLocalState leaves ambientLight white, so rain in the valley only greys it.
        Color colour = raining ? desert ? Color.white : (Color)RainAmbient : season == 3 ? (Color)WinterEvening : (Color)Evening;
        if (woods) return WoodsLight(time, season, interval, strength, raining, colour, out mapLightAlpha);
        if (strength <= 0f) return null;
        return colour * (strength * strength);
    }

    /// <summary>
    /// Game1.UpdateGameClock: outdoorLight = colour * num, num 0.3 growing 0.00225 a clock unit from the season's
    /// dusk, 0.75 growing 0.000625 from truly dark, never over 0.93; 0.3 on a rainy day; 0 in daylight. The colour's
    /// alpha is num too, so the lightmap holds colour * num * num.
    /// </summary>
    internal static float OutdoorStrength(int timeOfDay, int season, float interval, bool raining)
    {
        int startDark = StartingDarkTime(season), trulyDark = startDark + 200;
        float time = timeOfDay - timeOfDay % 100 + (int)(timeOfDay % 100 / 10 * 16.66f) + interval * 16.6f;
        if (timeOfDay >= trulyDark) return Mathf.Min(0.93f, 0.75f + (time - trulyDark) * 0.000625f);
        if (timeOfDay >= startDark) return Mathf.Min(0.93f, 0.3f + (time - startDark) * 0.00225f);
        return raining ? 0.3f : 0f;
    }

    /// <summary>
    /// Woods._updateWoodsLighting: its own (150, 120, 50) all day, turning into the outdoor light between dusk and
    /// moderately dark, while the map's light shafts fade out from there to truly dark. In the rain outdoorLight is
    /// itself made from this ambient, so the two settle on ambient * (1 - t) / (1 - num * t).
    /// </summary>
    private static Color WoodsLight(int time, int season, float interval, float strength, bool raining, Color evening, out float mapLightAlpha)
    {
        int startDark = StartingDarkTime(season);
        int start = Minutes(startDark), moderate = Minutes((startDark + startDark + 200) / 2), dark = Minutes(startDark + 200);
        float now = Minutes(time) + interval * 10f;
        float toOutdoor = Mathf.Clamp01((now - start) / (moderate - start));
        mapLightAlpha = 1f - Mathf.Clamp01((now - moderate) / (dark - moderate));
        Color own = WoodsAmbient;
        if (raining)
        {
            float settled = toOutdoor >= 1f ? 0f : (1f - toOutdoor) / (1f - strength * toOutdoor);
            return own * (settled * settled * strength * strength);
        }
        // Daylight outdoors is Color.White, but the blend has not started then.
        Color outdoor = evening * strength;
        Color blend = Color.Lerp(own, new Color(outdoor.r, outdoor.g, outdoor.b, strength), toOutdoor);
        return blend * blend.a;

        static int Minutes(int clockTime) => clockTime / 100 * 60 + clockTime % 100;
    }

    /// <summary>Game1.ambientLight as GameLocation.resetLocalState leaves it on arriving indoors; null for Color.White.</summary>
    private Color? ArriveIndoors(GameLocation next)
    {
        bool dark = IsDarkOut(clock);
        string name = next.LocationName ?? "";
        int[] own = mapLighting?.ambient;
        Color? ambient = own is { Length: >= 3 } ? (Color)new Color32((byte)own[0], (byte)own[1], (byte)own[2], 255)
            : name != "FarmHouse" ? (Color)IndoorDefault
            : dark ? (Color)IndoorNight : (Color?)null;
        switch (name)
        {
            case "JojaMart" or "SandyHouse" or "Sunroom" or "Submarine":
                ambient = Color.black;
                break;
            case "Hospital":
                ambient = (Color)new Color32(100, 100, 60, 255);
                break;
            case "ManorHouse":
                ambient = (Color)new Color32(150, 120, 50, 255);
                break;
            case "MovieTheater":
                ambient = (Color)new Color32(150, 170, 80, 255);
                break;
            case "Sewer":
                ambient = (Color)new Color32(250, 140, 160, 255);
                break;
            case "MermaidHouse":
                ambient = null;
                break;
            case "Greenhouse" when dark:
            {
                float strength = OutdoorStrength(clock.TimeOfDay, clock.SeasonIndex, 0f, ValleyRain());
                Color evening = clock.SeasonIndex == 3 ? WinterEvening : Evening;
                ambient = (ValleyRain() ? Color.white : evening) * (strength * strength);
                break;
            }
            // FarmCave.resetLocalState, once the fruit bats have moved in.
            case "FarmCave" when LocationManager.LocalFarmerComponent<OnlineGameState>()?.Snapshot?.milestones?.cave == "bats":
                ambient = (Color)new Color32(70, 90, 0, 255);
                break;
            default:
                if (dark && (name.StartsWith("Shed", StringComparison.Ordinal) || next.ContentMapName is "Shed" or "Shed2"))
                    ambient = IndoorNight;
                break;
        }
        // An AmbientLight of pure white means "nothing is dark" (Greenhouse, Shed).
        return ambient is { r: >= 1f, g: >= 1f, b: >= 1f } ? null : ambient;
    }

    private void BindWorld(LocationManager activeManager)
    {
        manager = activeManager;
        location = null;
        townLighting = null;
        farmer = null;
        inventory = null;
        farmerState = null;
        farmerStats = null;
        globalLight = null;
        activeGlows = null;
        tileSwaps.Clear();
        windowGlows.Clear();
        usedMapLights = 0;
        DisableUnusedLights();
        HideFarmerLights();
        if (manager == null) return;

        clock = FarmDayClock.Instance;
        worldId = CurrentWorldId;
        foreach (Light2D light in FindObjectsByType<Light2D>(FindObjectsSortMode.None))
        {
            if (light.gameObject.scene == manager.gameObject.scene &&
                light.lightType == Light2D.LightType.Global && light.blendStyleIndex == 0)
            {
                globalLight = light;
                break;
            }
        }
        if (globalLight == null)
        {
            var host = new GameObject("World Ambient Light");
            host.transform.SetParent(manager.transform, false);
            host.SetActive(false);
            globalLight = host.AddComponent<Light2D>();
            globalLight.targetSortingLayers = DefaultSortingLayer;
            globalLight.lightType = Light2D.LightType.Global;
            host.SetActive(true);
        }
    }

    private void EnterLocation(GameLocation next, int day)
    {
        location = next;
        townLighting = null;
        mapLighting = null;
        activeSwaps = null;
        activeGlows = null;
        mapNightApplied = null;
        townNightApplied = null;
        indoorAmbient = null;
        usedMapLights = 0;
        floor = 0;
        if (next != null)
        {
            ApplyWorldMaterial(next);
            litObjects = next.transform.hierarchyCount;
            string map = next.LocationName;
            if (MineManager.IsMineFloor(map)) int.TryParse(map, out floor);
            mine = floor > 0;
            outdoors = next.IsOutdoors && !mine && map is not "Mine";
            desert = map == "Desert";
            woods = map == "Woods";
            darkArt = mine || map is "Mine" or "SkullCave" or "BugLand" or "Sewer" or "WitchSwamp";
            if (mine) SetupMineLighting(floor, day);
            else
            {
                if (outdoors) SetupTownLighting();
                if (townLighting == null) SetupMapLighting(next);
                if (!outdoors) indoorAmbient = ArriveIndoors(next);
            }
            MapFireplaces.Arrive(next);
        }
        DisableUnusedLights();
        ArriveFarmerLights();
    }

    private void ApplyWorldMaterial(Component root, bool defaultsOnly = false)
    {
        if (root == null || worldMaterial == null) return;
        root.GetComponentsInChildren(true, renderers);
        foreach (Renderer renderer in renderers)
        {
            if (renderer is not (TilemapRenderer or SpriteRenderer)) continue;
            Material material = renderer.sharedMaterial;
            if (material != null && (!defaultsOnly && material.shader.name == "Universal Render Pipeline/2D/Sprite-Unlit-Default" ||
                                     material.shader.name == "Sprites/Default"))
                renderer.sharedMaterial = worldMaterial;
        }
        renderers.Clear();
    }

    /// <summary>Game1.isDarkOut: from the season's truly dark time.</summary>
    internal static bool IsDarkOut(FarmDayClock clock) =>
        clock != null && clock.TimeOfDay >= StartingDarkTime(clock.SeasonIndex) + 200;

    /// <summary>Game1.getStartingToGetDarkTime: 18:00, 17:00 in fall, 16:00 in winter.</summary>
    internal static int StartingDarkTime(int season) => season == 3 ? 1600 : season == 2 ? 1700 : 1800;

    private void SetupMapLighting(GameLocation next)
    {
        string map = next.ContentMapName ?? next.LocationName;
        mapLighting = MapLightingData.For(map);
        if (mapLighting == null) return;
        if (!tileSwaps.TryGetValue(next, out activeSwaps))
            tileSwaps[next] = activeSwaps = MapLightingData.BuildSwaps(next, mapLighting);
        // "Light" and "WindowLight": LightSource(type, the tile's centre, 1) in Color.Black.
        if (mapLighting.lights != null)
            foreach (var light in mapLighting.lights)
                AddMapLight(next.TileCenter(light.x, light.y), light.type, 1f, Color.black, fromMap: true);
        if (mapLighting.windowLights != null)
            foreach (var light in mapLighting.windowLights)
                AddMapLight(next.TileCenter(light.x, light.y), light.type, 1f, Color.black, window: true);
        // addLightGlows: indoors only.
        if (outdoors) return;
        if (!windowGlows.TryGetValue(next, out activeGlows) || activeGlows == null)
            windowGlows[next] = activeGlows = WindowGlow.Build(next, mapLighting, worldMaterial);
    }

    /// <summary>
    /// DayTiles / NightTiles: night's from truly dark, and all day in the rain (SandyHouse keeps the day's). The
    /// window glows (lightGlows) go with the day tiles.
    /// </summary>
    private void UpdateNightTiles(bool raining, bool dark)
    {
        if (townLighting != null)
        {
            if (townNightApplied == (dark || raining)) return;
            townLighting.ApplyTiles(location, dark || raining);
            townNightApplied = dark || raining;
            return;
        }
        if (mapLighting == null) return;
        bool night = dark || raining && !string.Equals(location.ContentMapName, "SandyHouse", StringComparison.OrdinalIgnoreCase);
        if (mapNightApplied == night) return;
        mapNightApplied = night;
        if (activeSwaps != null)
            foreach (var swap in activeSwaps)
                // Pam's house has no lamp where the trailer had one (switchOutNightTiles).
                if (swap.Layer != null && TileSpriteIndex.Get(swap.Layer.GetSprite(swap.Cell)) is var lamp &&
                    (lamp == swap.DayIndex || lamp == swap.NightIndex))
                    swap.Layer.SetTile(swap.Cell, SeasonalMapView.ForLayer(swap.Layer, night ? swap.Night : swap.Day));
        if (activeGlows != null) activeGlows.SetActive(!night);
    }

    private void SetupTownLighting()
    {
        string map = location.ContentMapName ?? location.LocationName;
        if (!map.Equals("Town", StringComparison.OrdinalIgnoreCase)) return;
        townLighting = Resources.Load<TownLightingData>("TownLighting");
        if (townLighting == null) return;
        foreach (TownLightingData.Lamp lamp in townLighting.Lamps)
            AddMapLight(location.TileCenter(lamp.x, lamp.y), SconceMask, 1f, Color.black, fromMap: true);
    }

    private static int StableWorldId(string account, string farm)
    {
        string key = string.IsNullOrEmpty(account) ? farm : account;
        int id = 17;
        if (key != null)
            foreach (char letter in key) id = unchecked(id * 31 + letter);
        return id;
    }

    /// <summary>
    /// MineShaft.chooseLevelType (no Shrine of Challenge): the floor's subtractive lighting colour. (80, 80, 40),
    /// (100, 100, 50) on the lava floors; 30% of floors past 2 brighter (120, 120, 40), of those 30% more
    /// (150, 150, 60); 15% past 5 (not 120) darker by area; dark floors (31-39, 110-119) and floor 100 fixed.
    /// </summary>
    internal static Color32 MineLighting(int level, int day, int worldId)
    {
        var random = new System.Random(unchecked(day * level + 4 * level + worldId / 2));
        bool skull = MineManager.IsSkullCavern(level);
        int area = level == 77377 ? 77377 : skull ? 121 : level >= 80 ? 80 : level >= 40 ? 40 : level is > 10 and < 30 ? 10 : 0;
        Color32 lighting = area == 80 ? new Color32(100, 100, 50, 255) : new Color32(80, 80, 40, 255);
        if (random.NextDouble() < 0.3 && level > 2)
        {
            lighting = new Color32(120, 120, 40, 255);
            if (random.NextDouble() < 0.3) lighting = new Color32(150, 150, 60, 255);
        }
        if (random.NextDouble() < 0.15 && level > 5 && level != 120)
            lighting = area switch
            {
                0 or 10 => new Color32(110, 110, 70, 255),
                40 => new Color32(0, 0, 0, 255),
                80 => new Color32(90, 130, 70, 255),
                _ => lighting
            };
        random.NextDouble(); // the mushroom floor roll
        bool dark = area != 40 && (level % 40 > 30 || level is >= 110 and < 120 || skull && MineManager.IsDarkSkullFloor(level));
        if (dark && level < 120) lighting = area == 80 ? new Color32(70, 100, 100, 255) : new Color32(150, 150, 120, 255);
        if (level == 100) lighting = new Color32(140, 140, 80, 255);
        if (area == 121)
        {
            lighting = new Color32(110, 110, 40, 255);
            if (random.NextDouble() < 0.05)
                lighting = random.NextDouble() < 0.5 ? new Color32(30, 30, 0, 255) : new Color32(150, 150, 50, 255);
        }
        if (area == 77377) lighting = new Color32(80, 80, 30, 255);
        return lighting;
    }

    /// <summary>The world's id as SetupMineLighting seeds it (Game1.uniqueIDForThisGame).</summary>
    internal static int CurrentWorldId => StableWorldId(StartupSession.Api?.UserName, StartupSession.Farmer?.farmName);

    /// <summary>
    /// chooseLevelType's rainbowLights: 3.5% of the lava floors (80-119, not every fifth) are mushroom
    /// floors, rolled after the lighting's rolls.
    /// </summary>
    internal static bool MineRainbowLights(int level, int day, int worldId)
    {
        if (level is < 80 or >= 120 || level % 5 == 0) return false;
        var random = new System.Random(unchecked(day * level + 4 * level + worldId / 2));
        if (random.NextDouble() < 0.3 && level > 2) random.NextDouble();
        random.NextDouble();
        return random.NextDouble() < 0.035;
    }

    /// <summary>
    /// MineShaft.findLadder's sharedLights and lightGlows, loadLevel's lava lights and setElevatorLit. All of them sit
    /// on a tile's top-left corner but the ladder's four.
    /// </summary>
    private void SetupMineLighting(int level, int day)
    {
        mineDay = day;
        var random = new System.Random(unchecked(day * level + 4 * level + worldId / 2));
        mineColor = MineLighting(level, day, worldId);

        var buildings = location.transform.Find("Buildings")?.GetComponent<Tilemap>();
        Transform oldGlows = location.transform.Find("Mine Light Glows");
        if (oldGlows != null) Destroy(oldGlows.gameObject);
        Transform glows = null;
        bool rainbow = MineRainbowLights(level, day, worldId) && MineResourceSpawner.IsMushroomFloorToday(level, day);
        Color lantern = new Color32(0, 50, 100, 255), ladder = new Color32(0, 20, 50, 255);
        if (buildings != null)
        {
            foreach (Vector3Int cell in buildings.cellBounds.allPositionsWithin)
            {
                int tile = TileSpriteIndex.Get(buildings.GetSprite(cell));
                if (tile < 0) continue;
                Vector3 corner = buildings.CellToWorld(cell) + Vector3.up;
                if (tile is 80 or 48 && level % 5 == 0 && !MineManager.IsSkullCavern(level))
                    // setElevatorLit: the lamp over the lift.
                    AddMapLight(corner, SconceMask, 2f, Color.black);
                else if (tile is 48 or 65 or 66 or 81 or 82 or 97 or 113)
                {
                    AddMapLight(corner, SconceMask, 2.5f, lantern);
                    // MineShaft.lightGlows: the lantern (66) at (0, 64) and the lamps 97 / 113 at (32, 32).
                    if (tile is not (66 or 97 or 113)) continue;
                    if (glows == null)
                    {
                        glows = new GameObject("Mine Light Glows").transform;
                        glows.SetParent(location.transform, false);
                    }
                    Vector2 offset = tile == 66 ? new Vector2(0f, 64f) : new Vector2(32f, 32f);
                    float px = cell.x * 64f + offset.x, py = -cell.y * 64f + offset.y;
                    MineLightGlow.Create(glows, corner + new Vector3(offset.x, -offset.y) / 64f, px, py,
                        MineGlowColor(level, rainbow, px, py));
                }
                else if (tile == 115)
                    for (int i = 0; i < 4; i++)
                        AddMapLight(corner + new Vector3(0.5f, 2f - i), SconceMask, (i + 1) * 0.25f, ladder);
            }
        }

        var water = level is >= 80 and <= 120 ? location.WaterMask : null;
        var back = water != null ? location.transform.Find("Back")?.GetComponent<Tilemap>() : null;
        if (back == null) return;
        Color lava = new Color32(0, 220, 220, 255);
        for (int y = 0; y < water.height; y++)
        for (int x = 0; x < water.width; x++)
        {
            // Rolled by findLadder and, on every 20th floor, by loadLevel again.
            bool lit = water.Contains(x, y) && random.NextDouble() < 0.1;
            if (level % 20 == 0 && water.Contains(x, y) && random.NextDouble() < 0.1) lit = true;
            if (lit) AddMapLight(back.CellToWorld(new Vector3Int(x, -y, 0)) + Vector3.up, SconceMask, 2f, lava);
        }
    }

    /// <summary>
    /// MineShaft.drawLightGlows' tint (premultiplied colour x alpha): PaleGoldenrod x 0.33 (x 0.5 on dark
    /// floors of area 0), White x 0.65 on the frozen floors, Red x 0.33 (Pink x 0.4 dark) on the lava floors,
    /// White x 0.8 in the Skull Cavern; a mushroom floor's glows run red, yellow, cyan, lime by (x + y) / 64.
    /// </summary>
    private static Color MineGlowColor(int level, bool rainbow, float px, float py)
    {
        if (rainbow)
            return ((int)(px / 64f + py / 64f) % 4) switch
            {
                0 => new Color(1f, 0f, 0f, 0.5f),
                1 => new Color(1f, 1f, 0f, 0.5f),
                2 => new Color(0f, 1f, 1f, 0.33f),
                _ => new Color(0f, 1f, 0f, 0.45f)
            };
        bool skull = MineManager.IsSkullCavern(level);
        bool frost = level is >= 40 and < 80;
        bool dark = !frost && (level % 40 > 30 || level is >= 110 and < 120 || skull && MineManager.IsDarkSkullFloor(level));
        var paleGoldenrod = new Color(238f / 255f, 232f / 255f, 170f / 255f);
        if (skull) return new Color(1f, 1f, 1f, 0.8f);
        if (frost) return new Color(1f, 1f, 1f, 0.65f);
        if (level >= 80) return dark ? new Color(1f, 192f / 255f, 203f / 255f, 0.4f) : new Color(1f, 0f, 0f, 0.33f);
        // getMineArea 0 (floors 1-10, 30-39) brightens on dark floors; area 10 keeps the default.
        bool area0 = level is <= 10 or >= 30;
        return new Color(paleGoldenrod.r, paleGoldenrod.g, paleGoldenrod.b, area0 && dark ? 0.5f : 0.33f);
    }

    internal void AddMapLight(Vector3 position, int type, float radius, Color taken, bool window = false, bool fromMap = false)
    {
        if (usedMapLights == mapLights.Count)
            mapLights.Add(WorldLightSource.Create(transform, "Map Light", type, radius, taken, Vector3.zero));
        mapLights[usedMapLights++].Configure(type, radius, taken, position, window, fromMap);
    }

    private void DisableUnusedLights()
    {
        for (int i = usedMapLights; i < mapLights.Count; i++)
            if (mapLights[i].gameObject.activeSelf) mapLights[i].gameObject.SetActive(false);
    }

    internal static int LightRingId(string itemId) => itemId switch
    {
        "ring_516" or "object_516" => 516,
        "ring_517" or "object_517" => 517,
        "ring_527" or "object_527" => 527,
        "ring_888" or "object_888" => 888,
        _ => 0
    };
}

/// <summary>
/// One of MineShaft.lightGlows: Cursors (88, 1779, 30 x 30) drawn over everything, its scale
/// (8 + 96 sin(((ms + x 777 + y 9746) % 3140) / 1000)) / 50 swelling and shrinking every 3.14 s.
/// </summary>
internal sealed class MineLightGlow : MonoBehaviour
{
    private float pixelX, pixelY;

    internal static void Create(Transform parent, Vector3 position, float px, float py, Color color)
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return;
        var go = new GameObject("Light Glow");
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        var renderer = go.AddComponent<SpriteRenderer>();
        // 30 pixels to one unit, so the scale below is the glow's width in tiles.
        renderer.sprite = AtlasSprites.FromTop(cursors, 88, 1779, 30, 30, new Vector2(0.5f, 0.5f), 30f);
        renderer.color = color;
        renderer.sortingOrder = 30000;
        var glow = go.AddComponent<MineLightGlow>();
        glow.pixelX = px;
        glow.pixelY = py;
        glow.Update();
    }

    private void Update()
    {
        double ms = Time.timeAsDouble * 1000.0;
        float scale = (float)((8.0 + 96.0 * System.Math.Sin((ms + pixelX * 777.0 + pixelY * 9746.0) % 3140.0 / 1000.0)) / 50.0);
        // The batch draws at 4 screen pixels a sheet pixel and 64 a tile: 30 x scale screen pixels wide.
        transform.localScale = Vector3.one * Mathf.Max(0f, scale * 30f / 64f);
    }
}
