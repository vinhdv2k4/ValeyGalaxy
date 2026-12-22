using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The bag's lower half of a festival menu: the frame, the slots and the OK button (MenuWithInventory).</summary>
internal abstract class FestivalMenu : MonoBehaviour
{
    protected const float Width = 880f, Height = 680f;
    protected static readonly Vector2 BagCorner = new(36f, 312f);

    protected readonly BagCursor Bag = new();
    private readonly MenuTicks clock = new();
    private readonly MenuComponent ok = new(new Rect(884f, 448f, 64f, 64f), new Rect(128, 256, 64, 64), 1f);
    private int openedFrame;

    protected OnlineGameState Online => Bag.Online;

    protected static T Create<T>(OnlineGameState online) where T : FestivalMenu
    {
        var menu = new GameObject(typeof(T).Name).AddComponent<T>();
        menu.Bag.Online = online;
        menu.openedFrame = Time.frameCount;
        InputController.SuppressWorldUseAfterModal();
        return menu;
    }

    protected void Close()
    {
        InputController.SuppressWorldUseAfterModal();
        Destroy(gameObject);
    }

    internal static void CloseOpen()
    {
        if (GrangeMenu.Current is { } grange) grange.Close();
        if (FestivalItemMenu.Current is { } choice) choice.Close();
    }

    protected abstract bool Accepts(OnlineStack stack);
    protected abstract void Pick(OnlineStack stack);
    /// <summary>What is over the bag; gives the item under the mouse, if any.</summary>
    protected abstract ItemData DrawTop(Vector2 mouse);
    protected virtual void ClickTop(Vector2 mouse) { }

    private void Update()
    {
        if (Online == null || Online.Snapshot == null) { Close(); return; }
        if (Time.frameCount == openedFrame) return;
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true || GameKeys.Pressed(GameKey.Interact) ||
            Gamepad.current?.buttonEast.wasPressedThisFrame == true)
            Leave();
    }

    private void Leave()
    {
        GameAudio.Play("bigDeSelect");
        Close();
    }

    private void OnGUI()
    {
        if (Online == null || Online.Snapshot == null) return;
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            StardewUiAtlas.DrawFade(0.5f);
            GUI.matrix *= Matrix4x4.Translate(new Vector2((int)(HudCanvas.Width / 2f - Width / 2f), Mathf.Max(0f, (int)(HudCanvas.Height / 2f - Height / 2f))));
            Vector2 mouse = Event.current.mousePosition;
            if (Event.current.type == EventType.MouseDown)
            {
                if (Event.current.button > 1) return;
                Event.current.Use();
                if (ok.Contains(mouse)) { Leave(); return; }
                int slot = BagCursor.SlotAt(BagCorner, mouse, Online.Snapshot.bagSize);
                if (slot < 0) ClickTop(mouse);
                else if (Bag.StackAt(slot) is { } stack && Accepts(stack)) Pick(stack);
                return;
            }
            float ticks = clock.Next();
            StardewUiAtlas.DrawGameMenuFrame(new Rect(-20f, 264f, Width, 288f));
            ok.Hover(mouse, ticks * 1.25f);
            ok.Draw();
            ItemData hovered = Bag.DrawSlots(BagCorner, mouse, ticks, highlight: Accepts);
            string instead = Bag.HoverText;
            if (DrawTop(mouse) is { } over) (hovered, instead) = (over, null);
            if (hovered == null) return;
            Vector2 corner = BagCursor.ScreenCorner();
            ItemTooltip.Draw(hovered, corner.x, corner.y, false, instead: instead);
        }
        finally { HudCanvas.End(previous); }
    }

    /// <summary>Utility.highlightSmallObjects: an Object that is no big craftable.</summary>
    internal static bool IsSmallObject(string id)
    {
        var item = ItemCatalogInfo.Get(id);
        return item?.isTool != true && item?.category != "Weapon" && ItemCatalogInfo.ObjectOf(id).Index >= 0 &&
            !id.StartsWith("big_craftable_", StringComparison.Ordinal) && !id.StartsWith("furniture_", StringComparison.Ordinal) &&
            !id.StartsWith("hat_", StringComparison.Ordinal);
    }

    /// <summary>Utility.highlightLuauSoupItems: something to eat that is no cooked dish, or the Mayor's shorts.</summary>
    internal static bool IsForSoup(string id)
    {
        var (index, category) = ItemCatalogInfo.ObjectOf(id);
        return index is 789 or 71 || IsSmallObject(id) && category != -7 && ItemCatalogInfo.Get(id) is { } item && item.edibility != -300;
    }

    /// <summary>Utility.highlightSantaObjects: a small object that can be trashed (no quest or special item) and given.</summary>
    internal static bool IsForSanta(string id) => IsSmallObject(id) && ItemCatalogInfo.Get(id)?.category != "Keepsake" &&
        ItemCatalogInfo.ObjectOf(id).Index is not (460 or 788 or 789 or 790 or 71 or 191 or 742 or 864 or 865 or 866 or 867 or 868 or 869 or 870 or 911);
}

