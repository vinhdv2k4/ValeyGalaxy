using UnityEngine;

/// <summary>
/// Game1.updateWeather and drawWeather: rain, snow and (WorldRainView.Debris.cs) what the wind carries. All of it is drawn
/// before the lightmap, so the night darkens it.
/// </summary>
internal sealed partial class WorldRainView : MonoBehaviour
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
    private Material lit;
    private Material WeatherMaterial => lit != null ? lit : lit = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.litWorldMaterial;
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
            frames[i] = AtlasSprites.FromTop(atlas, i * AtlasCell, 0, AtlasCell, AtlasCell, Vector2.up);

        pool = new GameObject("Rain drops").transform;
        pool.SetParent(transform, false);
        for (int i = 0; i < drops.Length; i++)
        {
            var renderer = new GameObject("Rain drop").AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(pool, false);
            renderer.sortingOrder = ScreenEffects.WeatherOrder;
            if (WeatherMaterial != null) renderer.sharedMaterial = WeatherMaterial;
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
            snowFrames[i] = AtlasSprites.FromTop(cursors, 368 + i * AtlasCell, 192, AtlasCell, AtlasCell, Vector2.up);
        snow = new GameObject("Snow").AddComponent<SpriteRenderer>();
        snow.transform.SetParent(transform, false);
        snow.drawMode = SpriteDrawMode.Tiled;
        snow.tileMode = SpriteTileMode.Continuous;
        snow.sprite = snowFrames[0];
        snow.color = new Color(1f, 1f, 1f, 0.8f);
        snow.sortingOrder = ScreenEffects.WeatherOrder;
        if (WeatherMaterial != null) snow.sharedMaterial = WeatherMaterial;
        return true;
    }

    private Vector2 SamplePosition(float width, float height) =>
        new((float)random.NextDouble() * width, (float)random.NextDouble() * height);

    private static float Wrap(float position, float size) =>
        position < -1f ? size : position > size + 1f ? -1f : position;

    private void OnDestroy()
    {
        WindSound.Stop();
    }
}
