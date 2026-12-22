using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// GameMenu: the frame, the eight tabs, the close button and the fade behind, in HUD pixels; each page is in its own
/// file. Places are measured from the top left of the frame drawn, 64 px under the original menu's own top.
/// </summary>
public sealed partial class GameMenuPagesUI : MonoBehaviour
{
    internal const int MapTab = 3;
    private const int InventoryTab = 0, SkillsTab = 1, SocialTab = 2, CraftingTab = 4, CollectionsTab = 5,
        OptionsTab = 6, ExitTab = 7;
    // 800 and 600 inside a border of 40 on each side; the frame starts 64 px lower.
    private const float Width = 880f, Height = 680f, FrameHeight = Height - 64f;
    private static readonly string[] PageNames =
        { "Túi đồ", "Kỹ năng", "Quan hệ", "Bản đồ", "Chế tạo", "Bộ sưu tập", "Tùy chọn", "Thoát" };

    private readonly CraftingPageView crafting = new(false);
    private readonly MenuTicks clock = new();
    private MenuComponent closeButton;
    private Texture2D mapTexture, objectsTexture, secondaryCursors;
    private IReadOnlyInventory inventory;
    private Action closeMenu;
    private OnlineGameState online;
    private FullInventoryMenuUI profile;
    private CharacterSheetUI characterSheet;
    private PlayerAppearance farmer;
    private int page, previousNonMapPage;
    /// <summary>The 60ths of a second since the last picture, and the mouse and the screen's far corner in the page's own pixels.</summary>
    private float ticks;
    private Vector2 mouse, corner;

    private void Awake()
    {
        if (PlayerPrefs.HasKey("GameMenu.VSync"))
            QualitySettings.vSyncCount = PlayerPrefs.GetInt("GameMenu.VSync") != 0 ? 1 : 0;
    }

    internal void Initialize(Texture2D map, Texture2D objects, Texture2D cursors2, TextAsset fish, TextAsset cooking,
        IReadOnlyInventory playerInventory, Action close)
    {
        mapTexture = map;
        objectsTexture = objects;
        secondaryCursors = cursors2;
        inventory = playerInventory;
        closeMenu = close;
        profile = GetComponentInParent<FullInventoryMenuUI>();
        characterSheet = GetComponentInChildren<CharacterSheetUI>(true);
        closeButton = MenuComponent.CloseButton(0f, -64f, Width);
        LoadVillagers();
        LoadCollections(fish, cooking);
    }

    internal void BindInventory(IReadOnlyInventory playerInventory) => inventory = playerInventory;

    private OnlineGameSnapshot Snapshot => online == null ? null : online.Snapshot;

    /// <summary>GameMenu.draw and the pages' own widths: the people's page is 36 px wider, the collections and exit pages 80 less.</summary>
    private static float PageWidth(int tab) => tab switch
    {
        SocialTab => Width + 36f,
        CollectionsTab or ExitTab => Width - 80f,
        _ => Width
    };

    /// <summary>GameMenu.readyToClose: not while an item is on the cursor.</summary>
    internal bool ReadyToClose => page switch
    {
        InventoryTab => bag.ReadyToClose,
        CraftingTab => crafting.ReadyToClose,
        SocialTab => openProfile == null,
        CollectionsTab => openLetter == null && letterClosed != Time.frameCount,
        OptionsTab => askingKey == null,
        _ => true
    };

    /// <summary>The menu closes (or the night closes it): a held item goes back into the bag.</summary>
    internal void CloseCrafting()
    {
        bag.Stow();
        crafting.Stow();
        crafting.FirstPage();
        LeaveOptions();
        openProfile = null;
        openLetter = null;
    }

    /// <summary>GameMenu.changeTab; the menu opens on the inventory page.</summary>
    internal void SelectPage(int index)
    {
        LeaveOptions();
        if (page != MapTab) previousNonMapPage = page;
        page = Mathf.Clamp(index, 0, PageNames.Length - 1);
        openProfile = null;
        if (page == SocialTab) OpenSocial();
        if (page == CollectionsTab) OpenCollections();
    }