/// <summary>
/// StorageContainer over the grange display (Event.checkAction, tiles 349-351): nine places for one small object each.
/// A click on the bag puts one on the first free place ("Ship"), a click on a place takes it back ("dwop").
/// </summary>
internal sealed class GrangeMenu : FestivalMenu
{
    private const int Places = 9, Columns = 3;
    private static GrangeMenu instance;
    internal static GrangeMenu Current => instance != null ? instance : null;
    private Action<string, int, int, Action<string>> change;

    internal static bool IsOpen => instance != null;

    /// <param name="change">(action, bag slot, place, answered): "grange_add" or "grange_take".</param>
    internal static void Open(OnlineGameState online, Action<string, int, int, Action<string>> change)
    {
        if (instance != null) return;
        instance = Create<GrangeMenu>(online);
        instance.change = change;
    }

    private OnlineStack At(int place) =>
        Array.Find(Online.Snapshot.dailyEvents?.grangeDisplay ?? Array.Empty<OnlineStack>(), stack => stack.slot == place && stack.amount > 0);

    protected override bool Accepts(OnlineStack stack) => IsSmallObject(stack.itemId);

    protected override void Pick(OnlineStack stack) => Send("grange_add", stack.slot, -1, "Ship");

    private void Send(string action, int slot, int place, string sound) => Bag.Send(done =>
    {
        change(action, slot, place, BagCursor.Finish(done, () => GameAudio.Play(sound)));
        return true;
    });

    private static Rect Place(int index)
    {
        int row = index / Columns;
        return new Rect((int)(Width / 2f - 32f * Columns) + index % Columns * 64f, 64f + row * 64f + (row - 1) * 4f, 64f, 64f);
    }

    protected override ItemData DrawTop(Vector2 mouse)
    {
        ItemData hovered = null;
        StardewUiAtlas.DrawGameMenuFrame(new Rect((int)(Width / 2f - 32f * Columns) - 56f, -8f, Columns * 64f + 112f, 320f));
        for (int i = 0; i < Places; i++)
        {
            Rect cell = Place(i);
            StardewUiAtlas.DrawMenuTile(10, cell);
            if (At(i) is not { } stack || Online.ResolveItem(stack.itemId) is not { } item) continue;
            bool over = cell.Contains(mouse);
            ItemMenuDrawing.Draw(cell.position, item, 1, over ? 1.1f : 1f);
            if (over) hovered = item;
        }
        return hovered;
    }

    protected override void ClickTop(Vector2 mouse)
    {
        for (int i = 0; i < Places; i++)
            if (Place(i).Contains(mouse) && At(i) != null) Send("grange_take", -1, i, "dwop");
    }
}

/// <summary>
/// ItemGrabMenu over the bag alone, with its question: what goes in the Luau's soup (Event.cs.1719) or to the secret friend.
/// One thing is taken and the menu closes.
/// </summary>
internal sealed class FestivalItemMenu : FestivalMenu
{
    private static FestivalItemMenu instance;
    internal static FestivalItemMenu Current => instance != null ? instance : null;
    private string question;
    private Func<string, bool> accepts;
    private Action<int> picked;

    internal static bool IsOpen => instance != null;

    internal static void Open(OnlineGameState online, string question, Func<string, bool> accepts, Action<int> picked)
    {
        if (instance != null) return;
        instance = Create<FestivalItemMenu>(online);
        instance.question = question;
        instance.accepts = accepts;
        instance.picked = picked;
    }

