using UnityEngine;

/// <summary>Viewport rain rendering.</summary>
internal sealed class WorldRainView : MonoBehaviour
{
    private const int DropCount = 70;
    private const float StepSeconds = 0.07f;
    private const float OriginalPixelsPerTile = 64f;
    private const int AtlasCell = 16;

    private struct Drop
    {
        public Vector2 Position;
        public float Elapsed;
        public int Frame;
        public SpriteRenderer Renderer;
    }

    private readonly Drop[] drops = new Drop[DropCount];
    private readonly Sprite[] frames = new Sprite[4];
    private readonly System.Random random = new();
    private FarmDayClock clock;
    private Transform pool;
    private Material unlit;
    private Camera lastCamera;
    private GameLocation lastMap;
    private Vector3 previousCameraPosition;
    private readonly Sprite[] snowFrames = new Sprite[16];
    private SpriteRenderer snow;

    /// <summary>Game1.isRaining during a night scene; null outside one.</summary>
    internal static bool? CutsceneRain;

    private void Awake() => clock = GetComponent<FarmDayClock>();

    private void LateUpdate()
    {
        var location = LocationManager.Instance?.CurrentLocation;
        var camera = Camera.main;
        UpdateSnow(location, camera);
        UpdateDebris(location, camera);
        if (!(CutsceneRain ?? clock.IsRainingOutdoors(location)) || camera == null || !camera.orthographic)
        {
            if (pool != null) pool.gameObject.SetActive(false);
            lastMap = null;
            return;
        }

        if (pool == null && !CreatePool()) return;
        pool.gameObject.SetActive(true);
        Vector3 cameraPosition = camera.transform.position;
        float height = 2f * camera.orthographicSize;
        float width = height * camera.aspect;
        bool reset = location != lastMap || camera != lastCamera;
        Vector3 cameraMovement = reset ? Vector3.zero : cameraPosition - previousCameraPosition;
        previousCameraPosition = cameraPosition;
        lastCamera = camera;
        lastMap = location;

        float elapsed = Mathf.Min(Time.unscaledDeltaTime, 0.25f);
        Vector3 topLeft = cameraPosition + new Vector3(-width * 0.5f, height * 0.5f,
            camera.nearClipPlane + 0.5f);
        for (int index = 0; index < drops.Length; index++)
        {
            ref Drop drop = ref drops[index];
            if (reset)
            {
                drop.Position = SamplePosition(width, height);
                drop.Frame = random.Next(frames.Length);
                drop.Elapsed = (float)random.NextDouble() * StepSeconds;
            }

            drop.Position.x -= cameraMovement.x;
            drop.Position.y += cameraMovement.y;
            drop.Elapsed += elapsed;
            while (drop.Elapsed >= StepSeconds)
            {
                drop.Elapsed -= StepSeconds;
                if (drop.Frame == 0)
                {
                    int stagger = index * 8 / drops.Length;
                    drop.Position += new Vector2(stagger - 16, 32 - stagger) / OriginalPixelsPerTile;
                    if (random.NextDouble() < 0.1) drop.Frame = 1;
                }
                else if ((drop.Frame = (drop.Frame + 1) % frames.Length) == 0)
                {
                    drop.Position = SamplePosition(width, height);
                }
            }
            drop.Position.x = Wrap(drop.Position.x, width);
            drop.Position.y = Wrap(drop.Position.y, height);
            drop.Renderer.sprite = frames[drop.Frame];
            drop.Renderer.transform.position = topLeft + new Vector3(drop.Position.x, -drop.Position.y);
        }
    }

