using UnityEngine;

/// <summary>The leaves of a windy day (Game1.updateWeather, drawWeather) and the air of the Secret Woods (Woods.cs).</summary>
internal sealed partial class WorldRainView
{
    private WeatherDebrisField wind, woodsLeaves;
    private float debrisTicks, globalWind = -0.25f, windGust;
    private int windKey = -1;
    private Vector3 debrisCamera;
    private GameLocation debrisMap, woodsMap;

    private SpriteRenderer[] baubles = new SpriteRenderer[0];
    private Vector2[] baublePositions;
    private int baubleCount;
    private Transform baublePool;
    private Vector2Int woodsSize;

    private void UpdateDebris(GameLocation location, Camera camera)
    {
        bool seen = location != null && camera != null && camera.orthographic;
        bool woods = seen && location.LocationName == "Woods";
        // Woods.ignoreDebrisWeather.
        bool windy = seen && !woods && clock.CurrentWeather == DailyEvents.FarmWeather.Wind && location.IsOutdoors &&
                     location.LocationName is not ("Desert" or "Mine") && !MineManager.IsMineFloor(location.LocationName);
        if (!windy && wind != null) wind.Shown = false;
        if (!woods) LeaveWoods();

        Vector2 moved = Vector2.zero;
        float height = 0f, width = 0f, viewW = 0f, viewH = 0f;
        if (seen)
        {
            height = 2f * camera.orthographicSize;
            width = height * camera.aspect;
            (viewW, viewH) = (width * OriginalPixelsPerTile, height * OriginalPixelsPerTile);
            Vector3 at = camera.transform.position;
            if (location == debrisMap)
                moved = new Vector2(at.x - debrisCamera.x, debrisCamera.y - at.y) * OriginalPixelsPerTile;
            debrisCamera = at;
        }
        debrisMap = location;

        if (windy)
        {
            // The month's petals, leaves or flakes; the same ones all day.
            int season = clock.SeasonIndex, key = clock.Day * 4 + season;
            wind ??= new WeatherDebrisField(transform, "Weather debris", WeatherMaterial, ScreenEffects.WeatherOrder);
            if (key != windKey && wind.Fill(season == 0 ? 0 : season == 3 ? 3 : 2, random.Next(16, 64), viewW, viewH, false)) windKey = key;
            wind.Shown = true;
            wind.Move(moved, viewW, viewH);
        }
        bool leaves = woods && EnterWoods(location, viewW, viewH);
        if (leaves) woodsLeaves.Move(moved, viewW, viewH);

        bool fading = LocationManager.Instance != null && LocationManager.Instance.IsFading;
        for (debrisTicks += Mathf.Min(Time.unscaledDeltaTime, 0.25f) * 60f; debrisTicks >= 1f; debrisTicks--)
        {
            if (windy)
            {
                Gust();
                wind.Tick(globalWind, clock.SeasonIndex, viewW, viewH, fading);
            }
            if (leaves) woodsLeaves.Tick(globalWind, clock.SeasonIndex, viewW, viewH, fading);
            if (woods) TickBaubles();
            if (globalWind >= -0.5f) continue;
            globalWind = Mathf.Min(-0.5f, globalWind + 0.015f);
            WindSound.SetVolume(-globalWind * 20f);
            if (globalWind == -0.5f) WindSound.Stop();
        }

        if (!windy && !woods) return;
        Vector3 topLeft = camera.transform.position + new Vector3(-width * 0.5f, height * 0.5f, camera.nearClipPlane + 0.5f);
        if (windy) wind.Draw(topLeft);
        if (leaves) woodsLeaves.Draw(topLeft);
        if (woods) DrawBaubles(location);
    }

    private void Gust()
    {
        if (clock.SeasonIndex == 2 && random.NextDouble() < 0.001 && windGust == 0f && globalWind >= -0.5f)
        {
            windGust += random.Next(-10, -1) / 100f;
            WindSound.Play(-globalWind * 20f);
        }
        else if (windGust != 0f)
        {
            windGust = Mathf.Max(-5f, windGust * 1.02f);
            globalWind = windGust - 0.5f;
            if (windGust < -0.2f && random.NextDouble() < 0.007) windGust = 0f;
        }
    }

