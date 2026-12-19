using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// The eight GameMenu pages use the standard GameMenu tab order.
/// Pages only display state that this project actually records.
/// </summary>
public sealed class GameMenuPagesUI : MonoBehaviour
{
    private static readonly string[] PageNames =
        { "Túi đồ", "Kỹ năng", "Quan hệ", "Bản đồ", "Chế tạo", "Bộ sưu tập", "Tùy chọn", "Thoát" };
    private static readonly string[] SkillNames =
        { "Trồng trọt", "Khai khoáng", "Hái lượm", "Câu cá", "Chiến đấu" };
    private static readonly int[] SkillOrder = { 0, 3, 2, 1, 4 };
    private static readonly Rect[] SkillIcons =
        { new(10, 428, 10, 10), new(30, 428, 10, 10),
            new(60, 428, 10, 10), new(20, 428, 10, 10),
            new(120, 428, 10, 10) };
    private static readonly Rect[] CollectionTabs =
        { new(640, 80, 16, 16), new(640, 64, 16, 16),
            new(656, 64, 16, 16), new(672, 64, 16, 16),
            new(688, 64, 16, 16), new(656, 80, 16, 16),
            new(688, 80, 16, 16) };
    /// <summary>Object.isPotentialBasicShippedCategory's objects, as the server's ShippingRules.FullCollection.</summary>
    private static readonly int[] ShippedItems = {
        16, 18, 20, 22, 24, 78, 88, 90, 91, 92, 174, 176, 180, 182, 184, 186, 188, 190, 192, 248, 250, 252, 254,
        256, 257, 258, 259, 260, 262, 264, 266, 268, 270, 271, 272, 274, 276, 278, 280, 281, 282, 283, 284, 289,
        296, 300, 303, 304, 305, 306, 307, 308, 330, 334, 335, 336, 337, 338, 340, 342, 344, 346, 348, 350, 376,
        378, 380, 382, 384, 386, 388, 390, 392, 393, 394, 396, 397, 398, 399, 400, 402, 404, 406, 408, 410, 412,
        414, 416, 417, 418, 420, 421, 422, 424, 426, 428, 430, 432, 433, 436, 438, 440, 442, 444, 445, 446, 447,
        454, 459, 591, 593, 595, 597, 613, 614, 634, 635, 636, 637, 638, 684, 709, 724, 725, 726, 766, 767, 768,
        769, 771, 787, 807, 812, 814, 815, 829, 830, 832, 834, 848, 851, 881, 909, 910
    };
    // The artifacts and minerals tabs list the museum's 95 pieces.
    private static int[] ArtifactItems => MuseumPieces.Artifacts;
    private static int[] MineralItems => MuseumPieces.Minerals;
    private readonly List<List<(string Name, string Ingredients, int Tile, bool Big, Rect Bounds)>> recipePages = new();
    private Dictionary<string, string> craftingDefinitions;
    private int[] recipeSkillLevels;
    private OnlineGameSnapshot recipeSnapshot;
    private int[] recipeLevelsOfSnapshot;
    private string[] shopRecipes;
    private readonly Vector3[] corners = new Vector3[4];
    private RectTransform menuRect;
    private Texture2D mapTexture;
    private Texture2D craftablesTexture;
    private Texture2D objectsTexture;
    private IReadOnlyInventory inventory;
    private Action closeMenu;
    private MenuTabStripUI tabStrip;
    private Texture2D secondaryCursors;
    private NpcDefinition[] villagers;
    private OnlineGameState online;
    private Texture2D font;
    private FullInventoryMenuUI profile;
    private CharacterSheetUI characterSheet;
    private int page;
    private int previousNonMapPage;
    private int socialOffset;
    private int recipePage;
    private int collectionTab;
    private int collectionPage;
    private int optionsOffset;
    private int activeSlider = -1;
    private bool draggingScroll;
    private int[] achievementIds = Array.Empty<int>();
    private Dictionary<int, string> achievementDefinitions;
    private Dictionary<int, string> fishNames = new();
    private int[] fishItems = Array.Empty<int>();
    private int[] cookingItems = Array.Empty<int>();
    private int heldCraftingSlot = -1;
    private bool inventoryChangePending;
    private int pendingExit;

    private void Awake()
    {
        if (PlayerPrefs.HasKey("GameMenu.Fullscreen"))
            Screen.fullScreen = PlayerPrefs.GetInt("GameMenu.Fullscreen") != 0;
        if (PlayerPrefs.HasKey("GameMenu.VSync"))
            QualitySettings.vSyncCount = PlayerPrefs.GetInt("GameMenu.VSync") != 0 ? 1 : 0;
    }

    internal void Initialize(RectTransform rect, Texture2D map, Texture2D craftables,
        Texture2D objects, TextAsset recipes,
        IReadOnlyInventory playerInventory, Action close)
    {
        menuRect = rect;
        mapTexture = map;
        craftablesTexture = craftables;
        objectsTexture = objects;
        inventory = playerInventory;
        closeMenu = close;
        villagers = Resources.Load<NpcCatalog>("NpcCatalog")?.characters
            .Where(npc => npc != null && !string.IsNullOrEmpty(npc.name))
            .OrderBy(npc => npc.name, StringComparer.OrdinalIgnoreCase).ToArray()
            ?? Array.Empty<NpcDefinition>();
        font = StardewUiAtlas.FontBold;
        profile = GetComponentInParent<FullInventoryMenuUI>();
        characterSheet = GetComponentInChildren<CharacterSheetUI>(true);
        TextAsset achievementData = Resources.Load<TextAsset>("Data/Achievements");
        if (achievementData != null)
        {
            achievementDefinitions = JsonConvert.DeserializeObject<Dictionary<int, string>>(achievementData.text);
            achievementIds = achievementDefinitions?.Keys.OrderBy(id => id).ToArray() ?? Array.Empty<int>();
        }
        if (recipes == null) return;
        try
        {
            craftingDefinitions = JsonConvert.DeserializeObject<Dictionary<string, string>>(recipes.text);
            if (craftingDefinitions != null) LayoutRecipes(craftingDefinitions);
        }
        catch (JsonException error)
        {
            Debug.LogWarning("Invalid crafting recipe data: " + error.Message);
        }
    }

    internal void BindInventory(IReadOnlyInventory playerInventory)
    {
        inventory = playerInventory;
    }

    internal void BindMenuControls(MenuTabStripUI tabs, Texture2D cursors2, TextAsset fish, TextAsset cooking)
    {
        tabStrip = tabs;
        secondaryCursors = cursors2;
        fishNames = ReadDefinitions(fish)
            .Where(entry => int.TryParse(entry.Key, out _))
            .ToDictionary(entry => int.Parse(entry.Key), entry => entry.Value.Split('/')[0]);
        // CollectionsPage excludes trash and the extended-family quest fish.
        fishItems = fishNames.Keys.Where(id => id < 898 && id is not (152 or 153 or 157)
            && id is not (>= 167 and <= 172)).OrderBy(id => id).ToArray();
        cookingItems = ReadDefinitions(cooking).Values.Select(value => value.Split('/'))
            .Where(fields => fields.Length > 2)
            .Select(fields => int.TryParse(fields[2].Split(' ')[0], out int id) ? id : -1)
            .Where(id => id >= 0 && id is not (217 or 279 or 772 or 773 or 873))
            .Distinct().OrderBy(id => id).ToArray();
    }

    private static Dictionary<string, string> ReadDefinitions(TextAsset data) =>
        (data == null ? null : JsonConvert.DeserializeObject<Dictionary<string, string>>(data.text)) ?? new();

    private static float FrameWidth(int tab) => tab switch
    {
        2 => 900f,
        5 or 7 => 784f,
        _ => 864f
    };

    public void SelectPage(int index)
    {
        if (activeSlider >= 0) PlayerPrefs.Save();
        if (page != 3) previousNonMapPage = page;
        page = Mathf.Clamp(index, 0, PageNames.Length - 1);
        if (page == 2) LocationManager.LocalFarmerComponent<OnlineGameState>()?.ReloadFriendships();
        tabStrip?.ShowPage(page, FrameWidth(page));
        heldCraftingSlot = -1;
        activeSlider = -1;
        draggingScroll = false;
        pendingExit = 0;
    }

