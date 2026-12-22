using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The town calendar outside Pierre's (Town action tile 41, 56: "Billboard 1"), drawn like
/// Menus/Billboard with dailyQuest = false: the season's 28 days with festivals and villagers'
/// birthdays, past days greyed and today outlined in blue. Layout is in the original's 4x pixels.
/// </summary>
internal sealed class CalendarBillboard : MonoBehaviour
{
    // Town Buildings actions: "Billboard 1" (calendar) at (41, 56), "Billboard 3" (Help Wanted) at (42, 56).
    private const int CalendarTileX = 41, QuestBoardTileX = 42, BoardTileY = 56;
    private const float Height = 198f * 4f;
    private float Width => questBoard ? 338f * 4f : 301f * 4f;
    private bool questBoard;
    private static readonly string[] Seasons = { "Mùa xuân", "Mùa hè", "Mùa thu", "Mùa đông" };

    // NPC birthdays (season 0-3, day). Dwarf, Sandy and Krobus are only marked once the farmer has met them.
    private static readonly (string Name, int Season, int Day)[] Birthdays =
    {
        ("Kent", 0, 4), ("Lewis", 0, 7), ("Vincent", 0, 10), ("Haley", 0, 14), ("Pam", 0, 18),
        ("Shane", 0, 20), ("Pierre", 0, 26), ("Emily", 0, 27),
        ("Jas", 1, 4), ("Gus", 1, 8), ("Maru", 1, 10), ("Alex", 1, 13), ("Sam", 1, 17),
        ("Demetrius", 1, 19), ("Dwarf", 1, 22), ("Willy", 1, 24),
        ("Penny", 2, 2), ("Elliott", 2, 5), ("Jodi", 2, 11), ("Abigail", 2, 13), ("Sandy", 2, 15), ("Marnie", 2, 18),
        ("Robin", 2, 21), ("George", 2, 24),
        ("Krobus", 3, 1), ("Linus", 3, 3), ("Caroline", 3, 7), ("Sebastian", 3, 10), ("Harvey", 3, 14), ("Wizard", 3, 17),
        ("Evelyn", 3, 20), ("Leah", 3, 23), ("Clint", 3, 26)
    };

    private sealed class Day
    {
        public string Festival = "";
        public bool NightMarket;
        public string Birthday = "";
        public Sprite Villager;
    }

    private static CalendarBillboard instance;
    private readonly Day[] days = new Day[28];
    private Texture2D billboard;
    private int season, year, today;
    // Billboard with dailyQuest: today's posting stays on the board after it is taken.
    private OnlineDailyQuest posting;
    private bool accepting, overAccept;
    private readonly MenuTicks clock = new();
    private readonly MenuComponent closeButton = MenuComponent.CloseButton(0f, 0f, 0f);

    internal static bool IsOpen => instance != null && instance.enabled;

    /// <summary>Opens the calendar when the farmer acts on it in Town.</summary>
    internal static bool TryOpen(Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        if (LocationManager.Instance?.CurrentLocation?.LocationName != "Town") return false;
        bool calendar = NpcShop.HitActionTile(pointer, standing, facing, CalendarTileX, BoardTileY);
        bool quests = !calendar && NpcShop.HitActionTile(pointer, standing, facing, QuestBoardTileX, BoardTileY);
        if (!calendar && !quests) return false;
        if (instance == null)
        {
            var host = new GameObject("CalendarBillboard");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<CalendarBillboard>();
        }
        instance.questBoard = quests;
        instance.Build();
        var online = FindFirstObjectByType<OnlineGameState>();
        if (quests) QuestPlaces.CheckBoard(online);
        instance.posting = QuestJournalSource.TodaysPosting(online?.Snapshot);
        instance.enabled = true;
        GameAudio.Play("bigSelect");
        InputController.SuppressWorldUseAfterModal();
        return true;
    }

    internal static void Close()
    {
        if (!IsOpen) return;
        instance.enabled = false;
        GameAudio.Play("bigDeSelect");
        InputController.SuppressWorldUseAfterModal();
    }

