using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Energy/Stamina and Health HUD meter controller.
/// Displays at the bottom-right corner of the screen with authentic pixel-art styling.
/// Features:
/// - 4x pixel scaled wooden meter frame with gold 'E' badge.
/// - Dynamic vertical stamina fill bar with smooth Red-Yellow-Green gradient and 3D top edge.
/// - Auto-sync with local player's NetworkCharacterStats.
/// - Shake effect for 1 s when energy is spent at 20 or less (Game1.staminaShakeTimer).
/// - Hover tooltip showing exact "{stamina}/{maxStamina}".
/// - Dynamic Health Bar when player is wounded (< maxHealth) or in combat.
/// </summary>
public sealed class EnergyBarHud : MonoBehaviour
{
    private static EnergyBarHud instance;
    public static EnergyBarHud Instance => instance;

    [Header("Target Stats")]
    [SerializeField] private NetworkCharacterStats characterStats;

    [Header("Visual Tuning")]
    [SerializeField] private bool showHealthWhenDamaged = true;

    private float staminaShakeTimer, hitShakeTimer, lowHealthTick;
    private int lastStamina = -1, lastHealth = -1;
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

        // Game1.pressUseToolButton: using a tool at 20 energy or less shakes the bar for 1000 ms.
        if (lastStamina >= 0 && characterStats.Stamina < lastStamina && characterStats.Stamina <= 20)
        {
            staminaShakeTimer = 1f;
        }
        lastStamina = characterStats.Stamina;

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
            if (health < 20) hitShakeTimer = health <= 10 ? 0.5f : 0.25f;
        }
        if (hitShakeTimer > 0f) hitShakeTimer -= Time.unscaledDeltaTime;
    }

    private void ResolveStats()
    {
        if (characterStats != null) return;
        var localPlayer = FindFirstObjectByType<NetworkPlayerController>();
        characterStats = localPlayer != null
            ? localPlayer.GetComponent<NetworkCharacterStats>()
            : GetComponent<NetworkCharacterStats>();
        if (characterStats != null)
            lastStamina = characterStats.Stamina;
    }

    private void CreateWhiteTexture()
    {
        if (whiteTexture != null) return;
        whiteTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        whiteTexture.SetPixel(0, 0, Color.white);
        whiteTexture.Apply();
    }

    public bool ShouldShowHealthBar()
    {
        if (showHealthWhenDamaged && characterStats != null && characterStats.Health < characterStats.MaxHealth)
            return true;

        string locName = LocationManager.Instance?.CurrentLocation?.LocationName ?? "";
        if (locName.IndexOf("Mine", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            locName.IndexOf("Cave", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            locName.IndexOf("Underground", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            int.TryParse(locName, out _))
        {
            return true;
        }

        if (MineManager.IsInMine)
            return true;

        return false;
    }

    private void OnGUI()
    {
        if (SceneManager.GetActiveScene().name != "GamePlay" ||
            StartupSession.IsOpening || FullInventoryMenuUI.IsOpen) return;

        ResolveStats();
        if (characterStats == null) return;

        CreateWhiteTexture();

        DrawStaminaBar();

        if (ShouldShowHealthBar())
        {
            DrawHealthBar();
        }
    }

    private void DrawStaminaBar()
    {
        const float scale = 4f;
        const float barW = 12f * scale; // 48px
        // Game1.drawHUD: the bar grows 0.625 px per energy point over 270 (Stardrops).
        int extra = (int)((characterStats.MaxStamina - 270) * 0.625f);
        float x = Screen.width - 56f;
        float y = Screen.height - 224f - 16f - extra;

        // Game1.drawHUD: Random.Next(-3, 4) px each way while the timer runs.
        if (staminaShakeTimer > 0f)
        {
            x += Random.Range(-3, 4);
            y += Random.Range(-3, 4);
        }

        DrawMeterFrame(x, y, barW, extra, isHealth: false, Color.white);
        DrawMeterCaps(x, y, barW, scale, extra, isHealth: false, Color.white);

        float stamina = Mathf.Max(0f, characterStats.Stamina);
        float maxStamina = Mathf.Max(1, characterStats.MaxStamina);
        float fillH = (int)(stamina * 0.625f);
        float fillY = y + 48f + (int)((maxStamina - stamina) * 0.625f);
        DrawFill(x, fillY, fillH, stamina / maxStamina);

        // Farmer.exhausted: the tired icon sits on top of the bar.
        if (characterStats.IsExhausted)
            StardewUiAtlas.DrawCursorsSprite(new Rect(x, y - 44f, 48f, 44f), new Rect(191, 406, 12, 11));

        Vector2 mouse = Event.current != null ? Event.current.mousePosition : Vector2.zero;
        if (mouse.x >= x && mouse.y >= y)
            DrawBorderedText($"{(int)stamina}/{characterStats.MaxStamina}", Color.white,
                new Vector2(x - 16f - (ShouldShowHealthBar() ? 64f : 0f), y + 64f));
        // Game1.drawHUD: hovering the tired icon (44 px above the bar) says "Exhausted" (Game1.cs.3747).
        if (characterStats.IsExhausted && mouse.x >= x && mouse.y >= y - 44f)
            DrawBorderedText("Kiệt sức", Color.white,
                new Vector2(x - 16f - (ShouldShowHealthBar() ? 64f : 0f), y + 96f));
    }

    private void DrawHealthBar()
    {
        const float scale = 4f;
        const float barW = 12f * scale; // 48px
        // Game1.drawHUD: the tube is 168 px plus one per health point over 100.
        int extra = characterStats.MaxHealth - 100;
        float x = Screen.width - 56f - 56f + (hitShakeTimer > 0f ? Random.Range(-3, 4) : 0);
        float y = Screen.height - 224f - 16f - extra;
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

        Vector2 mouse = Event.current != null ? Event.current.mousePosition : Vector2.zero;
        if (mouse.x >= x && mouse.y >= y && mouse.x < x + 32f)
            DrawBorderedText($"{Mathf.Max(0, characterStats.Health)}/{characterStats.MaxHealth}", Color.red,
                new Vector2(x - 32f, y + 64f));
    }

    /// <summary>Utility.getRedToGreenLerpColor fill with its 4 px top edge 50 darker.</summary>
    private void DrawFill(float x, float fillY, float fillH, float ratio)
    {
        if (fillH <= 0f) return;
        Color fillColor = GetRedToGreenLerpColor(ratio);
        DrawSolidRect(new Rect(x + 12f, fillY, 24f, fillH), fillColor);
        Color darkLip = new Color(Mathf.Max(0f, fillColor.r - 50f / 255f), Mathf.Max(0f, fillColor.g - 50f / 255f), fillColor.b, 1f);
        DrawSolidRect(new Rect(x + 12f, fillY, 24f, Mathf.Min(4f, fillH)), darkLip);
    }

    private void DrawMeterFrame(float x, float y, float width, int extra, bool isHealth, Color tint)
    {
        Rect midRect = isHealth ? StardewUiAtlas.HealthMidRect : StardewUiAtlas.StaminaMidRect;
        // Tube middle, stretched from 64 px below the top to the bottom cap.
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y + 64f, width, 104f + extra), midRect, tint);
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

    private static GUIStyle borderedStyle;

    /// <summary>Game1.drawWithBorder: the numbers in the dialogue font with a black outline, right-aligned to <paramref name="rightTop"/>.</summary>
    private void DrawBorderedText(string text, Color color, Vector2 rightTop)
    {
        // Built once (GUI.skin is only readable inside OnGUI), not on every GUI event while hovering.
        borderedStyle ??= new GUIStyle(GUI.skin.label)
        {
            fontSize = 26,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.UpperRight
        };
        Rect box = new Rect(rightTop.x - 200f, rightTop.y, 200f, 40f);
        borderedStyle.normal.textColor = Color.black;
        for (int dx = -2; dx <= 2; dx += 2)
            for (int dy = -2; dy <= 2; dy += 2)
                if (dx != 0 || dy != 0) GUI.Label(new Rect(box.x + dx, box.y + dy, box.width, box.height), text, borderedStyle);
        borderedStyle.normal.textColor = color;
        GUI.Label(box, text, borderedStyle);
    }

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