    private void OnGUI()
    {
        if (menuRect == null || font == null) return;
        GUI.depth = -35;
        menuRect.GetWorldCorners(corners);
        Canvas canvas = menuRect.GetComponentInParent<Canvas>();
        Camera uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera : null;
        Vector2 bottomLeft = RectTransformUtility.WorldToScreenPoint(uiCamera, corners[0]);
        Vector2 topRight = RectTransformUtility.WorldToScreenPoint(uiCamera, corners[2]);
        Rect bounds = new(bottomLeft.x, Screen.height - topRight.y,
            topRight.x - bottomLeft.x, topRight.y - bottomLeft.y);
        if (bounds.width <= 0f || bounds.height <= 0f) return;
        if (online == null && page != 0) online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        Matrix4x4 oldMatrix = GUI.matrix;
        if (page == 3)
        {
            try { DrawMap(bounds.width / 864f); }
            finally { GUI.matrix = oldMatrix; }
            return;
        }
        GUI.matrix = Matrix4x4.TRS(new Vector3(bounds.x, bounds.y, 0f),
            Quaternion.identity, new Vector3(bounds.width / 864f, bounds.height / 664f, 1f));
        try
        {
            float width = FrameWidth(page);
            Rect body = new(32f, 36f, width - 64f, 560f);
            if (page != 0)
                StardewUiAtlas.DrawGameMenuFrame(new Rect(0f, 0f, width, 616f));
            characterSheet?.DrawMiniPortrait(new Rect(136f, page == 1 ? -32f : -40f, 48f, 45f));
            switch (page)
            {
                case 0: DrawInventoryText(); break;
                case 1: DrawSkills(); break;
                case 2: DrawSocial(body); break;
                case 4: DrawCrafting(body); break;
                case 5: DrawCollections(body); break;
                case 6: DrawOptions(body); break;
                case 7: DrawExit(); break;
            }
        }
        finally { GUI.matrix = oldMatrix; }
    }

    private void DrawInventoryText()
    {
        if (profile == null) return;
        const string keys = "1234567890-=";
        int selected = inventory?.SelectedIndex ?? -1;
        for (int i = 0; i < keys.Length; i++)
        {
            Rect cell = BackpackGridUI.InventorySlotRect(i);
            Color previous = GUI.color;
            GUI.color = i == selected ? new Color(0.72f, 0.16f, 0.10f) :
                new Color(0.35f, 0.23f, 0.13f);
            DrawText(keys[i].ToString(), new Rect(cell.x, cell.y - 17f, cell.width, 20f), 1f, true);
            GUI.color = previous;
        }
        // Two columns of equipment icons around portrait.
        // InventoryPage.equipmentIcons: rings and boots on the left, hat, shirt and pants on the right.
        string equipmentTooltip = null;
        hoveredEquipment = null;
        DrawEquipmentSlot(new Rect(48, 320, 64, 64), EquipmentSlot.LeftRing, 41, ref equipmentTooltip);
        DrawEquipmentSlot(new Rect(48, 384, 64, 64), EquipmentSlot.RightRing, 41, ref equipmentTooltip);
        DrawEquipmentSlot(new Rect(48, 448, 64, 64), EquipmentSlot.Boots, 40, ref equipmentTooltip);
        DrawEquipmentSlot(new Rect(256, 320, 64, 64), EquipmentSlot.Hat, 42, ref equipmentTooltip);
        StardewUiAtlas.DrawMenuTilesSprite(new Rect(256, 384, 64, 64), StardewUiAtlas.MenuTileRect(69));
        StardewUiAtlas.DrawMenuTilesSprite(new Rect(256, 448, 64, 64), StardewUiAtlas.MenuTileRect(68));
        characterSheet?.DrawPortrait(new Rect(120, 320, 128, 192));

        DrawProfileLine(profile.PlayerName, new Rect(72f, 528f, 224f, 42f));
        string farm = profile.FarmName ?? "";
        if (!string.IsNullOrWhiteSpace(farm))
            DrawProfileLine(FarmTitle(farm),
                new Rect(330f, 332f, 492f, 44f));
        DrawProfileLine("Tiền hiện có: " + profile.CurrentFunds.ToString("N0") + "g",
            new Rect(330f, 392f, 492f, 44f));
        DrawProfileLine("Tổng thu nhập: " + profile.TotalEarnings.ToString("N0") + "g",
            new Rect(330f, 452f, 492f, 44f));
        // InventoryPage.draw: the pet's Cursors icon (160 + 48 for a dog + 16 a breed, 208) and name,
        // then the horse's icon (193, 192) and Farmer.horseName. The 1.5 page shows no hearts.
        var snapshot = (online ?? LocationManager.LocalFarmerComponent<OnlineGameState>())?.Snapshot;
        float horseX = 352f;
        if (!string.IsNullOrEmpty(profile.PetName))
        {
            // The adopted pet's kind and breed, else the ones chosen when the farmer was created.
            var milestones = snapshot?.milestones;
            CreatedFarmer farmer = StartupSession.Farmer;
            bool adopted = !string.IsNullOrEmpty(milestones?.pet);
            bool cat = adopted ? milestones.pet == "cat" : farmer?.pet == 0;
            int breed = Mathf.Clamp(adopted ? milestones.petBreed : farmer?.petBreed ?? 0, 0, 2);
            StardewUiAtlas.DrawCursorsSprite(new Rect(352f, 516f, 64f, 64f), new Rect((cat ? 160 : 208) + breed * 16, 208, 16, 16));
            DrawText(profile.PetName, new Rect(416f, 528f, 360f, 42f), 2f);
            horseX = 416f + Mathf.Max(64f, NpcBitmapText.GetStringWidth(NpcNames.Localize(profile.PetName), 2f)) + 8f;
        }
        string horseName = snapshot?.horse?.name?.TrimEnd();
        if (!string.IsNullOrEmpty(horseName))
        {
            StardewUiAtlas.DrawCursorsSprite(new Rect(horseX, 516f, 64f, 64f), new Rect(193, 192, 16, 16));
            DrawText(horseName, new Rect(horseX + 64f, 528f, 360f, 42f), 2f);
        }
        if (equipmentTooltip != null && !profile.HasHeldItem && Event.current.type == EventType.Repaint)
        {
            // A worn ring or boots also lists what it gives (Ring/Boots.drawTooltip).
            int split = equipmentTooltip.IndexOf('\n');
            GameText.DrawTooltip(split < 0 ? equipmentTooltip : equipmentTooltip.Substring(0, split),
                split < 0 ? null : equipmentTooltip.Substring(split + 1), FrameWidth(page), 616,
                GameText.ItemRows(hoveredEquipment));
        }
        if (profile.HasHeldItem || inventory == null || Event.current.type != EventType.Repaint) return;
        for (int i = 0; i < inventory.UnlockedSlots; i++)
        {
            if (!BackpackGridUI.InventorySlotRect(i).Contains(Event.current.mousePosition)) continue;
            var slot = inventory.GetSlot(i);
            if (slot?.Data != null && !slot.IsEmpty)
            {
                // Food and drink also show the energy and health they give back.
                if (Event.current.type == EventType.Repaint)
                    GameText.DrawTooltip(slot.Data.displayName,
                        string.IsNullOrWhiteSpace(slot.Data.description) ? null : slot.Data.description,
                        FrameWidth(page), 616, GameText.ItemRows(slot.Data), slot.Data);
            }
            break;
        }
    }

    /// <summary>
    /// One equipment slot: the empty-slot tile, or the worn item over the plain slot. A click
    /// equips the held item or takes the worn one off; releasing a dragged item here equips it.
    /// </summary>
    private ItemData hoveredEquipment;

    private void DrawEquipmentSlot(Rect bounds, EquipmentSlot slot, int emptyTile, ref string tooltip)
    {
        ItemData worn = profile.EquippedItem(slot);
        StardewUiAtlas.DrawMenuTilesSprite(bounds, StardewUiAtlas.MenuTileRect(worn != null ? 10 : emptyTile));
        if (worn != null)
            DrawSprite(worn.GetIcon(), new Rect(bounds.x + 8f, bounds.y + 8f, 48f, 48f));

        Event input = Event.current;
        bool over = bounds.Contains(input.mousePosition);
        if (over && worn != null) hoveredEquipment = worn;
        if (over && worn != null)
            tooltip = string.IsNullOrWhiteSpace(worn.description) ? worn.displayName : worn.displayName + "\n" + worn.description;
        bool click = input.type == EventType.MouseDown && input.button == 0;
        bool drop = input.type == EventType.MouseUp && input.button == 0 && profile.HasHeldItem;
        if (over && (click || drop))
        {
            profile.ClickEquipmentSlot(slot);
            input.Use();
        }
    }

    private void DrawProfileLine(string value, Rect bounds)
    {
        float width = NpcBitmapText.GetStringWidth(value, 2f);
        DrawText(value, bounds, width > bounds.width ? 2f * bounds.width / width : 2f, true);
    }

