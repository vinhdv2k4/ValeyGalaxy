using UnityEngine;

/// <summary>
/// Game1's washes over the whole view, drawn above the world and below the HUD: GameLocation.LightLevel (the lamp put out
/// before 20:00), screenGlowOnce, the blue of the rain and flashAlpha. All of them run at 60 ticks a second.
/// </summary>
internal sealed class ScreenEffects : MonoBehaviour
{
    internal const int WeatherOrder = short.MaxValue - 6;
    private const int DarkOrder = short.MaxValue - 5, GlowOrder = short.MaxValue - 4, RainOrder = short.MaxValue - 1,
        FlashOrder = short.MaxValue;
    private const float Gamma = 2.2f;

    private static ScreenEffects instance;
    private static float flashAlpha, glowAlpha, glowRate, glowMost, ticks;
    private static bool glowing, glowUp, glowHeld;
    private static Color glowColor;

    /// <summary>GameLocation.LightLevel: how black the room is.</summary>
    internal static float LightLevel;
    internal static float GlowAlpha => glowing ? glowAlpha : 0f;
    internal static bool Glowing => glowing;

    private SpriteRenderer dark, glow, rain, flash;
    private Material unlit;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        flashAlpha = glowAlpha = ticks = LightLevel = 0f;
        glowing = glowUp = glowHeld = false;
        var host = new GameObject("Screen Effects");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<ScreenEffects>();
    }

    /// <summary>Game1.flashAlpha: white, 0.1 less every tick.</summary>
    internal static void Flash(float alpha = 1f) => flashAlpha = alpha;

    /// <summary>
    /// Game1.screenGlowOnce: held, up by <paramref name="rate"/> a tick to <paramref name="most"/>; else up 0.03 a tick to
    /// 0.6 and down again by 0.01.
    /// </summary>
    internal static void Glow(Color color, bool hold, float rate = 0.005f, float most = 0.3f)
    {
        (glowColor, glowRate, glowMost, glowHeld) = (color, rate, most, hold);
        glowAlpha = 0f;
        glowUp = glowing = true;
    }

    /// <summary>Game1.screenGlowHold = false: it still goes to 0.6 before it fades.</summary>
    internal static void ReleaseGlow() => glowHeld = false;

    /// <summary>Game1.screenGlow = false.</summary>
    internal static void StopGlow() => glowing = glowHeld = false;

    /// <summary>
    /// The colour that, blended in linear light, looks like <paramref name="color"/> x <paramref name="alpha"/> blended the
    /// way the original does it, on the finished picture.
    /// </summary>
    internal static Color Blend(Color color, float alpha)
    {
        alpha = Mathf.Clamp01(alpha);
        if (alpha <= 0f || alpha >= 1f || QualitySettings.activeColorSpace != ColorSpace.Linear)
            return new Color(color.r, color.g, color.b, alpha);
        const float middle = 0.45f;
        float kept = Mathf.Pow(1f - alpha, Gamma), covered = 1f - kept, under = Mathf.Pow(middle, Gamma) * kept;
        float Channel(float c) => Mathf.Pow(Mathf.Clamp01(
            (Mathf.Pow((1f - alpha) * middle + alpha * c, Gamma) - under) / covered), 1f / Gamma);
        return new Color(Channel(color.r), Channel(color.g), Channel(color.b), covered);
    }

    private void LateUpdate()
    {
        for (ticks += Mathf.Min(Time.unscaledDeltaTime, 0.25f) * 60f; ticks >= 1f; ticks--) Tick();

        Camera camera = Camera.main;
        if (camera == null || !camera.orthographic)
        {
            if (dark != null) dark.enabled = glow.enabled = rain.enabled = flash.enabled = false;
            return;
        }
        if (dark == null) MakeSheets();
        var location = LocationManager.Instance?.CurrentLocation;
        bool wet = location != null && FarmDayClock.Instance != null &&
                   (WorldRainView.CutsceneRain ?? FarmDayClock.Instance.IsRainingToday) && location.IsOutdoors &&
                   location.LocationName is not ("Desert" or "Mine") && !MineManager.IsMineFloor(location.LocationName);
        float height = 2f * camera.orthographicSize + 1f;
        var size = new Vector3(height * camera.aspect + 1f, height, 1f);
        Vector3 at = camera.transform.position + Vector3.forward * (camera.nearClipPlane + 0.5f);
        Cover(dark, Color.black, LightLevel, at, size);
        Cover(glow, glowColor, GlowAlpha, at, size);
        Cover(rain, Color.blue, wet ? 0.2f : 0f, at, size);
        Cover(flash, Color.white, GameOptions.Is(GameOptions.ScreenFlash) ? flashAlpha : 0f, at, size);
    }

    private static void Tick()
    {
        if (flashAlpha > 0f) flashAlpha -= 0.1f;
        if (!glowing) return;
        if (glowHeld) glowAlpha = Mathf.Min(glowAlpha + glowRate, glowMost);
        else if (glowUp)
        {
            glowAlpha = Mathf.Min(glowAlpha + 0.03f, 0.6f);
            if (glowAlpha >= 0.6f) glowUp = false;
        }
        else if ((glowAlpha -= 0.01f) <= 0f) glowing = false;
    }

    private static void Cover(SpriteRenderer sheet, Color color, float alpha, Vector3 at, Vector3 size)
    {
        bool seen = alpha > 0f;
        if (sheet.enabled != seen) sheet.enabled = seen;
        if (!seen) return;
        sheet.color = Blend(color, alpha);
        sheet.transform.position = at;
        sheet.transform.localScale = size;
    }

    private void MakeSheets()
    {
        Material lit = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.litWorldMaterial;
        var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (shader != null) unlit = new Material(shader);
        Texture2D white = Texture2D.whiteTexture;
        Sprite sprite = AtlasSprites.Get(white, new Rect(0f, 0f, white.width, white.height), new Vector2(0.5f, 0.5f), white.width, true);
        SpriteRenderer Sheet(string label, int order, Material material)
        {
            var sheet = new GameObject(label).AddComponent<SpriteRenderer>();
            sheet.transform.SetParent(transform, false);
            sheet.sprite = sprite;
            sheet.sortingOrder = order;
            if (material != null) sheet.sharedMaterial = material;
            sheet.enabled = false;
            return sheet;
        }
        // The dark and the glow are drawn before the lightmap, the rain's blue and the flash after it.
        dark = Sheet("Dark room", DarkOrder, lit);
        glow = Sheet("Glow", GlowOrder, lit);
        rain = Sheet("Rain blue", RainOrder, unlit);
        flash = Sheet("Flash", FlashOrder, unlit);
    }

    private void OnDestroy()
    {
        if (unlit != null) Destroy(unlit);
        if (instance == this) instance = null;
    }
}
