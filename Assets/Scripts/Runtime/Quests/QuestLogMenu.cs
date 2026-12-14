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
    private const float Width = 832f, Height = 576f, SpriteZoom = 3f;
    private const int QuestsPerPage = 6;
    private static readonly Color DarkBlue = new(0f, 0f, 139f / 255f);

    private static QuestLogMenu instance;
    private OnlineGameState online;
    private Action openCalendar;
    private readonly List<List<IJournalQuest>> pages = new();
    private int currentPage, questPage = -1;
    private IJournalQuest shown;
    private int builtVersion = -1;
    private bool busy;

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
                    Keyboard.current?.eKey.wasPressedThisFrame == true ||
                    Keyboard.current?.jKey.wasPressedThisFrame == true ||
                    Mouse.current?.rightButton.wasPressedThisFrame == true ||
                    Gamepad.current?.buttonEast.wasPressedThisFrame == true;
        if (!back) return;
        if (questPage >= 0 && Mouse.current?.rightButton.wasPressedThisFrame == true) ExitQuestPage();
        else Close();
    }

    private void OnGUI()
    {
        GUI.depth = -60;
        float scale = Mathf.Min(1f, (Screen.width - 160f) / (Width + 128f), (Screen.height - 160f) / (Height + 128f));
        Vector2 origin = new((Screen.width - Width * scale) / 2f, (Screen.height - Height * scale) / 2f + 32f * scale);
        Matrix4x4 previousMatrix = GUI.matrix;
        Color previousColor = GUI.color;
        if (Event.current.type == EventType.Repaint)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
        GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1f)) * previousMatrix;
        Vector2 mouse = Event.current.mousePosition;
        string hover = null;

        ScrollText(QuestTextRenderer.String("QuestLog.cs.11373"), Width / 2f, -64f);
        if (Event.current.type == EventType.Repaint)
            StardewUiAtlas.DrawTextureBox(new Rect(0f, 0f, Width, Height), StardewUiAtlas.Cursors, new Rect(384, 373, 18, 18), Color.white, 4f);

        if (questPage < 0) DrawQuestList(mouse);
        else hover = DrawQuestPage(mouse);

        if (Button(new Rect(Width - 20f, -8f, 48f, 48f), new Rect(337, 494, 12, 12), mouse)) Close();
        if (questPage < 0 && openCalendar != null &&
            TextButton(new Rect(Width - 260f, Height + 16f, 260f, 64f), "Lịch sự kiện", mouse))
        {
            Close();
            openCalendar();
        }

        GUI.matrix = previousMatrix;
        if (!string.IsNullOrEmpty(hover) && Event.current.type == EventType.Repaint)
            GameText.DrawTooltip(hover, null, Screen.width, Screen.height);
        GUI.color = previousColor;
    }

    private void DrawQuestList(Vector2 mouse)
    {
        float rowHeight = (Height - 32f) / QuestsPerPage;
        var page = pages.Count > 0 ? pages[currentPage] : null;
        if (page == null && Event.current.type == EventType.Repaint)
            GameText.Draw(new Rect(64f, Height / 2f - 30f, Width - 128f, 60f), "Bạn chưa có nhiệm vụ nào.",
                GameText.Face.Dialogue, GameText.TextColor, centered: true);
        for (int index = 0; page != null && index < page.Count; index++)
        {
            var quest = page[index];
            var row = new Rect(16f, 16f + index * rowHeight, Width - 32f, rowHeight + 4f);
            bool hovered = row.Contains(mouse);
            if (Event.current.type == EventType.Repaint)
            {
                StardewUiAtlas.DrawTextureBox(row, StardewUiAtlas.Cursors, new Rect(384, 396, 15, 15),
                    hovered ? new Color(245f / 255f, 222f / 255f, 179f / 255f) : Color.white, 4f, false);
                if (quest.ShowNew || quest.ShowComplete)
                {
                    float pulse = 4f + Mathf.Sin(Time.unscaledTime * 4f) * 0.15f;
                    var stamp = new Rect(row.x + 68f - 11f * pulse, row.y + 44f - 4f * pulse, 23f * pulse, 9f * pulse);
                    StardewUiAtlas.DrawCursorsSprite(stamp, new Rect(quest.ShowComplete ? 341 : 317, 410, 23, 9));
                }
                else if (quest.IsTimed)
                    StardewUiAtlas.DrawCursorsSprite(new Rect(row.x + 32f, row.y + 28f, 36f, 36f), new Rect(410, 501, 9, 9));
                else
                    StardewUiAtlas.DrawCursorsSprite(new Rect(row.x + 32f, row.y + 28f, 12f, 32f), new Rect(395, 497, 3, 8));
                SpriteLabel(quest.Title, row.x + 132f, row.y + 20f);
            }
            if (hovered && Clicked())
            {
                questPage = index;
                shown = quest;
                GameAudio.Play("smallSelect");
                if (quest.ShowNew) online.MarkQuestsViewed(new[] { quest.Key });
            }
        }
        if (currentPage > 0 && Button(new Rect(-64f, 8f, 48f, 44f), new Rect(352, 495, 12, 11), mouse))
        {
            currentPage--;
            GameAudio.Play("shwip");
        }
        if (currentPage < pages.Count - 1 && Button(new Rect(Width + 16f, Height - 48f, 48f, 44f), new Rect(365, 495, 12, 11), mouse))
        {
            currentPage++;
            GameAudio.Play("shwip");
        }
    }

    private string DrawQuestPage(Vector2 mouse)
    {
        if (shown == null) { ExitQuestPage(); return null; }
        string hover = null;
        bool timed = shown.IsTimed && shown.DaysLeft > 0;
        if (Event.current.type == EventType.Repaint)
        {
            float titleWidth = NpcBitmapText.GetStringWidth(shown.Title, SpriteZoom);
            float titleShift = timed ? Mathf.Max(32f, titleWidth / 3f) - 32f : 0f;
            SpriteLabel(shown.Title, Width / 2f + titleShift - titleWidth / 2f, 32f);
            if (timed)
            {
                StardewUiAtlas.DrawCursorsSprite(new Rect(32f, 40f, 36f, 36f), new Rect(410, 501, 9, 9));
                string days = shown.DaysLeft > 1
                    ? QuestTextRenderer.Render("QuestLog.cs.11374", new[] { shown.DaysLeft.ToString() })
                    : QuestTextRenderer.String("Quest_FinalDay");
                GameText.Draw(new Rect(80f, 40f, Width - 128f, 48f), days, GameText.Face.Dialogue, GameText.TextColor);
            }
        }
        float textWidth = Width - 128f;
        float descriptionHeight = GameText.MeasureHeight(shown.Description, textWidth, GameText.Face.Dialogue);
        if (Event.current.type == EventType.Repaint)
            GameText.Draw(new Rect(64f, 96f, textWidth, descriptionHeight + 8f), shown.Description, GameText.Face.Dialogue, GameText.TextColor);

        var rewardBox = new Rect(Width / 2f - 80f, Height - 32f - 96f, 96f, 96f);
        if (shown.ShowComplete)
        {
            if (Event.current.type == EventType.Repaint)
            {
                SpriteLabel(QuestTextRenderer.String("QuestLog.cs.11376"), 36f, rewardBox.y + 25f);
                float bob = Mathf.Sin(Time.unscaledTime * 4f) * 2f;
                StardewUiAtlas.DrawCursorsSprite(rewardBox, new Rect(293, 360, 24, 24));
                if (shown.MoneyReward > 0)
                {
                    StardewUiAtlas.DrawCursorsSprite(new Rect(rewardBox.x + 16f, rewardBox.y + 16f - bob, 64f, 64f), new Rect(280, 410, 16, 16));
                    SpriteLabel(QuestTextRenderer.Render("LoadGameMenu.cs.11020", new[] { shown.MoneyReward.ToString() }), 448f, rewardBox.y + 25f);
                }
            }
            if (rewardBox.Contains(mouse) && Clicked() && !busy && shown.MoneyReward > 0)
            {
                busy = true;
                string key = shown.Key;
                online.ClaimQuest(key, (_, error) =>
                {
                    busy = false;
                    if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
                    GameAudio.Play("purchaseRepeat");
                    ExitQuestPage();
                });
            }
        }
        else
        {
            float y = 96f + descriptionHeight + 32f;
            string objective = shown.Objective;
            if (!string.IsNullOrEmpty(objective) && Event.current.type == EventType.Repaint)
            {
                StardewUiAtlas.DrawCursorsSprite(new Rect(96f + Mathf.Sin(Time.unscaledTime * 4f) * 4f, y + 8f, 20f, 16f), new Rect(412, 495, 5, 4));
                GameText.Draw(new Rect(128f, y - 8f, Width - 192f, 200f), objective, GameText.Face.Dialogue, DarkBlue);
            }
            if (shown.CanCancel)
            {
                var cancel = new Rect(4f, Height + 4f, 48f, 48f);
                if (cancel.Contains(mouse)) hover = QuestTextRenderer.String("QuestLog.cs.11364");
                if (Button(cancel, new Rect(322, 498, 12, 12), mouse) && !busy)
                {
                    busy = true;
                    online.CancelQuest(shown.Key, (_, error) =>
                    {
                        busy = false;
                        if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
                        GameAudio.Play("trashcan");
                        ExitQuestPage();
                    });
                }
            }
        }
        if (Button(new Rect(-64f, 8f, 48f, 44f), new Rect(352, 495, 12, 11), mouse)) ExitQuestPage();
        return hover;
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

    private static bool Button(Rect bounds, Rect source, Vector2 mouse)
    {
        if (Event.current.type == EventType.Repaint)
        {
            float grow = bounds.Contains(mouse) ? 4f : 0f;
            StardewUiAtlas.DrawCursorsSprite(new Rect(bounds.x - grow / 2f, bounds.y - grow / 2f, bounds.width + grow, bounds.height + grow), source);
        }
        return bounds.Contains(mouse) && Clicked();
    }

    private static bool TextButton(Rect bounds, string label, Vector2 mouse)
    {
        if (Event.current.type == EventType.Repaint)
        {
            StardewUiAtlas.DrawTextureBox(bounds, StardewUiAtlas.Cursors, new Rect(403, 373, 9, 9),
                bounds.Contains(mouse) ? new Color(1f, 0.71f, 0.76f) : Color.white, 4f);
            GameText.Draw(new Rect(bounds.x, bounds.y + 12f, bounds.width, 44f), label, GameText.Face.Dialogue, GameText.TextColor, centered: true);
        }
        return bounds.Contains(mouse) && Clicked();
    }

    /// <summary>SpriteText.drawString in the bold sprite font.</summary>
    private static void SpriteLabel(string value, float x, float y)
    {
        var font = StardewUiAtlas.FontBold;
        if (font == null || Event.current.type != EventType.Repaint || string.IsNullOrEmpty(value)) return;
        NpcBitmapText.Draw(font, new Rect(x, y + 4f, NpcBitmapText.GetStringWidth(value, SpriteZoom) + 8f, 80f), value, SpriteZoom);
    }

    /// <summary>SpriteText.drawStringWithScrollCenteredAt.</summary>
    private static void ScrollText(string value, float centerX, float y)
    {
        if (Event.current.type != EventType.Repaint) return;
        float width = NpcBitmapText.GetStringWidth(value, SpriteZoom);
        float x = centerX - width / 2f;
        StardewUiAtlas.DrawCursorsSprite(new Rect(x - 48f, y - 8f, 48f, 72f), new Rect(325, 318, 12, 18));
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y - 8f, width, 72f), new Rect(337, 318, 1, 18));
        StardewUiAtlas.DrawCursorsSprite(new Rect(x + width, y - 8f, 48f, 72f), new Rect(338, 318, 12, 18));
        SpriteLabel(value, x, y);
    }
}