    protected override bool Accepts(OnlineStack stack) => accepts(stack.itemId);

    protected override void Pick(OnlineStack stack)
    {
        Close();
        picked(stack.slot);
    }

    protected override ItemData DrawTop(Vector2 mouse)
    {
        float width = Mathf.Min(760f, GameText.Measure(question, GameText.Face.Dialogue) + 96f);
        float height = GameText.MeasureHeight(question, width - 88f, GameText.Face.Dialogue) + 88f;
        var box = new Rect((int)(Width / 2f - width / 2f), 232f - height, width, height);
        StardewUiAtlas.DrawStardewDialogueBox(box);
        GameText.Draw(new Rect(box.x + 44f, box.y + 44f, box.width - 88f, box.height - 60f), question, GameText.Face.Dialogue);
        return null;
    }
}

/// <summary>Event.draw at fall16: what lies on the farmer's stand, from (37, 56) + (4, 8) px, 60 px apart, with a shadow each.</summary>
internal sealed class GrangeStand : MonoBehaviour
{
    private readonly SpriteRenderer[] items = new SpriteRenderer[9], shadows = new SpriteRenderer[9];
    private readonly string[] shown = new string[9];
    private OnlineGameState online;

    internal static void Show(GameLocation fair, OnlineGameState online)
    {
        if (fair == null || online == null || fair.GetComponent<GrangeStand>() != null) return;
        fair.gameObject.AddComponent<GrangeStand>().online = online;
    }

    private void Update()
    {
        var display = online != null ? online.Snapshot?.dailyEvents?.grangeDisplay : null;
        for (int i = 0; i < 9; i++)
        {
            string id = null;
            if (display != null)
                foreach (OnlineStack stack in display)
                    if (stack.slot == i && stack.amount > 0) { id = stack.itemId; break; }
            if (id == shown[i]) continue;
            Sprite icon = id == null ? null : online.ResolveItem(id)?.GetIcon();
            if (id != null && icon == null) continue; // the catalogue is not here yet
            shown[i] = id;
            Lay(i, icon);
        }
    }

    private void Lay(int place, Sprite icon)
    {
        if (items[place] == null)
        {
            // The pixels of the square's top-left corner on the map; the item and its shadow lie on it.
            Vector3 corner = WorldSprite.Corner(GetComponent<GameLocation>()) +
                new Vector3(37f * 64f + 4f + place % 3 * 60f, -(56f * 64f + 8f + place / 3 * 64f), 0f) / 64f;
            shadows[place] = Part("Grange shadow", corner + new Vector3(4f + 24f, -(42f + 14f), 0f) / 64f, 0);
            Texture2D shadow = Resources.Load<NpcCatalog>("NpcCatalog")?.shadowTexture;
            if (shadow != null) shadows[place].sprite = AtlasSprites.FromTop(shadow, 0, 0, shadow.width, shadow.height, new Vector2(0.5f, 0.5f));
            items[place] = Part("Grange item", corner + new Vector3(0.5f, -0.5f, 0f), 1);
        }
        items[place].enabled = shadows[place].enabled = icon != null;
        items[place].sprite = icon;
        if (icon == null) return;
        // drawInMenu: 16 px of the sheet on the 64 px square, whatever the sprite's own pivot is.
        float scale = 1f / Mathf.Max(0.01f, Mathf.Max(icon.bounds.size.x, icon.bounds.size.y));
        Transform item = items[place].transform;
        item.localScale = Vector3.one * scale;
        Vector3 middle = item.TransformVector(icon.bounds.center);
        item.position = shadows[place].transform.position - new Vector3(28f, -56f, 0f) / 64f + new Vector3(0.5f, -0.5f, 0f) - middle;
    }

    private SpriteRenderer Part(string name, Vector3 at, int above)
    {
        var part = new GameObject(name).AddComponent<SpriteRenderer>();
        part.transform.SetParent(transform, false);
        part.transform.position = at;
        // Over the stand, whose tiles are of the Buildings layer; the farmer in front of it stays in front.
        part.sortingOrder = WorldSortOrder.GetOrder(WorldSprite.Corner(GetComponent<GameLocation>()).y - 59.4f, 0f, above);
        return part;
    }
}