    private bool CreatePool()
    {
        var atlas = Resources.Load<Texture2D>("Maps/rain");
        if (atlas == null || atlas.width < AtlasCell * frames.Length || atlas.height < AtlasCell)
        {
            enabled = false;
            return false;
        }

        // The imported sheet uses 16px cells, drawn as 64px cells.
        for (int i = 0; i < frames.Length; i++)
            frames[i] = Sprite.Create(atlas, new Rect(i * AtlasCell, atlas.height - AtlasCell, AtlasCell, AtlasCell),
                Vector2.up, AtlasCell, 0, SpriteMeshType.FullRect);

        pool = new GameObject("Rain drops").transform;
        pool.SetParent(transform, false);
        var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (shader != null && unlit == null) unlit = new Material(shader);
        for (int i = 0; i < drops.Length; i++)
        {
            var renderer = new GameObject("Rain drop").AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(pool, false);
            renderer.sortingOrder = short.MaxValue - 1;
            if (unlit != null) renderer.sharedMaterial = unlit;
            drops[i].Renderer = renderer;
        }
        return true;
    }

    // Game1.drawWeather: Cursors (368 + (ms % 1200) / 75 * 16, 192, 16, 16) tiled every 64px,
    // white * 0.8, anchored to the world (snowPos moves against the viewport at speed -1).
    private void UpdateSnow(GameLocation location, Camera camera)
    {
        bool snowing = clock.IsSnowingToday && location != null && location.IsOutdoors &&
                       location.LocationName is not ("Desert" or "Mine") &&
                       !MineManager.IsMineFloor(location.LocationName) &&
                       camera != null && camera.orthographic;
        if (!snowing)
        {
            if (snow != null) snow.gameObject.SetActive(false);
            return;
        }
        if (snow == null && !CreateSnow()) return;
        snow.gameObject.SetActive(true);
        float height = 2f * camera.orthographicSize;
        float width = height * camera.aspect;
        Vector3 c = camera.transform.position;
        float left = Mathf.Floor(c.x - width * 0.5f) - 1f;
        float top = Mathf.Ceil(c.y + height * 0.5f) + 1f;
        snow.size = new Vector2(Mathf.Ceil(width) + 3f, Mathf.Ceil(height) + 3f);
        snow.transform.position = new Vector3(left, top, c.z + camera.nearClipPlane + 0.5f);
        snow.color = new Color(1f, 1f, 1f, 0.8f * GameOptions.SnowTransparency);
        snow.sprite = snowFrames[(int)(Time.unscaledTime * 1000f % 1200f) / 75];
    }

    private bool CreateSnow()
    {
        var cursors = StardewUiAtlas.Cursors;
        if (cursors == null || cursors.width < 624 || cursors.height < 208) return false;
        for (int i = 0; i < snowFrames.Length; i++)
            snowFrames[i] = Sprite.Create(cursors, new Rect(368 + i * AtlasCell, cursors.height - 192 - AtlasCell,
                AtlasCell, AtlasCell), Vector2.up, AtlasCell, 0, SpriteMeshType.FullRect);
        snow = new GameObject("Snow").AddComponent<SpriteRenderer>();
        snow.transform.SetParent(transform, false);
        snow.drawMode = SpriteDrawMode.Tiled;
        snow.tileMode = SpriteTileMode.Continuous;
        snow.sprite = snowFrames[0];
        snow.color = new Color(1f, 1f, 1f, 0.8f);
        snow.sortingOrder = short.MaxValue - 1;
        var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (shader != null) snow.sharedMaterial = unlit != null ? unlit : (unlit = new Material(shader));
        return true;
    }

    // WeatherDebris / Game1.populateDebrisWeatherArray on windy days: 16-63 leaves (spring petals,
    // fall leaves, winter flakes) in viewport pixels, updated per 60 Hz tick, drawn at 3x.
    private sealed class Debris
    {
        public Vector2 Position;
        public float Dx, Dy;
        public int Index, Direction = 1, Timer = 100, IntervalOffset;
        public bool Blowing;
        public SpriteRenderer Renderer;
    }

    private const float DebrisPixelsPerUnit = 64f / 3f;
    private readonly System.Collections.Generic.List<Debris> debris = new();
    private Sprite[] debrisFrames;
    private Transform debrisPool;
    private int debrisKind = -1;
    private float debrisTick, globalWind = -0.25f, windGust;
    private Vector3 debrisCamera;

