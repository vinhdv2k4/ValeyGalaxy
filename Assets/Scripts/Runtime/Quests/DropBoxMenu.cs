using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Menus/QuestContainerMenu: a special order's drop box over the bag. A left click moves the whole stack (as much as is
/// still asked for), a right click one; what the box does not take is faint. Closing it hands the order in. The Lost and
/// Found box of the Mayor's manor uses it too, only to take from.
/// </summary>
internal sealed class DropBoxMenu : MonoBehaviour
{
    private const float Width = 880f, Height = 680f;
    private const int Rows = 3;
    private static readonly Vector2 BagCorner = new(36f, 312f), Trash = new(884f, 312f);

    private static DropBoxMenu instance;
    private readonly BagCursor bag = new();
    private readonly MenuTicks clock = new();
    private readonly MenuComponent ok = new(new Rect(884f, 448f, 64f, 64f), new Rect(128, 256, 64, 64), 1f);
    private OnlineGameState online;
    /// <summary>The drop box's name, or null for the Lost and Found box.</summary>
    private string box;
    private int openedFrame;

    internal static bool IsOpen => instance != null && instance.enabled;

    internal static void Open(OnlineGameState online, string box)
    {
        if (instance == null)
        {
            var host = new GameObject("QuestContainerMenu");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<DropBoxMenu>();
        }
        instance.online = instance.bag.Online = online;
        instance.box = box;
        instance.openedFrame = Time.frameCount;
        instance.enabled = true;
        InputController.SuppressWorldUseAfterModal();
    }

    internal static void Close()
    {
        if (!IsOpen) return;
        instance.enabled = false;
        GameAudio.Play("bigDeSelect");
        InputController.SuppressWorldUseAfterModal();
        string box = instance.box;
        // cleanupBeforeExit: the order is confirmed after the last move.
        if (box != null) instance.Send("confirm", 0, 0, null);
    }

    /// <summary>The running order this box belongs to.</summary>
    internal static OnlineSpecialOrder OrderOf(OnlineGameSnapshot snapshot, string box) =>
        Array.Find(snapshot?.orders?.active ?? Array.Empty<OnlineSpecialOrder>(), order => !order.complete &&
            Array.Exists(order.objectives, objective => objective.box == box));

    private OnlineSpecialOrder Order => OrderOf(online.Snapshot, box);
    private OnlineStack[] Inside => (box == null ? online.Snapshot?.orders?.returned : Order?.donated) ?? Array.Empty<OnlineStack>();
    private int Slots => box == null ? Mathf.Max(36, Inside.Length) / Rows * Rows : Order?.boxSlots ?? 9;
    private int Columns => Slots / Rows;
    private bool Accepts(OnlineStack stack) => box != null && Array.Exists(online.Snapshot.orders.boxItems ?? Array.Empty<OnlineDropBoxItems>(),
        entry => entry.box == box && Array.IndexOf(entry.slots, stack.slot) >= 0);

    private void Send(string action, int slot, int amount, string sound) => bag.Send(done =>
    {
        Action<string> finish = BagCursor.Finish(done, () => { if (sound != null) GameAudio.Play(sound); });
        if (box == null) online.TakeReturned(slot, finish);
        else online.UseDropBox(box, action, slot, amount, finish);
        return true;
    });

    private void Update()
    {
        if (online == null || online.Snapshot == null) { enabled = false; return; }
        if (Time.frameCount == openedFrame) return;
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true || GameKeys.Pressed(GameKey.Interact) ||
            Gamepad.current?.buttonEast.wasPressedThisFrame == true)
            Close();
    }

    private void OnGUI()
    {
        if (online == null || online.Snapshot == null) return;
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            StardewUiAtlas.DrawFade(0.5f);
            GUI.matrix *= Matrix4x4.Translate(new Vector2((int)(HudCanvas.Width / 2f - Width / 2f), Mathf.Max(0f, (int)(HudCanvas.Height / 2f - Height / 2f))));
            DrawMenu(Event.current.mousePosition);
        }
        finally { HudCanvas.End(previous); }
    }

    private Rect BoxSlot(int slot)
    {
        int row = slot / Columns;
        return new Rect((int)(Width / 2f - 32f * Columns) + slot % Columns * 64f, 64f + row * 64f + (row - 1) * 4f, 64f, 64f);
    }

    private void DrawMenu(Vector2 mouse)
    {
        if (Event.current.type == EventType.MouseDown) { Click(mouse, Event.current.button); return; }
        float ticks = clock.Next();
        bag.DrawTrash(Trash, mouse, ticks, falls: false);
        StardewUiAtlas.DrawGameMenuFrame(new Rect(-20f, 264f, Width, 288f));
        ok.Hover(mouse, ticks * 1.25f);
        ok.Draw();
        ItemData hovered = bag.DrawSlots(BagCorner, mouse, ticks, highlight: box == null ? null : Accepts);
        string instead = bag.HoverText;

        StardewUiAtlas.DrawGameMenuFrame(new Rect((int)(Width / 2f - 32f * Columns) - 56f, -8f, Columns * 64f + 112f, 320f));
        for (int i = 0; i < Slots; i++)
        {
            Rect cell = BoxSlot(i);
            StardewUiAtlas.DrawMenuTile(10, cell);
            var stack = Array.Find(Inside, entry => entry.slot == i && entry.amount > 0);
            if (stack == null || online.ResolveItem(stack.itemId) is not ItemData item) continue;
            bool over = cell.Contains(mouse);
            ItemMenuDrawing.Draw(cell.position, item, stack.amount, over ? 1.1f : 1f);
            if (over) (hovered, instead) = (item, null);
        }
        if (hovered == null) return;
        Vector2 corner = BagCursor.ScreenCorner();
        ItemTooltip.Draw(hovered, corner.x, corner.y, false, instead: instead);
    }

    private void Click(Vector2 mouse, int button)
    {
        if (button > 1) return;
        Event.current.Use();
        if (button == 0 && ok.Contains(mouse)) { Close(); return; }
        int slot = BagCursor.SlotAt(BagCorner, mouse, online.Snapshot.bagSize);
        if (slot >= 0)
        {
            if (bag.StackAt(slot) is { } stack && Accepts(stack)) Send("place", slot, button == 0 ? stack.amount : 1, "Ship");
            return;
        }
        for (int i = 0; i < Slots; i++)
            if (BoxSlot(i).Contains(mouse) && Array.Find(Inside, entry => entry.slot == i && entry.amount > 0) is { } inside)
                Send("take", i, button == 0 ? inside.amount : 1, "coin");
    }
}
