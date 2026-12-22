using UnityEngine;

/// <summary>SkillsPage: the farmer, the five skills with their professions, and the special items.</summary>
public sealed partial class GameMenuPagesUI
{
    private static readonly string[] SkillNames =
        { "Trồng trọt", "Khai khoáng", "Hái lượm", "Câu cá", "Chiến đấu" };
    // Farmer's skill numbers in the page's order.
    private static readonly int[] SkillOrder = { 0, 3, 2, 1, 4 };
    private static readonly Rect[] SkillIcons =
        { new(10, 428, 10, 10), new(30, 428, 10, 10), new(60, 428, 10, 10), new(20, 428, 10, 10), new(120, 428, 10, 10) };
    private static readonly int[] PanelFrames = { 0, 1, 0, 2 };
    private const float BarLeft = 384f;

    private int panelIndex;
    private float panelTimer;

    private void DrawSkills()
    {
        AnimatePanel();
        DrawFarmer(new Vector2(52f, 72f), new Vector2(84f, 104f), PanelFrames[panelIndex]);
        DrawCentered(profile?.PlayerName, 116f, 268f, GameText.Face.Small, GameText.Shadow.None);
        DrawCentered(FarmerTitle(Snapshot), 116f, 296f, GameText.Face.Small, GameText.Shadow.None);

        var stats = LocationManager.LocalFarmerComponent<NetworkCharacterStats>();
        string title = null, text = null;
        int hoveredProfession = -1;
        Rect professionBar = default;
        for (int row = 0; row < SkillNames.Length; row++)
        {
            int skill = SkillOrder[row];
            // Farmer.FarmingLevel etc.: the level reached plus food buffs (green number while buffed).
            int added = SkillBuff(stats, skill);
            int level = (Snapshot?.SkillLevel(skill) ?? 0) + added;
            float y = 60f + row * 56f;
            GameText.DrawAt(new Vector2(324f - GameText.Measure(SkillNames[row], GameText.Face.Small), y + 8f), SkillNames[row],
                GameText.Face.Small, shadow: GameText.Shadow.None);
            StardewUiAtlas.DrawCursorsSprite(new Rect(328f, y + 4f, 40f, 40f), SkillIcons[row], new Color(0f, 0f, 0f, 0.3f));
            StardewUiAtlas.DrawCursorsSprite(new Rect(332f, y, 40f, 40f), SkillIcons[row]);
            // skillAreas: the name says what the levels give.
            if (level > 0 && new Rect(212f, y, 148f, 36f).Contains(mouse)) (title, text) = (SkillNames[row], SkillAreaText(skill, level));

            for (int column = 0; column < 10; column++)
            {
                bool milestone = column % 5 == 4, filled = column < level;
                Rect empty = milestone ? new Rect(145, 338, 14, 9) : new Rect(129, 338, 8, 9), source = empty;
                if (filled) source.x += empty.width;
                var bar = new Rect(BarLeft + column * 36f + (column > 4 ? 24f : 0f), y, empty.width * 4f, 36f);
                // skillBars: a reached 5 or 10 tells its profession, once one is chosen.
                int profession = milestone && filled ? ProfessionFor(Snapshot, skill, column + 1) : -1;
                if (profession >= 0 && bar.Contains(mouse))
                {
                    (title, text) = NightResultsMenu.ProfessionText(profession);
                    (hoveredProfession, professionBar) = (profession, bar);
                    continue;
                }
                StardewUiAtlas.DrawCursorsSprite(new Rect(bar.x - 4f, bar.y + 4f, bar.width, bar.height), empty, new Color(0f, 0f, 0f, 0.35f));
                StardewUiAtlas.DrawCursorsSprite(bar, source, new Color(1f, 1f, 1f, filled ? 1f : 0.65f));
            }
            DrawLevelNumber(level, added > 0, 820f, y + 16f);
        }
        // The hovered profession: its icon in a box over the bar.
        if (hoveredProfession >= 0)
        {
            StardewUiAtlas.DrawTextureBox(new Rect(professionBar.x - 24f, professionBar.y - 32f, 96f, 96f), StardewUiAtlas.MenuTiles,
                StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f);
            StardewUiAtlas.DrawCursorsSprite(new Rect(professionBar.x - 8f, professionBar.y - 16f, 64f, 64f),
                new Rect(hoveredProfession % 6 * 16, 624 + hoveredProfession / 6 * 16, 16, 16));
        }

        StardewUiAtlas.DrawGameMenuFrame(new Rect(48f, 404f, 784f, 170f));
        DrawBorderLabel("Vật phẩm đặc biệt", 112f, 340f);
        string special = DrawSpecialItems();
        if (text == null && special != null) text = special;
        if (text != null) GameText.DrawTooltip(title, text, corner.x, corner.y);
    }

