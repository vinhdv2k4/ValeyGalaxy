using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// The UI viewport of the original HUD (Game1.uiViewport): every HUD part is laid out in the same pixels
/// as the authored InventoryCanvas (its CanvasScaler: 1920x1080, match 0.5), drawn under the screen fade
/// and hidden during events as Game1.drawHUD is. This host also draws the fade over the HUD and
/// Game1.uiOverlayTempSprites (the energy and health bars' drops, the Stardrop's sparkles), and listens
/// for F4 (Game1.displayHUD).
/// </summary>
internal sealed class HudCanvas : MonoBehaviour
{
    // GUI.depth, front to back as Game1._draw goes: overlay sprites, the fade, messages, the HUD.
    // Menus and everything else drawn with IMGUI stay in front (0 and below).
    internal const int SpritesDepth = 5, FadeDepth = 10, MessageDepth = 15, BuffsDepth = 20, ClockDepth = 21,
        ToolbarDepth = 22, BarsDepth = 23;

    private static readonly Vector2 Reference = new(1920f, 1080f);
    private static HudCanvas instance;
    private static bool hidden;

    /// <summary>The title screen, where the options (the UI scale) are the defaults.</summary>
    internal static bool AtTitle { private get; set; }

    /// <summary>Screen pixels per HUD pixel, as CanvasScaler works it out, times the options' UI scale.</summary>
    internal static float Scale => Mathf.Max(0.01f,
        Mathf.Sqrt(Screen.width / Reference.x * (Screen.height / Reference.y)) * (AtTitle ? 1f : GameOptions.UiScale));
    internal static float Width => Screen.width / Scale;
    internal static float Height => Screen.height / Scale;

    /// <summary>Game1.drawHUD: not while an event runs (Game1.eventUp: cutscenes, festivals), in the museum's menu nor after F4.</summary>
    internal static bool IsShown => !hidden && !IsEventUp && !MuseumMenu.IsOpen && SceneManager.GetActiveScene().name == "GamePlay";

    /// <summary>Game1.eventUp: a cutscene, the opening, a knockout or a festival.</summary>
    internal static bool IsEventUp => WorldMultiplayerManager.IsLocalCutscenePlaying ||
        DailyEventPlayer.Active?.AtFestival == true;

    /// <summary>Starts drawing in HUD pixels at a depth; give the result to <see cref="End"/>.</summary>
    internal static Matrix4x4 Begin(int depth)
    {
        GUI.depth = depth;
        Matrix4x4 previous = GUI.matrix;
        float scale = Scale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        return previous;
    }

    internal static void End(Matrix4x4 previous) => GUI.matrix = previous;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        hidden = false;
        if (instance != null) return;
        var host = new GameObject("HudCanvas");
        instance = host.AddComponent<HudCanvas>();
        DontDestroyOnLoad(host);
    }

    private void Update()
    {
        for (int i = sprites.Count - 1; i >= 0; i--)
            if (!sprites[i].Advance(Time.unscaledDeltaTime)) sprites.RemoveAt(i);

        // Game1.UpdateControlInput: F4 turns the HUD off and on.
        if (Keyboard.current?.f4Key.wasPressedThisFrame != true || IsEventUp || GameUi.IsMenuOrInventoryOpen ||
            SceneManager.GetActiveScene().name != "GamePlay") return;
        hidden = !hidden;
        GameAudio.Play("smallSelect");
        // Strings/StringsFromCSFiles Game1.cs.3666.
        if (hidden) HudToast.Show("Đã ẩn giao diện. Nhấn F4 để hiện lại.");
    }

    // ----- Game1.uiOverlayTempSprites -----

    private readonly List<HudSprite> sprites = new();

    internal static void Add(HudSprite sprite)
    {
        if (instance != null) instance.sprites.Add(sprite);
    }

    /// <summary>
    /// The drop flying off a bar (Cursors 366, 412, 5x6): each is 1 px of the sheet drawn at
    /// <paramref name="scale"/>, falling back with an acceleration of 0.5 a tick.
    /// </summary>
    internal static void Drop(Vector2 at, Vector2 motion, float scale, float alphaFade, Color color, float delayMs) =>
        Add(new HudSprite(StardewUiAtlas.Cursors, new Rect(366, 412, 5, 6), at, scale)
        {
            Motion = motion, Acceleration = new Vector2(0f, 0.5f), AlphaFade = alphaFade, Color = color, DelayMs = delayMs
        });

    private void OnGUI()
    {
        GUI.depth = SpritesDepth;
        if (Event.current.type != EventType.Repaint || sprites.Count == 0) return;
        Matrix4x4 previous = Begin(SpritesDepth);
        foreach (HudSprite sprite in sprites) sprite.Draw(Vector2.zero);
        End(previous);
    }
}

