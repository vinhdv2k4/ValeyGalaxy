using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Menus/SpecialOrdersBoard: the week's two special orders side by side; one may be taken, and the other fades. Laid out in
/// the original's pixels (1352 x 792, 4x art of LooseSprites/SpecialOrdersBoard).
/// </summary>
internal sealed class SpecialOrdersBoardMenu : MonoBehaviour
{
    private const float Width = 1352f, Height = 792f;

    // SpecialOrdersBoard.emojiIndices: the faces of LooseSprites/emojis from y 99 on, 14 a row.
    private static readonly string[] Faces =
    {
        "Abigail", "Penny", "Maru", "Leah", "Haley", "Emily", "Alex", "Shane", "Sebastian", "Sam", "Harvey", "Elliott", "Sandy",
        "Evelyn", "Marnie", "Caroline", "Robin", "Pierre", "Pam", "Jodi", "Lewis", "Linus", "Marlon", "Willy", "Wizard", "Morris",
        "Jas", "Vincent", "Krobus", "Dwarf", "Gus", "Gunther", "George", "Demetrius", "Clint", "Baby", "Baby", "Bear"
    };

    private static SpecialOrdersBoardMenu instance;
    private readonly MenuTicks clock = new();
    private readonly MenuComponent close = new(new Rect(Width - 20f, 0f, 48f, 48f), StardewUiAtlas.UpperRightCloseButtonRect);
    private OnlineGameState online;
    private Texture2D board, faces;
    private bool busy;

    internal static bool IsOpen => instance != null && instance.enabled;

    internal static void Open(OnlineGameState online)
    {
        if (online == null) return;
        if (instance == null)
        {
            var host = new GameObject("SpecialOrdersBoard");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<SpecialOrdersBoardMenu>();
        }
        var catalog = Resources.Load<MapDoorCatalog>("MapDoorCatalog");
        instance.board = catalog != null ? catalog.SceneSheet("SpecialOrdersBoard") : null;
        instance.faces = catalog != null ? catalog.SceneSheet("emojis") : null;
        instance.online = online;
        instance.busy = false;
        instance.enabled = true;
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

    private void Update()
    {
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true || GameKeys.Pressed(GameKey.Interact) ||
            Mouse.current?.rightButton.wasPressedThisFrame == true || Gamepad.current?.buttonEast.wasPressedThisFrame == true)
            Close();
    }

