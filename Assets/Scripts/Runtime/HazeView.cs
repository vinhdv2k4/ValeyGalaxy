using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The 64x64 clouds that drift over the whole view, over the map but under its darkness: the mines' fog
/// (MineShaft.fogSource: the dark floors' black, the quarry's white, and the coloured fog the bugs come with), and the
/// steam of the sewer and the baths (LooseSprites/steamAnimation).
/// </summary>
internal sealed class HazeView : MonoBehaviour
{
    private const float Cell = 4f; // 64 sheet pixels at 4 on the screen, 64 a tile
    private const int Size = 64;

    private static readonly Dictionary<Color, Sprite> Fogs = new();
    private static Sprite sewerSteam, bathSteam;
    private static HazeView instance;

    /// <summary>MineShaft.isFogUp on the floor the farmer is on: no music plays.</summary>
    internal static bool MineFog { get; private set; }

    private SpriteRenderer sheet;
    private AudioSource buzz;
    private GameLocation map;
    private MineMonsterSpawner floor;
    private Vector2 drift;
    private Color bugFog;
    private float fogAlpha;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        MineFog = false;
        if (instance != null) return;
        var host = new GameObject("Haze");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<HazeView>();
    }

    private void LateUpdate()
    {
        GameLocation location = LocationManager.Instance?.CurrentLocation;
        Camera camera = Camera.main;
        if (location != map) Enter(location);
        Sprite haze = null;
        float alpha = 1f;
        if (location != null && camera != null && camera.orthographic)
        {
            if (location.LocationName == "Sewer")
            {
                haze = sewerSteam != null ? sewerSteam : sewerSteam = Steam(new Color(200f / 255f, 1f, 200f / 255f), 0.75f);
                drift.y += Time.deltaTime * 100f / 64f;
            }
            else if (location.LocationName == "BathHouse_Pool")
            {
                haze = bathSteam != null ? bathSteam : bathSteam = Steam(Color.white, 0.8f);
                drift.y += Time.deltaTime * 100f / 64f;
            }
            else if (MineManager.IsMineFloor(location.LocationName))
            {
                haze = MineHaze(MineManager.CurrentFloor, out alpha);
                drift += new Vector2(30f, -30f) / 64f * Time.deltaTime;
            }
        }
        bool seen = haze != null && alpha > 0f;
        if (sheet == null)
        {
            if (!seen) return;
            MakeSheet();
        }
        if (sheet.enabled != seen) sheet.enabled = seen;
        if (!seen) return;

        drift = new Vector2(Mathf.Repeat(drift.x, Cell), Mathf.Repeat(drift.y, Cell));
        float height = 2f * camera.orthographicSize, width = height * camera.aspect;
        Vector3 eye = camera.transform.position;
        // The clouds hang in the map, so the sheet moves by whole cells only.
        float left = Mathf.Floor((eye.x - width / 2f - drift.x) / Cell) * Cell + drift.x;
        float bottom = Mathf.Floor((eye.y - height / 2f - drift.y) / Cell) * Cell + drift.y;
        var cells = new Vector2(Mathf.Ceil(width / Cell) + 1f, Mathf.Ceil(height / Cell) + 1f) * Cell;
        if (sheet.sprite != haze) sheet.sprite = haze;
        if (sheet.size != cells) sheet.size = cells;
        sheet.color = new Color(1f, 1f, 1f, alpha);
        sheet.transform.position = new Vector3(left, bottom, eye.z + camera.nearClipPlane + 0.5f);
    }

    private void Enter(GameLocation location)
    {
        map = location;
        floor = location != null ? location.GetComponent<MineMonsterSpawner>() : null;
        fogAlpha = 0f;
        drift = Vector2.zero;
        MineFog = false;
        if (buzz != null) buzz.Stop();
    }

    private Sprite MineHaze(int level, out float alpha)
    {
        bool up = floor != null && floor.IsFogActive;
        if (up != MineFog)
        {
            MineFog = up;
            if (up) bugFog = BugFog(level);
            else if (Dark(level)) bugFog = Color.black;
            GameAudio.RefreshLocationMusic();
        }
        if (FarmDayClock.Instance?.IsTimeStopped != true)
            fogAlpha = Mathf.MoveTowards(fogAlpha, up ? 1f : 0f, Time.deltaTime * 0.6f);
        Buzz(up);
        alpha = fogAlpha > 0f ? fogAlpha : 1f;
        if (fogAlpha > 0f) return Fog(bugFog);
        // MineShaft.loadLevel: ambientFog.
        if (level == 77377) return Fog(new Color(1f, 1f, 1f, 0.4f));
        return level < 40 && Dark(level) ? Fog(Color.black) : null;
    }

    private static bool Dark(int level) => level != 77377 && (level < 40 || level >= 80) && level % 40 > 30 ||
        level is >= 110 and < 120 || MineManager.IsDarkSkullFloor(level);

    /// <summary>MineShaft.performTenMinuteUpdate: the colour, with what it is multiplied by as its alpha.</summary>
    private static Color BugFog(int level)
    {
        if (level > 120) return new Color(138f / 255f, 43f / 255f, 226f / 255f, 1f); // BlueViolet
        if (level >= 80) return new Color(1f, 0f, 0f, 0.5f);
        if (level >= 40) return new Color(0f, 0f, 1f, 0.75f);
        return Dark(level) ? new Color(240f / 255f, 230f / 255f, 140f / 255f, 1f) // Khaki
            : new Color(0f, 128f / 255f, 0f, 0.75f);
    }

    /// <summary>MineShaft.bugLevelLoop, as loud as the fog is thick.</summary>
    private void Buzz(bool up)
    {
        if (fogAlpha <= 0f)
        {
            if (buzz != null && buzz.isPlaying) buzz.Stop();
            return;
        }
        if (buzz == null)
        {
            buzz = gameObject.AddComponent<AudioSource>();
            buzz.playOnAwake = false;
            buzz.loop = true;
            buzz.clip = GameAudio.Clip("bugLevelLoop");
        }
        buzz.volume = fogAlpha * GameAudio.SoundVolume;
        if (up && !buzz.isPlaying && buzz.clip != null) buzz.Play();
    }

    private static Sprite Fog(Color color)
    {
        if (!Fogs.TryGetValue(color, out Sprite fog) || fog == null)
            Fogs[color] = fog = Paint(StardewUiAtlas.Cursors, 640, 0, color, color.a);
        return fog;
    }

    private static Sprite Steam(Color color, float strength) =>
        Paint(Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.SceneSheet("steamAnimation"), 0, 0, color, strength);

    /// <summary>
    /// The cloud in this colour. The sheets hold colours already multiplied by their alpha; they are divided out again and
    /// weighed for blending in linear light.
    /// </summary>
    private static Sprite Paint(Texture2D source, int x, int top, Color color, float strength)
    {
        if (source == null) return null;
        var target = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var previous = RenderTexture.active;
        Graphics.Blit(source, target, new Vector2((float)Size / source.width, (float)Size / source.height),
            new Vector2((float)x / source.width, 1f - (float)(top + Size) / source.height));
        RenderTexture.active = target;
        var cloud = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "Haze", filterMode = FilterMode.Point };
        cloud.ReadPixels(new Rect(0f, 0f, Size, Size), 0, 0);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);
        Color[] pixels = cloud.GetPixels();
        for (int i = 0; i < pixels.Length; i++)
        {
            Color pixel = pixels[i];
            float full = Mathf.Max(pixel.a, 0.001f);
            pixels[i] = ScreenEffects.Blend(new Color(Mathf.Clamp01(pixel.r / full) * color.r,
                Mathf.Clamp01(pixel.g / full) * color.g, Mathf.Clamp01(pixel.b / full) * color.b), pixel.a * strength);
        }
        cloud.SetPixels(pixels);
        cloud.Apply(false, true);
        return Sprite.Create(cloud, new Rect(0f, 0f, Size, Size), Vector2.zero, 16f, 0, SpriteMeshType.FullRect);
    }

    private void MakeSheet()
    {
        sheet = new GameObject("Clouds").AddComponent<SpriteRenderer>();
        sheet.transform.SetParent(transform, false);
        sheet.drawMode = SpriteDrawMode.Tiled;
        sheet.sortingOrder = ScreenEffects.WeatherOrder;
        Material lit = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.litWorldMaterial;
        if (lit != null) sheet.sharedMaterial = lit;
    }
}