    /// <summary>The menu opened again: on the first tab, with every page as new.</summary>
    internal void Opened(int tab = InventoryTab)
    {
        previousNonMapPage = InventoryTab;
        page = InventoryTab;
        socialOffset = optionsOffset = 0;
        collectionTab = collectionPage = 0;
        SelectPage(tab);
    }

    private void ChangeTab(int index)
    {
        GameAudio.Play("smallSelect");
        SelectPage(index);
    }

    private void Update()
    {
        if (online == null) online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        if (openProfile != null)
        {
            UpdateProfileKeys();
            return;
        }
        if (openLetter != null)
        {
            openLetter.HandleInput();
            return;
        }
        if (page == OptionsTab && ListenForKey()) return;
        var pad = Gamepad.current;
        // GameMenu.receiveGamePadButton: the triggers go one page on or back.
        int step = pad == null ? 0 : pad.rightTrigger.wasPressedThisFrame ? 1 : pad.leftTrigger.wasPressedThisFrame ? -1 : 0;
        if (step != 0 && ReadyToClose && page + step is >= InventoryTab and <= ExitTab) ChangeTab(page + step);
        else if (page == MapTab && GameKeys.Pressed(GameKey.Map) && openedFrame != Time.frameCount) closeMenu?.Invoke();
        else if (page == InventoryTab) UpdateInventoryKeys();
    }

    private int openedFrame = -1;

    private void OnEnable() => openedFrame = Time.frameCount;

    private void OnGUI()
    {
        if (closeButton == null) return;
        if (online == null) online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        if (farmer == null) farmer = LocationManager.LocalFarmerComponent<PlayerAppearance>();
        Matrix4x4 previous = HudCanvas.Begin(-35);
        ticks = clock.Next();
        try
        {
            if (openProfile != null) { DrawProfile(); return; }
            if (page == MapTab) { DrawMap(); return; }
            DrawBehind();
            GUI.matrix *= Matrix4x4.Translate(MenuCorner);
            mouse = Event.current.mousePosition;
            corner = BagCursor.ScreenCorner();
            if (HandleTabs()) return;
            StardewUiAtlas.DrawGameMenuFrame(new Rect(0f, 0f, PageWidth(page), FrameHeight));
            switch (page)
            {
                case InventoryTab: DrawInventory(); break;
                case SkillsTab: DrawSkills(); break;
                case SocialTab: DrawSocial(); break;
                case CraftingTab: crafting.Draw(online, FrameHeight); break;
                case CollectionsTab: DrawCollections(); break;
                case OptionsTab: DrawOptions(); break;
                case ExitTab: DrawExit(); break;
            }
            DrawTabs();
            closeButton.Hover(mouse, ticks, 0.5f);
            if (openLetter == null) closeButton.Draw();
            DrawOpenLetter();
        }
        finally { HudCanvas.End(previous); }
    }

    /// <summary>The top left of the frame: the menu is centred, its top 64 px higher.</summary>
    private static Vector2 MenuCorner =>
        new((int)(HudCanvas.Width / 2f - Width / 2f), (int)(HudCanvas.Height / 2f - Height / 2f) + 64f);

    private static Rect TabRect(int tab) => new(64f + tab * 64f, -48f, 64f, 64f);

    /// <summary>GameMenu.receiveLeftClick: the close button, then the tabs, before the page.</summary>
    private bool HandleTabs()
    {
        if (Event.current.type != EventType.MouseDown || Event.current.button != 0 || !ReadyToClose) return false;
        if (closeButton.Clicked())
        {
            closeMenu?.Invoke();
            return true;
        }
        for (int tab = 0; tab < PageNames.Length; tab++)
        {
            if (tab == page || !TabRect(tab).Contains(mouse)) continue;
            Event.current.Use();
            ChangeTab(tab);
            return true;
        }
        return false;
    }