    private void DrawSkills()
    {
        characterSheet?.DrawPortrait(new Rect(52, 48, 128, 192));
        DrawProfileLine(profile?.PlayerName ?? "Nông dân", new Rect(40, 240, 152, 40));
        var snapshot = online?.Snapshot;
        // SkillsPage.draw: Farmer.getTitle under the name.
        DrawProfileLine(FarmerTitle(snapshot), new Rect(40, 272, 152, 32));
        var stats = LocationManager.LocalFarmerComponent<NetworkCharacterStats>();
        Vector2 mouse = Event.current.mousePosition;
        string tooltip = null;
        Rect? hoveredBar = null;
        int hoveredProfession = -1;
        for (int row = 0; row < SkillNames.Length; row++)
        {
            int skill = SkillOrder[row];
            // Farmer.FarmingLevel etc.: the level reached plus food buffs (green number while buffed).
            int added = SkillBuff(stats, skill);
            int level = (snapshot?.SkillLevel(skill) ?? 0) + added;
            float y = 48 + row * 56;
            DrawText(SkillNames[row], new Rect(188, y, 116, 36), 1.75f, true);
            DrawIconWithShadow(new Rect(308, y - 4, 40, 40), SkillIcons[row], SkillIcons[row], Color.white);
            // SkillsPage.skillAreas: hovering the name says what the levels give.
            if (level > 0 && new Rect(188, y, 160, 36).Contains(mouse))
                tooltip = SkillNames[row] + "\n" + SkillAreaText(skill, level);
            float x = 360;
            for (int column = 0; column < 10; column++)
            {
                bool milestone = (column + 1) % 5 == 0;
                bool filled = column < level;
                Rect empty = milestone ? new Rect(145, 338, 14, 9) : new Rect(129, 338, 8, 9);
                Rect source = empty;
                if (filled) source.x += empty.width;
                Rect bar = new(x, y - 4, empty.width * 4, 36);
                // SkillsPage.skillBars: a reached 5 or 10 shows its profession when hovered (none if not chosen).
                int profession = milestone && filled ? ProfessionFor(snapshot, skill, column + 1) : -1;
                if (profession >= 0 && new Rect(x - 4, y, 56, 36).Contains(mouse))
                {
                    var text = NightResultsMenu.ProfessionText(profession);
                    tooltip = text.Name + "\n" + text.Description;
                    hoveredBar = bar;
                    hoveredProfession = profession;
                }
                else
                    DrawIconWithShadow(bar, source, empty, new Color(1, 1, 1, filled ? 1f : 0.65f));
                x += milestone ? 60 : 36;
            }
            DrawLevelNumber(level, added > 0, 796f, y + 12f);
        }
        // The hovered profession: its icon (Cursors 624 + profession) in a box over the bar.
        if (hoveredBar is Rect over)
        {
            StardewUiAtlas.DrawGameMenuFrame(new Rect(over.x - 28, over.y - 28, 96, 96));
            StardewUiAtlas.DrawCursorsSprite(new Rect(over.x - 12, over.y - 12, 64, 64),
                new Rect(hoveredProfession % 6 * 16, 624 + hoveredProfession / 6 * 16, 16, 16));
        }
        StardewUiAtlas.DrawGameMenuFrame(new Rect(36, 384, 792, 200));
        DrawText("Vật phẩm & năng lực đặc biệt", new Rect(64, 410, 736, 38), 1.8f, true);
        if (tooltip != null) DrawTooltip(tooltip, FrameWidth(1), 616);
    }

    /// <summary>Food buff levels on a skill (Farmer.addedFarmingLevel etc.); none for combat here.</summary>
    private static int SkillBuff(NetworkCharacterStats stats, int skill) => stats == null ? 0 : skill switch
    {
        0 => stats.FarmingBonus,
        1 => stats.FishingBuff,
        2 => stats.ForagingBonus,
        3 => stats.MiningBonus,
        _ => 0
    };

    /// <summary>Farmer.getProfessionForSkill: the profession chosen at level 5 or 10, or -1.</summary>
    private static int ProfessionFor(OnlineGameSnapshot snapshot, int skill, int level)
    {
        if (snapshot == null) return -1;
        int first = skill * 6;
        for (int id = level == 5 ? first : first + 2; id < (level == 5 ? first + 2 : first + 6); id++)
            if (snapshot.HasProfession(id)) return id;
        return -1;
    }

    /// <summary>SkillsPage hover texts (StringsFromCSFiles SkillsPage.cs.11592-11602).</summary>
    private static string SkillAreaText(int skill, int level) => skill switch
    {
        0 => $"+{level} độ thành thạo bình tưới\n+{level} độ thành thạo cuốc",
        1 => $"+{level} độ thành thạo cần câu",
        2 => $"+{level} độ thành thạo rìu",
        3 => $"+{level} độ thành thạo cuốc chim",
        _ => $"+{level * 5} máu tối đa"
    };

    /// <summary>
    /// Farmer.getTitle by Farmer.Level, half the sum of the skill levels (buffs not counted; luck is 0 here).
    /// </summary>
    private static string FarmerTitle(OnlineGameSnapshot snapshot)
    {
        int level = 0;
        for (int skill = 0; skill < 5; skill++) level += snapshot?.SkillLevel(skill) ?? 0;
        level /= 2;
        bool male = StartupSession.Farmer == null || StartupSession.Farmer.gender != 1;
        return level >= 30 ? "Vua nông trại" : level > 28 ? "Bậc thầy mùa vụ" : level > 26 ? "Nhà nông học" :
            level > 24 ? "Nông dân" : level > 22 ? "Chủ trại chăn nuôi" : level > 20 ? "Người trồng cây" :
            level > 18 ? "Chủ trại" : level > 16 ? (male ? "Chàng nông dân" : "Cô nông dân") :
            level > 14 ? "Người vỡ đất" : level > 12 ? "Tiểu điền chủ" : level > 10 ? "Người cày xới" :
            level > 8 ? "Phụ việc nông trại" : level > 6 ? "Gã chăn bò" : level > 4 ? "Dân quê" :
            level > 2 ? "Tay mơ" : "Người mới";
    }

    /// <summary>
    /// NumberSprite.draw: Cursors digits (512 + d x 8 % 48, 128 + d x 8 / 48 x 8, 8x8) at 4x around their
    /// centre, right to left 28 px apart, two digits 12 px further right; a black 35% shadow 4 px left and down;
    /// LightGreen while buffed, else SandyBrown, at 75% for a 0.
    /// </summary>
    private static void DrawLevelNumber(int number, bool buffed, float x, float y)
    {
        if (number >= 10) x += 12f;
        Color color = buffed ? new Color(144 / 255f, 238 / 255f, 144 / 255f) : new Color(244 / 255f, 164 / 255f, 96 / 255f);
        if (number == 0) color.a = 0.75f;
        for (int pass = 0; pass < 2; pass++)
        {
            int value = number;
            float at = pass == 0 ? x - 4f : x;
            do
            {
                int digit = value % 10;
                value /= 10;
                Rect source = new(512 + digit * 8 % 48, 128 + digit * 8 / 48 * 8, 8, 8);
                Rect destination = new(at - 16f, (pass == 0 ? y + 4f : y) - 16f, 32f, 32f);
                StardewUiAtlas.DrawCursorsSprite(destination, source, pass == 0 ? new Color(0, 0, 0, 0.35f) : color);
                at -= 28f;
            } while (value > 0);
        }
    }

    private static void DrawIconWithShadow(Rect destination, Rect source, Rect shadow, Color color)
    {
        Rect offset = destination;
        offset.position += new Vector2(-4, 4);
        StardewUiAtlas.DrawCursorsSprite(offset, shadow, new Color(0, 0, 0, 0.35f));
        StardewUiAtlas.DrawCursorsSprite(destination, source, color);
    }

    // SocialPage.isDatable: Data/NPCDispositions "datable".
    private static readonly string[] DatableNpcs =
        { "Alex", "Elliott", "Harvey", "Sam", "Sebastian", "Shane", "Abigail", "Emily", "Haley", "Leah", "Maru", "Penny" };

    private static readonly string[] DatableWomen = { "Abigail", "Emily", "Haley", "Leah", "Maru", "Penny" };
    private NpcDefinition[] socialVillagers;
    private int socialVersion = -1;

    /// <summary>
    /// SocialPage: everyone who can be befriended, the closest friend first. Sandy comes with the bus,
    /// Krobus and the Dwarf once met.
    /// </summary>
    private NpcDefinition[] SocialVillagers()
    {
        int version = online != null ? online.FriendshipsVersion : 0;
        if (socialVillagers != null && version == socialVersion) return socialVillagers;
        socialVersion = version;
        bool bus = online?.Snapshot?.milestones?.rooms?.Any(room => room is { id: "vault", done: true }) == true;
        return socialVillagers = villagers
            .Where(npc => npc.name != "Sandy" || bus || online?.HasMet("Sandy") == true)
            .Concat(new[] { "Krobus", "Dwarf" }.Where(name => online?.HasMet(name) == true)
                .Select(name => new NpcDefinition { name = name }))
            .OrderByDescending(npc => online?.GetNpcFriendshipPoints(npc.name) ?? 0).ToArray();
    }