    // ── The Secret Woods ─────────────────────────────────────────────────────────────────────

    /// <summary>Woods.resetLocalState: 25 to 99 specks of light, and as many leaves except in winter; neither in the rain.</summary>
    private bool EnterWoods(GameLocation map, float viewW, float viewH)
    {
        if (map != woodsMap)
        {
            woodsMap = map;
            baubleCount = 0;
            bool raining = clock.IsRainingToday;
            int count = 25 + new System.Random(clock.Day).Next(0, 75);
            woodsLeaves ??= new WeatherDebrisField(transform, "Woods leaves", WeatherMaterial, ScreenEffects.WeatherOrder + 3);
            bool leaves = !raining && clock.SeasonIndex != 3 &&
                          woodsLeaves.Fill(clock.SeasonIndex == 2 ? 2 : 1, count, viewW, viewH, true);
            woodsLeaves.Shown = leaves;
            if (!raining) MakeBaubles(map, count);
        }
        // Woods.drawAboveAlwaysFrontLayer: no leaves during an event.
        if (clock.SeasonIndex == 3 || clock.IsRainingToday) return false;
        woodsLeaves.Shown = !clock.IsCutscenePaused;
        return woodsLeaves.Shown;
    }

    private void LeaveWoods()
    {
        if (woodsMap == null && baubleCount == 0) return;
        woodsMap = null;
        baubleCount = 0;
        if (woodsLeaves != null) woodsLeaves.Shown = false;
        if (baublePool != null) baublePool.gameObject.SetActive(false);
    }

    private void MakeBaubles(GameLocation map, int count)
    {
        var back = map.transform.Find("Back");
        woodsSize = back != null && back.TryGetComponent(out UnityEngine.Tilemaps.Tilemap tiles)
            ? new Vector2Int(tiles.cellBounds.xMax, -tiles.cellBounds.yMin + 1) * 64 : new Vector2Int(60, 60) * 64;
        if (baublePool == null)
        {
            baublePool = new GameObject("Woods lights").transform;
            baublePool.SetParent(transform, false);
        }
        baublePool.gameObject.SetActive(true);
        if (baubles.Length < count)
        {
            int had = baubles.Length;
            System.Array.Resize(ref baubles, count);
            for (int i = had; i < count; i++)
            {
                baubles[i] = new GameObject("Light").AddComponent<SpriteRenderer>();
                baubles[i].transform.SetParent(baublePool, false);
                baubles[i].transform.localRotation = Quaternion.Euler(0f, 0f, -i * 22.5f);
                baubles[i].sortingOrder = ScreenEffects.WeatherOrder + 3;
                if (WeatherMaterial != null) baubles[i].sharedMaterial = WeatherMaterial;
            }
        }
        baublePositions = new Vector2[count];
        for (int i = 0; i < baubles.Length; i++)
        {
            baubles[i].enabled = i < count;
            if (i < count) baublePositions[i] = new Vector2(random.Next(woodsSize.x), random.Next(woodsSize.y));
        }
        baubleCount = count;
    }

    private void TickBaubles()
    {
        // TotalGameTime.Milliseconds: only the part under a second.
        float sway = 0.01f * Mathf.Sin(2f * Mathf.PI * (Time.unscaledTime % 1f * 1000f) / 8000f);
        for (int i = 0; i < baubleCount; i++)
        {
            ref Vector2 at = ref baublePositions[i];
            at.x -= Mathf.Clamp(i * 0.01f, 0.4f, 1f) + i * sway;
            at.y += Mathf.Clamp(i * 0.02f, 0.5f, 1.2f);
            if (at.y > woodsSize.y || at.x < 0f) at = new Vector2(random.Next(woodsSize.x), -64f);
        }
    }

    private void DrawBaubles(GameLocation map)
    {
        Vector3 corner = WorldSprite.Corner(map);
        for (int i = 0; i < baubleCount; i++)
        {
            int frame = (int)((Time.unscaledTime * 1000f + i * 25) % 600f) / 150;
            baubles[i].sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors, 346 + frame * 5, 1971, 5, 5, Vector2.up);
            baubles[i].transform.position = corner + new Vector3(baublePositions[i].x, -baublePositions[i].y) / OriginalPixelsPerTile;
        }
    }
}
