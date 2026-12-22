using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Menus/EmoteMenu: the eight favourite emotes in a ring round the farmer. A left click does the one under the mouse, a
/// right click puts another on its place (EmoteSelector). Time goes on meanwhile. Positions are HUD pixels.
/// </summary>
internal sealed class EmoteMenu : MonoBehaviour
{
    private const float Size = 256f, ExpandSeconds = 0.2f, HintSeconds = 0.25f;
    private const int Radius = 24, Places = 8;

    private static EmoteMenu instance;
    private readonly MenuComponent[] buttons = new MenuComponent[Places];
    private readonly MenuTicks clock = new();
    private OnlineGameState online;
    private FarmerEmotes farmer;
    private string[] emotes;
    private float openedAt, hoveredAt;
    private int selected, openedFrame;

    internal static bool IsOpen => instance != null && instance.enabled;
    internal static Texture2D Sheet => FarmerSpriteCatalog.Load()?.emoteMenu;

    /// <summary>EmoteMenu.GetEmoteNonBubbleSpriteRect.</summary>
    internal static Rect SourceOf(int emote) => new(emote % 4 * 16, emote / 4 * 16, 16, 16);

    internal static void Open(OnlineGameState online, FarmerEmotes farmer)
    {
        if (online?.Snapshot?.emoteFavorites is not { Length: Places } favorites || farmer == null) return;
        if (instance == null)
        {
            var host = new GameObject("EmoteMenu");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<EmoteMenu>();
        }
        instance.online = online;
        instance.farmer = farmer;
        instance.emotes = favorites;
        for (int i = 0; i < Places; i++)
            instance.buttons[i] = new MenuComponent(new Rect(0f, 0f, 64f, 64f), SourceOf(FarmerEmote.IndexOf(favorites[i])), 4f, Sheet);
        instance.selected = -1;
        instance.openedAt = Time.unscaledTime;
        instance.openedFrame = Time.frameCount;
        instance.enabled = true;
        InputController.SuppressWorldUseAfterModal();
    }

    internal static void Close()
    {
        if (!IsOpen) return;
        instance.enabled = false;
        InputController.SuppressWorldUseAfterModal();
    }

    private void Update()
    {
        if (farmer == null || LocationManager.Instance?.IsWarping == true || WorldMultiplayerManager.IsLocalCutscenePlaying) { Close(); return; }
        if (Time.frameCount == openedFrame) return;
        if (GameKeys.Pressed(GameKey.Emote) || GameKeys.Pressed(GameKey.Menu) || Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
            Gamepad.current?.buttonEast.wasPressedThisFrame == true) Close();
    }

    private void OnGUI()
    {
        if (farmer == null) return;
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            float open = Mathf.Clamp01((Time.unscaledTime - openedAt) / ExpandSeconds);
            Vector2 middle = Place((int)(open * Radius));
            if (Event.current.type == EventType.MouseDown) { Click(Event.current.mousePosition, Event.current.button); return; }
            if (Event.current.type == EventType.Repaint) Draw(middle, open, Event.current.mousePosition);
        }
        finally { HudCanvas.End(previous); }
    }

    /// <summary>_SnapToPlayerPosition and _RepositionButtons: the box above the farmer, inside the screen.</summary>
    private Vector2 Place(int radius)
    {
        Vector2 middle = new(HudCanvas.Width / 2f, HudCanvas.Height / 2f);
        if (Camera.main != null)
        {
            // The box's middle is Farmer.Position + (32, -64).
            Vector3 at = farmer.GetComponent<CharacterMotor>().StandingPosition + new Vector3(0f, 80f / 64f, 0f);
            Vector3 screen = Camera.main.WorldToScreenPoint(at);
            middle = new Vector2(screen.x, Screen.height - screen.y) / HudCanvas.Scale;
        }
        middle.x = Mathf.Max(Size / 2f, Mathf.Min((int)middle.x, HudCanvas.Width - Size / 2f));
        middle.y = Mathf.Max(Size / 2f, Mathf.Min((int)middle.y, HudCanvas.Height - Size / 2f));
        for (int i = 0; i < Places; i++)
        {
            float angle = 2f * Mathf.PI * i / Places;
            buttons[i].Bounds.position = middle + new Vector2((int)(Mathf.Cos(angle) * radius), (int)(-Mathf.Sin(angle) * radius)) * 4f -
                new Vector2(32f, 32f);
        }
        return middle;
    }

    private int At(Vector2 mouse) => System.Array.FindIndex(buttons, button => button.Contains(mouse));

    private void Draw(Vector2 middle, float open, Vector2 mouse)
    {
        int over = At(mouse);
        if (over != selected) (selected, hoveredAt) = (over, Time.unscaledTime);
        float ticks = clock.Next();
        var tint = new Color(1f, 1f, 1f, open);
        for (int i = 0; i < Places; i++)
        {
            buttons[i].Scale = i == selected ? 5f : Mathf.Max(4f, buttons[i].Scale - 10f * ticks / 60f);
            buttons[i].Draw(tint);
        }
        if (selected < 0) return;
        SpriteText.DrawScrollCentered(FarmerEmote.Of(emotes[selected])?.Name, middle.x, middle.y + Size / 2f);
        if (Time.unscaledTime - hoveredAt < HintSeconds) return;
        // The right mouse button and a pencil: it can be changed.
        StardewUiAtlas.DrawSheet(Sheet, new Rect(mouse.x + 32f, mouse.y + 32f, 32f, 32f), new Rect(64, 0, 16, 16));
        StardewUiAtlas.DrawSheet(Sheet, new Rect(mouse.x + 64f, mouse.y + 32f, 32f, 32f), new Rect(64, 16, 16, 16));
    }

    private void Click(Vector2 mouse, int button)
    {
        if (button > 1) return;
        Event.current.Use();
        int over = At(mouse);
        if (button == 1)
        {
            if (over < 0) return;
            Close();
            EmoteSelector.Open(online, farmer, over);
            return;
        }
        Close();
        if (over >= 0) farmer.Perform(emotes[over]);
    }
}