    /// <summary>SocialPage.drawNPCSlot (no one is married here, so there are no 14 hearts and no spouse).</summary>
    private void DrawSocial(Rect area)
    {
        const int visible = 5;
        NpcDefinition[] list = SocialVillagers();
        DrawListScroll(area, ref socialOffset, list.Length - visible);
        // drawVerticalPartition(small) beside the names, the hearts and the gifts.
        foreach (float x in new[] { 268f, 620f, 752f })
            StardewUiAtlas.DrawMenuTilesSprite(new Rect(x, 32f, 64f, 552f), StardewUiAtlas.MenuTileRect(26));
        for (int row = 0; row < visible && row + socialOffset < list.Length; row++)
        {
            NpcDefinition npc = list[row + socialOffset];
            float y = 40 + row * 112;
            var friendship = online?.GetNpcFriendship(npc.name);
            int hearts = (friendship?.points ?? 0) / 250;
            bool datable = System.Array.IndexOf(DatableNpcs, npc.name) >= 0, dating = friendship?.dating == true;
            // Krobus and the Dwarf are not in the villagers' catalog: their sheets come with the map's doors.
            if (npc.animationFrames == null)
                DrawAtlas(Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.SceneSheet(npc.name),
                    new Rect(44, y, 64, 96), new Rect(0, 0, 16, 24));
            else DrawNpcMugshot(npc, new Rect(44, y, 64, 96));
            DrawText(online == null || online.HasMet(npc.name) ? NpcNames.Of(npc.name) : "???",
                new Rect(114, y + (datable ? 24 : 28), 172, 42), 2f, true);
            if (datable)
                GameText.Draw(new Rect(100, y + 64, 200, 32), !dating ? "(độc thân)" :
                    System.Array.IndexOf(DatableWomen, npc.name) >= 0 ? "(bạn gái)" : "(bạn trai)",
                    GameText.Face.Small, centered: true);
            // For a bachelor or bachelorette not dated, hearts 9-10 are the full heart drawn black at 35%.
            for (int heart = 0; heart < 10; heart++)
            {
                bool locked = datable && !dating && heart >= 8;
                StardewUiAtlas.DrawCursorsSprite(new Rect(316 + heart * 32, y + 36, 28, 24),
                    new Rect(heart < hearts || locked ? 211 : 218, 428, 7, 6),
                    locked ? new Color(0f, 0f, 0f, 0.35f) : (Color?)null);
            }

            if (secondaryCursors != null && online?.Snapshot != null)
            {
                int day = Mathf.Max(1, online.Snapshot.gameDay);
                int gifts = friendship != null && friendship.lastGiftDay > 0 &&
                    friendship.lastGiftDay / 7 == day / 7 ? friendship.giftsThisWeek : 0;
                DrawSocialIcon(new Rect(688, y - 4, 56, 48), new Rect(166, 174, 14, 12));
                for (int gift = 0; gift < 2; gift++)
                    StardewUiAtlas.DrawCursorsSprite(new Rect(680 + gift * 40, y + 52, 36, 36),
                        new Rect(gifts >= 2 - gift ? 236 : 227, 425, 9, 9));
                // Talked to today.
                DrawSocialIcon(new Rect(808, y, 52, 44), new Rect(180, 175, 13, 11));
                StardewUiAtlas.DrawCursorsSprite(new Rect(816, y + 52, 36, 36),
                    new Rect(friendship?.talkedToday == true ? 236 : 227, 425, 9, 9));
            }
            // The bouquet beside a boyfriend or girlfriend.
            if (dating) DrawItemTile(objectsTexture, 458, new Rect(262, y, 32, 32), 16, Color.white);
            if (row < visible - 1)
                StardewUiAtlas.DrawCursorsSprite(new Rect(104, y + 100, 744, 4), StardewUiAtlas.DividerStripeRect);
        }
    }

    /// <summary>Utility.drawWithShadow (no horizontal offset, 20%) from LooseSprites/Cursors2.</summary>
    private void DrawSocialIcon(Rect bounds, Rect source)
    {
        DrawAtlas(secondaryCursors, new Rect(bounds.x, bounds.y + 4f, bounds.width, bounds.height), source, new Color(0f, 0f, 0f, 0.2f));
        DrawAtlas(secondaryCursors, bounds, source);
    }

    private static readonly (string Id, string Name, Rect Bounds)[] MapPoints =
    {
        ("Farm", null, new Rect(324, 252, 188, 132)),
        ("Backwoods", "Rừng sau núi", new Rect(360, 96, 188, 132)),
        ("BusStop", "Trạm xe buýt", new Rect(516, 224, 76, 100)),
        ("WizardHouse", "Tháp Pháp sư", new Rect(196, 352, 36, 76)),
        ("AnimalShop", "Trang trại của Marnie", new Rect(420, 392, 76, 40)),
        ("CommunityCenter", "Trung tâm Cộng đồng", new Rect(692, 204, 44, 36)),
        ("SeedShop", "Cửa hàng tạp hóa Pierre", new Rect(696, 296, 28, 40)),
        ("Saloon", "Quán rượu Stardrop", new Rect(716, 352, 28, 40)),
        ("ManorHouse", "Dinh thự Thị trưởng", new Rect(768, 388, 44, 56)),
        ("Blacksmith", "Lò rèn", new Rect(852, 388, 80, 36)),
        ("ArchaeologyHouse", "Bảo tàng", new Rect(892, 416, 32, 28)),
        ("ScienceHouse", "Tiệm thợ mộc", new Rect(732, 148, 48, 32)),
        ("Mine", "Hầm mỏ", new Rect(880, 96, 16, 24)),
        ("AdventureGuild", "Hội Thám hiểm", new Rect(900, 108, 32, 36)),
        ("Railroad", "Đường ray", new Rect(576, 60, 48, 36)),
        ("FishShop", "Tiệm cá", new Rect(844, 608, 36, 40))
    };

    /// <summary>"Nông trại X" for the farm name typed at creation (an old " Farm" suffix is dropped).</summary>
    internal static string FarmTitle(string farm)
    {
        farm = (farm ?? "").Trim();
        if (farm.EndsWith(" Farm", StringComparison.OrdinalIgnoreCase)) farm = farm.Substring(0, farm.Length - 5).TrimEnd();
        if (farm.Length == 0) return "Nông trại";
        return farm.StartsWith("Nông trại", StringComparison.OrdinalIgnoreCase) ? farm : "Nông trại " + farm;
    }

    /// <summary>The map's caption for places without a map point of their own.</summary>
    private static string AreaName(string locationId) => locationId switch
    {
        "Town" => "Thị trấn Pelican",
        "Forest" => "Rừng Cindersap",
        "Mountain" => "Núi",
        "Beach" => "Bãi biển",
        "Desert" => "Sa mạc Calico",
        "Woods" => "Khu rừng bí mật",
        "Sewer" => "Cống ngầm",
        "BugLand" => "Cống ngầm đột biến",
        "WitchSwamp" => "Đầm lầy Phù thủy",
        "Summit" => "Đỉnh núi",
        "Tent" => "Lều của Linus",
        "Hospital" => "Phòng khám",
        "JojaMart" => "JojaMart",
        "SkullCave" => "Hang Đầu lâu",
        _ when locationId.Length > 0 && !locationId.All(char.IsLetterOrDigit) => locationId,
        _ => locationId.Length == 0 ? "" : System.Text.RegularExpressions.Regex.Replace(locationId, "(?<=[a-z])(?=[A-Z])", " ")
    };