    /// <summary>The farmer walks on the spot while the mouse is on the picture.</summary>
    private void AnimatePanel()
    {
        if (!new Rect(64f, 72f, 128f, 192f).Contains(mouse))
        {
            panelIndex = 0;
            return;
        }
        panelTimer -= ticks * 1000f / 60f;
        if (panelTimer > 0f || ticks <= 0f) return;
        panelIndex = (panelIndex + 1) % PanelFrames.Length;
        panelTimer = 150f;
    }

    /// <summary>IClickableMenu.drawBorderLabel.</summary>
    private static void DrawBorderLabel(string text, float x, float y)
    {
        float width = (int)GameText.Measure(text, GameText.Face.Small);
        y += 52f;
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y, 24f, 64f), new Rect(256, 267, 6, 16));
        StardewUiAtlas.DrawCursorsSprite(new Rect(x + 24f, y, width, 64f), new Rect(262, 267, 1, 16));
        StardewUiAtlas.DrawCursorsSprite(new Rect(x + 24f + width, y, 24f, 64f), new Rect(263, 267, 6, 16));
        GameText.DrawAt(new Vector2(x + 24f, y + 20f), text, GameText.Face.Small);
    }

    /// <summary>
    /// The things that are kept outside the bag, each in its own of eleven places 61 px apart. The
    /// spring onions' lesson and the Key To The Town are not in the game.
    /// </summary>
    private string DrawSpecialItems()
    {
        string hovered = null;
        var milestones = Snapshot?.milestones;
        Draw(0, milestones?.HasSeen("canUnderstandDwarves") == true, new Rect(129, 320, 16, 16), "Hướng dẫn tiếng Người Lùn");
        Draw(1, milestones?.HasSeen("rustyKey") == true, new Rect(145, 320, 16, 16), "Chìa khóa gỉ");
        Draw(2, milestones?.HasSeen("hasClubCard") == true, new Rect(161, 320, 16, 16), "Thẻ câu lạc bộ");
        Draw(3, milestones?.HasSeen("SecretNote20_done") == true, new Rect(176, 320, 16, 16), "Bùa may mắn");
        Draw(4, Snapshot?.HasClaimedMineChest(120) == true, new Rect(192, 320, 16, 16), "Chìa khóa đầu lâu");
        Draw(5, (Snapshot?.dailyEvents?.CompletedOn("magnifying_glass") ?? 0) > 0, new Rect(208, 320, 16, 16), "Kính lúp");
        Draw(6, milestones?.HasSeen("hasDarkTalisman") == true, new Rect(225, 320, 16, 16), "Bùa hắc ám");
        Draw(7, milestones?.HasSeen(WizardMagic.MagicInkFlag) == true, new Rect(241, 320, 16, 16), "Mực phép");
        Draw(8, milestones?.HasSeen("2120303") == true, new Rect(192, 336, 16, 16), "Kiến thức của gấu");
        return hovered;

        void Draw(int place, bool owned, Rect source, string name)
        {
            var bounds = new Rect(96f + 61f * place, 452f, 64f, 64f);
            if (!owned) return;
            DrawShadowed(bounds, source);
            if (bounds.Contains(mouse)) hovered = name;
        }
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

    /// <summary>Farmer.Level.</summary>
    private static int FarmerLevel(OnlineGameSnapshot snapshot)
    {
        int level = 0;
        for (int skill = 0; skill < 5; skill++) level += snapshot?.SkillLevel(skill) ?? 0;
        return level / 2;
    }

    /// <summary>
    /// Farmer.getTitle by Farmer.Level, half the sum of the skill levels (buffs not counted; luck is 0 here).
    /// </summary>
    private static string FarmerTitle(OnlineGameSnapshot snapshot)
    {
        int level = FarmerLevel(snapshot);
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
}
