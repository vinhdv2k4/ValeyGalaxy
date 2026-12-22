using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Menus/QuestLog ("Journal"): six quests a page, each with its new/complete stamp or its marker;
/// a quest's page shows its description, days left, objective, the reward box to collect gold, and
/// the cancel button for daily quests. Laid out in the original's pixels (832 x 576, 4x art).
/// </summary>
internal sealed class QuestLogMenu : MonoBehaviour
{
    private const float Width = 832f, Height = 576f;
    private const int QuestsPerPage = 6;
    private static readonly Color DarkBlue = new(0f, 0f, 139f / 255f);

    private static QuestLogMenu instance;
    private OnlineGameState online;
    private Action openCalendar;
    private readonly List<List<IJournalQuest>> pages = new();
    private int currentPage, questPage = -1;
    private IJournalQuest shown;
    private int builtVersion = -1;
    private bool busy, scrolling;
    private int hoveredRow = -1;
    private float scroll, contentHeight;
    private readonly MenuTicks clock = new();
    private readonly MenuComponent closeButton = new(new Rect(Width - 20f, -8f, 48f, 48f), StardewUiAtlas.UpperRightCloseButtonRect),
        back = new(new Rect(-64f, 8f, 48f, 44f), new Rect(352, 495, 12, 11)),
        forward = new(new Rect(Width + 16f, Height - 48f, 48f, 44f), new Rect(365, 495, 12, 11)),
        rewardBox = new(new Rect(Width / 2f - 80f, Height - 128f, 96f, 96f), new Rect(293, 360, 24, 24), shadow: true),
        cancel = new(new Rect(4f, Height + 4f, 48f, 48f), new Rect(322, 498, 12, 12), shadow: true),
        upArrow = new(new Rect(Width + 16f, 96f, 44f, 48f), new Rect(421, 459, 11, 12)),
        downArrow = new(new Rect(Width + 16f, Height - 64f, 44f, 48f), new Rect(421, 472, 11, 12)),
        bar = new(new Rect(Width + 28f, 148f, 24f, 40f), new Rect(435, 463, 6, 10));

    internal static bool IsOpen => instance != null && instance.enabled;

    /// <summary>Opens the journal; <paramref name="calendar"/> opens the calendar of events from it.</summary>
    internal static void Open(OnlineGameState online, Action calendar)
    {
        if (online == null) return;
        if (instance == null)
        {
            var host = new GameObject("QuestLogMenu");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<QuestLogMenu>();
        }
        instance.online = online;
        instance.openCalendar = calendar;
        instance.questPage = -1;
        instance.currentPage = 0;
        instance.shown = null;
        instance.builtVersion = -1;
        instance.enabled = true;
        QuestLogButton.DismissPing();
        GameAudio.Play("bigSelect");
        InputController.SuppressWorldUseAfterModal();
    }

    internal static void Close()
    {
        if (!IsOpen) return;
        instance.enabled = false;
        GameAudio.Play("bigDeSelect");
        InputController.SuppressWorldUseAfterModal();
    }

    /// <summary>QuestLog.paginateQuests.</summary>
    private void Paginate()
    {
        pages.Clear();
        var quests = QuestJournalSource.Build(online.Snapshot);
        for (int i = 0; i < quests.Count; i += QuestsPerPage)
            pages.Add(quests.GetRange(i, Math.Min(QuestsPerPage, quests.Count - i)));
        currentPage = Mathf.Clamp(currentPage, 0, Mathf.Max(0, pages.Count - 1));
        builtVersion = online.Snapshot?.version ?? -1;
        if (shown != null)
        {
            // Keep showing the same quest with its new progress, or go back if it is gone.
            shown = pages.Count > 0 ? FindByKey(shown.Key) : null;
            if (shown == null) questPage = -1;
        }
    }

    private IJournalQuest FindByKey(string key)
    {
        foreach (var page in pages)
            foreach (var quest in page)
                if (quest.Key == key) return quest;
        return null;
    }

    private void Update()
    {
        if (online == null) { Close(); return; }
        if ((online.Snapshot?.version ?? -1) != builtVersion) Paginate();
        bool back = Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
                    GameKeys.Pressed(GameKey.Interact) ||
                    GameKeys.Pressed(GameKey.Journal);
        var pad = Gamepad.current;
        if (pad?.buttonEast.wasPressedThisFrame == true)
        {
            // QuestLog.receiveKeyPress: the pad's menu button goes back to the list first.
            if (questPage >= 0) { ExitQuestPage(); return; }
            back = true;
        }
        int step = pad == null || questPage >= 0 ? 0 : pad.rightTrigger.wasPressedThisFrame ? 1 : pad.leftTrigger.wasPressedThisFrame ? -1 : 0;
        if (step != 0 && currentPage + step >= 0 && currentPage + step < pages.Count)
        {
            currentPage += step;
            GameAudio.Play("shwip");
        }
        if (back) Close();
    }

