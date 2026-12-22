using UnityEngine;

/// <summary>
/// Energy/Stamina and Health HUD meter controller.
/// Displays at the bottom-right corner of the screen with authentic pixel-art styling.
/// Features:
/// - 4x pixel scaled wooden meter frame with gold 'E' badge.
/// - Dynamic vertical stamina fill bar with smooth Red-Yellow-Green gradient and 3D top edge.
/// - Auto-sync with local player's NetworkCharacterStats.
/// - Shake effect for 1 s when a tool is raised at 20 or less (Game1.staminaShakeTimer).
/// - Hover tooltip showing exact "{stamina}/{maxStamina}".
/// - Dynamic Health Bar when player is wounded (< maxHealth) or in combat.
/// </summary>
public sealed class EnergyBarHud : MonoBehaviour
{
    private static EnergyBarHud instance;
    public static EnergyBarHud Instance => instance;

    [Header("Target Stats")]
    [SerializeField] private NetworkCharacterStats characterStats;

    private float staminaShakeTimer, hitShakeTimer, lowHealthTick;
    private int lastHealth = -1;
    private Texture2D whiteTexture;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(this);
            return;
        }
        instance = this;

        CreateWhiteTexture();
        ResolveStats();
    }

    private void Start()
    {
        ResolveStats();
    }

    private void Update()
    {
        if (characterStats == null)
        {
            ResolveStats();
            return;
        }

        if (staminaShakeTimer > 0f)
            staminaShakeTimer -= Time.unscaledDeltaTime;

        // Farmer.takeDamage: hitShakeTimer = 100 ms per point; Game1.UpdateOther: every second under
        // 20 health it shakes 250 ms (500 ms at 10 or less).
        int health = characterStats.Health;
        if (lastHealth >= 0 && health < lastHealth) hitShakeTimer = 0.1f * (lastHealth - health);
        lastHealth = health;
        lowHealthTick += Time.unscaledDeltaTime;
        if (lowHealthTick > 1f)
        {
            lowHealthTick = 0f;
            if (health < 20 && !HudCanvas.IsEventUp)
            {
                hitShakeTimer = health <= 10 ? 0.5f : 0.25f;
                // At 10 or less three drops of blood leave the health bar (not under a fade).
                if (health <= 10 && HudCanvas.IsShown && LocationManager.Instance?.IsWarping != true)
                    for (int i = 0; i < 3; i++)
                        HudCanvas.Drop(new Vector2(Random.Range(0, 32) + HudCanvas.Width - 112f,
                                HudCanvas.Height - 224f - (characterStats.MaxHealth - 100) - 16f + 4f),
                            new Vector2(-1.5f, Random.Range(-1, 2) - 8f), 4f, 0.017f, Color.red, i * 150f);
            }
        }
        if (hitShakeTimer > 0f) hitShakeTimer -= Time.unscaledDeltaTime;
    }

    /// <summary>
    /// Game1.pressUseToolButton: raising any tool but a melee weapon at 20 energy or less shakes the bar for
    /// 1000 ms and four drops of sweat fly off it.
    /// </summary>
    internal static void ToolRaised(NetworkCharacterStats stats)
    {
        if (instance == null || stats == null || stats.ExactStamina > 20f || HudCanvas.IsEventUp) return;
        instance.staminaShakeTimer = 1f;
        if (!HudCanvas.IsShown) return;
        for (int i = 0; i < 4; i++)
            HudCanvas.Drop(new Vector2(Random.Range(0, 32) + HudCanvas.Width - 56f,
                    HudCanvas.Height - 224f - 16f - (int)((stats.MaxStamina - 270) * 0.715f)),
                new Vector2(-2f, -10f), 3f, 0.012f, SkyBlue, i * 30f);
    }

    /// <summary>Farmer.doneEating, a Stardrop: the bar shakes for 12 s while white and lime sparkles rise along it.</summary>
    internal static void StardropEaten(NetworkCharacterStats stats)
    {
        if (instance == null || stats == null) return;
        instance.staminaShakeTimer = 12f;
        if (!HudCanvas.IsShown) return;
        for (int i = 0; i < 40; i++)
            HudCanvas.Add(HudSprite.Sparkle(new Vector2(HudCanvas.Width - 48f - 8f - Random.Range(0, 64),
                    Random.Range(-64, 64) + HudCanvas.Height - 224f - 16f - (int)((stats.MaxStamina - 270) * 0.715f)),
                Random.value < 0.5f ? Color.white : Color.green, 200f * i));
    }

    private static readonly Color SkyBlue = new(135f / 255f, 206f / 255f, 235f / 255f);

    private void ResolveStats()
    {
        if (characterStats != null) return;
        var localPlayer = FindFirstObjectByType<NetworkPlayerController>();
        characterStats = localPlayer != null
            ? localPlayer.GetComponent<NetworkCharacterStats>()
            : GetComponent<NetworkCharacterStats>();
    }

    private void CreateWhiteTexture()
    {
        if (whiteTexture != null) return;
        whiteTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        whiteTexture.SetPixel(0, 0, Color.white);
        whiteTexture.Apply();
    }

    /// <summary>
    /// Game1.drawHUD: in a mine floor (MineShaft, not the lobby "Mine"), the Secret Woods, a slime hutch or
    /// the volcano, and anywhere else while the farmer is hurt.
    /// </summary>
    public bool ShouldShowHealthBar()
    {
        if (characterStats != null && characterStats.Health < characterStats.MaxHealth) return true;
        string location = LocationManager.Instance?.CurrentLocation?.LocationName ?? "";
        return MineManager.IsMineFloor(location) || location == "Woods" ||
            location.StartsWith("SlimeHutch", System.StringComparison.OrdinalIgnoreCase) ||
            location.StartsWith("VolcanoDungeon", System.StringComparison.OrdinalIgnoreCase);
    }

    private void OnGUI()
    {
        GUI.depth = HudCanvas.BarsDepth;
        if (Event.current.type != EventType.Repaint || !HudCanvas.IsShown) return;

        ResolveStats();
        if (characterStats == null) return;

        CreateWhiteTexture();
        Matrix4x4 previous = HudCanvas.Begin(HudCanvas.BarsDepth);
        DrawStaminaBar();
        if (ShouldShowHealthBar()) DrawHealthBar();
        HudCanvas.End(previous);
    }

    private const string Exhausted = "Kiệt sức";

    private void DrawStaminaBar()
    {
        const float scale = 4f;
        const float barW = 12f * scale; // 48px
        // Game1.drawHUD: the bar grows 0.625 px per energy point over 270 (Stardrops).
        int extra = (int)((characterStats.MaxStamina - 270) * 0.625f);
        float x = HudCanvas.Width - 56f;
        float y = HudCanvas.Height - 224f - 16f - extra;

        // Game1.drawHUD: Random.Next(-3, 4) px each way while the timer runs.
        if (staminaShakeTimer > 0f)
        {
            x += Random.Range(-3, 4);
            y += Random.Range(-3, 4);
        }

        DrawMeterFrame(x, y, barW, extra, isHealth: false, Color.white);
        DrawMeterCaps(x, y, barW, scale, extra, isHealth: false, Color.white);

        float stamina = Mathf.Max(0f, characterStats.ExactStamina);
        float maxStamina = Mathf.Max(1, characterStats.MaxStamina);
        float fillH = (int)(stamina * 0.625f);
        float fillY = y + 48f + (int)((maxStamina - (int)stamina) * 0.625f);
        DrawFill(x, fillY, fillH, stamina / maxStamina);

        // Farmer.exhausted: the tired icon sits on top of the bar.
        if (characterStats.IsExhausted)
            StardewUiAtlas.DrawCursorsSprite(new Rect(x, y - 44f, 48f, 44f), new Rect(191, 406, 12, 11));

        Vector2 mouse = Event.current.mousePosition;
        float textX = x - GameText.Measure("999/999", GameText.Face.Dialogue) - 16f - (ShouldShowHealthBar() ? 64f : 0f);
        if (mouse.x >= x && mouse.y >= y)
            DrawNumbers($"{(int)stamina}/{characterStats.MaxStamina}", Color.white, new Vector2(textX, y + 64f));
        // Game1.drawHUD: hovering the tired icon (44 px above the bar) says "Exhausted" (Game1.cs.3747).
        if (characterStats.IsExhausted && mouse.x >= x && mouse.y >= y - 44f)
            DrawNumbers(Exhausted, Color.white, new Vector2(textX + GameText.Measure("999/999", GameText.Face.Dialogue) -
                GameText.Measure(Exhausted, GameText.Face.Dialogue), y + 96f));
    }

    private void DrawHealthBar()
    {
        const float scale = 4f;
        const float barW = 12f * scale; // 48px
        // Game1.drawHUD: the tube is 168 px plus one per health point over 100.
        int extra = characterStats.MaxHealth - 100;
        float x = HudCanvas.Width - 56f - 56f - (hitShakeTimer > 0f ? Random.Range(-3, 4) : 0);
        float y = HudCanvas.Height - 224f - 16f - extra;
        // Below 20 health the frame pulses pink.
        Color frameTint = characterStats.Health < 20
            ? new Color(1f, 0.75f, 0.8f) * (Mathf.Sin(Time.time * 1000f / (Mathf.Max(1, characterStats.Health) * 50f)) / 4f + 0.9f)
            : Color.white;

        DrawMeterFrame(x, y, barW, extra, isHealth: true, frameTint);
        DrawMeterCaps(x, y, barW, scale, extra, isHealth: true, frameTint);

        float maxHealth = Mathf.Max(1, characterStats.MaxHealth);
        float ratio = Mathf.Clamp01(characterStats.Health / maxHealth);
        float tube = 168f + extra;
        float fillH = (int)(ratio * tube);
        DrawFill(x, y + 48f + tube - fillH, fillH, ratio);

        Vector2 mouse = Event.current.mousePosition;
        if (mouse.x >= x && mouse.y >= y && mouse.x < x + 32f)
            DrawNumbers($"{Mathf.Max(0, characterStats.Health)}/{characterStats.MaxHealth}", Color.red,
                new Vector2(x - GameText.Measure("999/999", GameText.Face.Dialogue) - 32f, y + 64f));
    }

    /// <summary>Utility.getRedToGreenLerpColor fill; its 4 px top edge, 50 darker, is there even when the bar is empty.</summary>
    private void DrawFill(float x, float fillY, float fillH, float ratio)
    {
        Color fillColor = GetRedToGreenLerpColor(ratio);
        DrawSolidRect(new Rect(x + 12f, fillY, 24f, fillH), fillColor);
        Color darkLip = new Color(Mathf.Max(0f, fillColor.r - 50f / 255f), Mathf.Max(0f, fillColor.g - 50f / 255f), fillColor.b, 1f);
        DrawSolidRect(new Rect(x + 12f, fillY, 24f, 4f), darkLip);
    }

    private void DrawMeterFrame(float x, float y, float width, int extra, bool isHealth, Color tint)
    {
        Rect midRect = isHealth ? StardewUiAtlas.HealthMidRect : StardewUiAtlas.StaminaMidRect;
        // Tube middle, stretched from 64 px below the top over the start of the bottom cap (8 px less for health).
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y + 64f, width, (isHealth ? 96f : 104f) + extra), midRect, tint);
    }

    private void DrawMeterCaps(float x, float y, float width, float scale, int extra, bool isHealth, Color tint)
    {
        Rect topRect = isHealth ? StardewUiAtlas.HealthTopRect : StardewUiAtlas.StaminaTopRect;
        Rect botRect = isHealth ? StardewUiAtlas.HealthBotRect : StardewUiAtlas.StaminaBotRect;

        // Top Badge (with "E" or Cross)
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y, width, 16f * scale), topRect, tint);
        // Bottom rounded Cap
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y + 160f + extra, width, 16f * scale), botRect, tint);
    }

    private void DrawSolidRect(Rect rect, Color color)
    {
        if (whiteTexture == null) CreateWhiteTexture();
        Color oldColor = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, whiteTexture);
        GUI.color = oldColor;
    }

    // Utility.getRedToGreenLerpColor: red 255 up to half, then falling; green rising to 255 at half.
    private static Color GetRedToGreenLerpColor(float ratio) =>
        new Color(ratio <= 0.5f ? 1f : (1f - ratio) * 2f, Mathf.Min(1f, ratio * 2f), 0f);

    /// <summary>Game1.drawWithBorder with a clear border colour: the numbers in the plain dialogue font.</summary>
    private static void DrawNumbers(string text, Color color, Vector2 at) =>
        GameText.Draw(new Rect(at, new Vector2(400f, 48f)), text, GameText.Face.Dialogue, color, shadow: false);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureHudBootstrap()
    {
        if (FindFirstObjectByType<EnergyBarHud>() == null)
        {
            var hudObj = new GameObject("EnergyBarHud");
            hudObj.AddComponent<EnergyBarHud>();
            DontDestroyOnLoad(hudObj);
        }
    }
}