    /// <summary>GameMenu.draw: the tabs over the page, the open one 8 px lower; the farmer's head is on the skills tab.</summary>
    private void DrawTabs()
    {
        for (int tab = 0; tab < PageNames.Length; tab++)
        {
            Rect at = TabRect(tab);
            float down = tab == page ? 8f : 0f;
            StardewUiAtlas.DrawCursorsSprite(new Rect(at.x, at.y + down, 64f, 64f), new Rect(tab * 16, 368, 16, 16));
            if (tab == SkillsTab) FarmerPortrait.DrawMini(farmer, new Vector2(at.x + 8f, at.y + 12f + down), 3f);
        }
        for (int tab = 0; tab < PageNames.Length; tab++)
            if (TabRect(tab).Contains(mouse)) GameText.DrawHoverText(PageNames[tab], GameText.Face.Small, corner.x, corner.y);
    }

    /// <summary>Game1.drawBackground: the sky of the season instead of the fade, when the options ask for it.</summary>
    internal static void DrawBehind()
    {
        if (!GameOptions.Is(GameOptions.MenuBackgrounds))
        {
            StardewUiAtlas.DrawFade(0.4f);
            return;
        }
        var clock = FarmDayClock.Instance;
        // Game1.getTrulyDarkTime.
        bool dark = clock != null && clock.TimeOfDay >= (clock.SeasonIndex switch { 2 => 1900, 3 => 1800, _ => 2000 }), wet = clock != null && clock.IsRainingOutdoors(LocationManager.Instance?.CurrentLocation);
        int season = clock == null ? 0 : clock.SeasonIndex;
        float width = HudCanvas.Width, height = HudCanvas.Height;
        StardewUiAtlas.DrawCursorsSprite(new Rect(0f, 0f, width, height),
            dark ? new Rect(639, 858, 1, 144) : wet ? new Rect(640, 858, 1, 184) : new Rect(639 + season, 1051, 1, 400));
        var hills = new Rect(0, season == 3 ? 1035 : wet || dark ? 886 : 737, 639, 148);
        StardewUiAtlas.DrawCursorsSprite(new Rect(-120f, height - 592f, 2556f, 592f), hills);
        StardewUiAtlas.DrawCursorsSprite(new Rect(2436f, height - 592f, 2556f, 592f), hills);
        if (!wet || Event.current.type != EventType.Repaint) return;
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 1f, 0.2f);
        GUI.DrawTexture(new Rect(0f, 0f, width, height), Texture2D.whiteTexture);
        GUI.color = previous;
    }

    // ── Shared by the pages ──────────────────────────────────────────────────────────────────

    /// <summary>A left click in a place; the event is used up.</summary>
    private static bool Pressed(Rect bounds)
    {
        Event current = Event.current;
        if (current.type != EventType.MouseDown || current.button != 0 || !bounds.Contains(current.mousePosition)) return false;
        current.Use();
        return true;
    }

    /// <summary>The wheel, wherever the mouse is: 1 down, -1 up.</summary>
    private static int Wheel()
    {
        Event current = Event.current;
        if (current.type != EventType.ScrollWheel || current.delta.y == 0f) return 0;
        current.Use();
        return current.delta.y > 0f ? 1 : -1;
    }

    /// <summary>drawTextWithShadow in the dialogue font, centred on a place.</summary>
    private static void DrawCentered(string text, float x, float y, GameText.Face face = GameText.Face.Dialogue,
        GameText.Shadow shadow = GameText.Shadow.Left, Color? color = null)
    {
        if (!string.IsNullOrEmpty(text)) GameText.DrawAt(new Vector2(x - GameText.Measure(text, face) / 2f, y), text, face, color, shadow);
    }

    /// <summary>
    /// The arrows and the bar beside the people's and the options' lists: SocialPage and OptionsPage have the same, but
    /// the people's arrows shrink when pressed.
    /// </summary>
    private sealed class ListScroll
    {
        private readonly MenuComponent up, down;
        private readonly Rect runner;
        private readonly float left;
        private readonly int visible;
        private readonly bool people;
        private bool dragging;

        /// <param name="left">The page's right edge.</param>
        internal ListScroll(float left, int visible, bool people)
        {
            this.left = left;
            this.visible = visible;
            this.people = people;
            up = new MenuComponent(new Rect(left + 16f, 0f, 44f, 48f), new Rect(421, 459, 11, 12));
            down = new MenuComponent(new Rect(left + 16f, FrameHeight - 64f, 44f, 48f), new Rect(421, 472, 11, 12));
            runner = new Rect(left + 28f, 52f, 24f, Height - 184f);
        }

        internal void Release() => dragging = false;

        internal void Handle(ref int offset, int count)
        {
            Event current = Event.current;
            Vector2 at = current.mousePosition;
            int most = Mathf.Max(0, count - visible);
            if (current.type == EventType.ScrollWheel)
            {
                int wheel = Wheel();
                if (wheel != 0 && offset + wheel >= 0 && offset + wheel <= most) Step(ref offset, wheel, "shiny4");
                return;
            }
            if (current.type == EventType.MouseUp) dragging = false;
            if (current.type == EventType.MouseDrag && dragging)
            {
                Follow(ref offset, count, at.y);
                current.Use();
                return;
            }
            if (current.type != EventType.MouseDown || current.button != 0) return;
            if (up.Contains(at) && offset > 0) Step(ref offset, -1, "shwip");
            else if (down.Contains(at) && offset < most) Step(ref offset, 1, "shwip");
            else if (Bar(offset, count).Contains(at)) dragging = true;
            else if (!down.Contains(at) && at.x > left && at.x < left + 128f && at.y > -64f && at.y < FrameHeight) Follow(ref offset, count, at.y);
            else return;
            current.Use();
        }

        private void Step(ref int offset, int step, string sound)
        {
            offset += step;
            var arrow = step < 0 ? up : down;
            arrow.Scale = people ? 3.5f : arrow.BaseScale;
            GameAudio.Play(sound);
        }

        private void Follow(ref int offset, int count, float y)
        {
            float before = Bar(offset, count).y;
            offset = Mathf.Min(Mathf.Max(0, count - visible), Mathf.Max(0, (int)(count * ((y - runner.y) / runner.height))));
            if (Bar(offset, count).y != before) GameAudio.Play("shiny4");
        }

        private Rect Bar(int offset, int count)
        {
            float last = down.Bounds.y - 44f, y = (int)runner.height / Mathf.Max(1, count - visible + 1) * offset + runner.y;
            return new Rect(runner.x, y > last || people && offset == count - visible ? last : y, 24f, 40f);
        }

        internal void Draw(int offset, int count, Vector2 mouse, float ticks)
        {
            up.Hover(mouse, ticks);
            down.Hover(mouse, ticks);
            up.Draw();
            down.Draw();
            if (!people && count <= visible) return;
            StardewUiAtlas.DrawTextureBox(runner, StardewUiAtlas.Cursors, new Rect(403, 383, 6, 6), Color.white, 4f, people);
            StardewUiAtlas.DrawCursorsSprite(Bar(offset, count), new Rect(435, 463, 6, 10));
        }
    }

    /// <summary>The name of an achievement (Data/Achievements field 0).</summary>
    internal static string AchievementTitle(int id)
    {
        TextAsset data = Resources.Load<TextAsset>("Data/Achievements");
        var titles = data != null ? JsonConvert.DeserializeObject<Dictionary<int, string>>(data.text) : null;
        return titles != null && titles.TryGetValue(id, out string fields) ? fields.Split('^')[0] : null;
    }

    /// <summary>"Nông trại X" for the farm name typed at creation (an old " Farm" suffix is dropped).</summary>
    internal static string FarmTitle(string farm)
    {
        farm = (farm ?? "").Trim();
        if (farm.EndsWith(" Farm", StringComparison.OrdinalIgnoreCase)) farm = farm.Substring(0, farm.Length - 5).TrimEnd();
        if (farm.Length == 0) return "Nông trại";
        return farm.StartsWith("Nông trại", StringComparison.OrdinalIgnoreCase) ? farm : "Nông trại " + farm;
    }

    private static Dictionary<string, string> ReadDefinitions(TextAsset data) =>
        (data == null ? null : JsonConvert.DeserializeObject<Dictionary<string, string>>(data.text)) ?? new();
}