    private void DrawMap(float uiScale)
    {
        const float width = 1264f;
        const float height = 880f;
        float scale = Mathf.Min(uiScale, (Screen.width - 24f) / width, (Screen.height - 24f) / height);
        if (scale <= 0f) return;
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - width * scale) / 2,
            (Screen.height - height * scale) / 2, 0), Quaternion.identity, new Vector3(scale, scale, 1));
        Rect frame = new(0, 0, width, 784);
        Rect art = new(32, 32, 1200, 720);
        StardewUiAtlas.DrawGameMenuFrame(frame);
        DrawAtlas(mapTexture, art, new Rect(0, 0, 300, 180));
        int farmType = StartupSession.Farmer?.farmType ?? 1;
        if (farmType is >= 1 and <= 6)
            DrawAtlas(mapTexture, new Rect(art.x, art.y + 172, 524, 244),
                new Rect((farmType - 1) % 2 * 131, 180 + (farmType - 1) / 2 * 61, 131, 61));

        string farm = FarmTitle(profile?.FarmName);
        string locationId = LocationManager.Instance?.CurrentLocation?.LocationName ?? "";
        string location = AreaName(locationId);
        Vector2? marker = null;
        if (locationId is "Farm" or "FarmHouse" or "FarmCave" or "Greenhouse" or "Barn" or "Coop")
        {
            location = farm;
            marker = new Vector2(384, 288);
        }
        else
        {
            if (locationId.StartsWith("UndergroundMine", StringComparison.Ordinal) || locationId == "MineLobby" ||
                int.TryParse(locationId, out _))
                locationId = "Mine";
            foreach (var point in MapPoints)
            {
                if (point.Id != locationId) continue;
                location = point.Name;
                marker = point.Bounds.center;
                break;
            }
            var tile = profile?.PlayerMapTile ?? new Vector2Int(58, 50);
            marker ??= locationId switch
            {
                "Town" when tile.x > 84 && tile.y < 68 => new Vector2(900, 324),
                "Town" when tile.x > 80 && tile.y >= 68 => new Vector2(880, 432),
                "Town" when tile.y <= 42 => new Vector2(712, 256),
                "Town" when tile.y < 76 => new Vector2(700, 352),
                "Town" => new Vector2(728, 436),
                "Forest" when tile.y > 51 => new Vector2(280, 540),
                "Forest" when tile.x < 58 => new Vector2(252, 416),
                "Forest" => new Vector2(436, 428),
                "Mountain" when tile.x < 38 => new Vector2(740, 144),
                "Mountain" when tile.x < 96 => new Vector2(880, 152),
                "Mountain" => new Vector2(1012, 160),
                "Beach" => new Vector2(808, 564),
                _ => null
            };
        }
        if (marker is Vector2 pin)
            characterSheet?.DrawMiniPortrait(new Rect(art.x + pin.x - 32, art.y + pin.y - 32, 64, 60));

        if (!string.IsNullOrEmpty(location))
        {
            float span = Mathf.Clamp(NpcBitmapText.GetStringWidth(location, 2.25f) + 32f, 128f, 1000f);
            float x = (width - span) / 2;
            const float y = 800f;
            StardewUiAtlas.DrawCursorsSprite(new Rect(x - 28, y, 28, 68), new Rect(324, 299, 7, 17));
            StardewUiAtlas.DrawCursorsSprite(new Rect(x, y, span, 68), new Rect(331, 299, 1, 17));
            StardewUiAtlas.DrawCursorsSprite(new Rect(x + span, y, 28, 68), new Rect(332, 299, 7, 17));
            DrawProfileLine(location, new Rect(x, y + 10, span, 46));
        }
        Rect close = new(width - 56, 4, 48, 48);
        if (DrawSpriteButton(close, StardewUiAtlas.UpperRightCloseButtonRect))
        {
            closeMenu?.Invoke();
            return;
        }
        Vector2 mouse = Event.current.mousePosition;
        foreach (var point in MapPoints)
        {
            if (!point.Bounds.Contains(mouse - art.position)) continue;
            DrawTooltip(point.Name ?? farm, width, height);
            break;
        }
        if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
        {
            Event.current.Use();
            if (tabStrip != null) tabStrip.SelectTab(previousNonMapPage);
            else closeMenu?.Invoke();
        }
    }

    private void LayoutRecipes(Dictionary<string, string> definitions)
    {
        recipePages.Clear();
        const int columns = 10;
        const int cellsPerPage = columns * 4;
        var occupied = new bool[cellsPerPage];
        int cell = 0;
        recipePages.Add(new());
        foreach (var recipe in definitions)
        {
            string[] fields = recipe.Value.Split('/');
            if (fields.Length < 5 || !int.TryParse(fields[2].Split(' ')[0], out int tile)) continue;
            bool learnedFromSkill = SkillRecipeRequirement.TryRead(fields[4], out int skill, out int level) &&
                recipeSkillLevels != null && skill < recipeSkillLevels.Length && recipeSkillLevels[skill] >= level;
            bool learnedFromShop = shopRecipes != null && Array.IndexOf(shopRecipes, recipe.Key) >= 0;
            if (fields[4] != "default" && recipe.Key != "Furnace" && !learnedFromSkill && !learnedFromShop) continue;
            bool big = fields[3] == "true";
            while (occupied[cell] || (big && (cell >= cellsPerPage - columns || occupied[cell + columns])))
            {
                if (++cell < cellsPerPage) continue;
                recipePages.Add(new());
                Array.Clear(occupied, 0, occupied.Length);
                cell = 0;
            }
            var bounds = new Rect(48 + cell % columns * 72, 48 + cell / columns * 72, 64, big ? 128 : 64);
            recipePages[^1].Add((recipe.Key, fields[0], tile, big, bounds));
            occupied[cell] = true;
            if (big) occupied[cell + columns] = true;
        }
    }

    private void DrawCrafting(Rect area)
    {
        // A level's recipes are learned on its night screen (Farmer.newLevels): RecipeSkillLevel.
        var snapshot = online?.Snapshot;
        if (!ReferenceEquals(snapshot, recipeSnapshot))
        {
            recipeSnapshot = snapshot;
            recipeLevelsOfSnapshot = snapshot == null ? null : new[]
            {
                snapshot.RecipeSkillLevel(0), snapshot.RecipeSkillLevel(1), snapshot.RecipeSkillLevel(2),
                snapshot.RecipeSkillLevel(3), snapshot.RecipeSkillLevel(4)
            };
        }
        var levels = recipeLevelsOfSnapshot;
        var learned = snapshot?.learnedShopRecipes;
        if (!ReferenceEquals(levels, recipeSkillLevels) || !ReferenceEquals(learned, shopRecipes))
        {
            bool changed = !(levels ?? Array.Empty<int>()).SequenceEqual(recipeSkillLevels ?? Array.Empty<int>()) ||
                !(learned ?? Array.Empty<string>()).SequenceEqual(shopRecipes ?? Array.Empty<string>());
            recipeSkillLevels = levels;
            shopRecipes = learned;
            if (changed && craftingDefinitions != null)
            {
                LayoutRecipes(craftingDefinitions);
                recipePage = Mathf.Clamp(recipePage, 0, recipePages.Count - 1);
            }
        }
        if (Event.current.type == EventType.MouseDown && Event.current.button == 1 && heldCraftingSlot >= 0)
        {
            heldCraftingSlot = -1;
            Event.current.Use();
        }
        string tooltip = null;
        if (recipePages.Count > 0)
        {
            DrawListScroll(new Rect(area.x, area.y, area.width, 296), ref recipePage, recipePages.Count - 1);
            foreach (var recipe in recipePages[recipePage])
            {
                bool unlocked = recipe.Name != "Furnace" ||
                    online?.Snapshot?.milestones?.HasSeen("furnace_blueprint") == true;
                bool canCraft = unlocked && DoesFarmerHaveIngredients(recipe.Ingredients);
                DrawItemTile(recipe.Big ? craftablesTexture : objectsTexture, recipe.Tile, recipe.Bounds,
                    // CraftingPage.draw: not learned = Black * 0.35, missing ingredients = DimGray * 0.4.
                    recipe.Big ? 32 : 16, canCraft ? Color.white
                        : !unlocked ? new Color(0f, 0f, 0f, 0.35f) : new Color(0.41f, 0.41f, 0.41f, 0.4f));
                if (!recipe.Bounds.Contains(Event.current.mousePosition)) continue;
                bool advanced = PlayerPrefs.GetInt("GameMenu.AdvancedCrafting", 0) != 0;
                tooltip = recipe.Name + "\n" + (unlocked ? FormatIngredients(recipe.Ingredients, advanced) :
                    "Clint sẽ mang bản vẽ sau khi bạn khai thác quặng đồng.");
                if (Pressed(recipe.Bounds) && canCraft && !inventoryChangePending && heldCraftingSlot < 0)
                {
                    if (online == null) NpcConversation.ShowNotice("Đăng nhập để chế tạo.");
                    else
                    {
                        inventoryChangePending = true;
                        online.Craft(recipe.Name, FinishInventoryChange);
                    }
                }
            }
        }

        StardewUiAtlas.DrawMenuTile(4, new Rect(0, 328, 64, 64));
        StardewUiAtlas.DrawMenuTile(6, new Rect(64, 328, 736, 64));
        StardewUiAtlas.DrawMenuTile(7, new Rect(800, 328, 64, 64));
        string inventoryTooltip = DrawCraftingInventory();
        tooltip ??= inventoryTooltip;

        Rect trash = new(880, 240, 72, 104);
        bool overTrash = trash.Contains(Event.current.mousePosition);
        StardewUiAtlas.DrawTrashCan(trash, online?.Snapshot?.trashCanLevel ?? 0, overTrash && heldCraftingSlot >= 0);
        IReadOnlyItemSlot held = heldCraftingSlot < 0 ? null : inventory?.GetSlot(heldCraftingSlot);
        if (held?.Data != null && !held.IsEmpty)
        {
            if (Pressed(trash) && !inventoryChangePending && online != null)
            {
                inventoryChangePending = true;
                online.DiscardInventory(heldCraftingSlot, held.Data.itemId, FinishInventoryChange);
                GameAudio.Play("trashcan");
                heldCraftingSlot = -1;
            }
            else
            {
                Vector2 mouse = Event.current.mousePosition;
                Rect item = new(mouse.x + 12, mouse.y + 12, 64, 64);
                DrawSprite(held.Data.GetIcon(), item);
                StardewUiAtlas.DrawStackCount(item, held.Amount, held.Data?.itemId);
            }
        }
        else if (heldCraftingSlot < 0 && tooltip != null)
        {
            DrawTooltip(tooltip, FrameWidth(page), 616);
        }
    }

    private string DrawCraftingInventory()
    {
        if (inventory == null) return null;
        string tooltip = null;
        for (int i = 0; i < InventoryModel.MaxCapacity; i++)
        {
            Rect cell = BackpackGridUI.InventorySlotRect(i);
            cell.y += 328;
            StardewUiAtlas.DrawMenuTilesSprite(cell, StardewUiAtlas.SlotNormalRect);
            if (i >= inventory.UnlockedSlots)
            {
                StardewUiAtlas.DrawMenuTilesSprite(cell, StardewUiAtlas.SlotLockedRect,
                    new Color(1, 1, 1, 0.5f));
                continue;
            }

            IReadOnlyItemSlot slot = inventory.GetSlot(i);
            if (i == heldCraftingSlot)
                StardewUiAtlas.DrawMenuTilesSprite(cell, StardewUiAtlas.SlotSelectedRect);
            else if (slot?.Data != null && !slot.IsEmpty)
            {
                DrawSprite(slot.Data.GetIcon(), new Rect(cell.x + 8, cell.y + 8, 48, 48));
                StardewUiAtlas.DrawStackCount(cell, slot.Amount, slot.Data?.itemId);
                if (cell.Contains(Event.current.mousePosition)) tooltip = slot.Data.displayName;
            }

            if (!Pressed(cell) || inventoryChangePending) continue;
            if (heldCraftingSlot < 0)
            {
                if (slot?.Data != null && !slot.IsEmpty) heldCraftingSlot = i;
                continue;
            }
            if (heldCraftingSlot != i)
            {
                if (online == null) NpcConversation.ShowNotice("Đăng nhập để thay đổi túi đồ.");
                else
                {
                    inventoryChangePending = true;
                    online.SwapInventory(heldCraftingSlot, i, FinishInventoryChange);
                }
            }
            heldCraftingSlot = -1;
        }
        return tooltip;
    }

    private void FinishInventoryChange(string error)
    {
        inventoryChangePending = false;
        if (!string.IsNullOrEmpty(error)) NpcConversation.ShowNotice(error);
    }

    private string FormatIngredients(string encoded, bool showHeldCount)
    {
        string[] tokens = encoded.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        List<string> lines = new();
        for (int i = 0; i + 1 < tokens.Length; i += 2)
        {
            string item = tokens[i] switch
            {
                "388" => "Wood",
                "390" => "Stone",
                "771" => "Fiber",
                "92" => "Sap",
                "382" => "Coal",
                "378" => "Copper Ore",
                "380" => "Iron Ore",
                "384" => "Gold Ore",
                _ when RecipeCategories.IsCategory(tokens[i]) => RecipeCategories.Label(tokens[i]),
                _ => FarmRanchAssets.ItemName(MapStardewIdToItemId(tokens[i])) ?? tokens[i]
            };
            string amount = showHeldCount ? GetCountOfItem(tokens[i]) + "/" + tokens[i + 1] : tokens[i + 1];
            lines.Add(item + " " + amount);
        }
        return string.Join("\n", lines);
    }

    private static readonly string[] CollectionNames =
        { "Hàng đã bán", "Cá", "Cổ vật", "Khoáng vật", "Nấu ăn", "Thành tựu", "Thư từ" };
    private static readonly Color Undiscovered = new(0, 0, 0, 0.2f);
    private const int CollectionPageSize = 70;

    private void DrawCollections(Rect area)
    {
        string tooltip = null;
        int tooltipPrice = -1;
        for (int i = 0; i < CollectionTabs.Length; i++)
        {
            Rect tab = new(i == collectionTab ? -40 : -48, 64 + i * 64, 64, 64);
            StardewUiAtlas.DrawCursorsSprite(tab, CollectionTabs[i]);
            if (tab.Contains(Event.current.mousePosition)) tooltip = CollectionNames[i];
            if (!Pressed(tab) || collectionTab == i) continue;
            collectionTab = i;
            collectionPage = 0;
            GameAudio.Play("smallSelect");
        }

        if (collectionTab == 5)
        {
            string achievementTooltip = DrawAchievements();
            tooltip ??= achievementTooltip;
        }
        else if (collectionTab == 6)
        {
            DrawText("Thư từ", new Rect(48, 56, 680, 44), 2f);
        }
        else
        {
            int[] items = collectionTab switch
            {
                0 => ShippedItems,
                1 => fishItems,
                2 => ArtifactItems,
                3 => MineralItems,
                _ => cookingItems
            };
            DrawCollectionPager(area, items.Length);
            int start = collectionPage * CollectionPageSize;
            for (int i = start; i < Mathf.Min(items.Length, start + CollectionPageSize); i++)
            {
                int tile = items[i];
                int count = GetCollectionCount(tile);
                Rect bounds = CollectionCell(i - start);
                DrawItemTile(objectsTexture, tile, bounds, 16, count > 0 ? Color.white : Undiscovered);
                // CollectionsPage: a piece found but not yet in the museum is marked for donating.
                bool museumTab = collectionTab is 2 or 3;
                bool donated = museumTab && Array.IndexOf(online?.Snapshot?.museumDonations ?? Array.Empty<int>(), tile) >= 0;
                if (museumTab && count > 0 && !donated)
                    GameText.Draw(new Rect(bounds.xMax - 18, bounds.y - 2, 20, 26), "!", GameText.Face.Small, new Color(1f, 0.8f, 0.1f));
                if (bounds.Contains(Event.current.mousePosition))
                {
                    // CollectionsPage.createDescription: a found item shows its price at the bottom.
                    tooltipPrice = count > 0 ? ItemCatalogInfo.ObjectPrice(tile) : -1;
                    string name = collectionTab == 1 && fishNames.TryGetValue(tile, out string fish)
                        ? fish : GetItemName(tile);
                    tooltip = count <= 0 ? "???" : collectionTab switch
                    {
                        0 => $"{name}\nĐã gửi {count}",
                        1 => $"{name}\nĐã câu {count} con",
                        4 => $"{name}\nĐã nấu {count} lần",
                        _ => donated ? $"{name}\nĐã quyên góp cho bảo tàng" : $"{name}\nChưa quyên góp cho bảo tàng"
                    };
                }
            }
        }

        if (tooltip != null) DrawTooltip(tooltip, FrameWidth(page), 616, tooltipPrice);
    }

    private int GetCollectionCount(int tile)
    {
        // Artifacts and minerals: found (held, stored or donated at some point) or not.
        if (collectionTab is 2 or 3)
        {
            int[] found = collectionTab == 2 ? online?.Snapshot?.artifactsFound : online?.Snapshot?.mineralsFound;
            return found != null && Array.IndexOf(found, tile) >= 0 ? 1 : 0;
        }
        // Cooking: Farmer.recipesCooked, by dish index.
        if (collectionTab == 4) return online?.Snapshot?.cooking?.TimesCooked(tile) ?? 0;
        OnlineCollectionCount[] counts = collectionTab switch
        {
            0 => online?.Snapshot?.itemsShipped,
            1 => online?.Snapshot?.fishCaught,
            _ => null
        };
        if (counts == null) return 0;
        string id = tile.ToString();
        string itemId = MapStardewIdToItemId(id);
        int total = 0;
        foreach (var entry in counts)
            if (entry != null && (entry.itemId == id || entry.itemId == itemId))
                total += entry.amount;
        return total;
    }

    private string DrawAchievements()
    {
        int[] earnedIds = online?.Snapshot?.achievements ?? Array.Empty<int>();
        var visible = new List<int>(achievementIds.Length);
        foreach (int id in achievementIds)
        {
            string[] fields = achievementDefinitions[id].Split('^');
            if (fields.Length < 4) continue;
            bool earned = Array.IndexOf(earnedIds, id) >= 0;
            bool visibleBeforeEarned = string.Equals(fields[2], "true", StringComparison.OrdinalIgnoreCase)
                && (fields[3] == "-1" || fields[3].Split(' ').All(value =>
                    int.TryParse(value, out int prerequisite) && Array.IndexOf(earnedIds, prerequisite) >= 0));
            if (earned || visibleBeforeEarned) visible.Add(id);
        }

        DrawCollectionPager(new Rect(32, 36, FrameWidth(page) - 64, 560), visible.Count);
        string tooltip = null;
        int start = collectionPage * CollectionPageSize;
        for (int i = start; i < Mathf.Min(visible.Count, start + CollectionPageSize); i++)
        {
            int id = visible[i];
            bool earned = Array.IndexOf(earnedIds, id) >= 0;
            Rect icon = CollectionCell(i - start);
            StardewUiAtlas.DrawCursorsSprite(icon, new Rect(192, 128, 64, 64),
                earned ? Color.white : Undiscovered);
            if (earned)
            {
                int medal = new System.Random(id).Next(12);
                StardewUiAtlas.DrawCursorsSprite(new Rect(icon.x + 16, icon.y + 20, 32, 32),
                    new Rect(256 + medal % 6 * 32, 128 + medal / 6 * 32, 32, 32));
            }
            if (icon.Contains(Event.current.mousePosition))
            {
                string[] fields = achievementDefinitions[id].Split('^');
                tooltip = fields[0] + "\n" + fields[1];
            }
        }
        return tooltip;
    }

    private static Rect CollectionCell(int index) => new(48 + index % 10 * 68, 48 + index / 10 * 68, 64, 64);

    private void DrawCollectionPager(Rect area, int count)
    {
        int maximum = Mathf.Max(0, (count - 1) / CollectionPageSize);
        collectionPage = Mathf.Clamp(collectionPage, 0, maximum);
        HandleScroll(area, ref collectionPage, maximum);
        if (collectionPage > 0 && DrawSpriteButton(new Rect(48, 536, 48, 44), new Rect(352, 495, 12, 11)))
            collectionPage--;
        if (collectionPage < maximum && DrawSpriteButton(new Rect(704, 536, 48, 44), new Rect(365, 495, 12, 11)))
            collectionPage++;
    }

    private static readonly string[] OptionRows =
    {
        "Chung", "Hiện chân dung", "Hiện chân dung người bán", "Hiện thông tin chế tạo nâng cao",
        "Âm thanh", "Âm lượng chung", "Âm lượng nhạc", "Âm lượng hiệu ứng", "Âm lượng môi trường", "Âm lượng bước chân",
        "Đồ họa", "Toàn màn hình", "Đồng bộ dọc (VSync)"
    };

    private void DrawOptions(Rect area)
    {
        const int visible = 7;
        DrawListScroll(area, ref optionsOffset, OptionRows.Length - visible);
        for (int row = 0; row < visible; row++)
        {
            int option = optionsOffset + row;
            string label = OptionRows[option];
            float y = 48 + row * 74;
            switch (option)
            {
                case 0 or 4 or 10:
                    DrawText(label + ":", new Rect(48, y + 4, 760, 52), 2.4f);
                    break;
                case 1:
                    DrawPreference(label, y, "GameMenu.ShowPortraits", true);
                    break;
                case 2:
                    DrawPreference(label, y, "GameMenu.ShowMerchantPortraits", true);
                    break;
                case 3:
                    DrawPreference(label, y, "GameMenu.AdvancedCrafting", false);
                    break;
                case 5:
                    DrawVolume(option, label, y, AudioListener.volume, value =>
                    {
                        AudioListener.volume = value;
                        PlayerPrefs.SetFloat("GameMenu.Volume", value);
                    });
                    break;
                case >= 6 and <= 9:
                    var channel = (GameAudio.Channel)(option - 6);
                    DrawVolume(option, label, y, GameAudio.GetChannelVolume(channel),
                        value => GameAudio.SetChannelVolume(channel, value));
                    break;
                case 11:
                    if (DrawOptionCheckbox(label, y, Screen.fullScreen))
                    {
                        bool fullscreen = !Screen.fullScreen;
                        Screen.fullScreen = fullscreen;
                        SavePreference("GameMenu.Fullscreen", fullscreen);
                    }
                    break;
                case 12:
                    if (DrawOptionCheckbox(label, y, QualitySettings.vSyncCount > 0))
                    {
                        QualitySettings.vSyncCount = QualitySettings.vSyncCount == 0 ? 1 : 0;
                        SavePreference("GameMenu.VSync", QualitySettings.vSyncCount > 0);
                    }
                    break;
            }
        }

        if (Event.current.type == EventType.MouseUp && activeSlider >= 0)
        {
            activeSlider = -1;
            PlayerPrefs.Save();
        }
    }

    private void DrawPreference(string label, float y, string key, bool fallback)
    {
        bool enabled = PlayerPrefs.GetInt(key, fallback ? 1 : 0) != 0;
        if (DrawOptionCheckbox(label, y, enabled)) SavePreference(key, !enabled);
    }

    private static void SavePreference(string key, bool enabled)
    {
        PlayerPrefs.SetInt(key, enabled ? 1 : 0);
        PlayerPrefs.Save();
    }

    private bool DrawOptionCheckbox(string label, float y, bool enabled)
    {
        StardewUiAtlas.DrawCursorsSprite(new Rect(48, y + 4, 36, 36),
            new Rect(enabled ? 236 : 227, 425, 9, 9));
        DrawText(label, new Rect(96, y + 8, 712, 44), 2f);
        if (!Pressed(new Rect(48, y, 760, 56))) return false;
        GameAudio.Play("drumkit6");
        return true;
    }

    private void DrawVolume(int option, string label, float y, float value, Action<float> change)
    {
        DrawText(label, new Rect(48, y + 9, 252, 40), 1.8f);
        Rect slider = new(310, y + 8, 440, 24);
        StardewUiAtlas.DrawTextureBox(slider, StardewUiAtlas.Cursors,
            new Rect(403, 383, 6, 6), Color.white, 4f, false);
        StardewUiAtlas.DrawCursorsSprite(new Rect(slider.x + (slider.width - 40) * value, slider.y, 40, 24),
            new Rect(420, 441, 10, 6));
        DrawText(Mathf.RoundToInt(value * 100) + "%", new Rect(766, y + 9, 72, 40), 1.6f);
        Event current = Event.current;
        bool start = Pressed(new Rect(slider.x, y, slider.width, 48));
        if (start) activeSlider = option;
        if (start || (activeSlider == option && current.type == EventType.MouseDrag))
        {
            change(Mathf.Clamp01((current.mousePosition.x - slider.x - 20) / (slider.width - 40)));
            if (!start) current.Use();
        }
    }

    private void DrawExit()
    {
        Rect title = new((FrameWidth(page) - 304) / 2, 160, 304, 96);
        Rect desktop = new((FrameWidth(page) - 352) / 2, 296, 352, 96);
        if (DrawExitButton(title, pendingExit == 1 ? "Xác nhận về màn hình chính" : "Về màn hình chính"))
        {
            if (pendingExit == 1)
            {
                closeMenu?.Invoke();
                StartupSession.ReturnToTitle();
            }
            else pendingExit = 1;
        }
        if (DrawExitButton(desktop, pendingExit == 2 ? "Xác nhận thoát game" : "Thoát game"))
        {
            if (pendingExit == 2)
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
            else pendingExit = 2;
        }
    }

    private bool DrawExitButton(Rect bounds, string label)
    {
        StardewUiAtlas.DrawTextureBox(bounds, StardewUiAtlas.Cursors,
            new Rect(432, 439, 9, 9), bounds.Contains(Event.current.mousePosition) ?
                new Color(0.96f, 0.87f, 0.7f) : Color.white, 4f);
        DrawProfileLine(label, new Rect(bounds.x + 16, bounds.y + 36, bounds.width - 32, 44));
        if (!Pressed(bounds)) return false;
        GameAudio.Play("smallSelect");
        return true;
    }

    private void DrawListScroll(Rect area, ref int offset, int maximum)
    {
        if (maximum <= 0) return;
        HandleScroll(area, ref offset, maximum);
        float x = FrameWidth(page) + 16;
        Rect up = new(x, area.y, 44, 48);
        Rect down = new(x, area.yMax - 48, 44, 48);
        if (DrawSpriteButton(up, new Rect(421, 459, 11, 12))) offset = Mathf.Max(0, offset - 1);
        if (DrawSpriteButton(down, new Rect(421, 472, 11, 12))) offset = Mathf.Min(maximum, offset + 1);
        Rect track = new(x + 10, up.yMax + 4, 24, down.y - up.yMax - 8);
        StardewUiAtlas.DrawTextureBox(track, StardewUiAtlas.Cursors, new Rect(403, 383, 6, 6),
            Color.white, 4f, false);
        Event current = Event.current;
        bool start = Pressed(track);
        if (start) draggingScroll = true;
        if (start || (draggingScroll && current.type == EventType.MouseDrag))
        {
            float position = (current.mousePosition.y - track.y - 20) / (track.height - 40);
            offset = Mathf.RoundToInt(Mathf.Clamp01(position) * maximum);
            if (!start) current.Use();
        }
        if (current.type == EventType.MouseUp) draggingScroll = false;
        StardewUiAtlas.DrawCursorsSprite(new Rect(track.x, track.y + (track.height - 40) * offset / maximum, 24, 40),
            new Rect(435, 463, 6, 10));
    }

    private static bool DrawSpriteButton(Rect bounds, Rect sprite)
    {
        StardewUiAtlas.DrawCursorsSprite(bounds, sprite);
        if (!Pressed(bounds)) return false;
        GameAudio.Play("smallSelect");
        return true;
    }

    private static bool Pressed(Rect bounds)
    {
        Event current = Event.current;
        if (current.type != EventType.MouseDown || current.button != 0 ||
            !bounds.Contains(current.mousePosition)) return false;
        current.Use();
        return true;
    }

    private static void HandleScroll(Rect area, ref int offset, int maximum)
    {
        Event current = Event.current;
        if (current.type != EventType.ScrollWheel || !area.Contains(current.mousePosition)) return;
        offset = Mathf.Clamp(offset + (current.delta.y > 0 ? 1 : -1), 0, maximum);
        current.Use();
    }

    private void DrawTooltip(string value, float width, float height, int price = -1)
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(value)) return;
        int split = value.IndexOf('\n');
        GameText.DrawTooltip(split < 0 ? value : value.Substring(0, split),
            split < 0 ? null : value.Substring(split + 1), width, height, null, null, price);
    }

    private void DrawBoldTooltip(string value, float width, float height)
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(value)) return;
        string[] lines = value.Split('\n');
        const float scale = 1.65f, horizontalPadding = 20f, verticalPadding = 16f, gap = 16f;
        float maxWidth = Mathf.Min(460f, width);
        float measuredWidth = lines.Max(line => NpcBitmapText.GetStringWidth(line, scale));
        float w = Mathf.Clamp(Mathf.Ceil(measuredWidth + 2f * horizontalPadding + 8f), 112f, maxWidth);
        float textWidth = w - 2f * horizontalPadding;
        float textHeight = NpcBitmapText.MeasureWrappedHeight(value, textWidth, scale);
        float h = Mathf.Min(height, Mathf.Ceil(textHeight + 2f * verticalPadding));
        Vector2 mouse = Event.current.mousePosition;
        float x = mouse.x + gap + w <= width ? mouse.x + gap : mouse.x - w - gap;
        float y = mouse.y + gap + h <= height ? mouse.y + gap : mouse.y - h - gap;
        Rect bounds = new(Mathf.Clamp(x, 0f, width - w), Mathf.Clamp(y, 0f, height - h), w, h);
        StardewUiAtlas.DrawTextureBox(bounds, StardewUiAtlas.Cursors, new Rect(384, 373, 18, 18),
            Color.white, 4f, false);
        DrawText(value, new Rect(bounds.x + horizontalPadding, bounds.y + verticalPadding,
            textWidth, h - 2f * verticalPadding), scale);
    }

    private static void DrawAtlas(Texture2D atlas, Rect destination, Rect source, Color? tint = null)
    {
        if (atlas == null || source.x < 0 || source.y < 0 || source.xMax > atlas.width ||
            source.yMax > atlas.height || Event.current.type != EventType.Repaint) return;
        Color previous = GUI.color;
        if (tint.HasValue) GUI.color = tint.Value;
        GUI.DrawTextureWithTexCoords(destination, atlas, StardewUiAtlas.ToUv(source, atlas.width, atlas.height));
        GUI.color = previous;
    }

    private static void DrawItemTile(Texture2D atlas, int id, Rect destination, int tileHeight, Color tint)
    {
        if (atlas == null || atlas.width < 16 || id < 0) return;
        int columns = atlas.width / 16;
        DrawAtlas(atlas, destination, new Rect(id % columns * 16, id / columns * tileHeight, 16, tileHeight), tint);
    }

    private void DrawText(string value, Rect bounds, float scale, bool centered = false)
        => NpcBitmapText.Draw(font, bounds, NpcNames.Localize(value), scale, centered);

    private static void DrawSprite(Sprite sprite, Rect destination)
    {
        if (sprite == null || sprite.texture == null) return;
        Texture2D texture = sprite.texture;
        Rect pixels = sprite.textureRect;
        GUI.DrawTextureWithTexCoords(destination, texture,
            new Rect(pixels.x / texture.width, pixels.y / texture.height,
                pixels.width / texture.width, pixels.height / texture.height));
    }

    private static void DrawNpcMugshot(NpcDefinition npc, Rect destination)
    {
        if (npc.animationFrames == null || npc.animationFrames.Length == 0) return;
        DrawAtlas(npc.animationFrames[0]?.texture, destination, new Rect(0, 0, 16, 24));
    }

    private static string GetItemName(int tileId)
    {
        return tileId switch
        {
            24 => "Parsnip",
            188 => "Green Bean",
            190 => "Cauliflower",
            192 => "Potato",
            388 => "Wood",
            390 => "Stone",
            771 => "Fiber",
            92 => "Sap",
            382 => "Coal",
            378 => "Copper Ore",
            380 => "Iron Ore",
            384 => "Gold Ore",
            16 => "Wild Horseradish",
            18 => "Daffodil",
            20 => "Leek",
            22 => "Dandelion",
            88 => "Coconut",
            90 => "Cactus Fruit",
            128 => "Pufferfish",
            129 => "Anchovy",
            130 => "Tuna",
            131 => "Sardine",
            132 => "Bream",
            136 => "Largemouth Bass",
            137 => "Smallmouth Bass",
            138 => "Rainbow Trout",
            139 => "Salmon",
            140 => "Walleye",
            60 => "Emerald",
            62 => "Aquamarine",
            64 => "Ruby",
            66 => "Amethyst",
            68 => "Topaz",
            70 => "Jade",
            72 => "Diamond",
            74 => "Prismatic Shard",
            80 => "Quartz",
            82 => "Fire Quartz",
            194 => "Fried Egg",
            195 => "Omelet",
            196 => "Salad",
            197 => "Cheese Cauliflower",
            _ => ItemNames.Get("object_" + tileId) ?? "Vật phẩm #" + tileId
        };
    }

    private static string MapStardewIdToItemId(string id)
    {
        return id switch
        {
            "388" => "wood",
            "390" => "stone",
            "771" => "fiber",
            "382" => "coal",
            "378" => "copper_ore",
            "380" => "iron_ore",
            "384" => "gold_ore",
            "24" => "parsnip",
            "188" => "green_bean",
            "190" => "cauliflower",
            "192" => "potato",
            _ when id.StartsWith("(BC)", StringComparison.Ordinal) => "big_craftable_" + id.Substring(4),
            _ when id.StartsWith("(O)", StringComparison.Ordinal) => MapStardewIdToItemId(id.Substring(3)),
            _ => "object_" + id
        };
    }

    private int GetCountOfItem(string id)
    {
        if (inventory == null) return 0;
        string mappedId = MapStardewIdToItemId(id);
        int total = 0;
        for (int slotIndex = 0; slotIndex < inventory.UnlockedSlots; slotIndex++)
        {
            IReadOnlyItemSlot slot = inventory.GetSlot(slotIndex);
            if (slot?.Data == null || slot.IsEmpty) continue;
            string held = ItemQuality.BaseId(slot.Data.itemId);
            bool match = RecipeCategories.IsCategory(id)
                ? RecipeCategories.Matches(id, held)
                : string.Equals(held, mappedId, StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(held, id, StringComparison.OrdinalIgnoreCase);
            if (match) total += slot.Amount;
        }
        return total;
    }

    private bool DoesFarmerHaveIngredients(string recipeIngredients)
    {
        if (inventory == null) return false;
        string[] tokens = recipeIngredients.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i + 1 < tokens.Length; i += 2)
        {
            if (!int.TryParse(tokens[i + 1], out int required)) continue;
            if (GetCountOfItem(tokens[i]) < required) return false;
        }
        return true;
    }
}