    private void UpdateDebris(GameLocation location, Camera camera)
    {
        bool windy = clock.CurrentWeather == DailyEvents.FarmWeather.Wind && location != null && location.IsOutdoors &&
                     location.LocationName is not ("Desert" or "Mine") &&
                     !MineManager.IsMineFloor(location.LocationName) && camera != null && camera.orthographic;
        if (!windy)
        {
            if (debrisPool != null) debrisPool.gameObject.SetActive(false);
            debrisKind = -1;
            return;
        }
        float height = 2f * camera.orthographicSize, width = height * camera.aspect;
        float viewW = width * OriginalPixelsPerTile, viewH = height * OriginalPixelsPerTile;
        int season = clock.SeasonIndex;
        int kind = season == 0 ? 0 : season == 3 ? 3 : 2;
        Vector3 cam = camera.transform.position;
        if (kind != debrisKind && !PopulateDebris(kind, viewW, viewH)) return;
        debrisPool.gameObject.SetActive(true);

        Vector3 moved = cam - debrisCamera;
        debrisCamera = cam;
        foreach (var d in debris)
        {
            d.Position.x -= moved.x * OriginalPixelsPerTile;
            d.Position.y += moved.y * OriginalPixelsPerTile;
            if (d.Position.y > viewH + 80f) d.Position.y = -64f;
            else if (d.Position.y < -64f) d.Position.y = viewH;
            if (d.Position.x > viewW + 80f) d.Position.x = -64f;
            else if (d.Position.x < -80f) d.Position.x = viewW;
        }

        debrisTick += Mathf.Min(Time.unscaledDeltaTime, 0.25f);
        while (debrisTick >= 1f / 60f)
        {
            debrisTick -= 1f / 60f;
            if (season == 2 && random.NextDouble() < 0.001 && windGust == 0f && globalWind >= -0.5f)
                windGust += random.Next(-10, -1) / 100f;
            else if (windGust != 0f)
            {
                windGust = Mathf.Max(-5f, windGust * 1.02f);
                globalWind = windGust - 0.5f;
                if (windGust < -0.2f && random.NextDouble() < 0.007) windGust = 0f;
            }
            foreach (var d in debris) StepDebris(d, season, viewW, viewH);
            if (globalWind < -0.5f) globalWind = Mathf.Min(-0.5f, globalWind + 0.015f);
        }

        Vector3 topLeft = cam + new Vector3(-width * 0.5f, height * 0.5f, camera.nearClipPlane + 0.5f);
        foreach (var d in debris)
        {
            if (kind != 3) d.Renderer.sprite = debrisFrames[d.Index];
            d.Renderer.transform.position = topLeft + new Vector3(Mathf.Round(d.Position.x) / OriginalPixelsPerTile,
                -Mathf.Round(d.Position.y) / OriginalPixelsPerTile);
        }
    }

    private void StepDebris(Debris d, int season, float viewW, float viewH)
    {
        d.Position.x += d.Dx + globalWind;
        d.Position.y += d.Dy + 0.5f;
        if (d.Dy < 0f && !d.Blowing) d.Dy += 0.01f;
        if (d.Position.x < -80f)
        {
            d.Position.x = viewW;
            d.Position.y = random.Next(0, Mathf.Max(1, (int)viewH - 64));
        }
        if (d.Position.y > viewH + 16f)
        {
            d.Position.x = random.Next(0, Mathf.Max(1, (int)viewW));
            d.Position.y = -64f;
            d.Dy = random.Next(-15, 10) / 50f;
            d.Dx = random.Next(-10, 0) / 50f;
        }
        else if (d.Position.y < -64f)
        {
            d.Position.y = viewH;
            d.Position.x = random.Next(0, Mathf.Max(1, (int)viewW));
        }
        if (d.Blowing)
        {
            d.Dy -= 0.01f;
            if (random.NextDouble() < 0.006 || d.Dy < -2f) d.Blowing = false;
        }
        else if (season <= 1 && random.NextDouble() < 0.001) d.Blowing = true;

        d.Timer -= 16;
        if (d.Timer > 0) return;
        d.Timer = 100 + d.IntervalOffset;
        d.Index += d.Direction;
        if (d.Direction == 0) d.Direction = d.Index < 9 ? 1 : -1;
        if (d.Index > 10)
        {
            if (random.NextDouble() < 0.82)
            {
                d.Index--;
                d.Direction = 0;
                d.Dx += 0.1f;
                d.Dy -= 0.2f;
            }
            else d.Index = 0;
        }
        else if (d.Index == 4 && d.Direction == -1)
        {
            d.Index++;
            d.Direction = 0;
            d.Dx -= 0.1f;
            d.Dy -= 0.1f;
        }
        if (d.Index == 7 && d.Direction == -1) d.Dy -= 0.2f;
        d.Index = Mathf.Clamp(d.Index, 0, 10);
    }