    private void Build()
    {
        var catalog = Resources.Load<NpcCatalog>("NpcCatalog");
        billboard = catalog != null ? catalog.billboard : null;
#if UNITY_EDITOR
        if (billboard == null)
            billboard = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Content/LooseSprites/Billboard.png");
#endif
        int absolute = Mathf.Max(1, FarmDayClock.Instance?.Day ?? 1);
        season = (absolute - 1) / 28 % 4;
        year = (absolute - 1) / 112 + 1;
        today = (absolute - 1) % 28 + 1;
        for (int i = 0; i < days.Length; i++) days[i] = new Day();

        foreach (var entry in DailyEventAssets.Calendar.Events)
        {
            if (entry.kind != "festival") continue;
            int dayOfYear = (entry.day - 1) % 112;
            if (dayOfYear / 28 != season) continue;
            int dayOfMonth = dayOfYear % 28;
            // The Night Market runs three nights (winter 15-17) and gets its own marker.
            if (entry.id == "night_market")
                for (int d = dayOfMonth; d < Mathf.Min(28, dayOfMonth + 3); d++) days[d].NightMarket = true;
            else days[dayOfMonth].Festival = entry.title;
        }

        var sprites = new Dictionary<string, Sprite>();
        var online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        var doors = Resources.Load<MapDoorCatalog>("MapDoorCatalog");
        if (catalog != null)
            foreach (var npc in catalog.characters)
            {
                // NPC.getMugShotSourceRect: the top 16x24 of the first frame, cut from the sheet itself
                // (some imported sheets, like Haley's, were auto-sliced into whole-row sprites).
                Texture2D sheet = npc?.animationFrames != null && npc.animationFrames.Length > 0
                    ? npc.animationFrames[0]?.texture : null;
                if (sheet != null && sheet.width >= 16 && sheet.height >= 24)
                    sprites[npc.name] = AtlasSprites.FromTop(sheet, 0, 0, 16, 24, new Vector2(0.5f, 0f));
            }
        foreach (string name in new[] { "Krobus", "Dwarf" })
            if (doors?.SceneSheet(name) is Texture2D sheet && sheet.width >= 16 && sheet.height >= 24)
                sprites[name] = AtlasSprites.FromTop(sheet, 0, 0, 16, 24, new Vector2(0.5f, 0f));
        foreach (var (name, birthdaySeason, day) in Birthdays)
        {
            if (birthdaySeason != season ||
                name is "Dwarf" or "Sandy" or "Krobus" && online?.GetNpcFriendship(name) == null) continue;
            // Billboard: a festival hides the birthday, the villager's picture with it. Kent comes home in the second year.
            if (days[day - 1].Festival.Length > 0 || name == "Kent" && year < 2) continue;
            days[day - 1].Birthday = "Sinh nhật của " + NpcNames.Of(name);
            sprites.TryGetValue(name, out days[day - 1].Villager);
        }
    }