    /// <summary>Game1.dialogueButtonScale.</summary>
    private static float ButtonScale => 16f * Mathf.Sin(Time.unscaledTime * 1000f % 1570f / 500f);

    private void OnGUI()
    {
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            StardewUiAtlas.DrawFade(0.75f);
            GUI.matrix *= Matrix4x4.Translate(new Vector2((int)(HudCanvas.Width / 2f - Width / 2f), (int)(HudCanvas.Height / 2f - Height / 2f) + 32f));
            Vector2 mouse = Event.current.mousePosition;
            float ticks = clock.Next();
            if (closeButton.Clicked()) { Close(); return; }
            foreach (var button in new[] { forward, back, cancel }) button.Hover(mouse, ticks, 0.2f);
            closeButton.Hover(mouse, ticks, 0.5f);

            SpriteText.DrawScrollCentered(QuestTextRenderer.String("QuestLog.cs.11373"), Width / 2f, -64f);
            StardewUiAtlas.DrawTextureBox(new Rect(0f, 0f, Width, Height), StardewUiAtlas.Cursors, new Rect(384, 373, 18, 18), Color.white, 4f);
            string hover = null;
            if (questPage < 0) DrawQuestList(mouse);
            else hover = DrawQuestPage(mouse, ticks);
            closeButton.Draw();
            if (questPage < 0 && openCalendar != null &&
                TextButton(new Rect(Width - 260f, Height + 16f, 260f, 64f), "Lịch sự kiện", mouse))
            {
                Close();
                openCalendar();
                return;
            }
            // A click on nothing leaves the list, or goes back to it from a quest.
            if (questPage < 0) { if (Clicked()) Close(); }
            else if (NeedsScroll) HandleScroll(mouse);
            else if (Clicked()) ExitQuestPage();
            if (hover == null) return;
            Vector2 corner = BagCursor.ScreenCorner();
            GameText.DrawHoverText(hover, GameText.Face.Dialogue, corner.x, corner.y);
        }
        finally { HudCanvas.End(previous); }
    }

    private void DrawQuestList(Vector2 mouse)
    {
        const float rowHeight = (int)(Height - 32f) / QuestsPerPage;
        var page = pages.Count > 0 ? pages[currentPage] : null;
        int over = -1;
        for (int index = 0; page != null && index < page.Count; index++)
        {
            var quest = page[index];
            var row = new Rect(16f, 16f + index * rowHeight, Width - 32f, rowHeight + 4f);
            bool hovered = row.Contains(mouse);
            if (hovered) over = index;
            StardewUiAtlas.DrawTextureBox(row, StardewUiAtlas.Cursors, new Rect(384, 396, 15, 15),
                hovered ? new Color32(245, 222, 179, 255) : Color.white, 4f, false);
            if (quest.ShowNew || quest.ShowComplete)
            {
                float zoom = 4f + ButtonScale * 10f / 250f;
                DrawShadowed(new Rect(row.x + 68f - 11f * zoom, row.y + 44f - 4f * zoom, 23f * zoom, 9f * zoom), new Rect(quest.ShowComplete ? 341 : 317, 410, 23, 9));
            }
            else if (quest.IsTimed) DrawShadowed(new Rect(row.x + 32f, row.y + 28f, 36f, 36f), new Rect(410, 501, 9, 9));
            else DrawShadowed(new Rect(row.x + 32f, row.y + 28f, 12f, 32f), new Rect(395, 497, 3, 8));
            SpriteText.Draw(quest.Title, row.x + 132f, row.y + 20f);
            if (!hovered || !Clicked()) continue;
            questPage = index;
            shown = quest;
            scroll = 0f;
            GameAudio.Play("smallSelect");
            if (quest.ShowNew) online.MarkQuestsViewed(new[] { quest.Key });
            return;
        }
        if (Event.current.type == EventType.Repaint)
        {
            if (over >= 0 && over != hoveredRow) GameAudio.Play("Cowboy_gunshot");
            hoveredRow = over;
        }
        if (currentPage > 0)
        {
            back.Draw();
            if (back.Clicked()) { currentPage--; GameAudio.Play("shwip"); }
        }
        if (currentPage >= pages.Count - 1) return;
        forward.Draw();
        if (forward.Clicked()) { currentPage++; GameAudio.Play("shwip"); }
    }

    private string DrawQuestPage(Vector2 mouse, float ticks)
    {
        if (shown == null) { ExitQuestPage(); return null; }
        string hover = null;
        bool timed = shown.IsTimed && shown.DaysLeft > 0;
        SpriteText.DrawCentered(shown.Title, Width / 2f + (timed ? Mathf.Max(32f, (int)SpriteText.Width(shown.Title) / 3) - 32f : 0f), 32f);
        if (timed)
        {
            DrawShadowed(new Rect(32f, 40f, 36f, 36f), new Rect(410, 501, 9, 9));
            string days = shown.DaysLeft > 1
                ? QuestTextRenderer.Render("QuestLog.cs.11374", new[] { shown.DaysLeft.ToString() })
                : QuestTextRenderer.String("Quest_FinalDay");
            GameText.DrawAt(new Vector2(80f, 40f), days, GameText.Face.Dialogue);
        }
        float textWidth = Width - 128f, descriptionHeight = GameText.MeasureHeight(shown.Description, textWidth, GameText.Face.Dialogue);
        string objective = shown.ShowComplete ? null : shown.Objective;
        float objectiveHeight = string.IsNullOrEmpty(objective) ? 0f : GameText.MeasureHeight(objective, Width - 192f, GameText.Face.Dialogue);
        contentHeight = descriptionHeight + 32f + objectiveHeight;
        if (!NeedsScroll) scroll = 0f;

        // The text rolls inside its window, 32 px from the sides.
        GUI.BeginGroup(TextWindow);
        GameText.Draw(new Rect(32f, -scroll, textWidth, descriptionHeight + 8f), shown.Description, GameText.Face.Dialogue, leftShadow: true);
        if (objectiveHeight > 0f)
        {
            float y = descriptionHeight + 32f - scroll;
            // The arrow lies on its side: turned a quarter about its corner.
            Matrix4x4 matrix = GUI.matrix;
            var corner = new Vector2(64f + 8f * ButtonScale / 10f, y);
            foreach (bool shadow in new[] { true, false })
            {
                GUI.matrix = matrix * Matrix4x4.TRS(corner + (shadow ? new Vector2(-4f, 4f) : Vector2.zero), Quaternion.Euler(0f, 0f, 90f), Vector3.one);
                StardewUiAtlas.DrawCursorsSprite(new Rect(0f, 0f, 20f, 16f), new Rect(412, 495, 5, 4), shadow ? new Color(0f, 0f, 0f, 0.35f) : Color.white);
            }
            GUI.matrix = matrix;
            GameText.Draw(new Rect(96f, y - 8f, Width - 192f, objectiveHeight + 8f), objective, GameText.Face.Dialogue, DarkBlue, leftShadow: true);
        }
        GUI.EndGroup();

        if (shown.ShowComplete)
        {
            rewardBox.Scale = rewardBox.BaseScale + ButtonScale / 20f;
            SpriteText.Draw(QuestTextRenderer.String("QuestLog.cs.11376"), 36f, rewardBox.Bounds.y + 25f);
            rewardBox.Draw();
            if (shown.MoneyReward > 0)
            {
                StardewUiAtlas.DrawCursorsSprite(new Rect(rewardBox.Bounds.x + 16f, rewardBox.Bounds.y + 16f - ButtonScale / 2f, 64f, 64f), new Rect(280, 410, 16, 16));
                SpriteText.Draw(QuestTextRenderer.Render("LoadGameMenu.cs.11020", new[] { shown.MoneyReward.ToString() }), 448f, rewardBox.Bounds.y + 25f);
                if (rewardBox.Clicked() && !busy)
                    Ask("purchaseRepeat", done => online.ClaimQuest(shown.Key, done));
            }
        }
        else
        {
            if (shown.CanCancel)
            {
                if (cancel.Contains(mouse)) hover = QuestTextRenderer.String("QuestLog.cs.11364");
                cancel.Draw();
                if (cancel.Clicked() && !busy) Ask("trashcan", done => online.CancelQuest(shown.Key, done));
            }
            if (NeedsScroll) DrawScrollBar(mouse, ticks);
        }
        back.Draw();
        if (back.Clicked()) ExitQuestPage();
        return hover;
    }

    /// <summary>The reward taken or the quest given up: the page is left once the server has done it.</summary>
    private void Ask(string sound, Action<Action<OnlineGameSnapshot, string>> order)
    {
        busy = true;
        order((_, error) =>
        {
            busy = false;
            if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
            GameAudio.Play(sound);
            questPage = -1;
            shown = null;
            builtVersion = -1;
        });
    }

    // ── A text too long for the page ─────────────────────────────────────────────────────────

    private static readonly Rect TextWindow = new(32f, 96f, Width - 64f, Height - 128f), BarTrack = new(Width + 28f, 148f, 24f, 360f);

    private bool NeedsScroll => questPage >= 0 && shown is { ShowComplete: false } && contentHeight > TextWindow.height;
    private float MostScroll => contentHeight - TextWindow.height;

    private void ScrollTo(float amount, string sound)
    {
        amount = Mathf.Clamp(amount, 0f, MostScroll);
        if (amount < 8f) amount = 0f;
        else if (amount > MostScroll - 8f) amount = MostScroll;
        if (Mathf.Approximately(amount, scroll)) return;
        scroll = amount;
        GameAudio.Play(sound);
    }

    private void HandleScroll(Vector2 mouse)
    {
        Event current = Event.current;
        if (current.type == EventType.ScrollWheel) { ScrollTo(scroll + Mathf.Sign(current.delta.y) * 32f, "shiny4"); current.Use(); }
        else if (upArrow.Clicked()) ScrollTo(scroll - 64f, "shwip");
        else if (downArrow.Clicked()) ScrollTo(scroll + 64f, "shwip");
        else if (current.type == EventType.MouseDown && current.button == 0 && new Rect(Width, 0f, 128f, Height).Contains(mouse))
        {
            scrolling = true;
            current.Use();
        }
        else if (current.rawType == EventType.MouseUp) scrolling = false;
        if (scrolling && current.type is EventType.Used or EventType.MouseDrag)
            ScrollTo(Mathf.Clamp01((mouse.y - BarTrack.y) / (BarTrack.height - 40f)) * MostScroll, "shiny4");
    }

    private void DrawScrollBar(Vector2 mouse, float ticks)
    {
        var edge = new Color(0f, 0f, 0f, 0.15f);
        if (scroll > 0f) StardewUiAtlas.DrawSheet(Texture2D.whiteTexture, new Rect(TextWindow.x, TextWindow.y, TextWindow.width, 4f), new Rect(0, 0, 4, 4), edge);
        if (scroll < MostScroll) StardewUiAtlas.DrawSheet(Texture2D.whiteTexture, new Rect(TextWindow.x, TextWindow.yMax - 4f, TextWindow.width, 4f), new Rect(0, 0, 4, 4), edge);
        bar.Bounds.y = (int)(BarTrack.y + (BarTrack.height - 40f) / Mathf.Max(1f, MostScroll) * scroll);
        foreach (var part in new[] { upArrow, downArrow, bar })
        {
            part.Hover(mouse, ticks);
            part.Draw();
        }
    }

    private void ExitQuestPage()
    {
        questPage = -1;
        shown = null;
        builtVersion = -1;
        GameAudio.Play("shwip");
    }

    private static bool Clicked()
    {
        if (Event.current.type != EventType.MouseDown || Event.current.button != 0) return false;
        Event.current.Use();
        return true;
    }

    private static bool TextButton(Rect bounds, string label, Vector2 mouse)
    {
        StardewUiAtlas.DrawTextureBox(bounds, StardewUiAtlas.Cursors, new Rect(403, 373, 9, 9),
            bounds.Contains(mouse) ? new Color32(255, 182, 193, 255) : Color.white, 4f);
        GameText.Draw(new Rect(bounds.x, bounds.y + 12f, bounds.width, 44f), label, GameText.Face.Dialogue, centered: true, leftShadow: true);
        return bounds.Contains(mouse) && Clicked();
    }

    /// <summary>Utility.drawWithShadow: 35% black, 4 px left and down.</summary>
    private static void DrawShadowed(Rect place, Rect source)
    {
        StardewUiAtlas.DrawCursorsSprite(new Rect(place.x - 4f, place.y + 4f, place.width, place.height), source, new Color(0f, 0f, 0f, 0.35f));
        StardewUiAtlas.DrawCursorsSprite(place, source);
    }
}