    private bool PopulateDebris(int kind, float viewW, float viewH)
    {
        var cursors = StardewUiAtlas.Cursors;
        if (cursors == null || cursors.height < 1240 || cursors.width < 528) return false;
        if (debrisPool == null)
        {
            debrisPool = new GameObject("Weather debris").transform;
            debrisPool.SetParent(transform, false);
        }
        foreach (var d in debris) Destroy(d.Renderer.gameObject);
        debris.Clear();
        if (debrisFrames != null) foreach (var f in debrisFrames) if (f != null) Destroy(f);

        Sprite Cut(int x, int y, int w, int h) => Sprite.Create(cursors, new Rect(x, cursors.height - y - h, w, h),
            Vector2.up, DebrisPixelsPerUnit, 0, SpriteMeshType.FullRect);
        int row = kind == 0 ? 1184 : kind == 1 ? 1200 : 1216;
        debrisFrames = new Sprite[kind == 3 ? 5 : 11];
        for (int i = 0; i < debrisFrames.Length; i++)
            debrisFrames[i] = kind == 3 ? Cut(391 + 4 * i, 1236, 4, 4) : Cut(352 + i * 16, row, 16, 16);

        var unlitShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (unlitShader != null && unlit == null) unlit = new Material(unlitShader);
        int count = random.Next(16, 64);
        for (int i = 0; i < count; i++)
        {
            var renderer = new GameObject("Debris").AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(debrisPool, false);
            renderer.sortingOrder = short.MaxValue - 1;
            if (unlit != null) renderer.sharedMaterial = unlit;
            renderer.sprite = debrisFrames[kind == 3 ? random.Next(5) : 0];
            debris.Add(new Debris
            {
                Position = new Vector2(random.Next(0, Mathf.Max(1, (int)viewW)), random.Next(0, Mathf.Max(1, (int)viewH))),
                Dx = random.Next(-10, 0) / 50f,
                Dy = random.Next(10) / 50f,
                IntervalOffset = kind == 3 ? 0 : (random.Next(25) - 12) * 2,
                Renderer = renderer,
            });
        }
        debrisKind = kind;
        debrisCamera = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        return true;
    }

    private Vector2 SamplePosition(float width, float height) =>
        new((float)random.NextDouble() * width, (float)random.NextDouble() * height);

    private static float Wrap(float position, float size) =>
        position < -1f ? size : position > size + 1f ? -1f : position;

    private void OnDestroy()
    {
        foreach (var frame in frames) if (frame != null) Destroy(frame);
        foreach (var frame in snowFrames) if (frame != null) Destroy(frame);
        if (snow != null) Destroy(snow.gameObject);
        if (debrisFrames != null) foreach (var f in debrisFrames) if (f != null) Destroy(f);
        if (debrisPool != null) Destroy(debrisPool.gameObject);
        if (unlit != null) Destroy(unlit);
        if (pool != null) Destroy(pool.gameObject);
    }
}