    private void OnGUI()
    {
        var orders = online != null ? online.Snapshot?.orders : null;
        if (orders == null) return;
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            StardewUiAtlas.DrawFade(0.75f);
            float top = (int)(HudCanvas.Height / 2f - Height / 2f);
            GUI.matrix *= Matrix4x4.Translate(new Vector2((int)(HudCanvas.Width / 2f - Width / 2f), top));
            if (close.Clicked()) { Close(); return; }
            StardewUiAtlas.DrawSheet(board, new Rect(0f, 0f, Width, Height), new Rect(0, 0, 338, 198));
            if (!orders.accepted)
            {
                string title = QuestTextRenderer.String("ChooseOne");
                SpriteText.DrawScrollCentered(title, Width / 2f, Mathf.Max(10f - top, -70f), SpriteText.Width(title + "W"));
            }
            var offers = orders.offers ?? Array.Empty<OnlineSpecialOrder>();
            Vector2 mouse = Event.current.mousePosition;
            for (int i = 0; i < Mathf.Min(2, offers.Length); i++)
            {
                DrawOrder(offers[i], i == 0 ? 96f : 736f, IsFaded(orders, offers[i]));
                if (!orders.accepted) DrawAccept(offers[i], Width * (i * 2 + 1) / 4f - 128f, mouse);
            }
            close.Hover(mouse, clock.Next(), 0.5f);
            close.Draw();
        }
        finally { HudCanvas.End(previous); }
    }

    /// <summary>DrawQuestDetails: once one was taken this week, the others are faint, and a finished one as well.</summary>
    private static bool IsFaded(OnlineSpecialOrders orders, OnlineSpecialOrder offer)
    {
        foreach (var order in orders.active ?? Array.Empty<OnlineSpecialOrder>())
            if (!order.complete && Array.Exists(orders.offers, other => other.key == order.key)) return order.key != offer.key;
        return orders.accepted;
    }

    private void DrawOrder(OnlineSpecialOrder order, float x, bool faded)
    {
        const GameText.Face face = GameText.Face.Dialogue;
        float alpha = faded ? 0.25f : 1f;
        var shadow = faded ? GameText.Shadow.None : GameText.Shadow.Left;
        Color color = GameText.TextColor;
        color.a = alpha;
        int index = Array.IndexOf(Faces, order.requester);
        if (index >= 0) DrawShadowed(faces, new Vector2(x, 128f), new Rect(index % 14 * 9, 99 + index / 14 * 9, 9, 9), alpha, faded ? 0f : 0.3f);
        string name = order.Name;
        GameText.DrawAt(new Vector2(x + 256f - GameText.Measure(name, face) / 2f, 128f), name, face, color, shadow);
        // Too long a text is set smaller, a twentieth at a time, until it is 400 px high.
        float scale = 1f;
        string text = order.Description;
        while (GameText.MeasureHeight(text, 512f, face, scale) > 400f && scale > 0.25f) scale -= 0.05f;
        GameText.Draw(new Rect(x, 192f, 512f, 400f), text, face, color, scale, shadow: !faded, leftShadow: true);
        if (faded) return;
        DrawShadowed(StardewUiAtlas.Cursors, new Vector2(x, 576f), new Rect(410, 501, 9, 9), 1f, 0.3f);
        GameText.DrawAt(new Vector2(x + 48f, 576f), order.daysLeft > 1
            ? QuestTextRenderer.Render("QuestLog.cs.11374", new[] { order.daysLeft.ToString() })
            : QuestTextRenderer.String("Quest_FinalDay"), face);
    }

    private void DrawAccept(OnlineSpecialOrder order, float x, Vector2 mouse)
    {
        // The mouse makes no difference: the board's hover asks for the Help Wanted quest (SpecialOrdersBoard.performHoverAction).
        string label = QuestTextRenderer.String("AcceptQuest");
        var button = new Rect(x, Height - 128f, GameText.Measure(label, GameText.Face.Dialogue) + 24f, GameText.LineHeight(GameText.Face.Dialogue) + 24f);
        bool hovered = button.Contains(mouse) && QuestJournalSource.TodaysPosting(online.Snapshot) != null;
        StardewUiAtlas.DrawTextureBox(button, StardewUiAtlas.Cursors, new Rect(403, 373, 9, 9),
            hovered ? new Color32(255, 182, 193, 255) : Color.white, hovered ? 6f : 4f);
        GameText.DrawAt(new Vector2(button.x + 12f, button.y + 16f), label, GameText.Face.Dialogue);
        if (busy || !button.Contains(mouse) || Event.current.type != EventType.MouseDown || Event.current.button != 0) return;
        Event.current.Use();
        busy = true;
        GameAudio.Play("newArtifact");
        online.AcceptOrder(order.key, error =>
        {
            busy = false;
            if (error != null) NpcConversation.ShowNotice(error);
        });
    }

    private static void DrawShadowed(Texture2D sheet, Vector2 at, Rect source, float alpha, float shadow)
    {
        var place = new Rect(at, source.size * 4f);
        if (shadow > 0f) StardewUiAtlas.DrawSheet(sheet, new Rect(at.x - 4f, at.y + 4f, place.width, place.height), source, new Color(0f, 0f, 0f, shadow));
        StardewUiAtlas.DrawSheet(sheet, place, source, new Color(1f, 1f, 1f, alpha));
    }
}