/// <summary>A TemporaryAnimatedSprite drawn on the HUD, moved once every 60th of a second as the original is.</summary>
internal sealed class HudSprite
{
    private readonly Texture2D texture;
    private readonly Rect source;
    private Vector2 position;
    private float scale, alpha = 1f, ageMs, pendingTicks;

    internal Vector2 Motion, Acceleration;
    internal float ScaleChange, AlphaFade, DelayMs;
    /// <summary>Frames run right from the source rectangle; the sprite ends after the last one.</summary>
    internal int Frames = 1;
    internal float FrameMs = float.PositiveInfinity;
    internal Color Color = Color.white;
    internal bool Flipped;

    internal HudSprite(Texture2D texture, Rect source, Vector2 position, float scale)
    {
        this.texture = texture;
        this.source = source;
        this.position = position;
        this.scale = scale;
    }

    /// <summary>TemporaryAnimatedSprite(row, position, color): eight 64 px frames of 100 ms from TileSheets/animations.</summary>
    internal static HudSprite Sparkle(Vector2 position, Color color, float delayMs = 0f) =>
        new(SheetAnimation.Sheet, new Rect(0f, Random.Range(10, 12) * 64f, 64f, 64f), position, 1f)
            { Frames = 8, FrameMs = 100f, Color = color, DelayMs = delayMs };

    /// <summary>False once the sprite is over.</summary>
    internal bool Advance(float seconds)
    {
        if (DelayMs > 0f)
        {
            DelayMs -= seconds * 1000f;
            return true;
        }
        ageMs += seconds * 1000f;
        pendingTicks = Mathf.Min(pendingTicks + seconds * 60f, 30f);
        for (; pendingTicks >= 1f; pendingTicks--)
        {
            alpha -= AlphaFade;
            position += Motion;
            Motion += Acceleration;
            scale += ScaleChange;
        }
        return alpha > 0f && scale > 0f && ageMs < Frames * FrameMs;
    }

    internal void Draw(Vector2 offset)
    {
        if (DelayMs > 0f || texture == null) return;
        int frame = Frames > 1 ? Mathf.Min(Frames - 1, (int)(ageMs / FrameMs)) : 0;
        Color previous = GUI.color;
        GUI.color = new Color(Color.r, Color.g, Color.b, Color.a * Mathf.Clamp01(alpha));
        Rect uv = StardewUiAtlas.ToUv(new Rect(source.x + frame * source.width, source.y, source.width, source.height),
            texture.width, texture.height);
        if (Flipped) uv = new Rect(uv.xMax, uv.y, -uv.width, uv.height);
        GUI.DrawTextureWithTexCoords(
            new Rect(offset.x + position.x, offset.y + position.y, source.width * scale, source.height * scale), texture, uv);
        GUI.color = previous;
    }
}

/// <summary>
/// Game1._draw's fadeToBlack: over the world, the HUD and its messages, under menus and dialogue. A
/// canvas cannot cover IMGUI, so LocationManager's fade picture is drawn here in its colour instead.
/// </summary>
internal sealed class HudFade : MonoBehaviour
{
    internal UnityEngine.UI.Image Source;

    private void OnGUI()
    {
        GUI.depth = HudCanvas.FadeDepth;
        if (Event.current.type != EventType.Repaint || Source == null || !Source.enabled || Source.color.a <= 0f) return;
        Color previous = GUI.color;
        GUI.color = Source.color;
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previous;
    }
}

/// <summary>
/// Game1.globalFadeToBlack and globalFadeToClear at 0.02 a tick, for the menus that change to the farm and back:
/// what <see cref="Through"/> is given happens in the dark. A menu draws nothing and takes no input meanwhile.
/// </summary>
internal static class ScreenFade
{
    private const float Seconds = 1f / 0.02f / 60f;
    private static LocationManager host;
    private static Coroutine running;
    private static bool swapping;

    internal static bool IsActive => host != null && running != null;

    internal static void Through(System.Action swap)
    {
        Stop();
        host = LocationManager.Instance;
        if (host == null) { swap(); return; }
        running = host.StartCoroutine(Run(swap));
    }

    /// <summary>The menu was closed by something else (a night, a warp).</summary>
    internal static void Stop()
    {
        if (!IsActive || swapping) return;
        host.StopCoroutine(running);
        running = null;
        host.SetCutsceneFade(0f);
    }

    private static System.Collections.IEnumerator Run(System.Action swap)
    {
        for (float t = 0f; t < Seconds; t += Time.unscaledDeltaTime)
        {
            host.SetCutsceneFade(t / Seconds);
            yield return null;
        }
        host.SetCutsceneFade(1f);
        yield return null;
        swapping = true;
        try { swap(); }
        finally { swapping = false; }
        for (float t = 0f; t < Seconds; t += Time.unscaledDeltaTime)
        {
            host.SetCutsceneFade(1f - t / Seconds);
            yield return null;
        }
        host.SetCutsceneFade(0f);
        running = null;
    }
}