    private void Update()
    {
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
            GameKeys.Pressed(GameKey.Interact) ||
            Mouse.current?.rightButton.wasPressedThisFrame == true ||
            Gamepad.current?.buttonEast.wasPressedThisFrame == true)
            Close();
    }

    private void OnGUI()
    {
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            StardewUiAtlas.DrawFade(0.75f);
            GUI.matrix *= Matrix4x4.Translate(new Vector2((int)(HudCanvas.Width / 2f - Width / 2f), (int)(HudCanvas.Height / 2f - Height / 2f)));
            Vector2 mouse = Event.current.mousePosition;
            // Billboard's own place for upperRightCloseButton.
            closeButton.Bounds.position = new Vector2(Width - 20f, 0f);
            if (closeButton.Clicked()) { Close(); return; }
            string hover = "";
            if (questBoard) DrawHelpWanted(mouse);
            else hover = DrawCalendar(mouse);
            closeButton.Hover(mouse, clock.Next(), 0.5f);
            closeButton.Draw();
            if (hover.Length == 0) return;
            Vector2 corner = BagCursor.ScreenCorner();
            GameText.DrawHoverText(hover, GameText.Face.Dialogue, corner.x, corner.y);
        }
        finally { HudCanvas.End(previous); }
    }

    /// <summary>Game1.dialogueButtonScale.</summary>
    private static float ButtonScale => 16f * Mathf.Sin(Time.unscaledTime * 1000f % 1570f / 500f);

    /// <summary>Billboard.draw and performHoverAction of the calendar; gives the text of the day under the mouse.</summary>
    private string DrawCalendar(Vector2 mouse)
    {
        string hover = "";
        DrawBillboard(new Rect(0f, 0f, Width, Height), new Rect(0, 198, 301, 198));
        GameText.DrawAt(new Vector2(160f, 80f), Seasons[season], GameText.Face.Dialogue, shadow: GameText.Shadow.None);
        GameText.DrawAt(new Vector2(448f, 80f), "Năm " + year, GameText.Face.Dialogue, shadow: GameText.Shadow.None);
        for (int i = 0; i < days.Length; i++)
        {
            var day = days[i];
            var cell = new Rect(152f + i % 7 * 128f, 200f + i / 7 * 128f, 124f, 124f);
            if (cell.Contains(mouse))
                hover = day.Birthday.Length > 0 ? day.Birthday + (day.NightMarket ? "\nChợ Đêm" : "")
                    : day.Festival.Length > 0 ? day.Festival : day.NightMarket ? "Chợ Đêm" : "";
            if (Event.current.type != EventType.Repaint) continue;
            float bob = ButtonScale / 2f;
            if (day.NightMarket) DrawFloating(StardewUiAtlas.Cursors, new Vector2(cell.x + 12f, cell.y + 60f - bob), new Rect(346, 392, 8, 8));
            else if (day.Festival.Length > 0)
                DrawFloating(billboard, new Vector2(cell.x + 40f, cell.y + 56f - bob), new Rect(1 + (int)(Time.unscaledTime * 1000f % 600f / 100f) * 14, 398, 14, 12));
            if (day.Villager != null) DrawSprite(new Rect(cell.x + 48f, cell.y + 28f, 64f, 96f), day.Villager);
            if (today > i + 1)
            {
                GUI.color = new Color(0.5f, 0.5f, 0.5f, 0.25f);
                GUI.DrawTexture(cell, Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            else if (today == i + 1)
            {
                int grow = (int)(ButtonScale / 2f);
                StardewUiAtlas.DrawTextureBox(new Rect(cell.x - grow, cell.y - grow, cell.width + grow * 2f, cell.height + grow * 2f),
                    StardewUiAtlas.Cursors, new Rect(379, 357, 3, 3), Color.blue, 4f, false);
            }
        }
        return hover;
    }

    /// <summary>Utility.drawWithShadow: 35% black, 4 px left and down.</summary>
    private static void DrawFloating(Texture2D sheet, Vector2 at, Rect source)
    {
        var place = new Rect(at, source.size * 4f);
        StardewUiAtlas.DrawSheet(sheet, new Rect(at.x - 4f, at.y + 4f, place.width, place.height), source, new Color(0f, 0f, 0f, 0.35f));
        StardewUiAtlas.DrawSheet(sheet, place, source);
    }

    /// <summary>
    /// Billboard.draw with dailyQuestBoard: the posting's description and the "Accept Quest" button
    /// (Billboard.receiveLeftClick), or Billboard_NothingPosted.
    /// </summary>
    private void DrawHelpWanted(Vector2 mouse)
    {
        DrawBillboard(new Rect(0f, 0f, Width, Height), new Rect(0, 0, 338, 198));
        if (posting == null)
        {
            GameText.DrawAt(new Vector2(384f, 320f), QuestTextRenderer.String("Billboard_NothingPosted"), GameText.Face.Dialogue, shadow: GameText.Shadow.None);
            return;
        }
        GameText.Draw(new Rect(352f, 256f, 640f, 500f), QuestTextRenderer.Description(posting.description), GameText.Face.Dialogue, leftShadow: true);
        var online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        if (online == null || QuestJournalSource.TodaysPosting(online.Snapshot) == null) return;
        string label = QuestTextRenderer.String("AcceptQuest");
        var button = new Rect(Width / 2f - 128f, Height - 128f, GameText.Measure(label, GameText.Face.Dialogue) + 24f, GameText.LineHeight(GameText.Face.Dialogue) + 24f);
        bool hovered = button.Contains(mouse);
        if (Event.current.type == EventType.Repaint)
        {
            if (hovered && !overAccept) GameAudio.Play("Cowboy_gunshot");
            overAccept = hovered;
        }
        StardewUiAtlas.DrawTextureBox(button, StardewUiAtlas.Cursors, new Rect(403, 373, 9, 9),
            hovered ? new Color32(255, 182, 193, 255) : Color.white, hovered ? 6f : 4f);
        GameText.DrawAt(new Vector2(button.x + 12f, button.y + 16f), label, GameText.Face.Dialogue);
        if (!hovered || accepting || Event.current.type != EventType.MouseDown || Event.current.button != 0) return;
        Event.current.Use();
        accepting = true;
        GameAudio.Play("newArtifact");
        online.AcceptQuest((_, error) =>
        {
            accepting = false;
            if (!string.IsNullOrEmpty(error)) NpcConversation.ShowNotice(error);
        });
    }

    private void DrawBillboard(Rect destination, Rect source)
    {
        if (billboard == null || Event.current.type != EventType.Repaint) return;
        GUI.DrawTextureWithTexCoords(destination, billboard, new Rect(source.x / billboard.width,
            1f - (source.y + source.height) / billboard.height, source.width / billboard.width, source.height / billboard.height));
    }

    private static void DrawSprite(Rect destination, Sprite sprite)
    {
        Rect source = sprite.textureRect;
        Texture2D texture = sprite.texture;
        GUI.DrawTextureWithTexCoords(destination, texture, new Rect(source.x / texture.width,
            source.y / texture.height, source.width / texture.width, source.height / texture.height));
    }
}
