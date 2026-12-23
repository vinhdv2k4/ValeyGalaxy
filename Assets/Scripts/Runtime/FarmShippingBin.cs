using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The farm's ShippingBin building: the lid that opens for a farmer beside it, the held stack dropped in with a
/// left click, and the shipping ItemGrabMenu on the action button.
/// </summary>
public sealed class FarmShippingBin : MonoBehaviour
{
    /// <summary>The farm's own bin; a Shipping Bin built by Robin stands wherever it was put.</summary>
    private const int StarterX = 71, StarterY = 14;
    private int TileX = StarterX;
    private int TileY = StarterY;
    private const float Reach = 1.75f;
    private static FarmShippingBin openBin;
    private Sprite sprite;
    private BoxCollider2D hitbox;
    private OnlineGameState online;
    private PlayerInventory playerInventory;
    private bool busy;
    private int openedFrame;

    public static bool IsMenuOpen => openBin != null;
    internal static void CloseMenu() => openBin?.Close();

    public static void Attach(GameLocation farm)
    {
        if (farm == null || farm.LocationName != "Farm" ||
            farm.transform.Find("ShippingBin")?.GetComponent<FarmShippingBin>() != null) return;
        var go = new GameObject("ShippingBin");
        go.transform.SetParent(farm.transform, false);
        go.transform.localPosition = new Vector3(StarterX, -StarterY - 1f, 0f);
        go.AddComponent<FarmShippingBin>();
    }

    /// <summary>A finished Shipping Bin building (2x1 at map tile x, y), drawn and used like the farm's own.</summary>
    internal static void AttachBuilt(Transform parent, int x, int y)
    {
        var go = new GameObject("ShippingBin (built)");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(x, -y - 1f, 0f);
        var bin = go.AddComponent<FarmShippingBin>();
        bin.TileX = x;
        bin.TileY = y;
    }

    private void Awake()
    {
        var texture = Resources.Load<Texture2D>("Startup/ShippingBin");
        if (texture == null) { Debug.LogError("Shipping bin texture is missing."); return; }
        sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            Vector2.zero, 16f);
        var renderer = gameObject.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = SortOrder;
        hitbox = gameObject.AddComponent<BoxCollider2D>();
        hitbox.isTrigger = true;
        hitbox.size = sprite.bounds.size;
        hitbox.offset = sprite.bounds.center;
        // ShippingBin.initLid: at tile (x, y - 1) + (1, -7) * 4 pixels, just in front of the bin.
        lid = Layer("Lid", new Vector2(4f, -28f), 1);
        DrawLid();
    }

    private int SortOrder => WorldSortOrder.GetOrder(transform.position.y + 1f);

    /// <summary>A sprite placed like the original's: 64ths of a tile right and down from tile (x, y - 1).</summary>
    private SpriteRenderer Layer(string name, Vector2 pixels, int order)
    {
        var layer = new GameObject(name).AddComponent<SpriteRenderer>();
        layer.transform.SetParent(transform, false);
        layer.transform.localPosition = new Vector3(pixels.x / 64f, 2f - pixels.y / 64f, 0f);
        layer.sortingOrder = SortOrder + order;
        return layer;
    }

    private static Sprite CursorsFrame(int x, int top, int width, int height) => StardewUiAtlas.Cursors == null ? null
        : AtlasSprites.FromTop(StardewUiAtlas.Cursors, x, top, width, height, new Vector2(0f, 1f), 16f);

    // ------------------------------------------------------------------ the lid

    private const int LidFrames = 13;
    private const float LidFrameTime = 0.02f;
    private SpriteRenderer lid;
    private int lidFrame, lidShown = -1;
    private float lidTimer;
    /// <summary>pingPongMotion: 1 opening or open, -1 closing or shut.</summary>
    private int lidMotion = -1;

    /// <summary>shippingBinLidOpenArea: 4 x 3 tiles from (x - 1, y - 1), touched by the farmer's bounding box.</summary>
    private bool FarmerAtLid()
    {
        var motor = LocationManager.Instance != null ? LocationManager.Instance.LocalFarmer : null;
        if (motor == null || LocationManager.Instance.CurrentLocation?.LocationName != "Farm") return false;
        Vector2 feet = motor.StandingPosition;
        const float halfWidth = 24f / 64f, halfHeight = 16f / 64f;
        return feet.x + halfWidth > TileX - 1 && feet.x - halfWidth < TileX + 3 &&
            -feet.y + halfHeight > TileY - 1 && -feet.y - halfHeight < TileY + 2;
    }

    private void UpdateLid()
    {
        if (lid == null) return;
        if (FarmerAtLid())
        {
            if (lidMotion != 1) GameAudio.Play("doorCreak");
            lidMotion = 1;
        }
        else if (lidFrame > 0)
        {
            if (lidMotion != -1) GameAudio.Play("doorCreakReverse");
            lidMotion = -1;
        }
        if (lidMotion == 1 ? lidFrame == LidFrames - 1 : lidFrame == 0) { lidTimer = 0f; return; }
        lidTimer += Time.deltaTime;
        while (lidTimer >= LidFrameTime && (lidMotion == 1 ? lidFrame < LidFrames - 1 : lidFrame > 0))
        {
            lidTimer -= LidFrameTime;
            lidFrame += lidMotion;
            if (lidFrame == 0) GameAudio.Play("woodyStep");
        }
        DrawLid();
    }

    private void DrawLid()
    {
        if (lidShown == lidFrame) return;
        lidShown = lidFrame;
        lid.sprite = CursorsFrame(134 + lidFrame * 30, 226, 30, 25);
    }

    // ------------------------------------------------------------------ showShipment

    /// <summary>
    /// ShippingBin.showShipment: the bin's mouth opens and shuts around the item as it falls in. A thrown stack also
    /// makes "backpackIN" first, with "Ship" a quarter second later.
    /// </summary>
    private void ShowShipment(ItemData item, bool thrown)
    {
        if (thrown) GameAudio.Play("backpackIN");
        else GameAudio.Play("Ship");
        if (isActiveAndEnabled) StartCoroutine(Shipment(item?.GetIcon(), thrown));
    }

    private IEnumerator Shipment(Sprite icon, bool thrown)
    {
        var back = Layer("ShipmentBack", new Vector2(-4f, 20f), 2);
        var front = Layer("ShipmentFront", new Vector2(-4f, 68f), 4);
        var start = new Vector2((7 + Random.Range(0, 6)) * 4f, 8f);
        var falling = Layer("ShipmentItem", start, 3);
        if (icon != null)
            falling.sprite = AtlasSprites.Get(icon.texture, icon.textureRect, new Vector2(0f, 1f), 16f);
        shipmentParts.Add(back.gameObject); shipmentParts.Add(front.gameObject); shipmentParts.Add(falling.gameObject);
        bool shipSound = !thrown;
        for (float age = 0f; age < 0.5f; age += Time.deltaTime)
        {
            if (!shipSound && age >= 0.25f) { shipSound = true; GameAudio.Play("Ship"); }
            // Three frames of 100 ms, there and back.
            int step = Mathf.Min(4, (int)(age / 0.1f)), frame = step > 2 ? 4 - step : step;
            back.sprite = CursorsFrame(524 + frame * 34, 218, 34, 22);
            front.sprite = CursorsFrame(524 + frame * 34, 230, 34, 10);
            // motion 0.3 and acceleration 0.2 pixels a tick, alphaFade 0.045, scaleChange -0.05 from 4.
            float ticks = age * 60f, alpha = 1f - 0.045f * ticks;
            falling.enabled = alpha > 0f;
            falling.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
            float fall = 0.3f * ticks + 0.1f * ticks * Mathf.Max(0f, ticks - 1f);
            falling.transform.localPosition = new Vector3(start.x / 64f, 2f - (start.y + fall) / 64f, 0f);
            falling.transform.localScale = Vector3.one * Mathf.Max(0f, (4f - 0.05f * ticks) / 4f);
            yield return null;
        }
        foreach (var part in new[] { back, front, falling })
        {
            shipmentParts.Remove(part.gameObject);
            Destroy(part.gameObject);
        }
    }

    private readonly System.Collections.Generic.List<GameObject> shipmentParts = new();

    // ------------------------------------------------------------------ using the bin

    internal bool IsInReach(Vector2 standing) => hitbox != null &&
        Vector2.Distance(standing, hitbox.ClosestPoint(standing)) <= Reach;

    private static Vector2Int TileOf(Vector2 world) => new(Mathf.FloorToInt(world.x), Mathf.FloorToInt(-world.y));

    private static Vector2Int TileAhead(Vector2 standing, Vector2 facing)
    {
        bool sideways = Mathf.Abs(facing.x) > Mathf.Abs(facing.y);
        return TileOf(standing) + (sideways ? new Vector2Int(facing.x > 0f ? 1 : -1, 0)
            : new Vector2Int(0, facing.y > 0f ? -1 : 1));
    }

    /// <summary>
    /// The action button (<paramref name="interaction"/>) on the bin opens its menu (ShippingBin.doAction); the use
    /// button drops the held stack in (ShippingBin.leftClicked) and never opens it. A null pointer is the keyboard.
    /// </summary>
    public static bool TryInteract(Vector2? pointer, bool interaction, Vector2 standing, Vector2 facing,
        OnlineGameState onlineState, PlayerInventory inventory)
    {
        var farm = LocationManager.Instance?.CurrentLocation;
        if (farm == null || farm.LocationName != "Farm") return false;
        Vector2Int farmer = TileOf(standing);
        Vector2Int target = pointer.HasValue ? TileOf(pointer.Value) : TileAhead(standing, facing);
        foreach (FarmShippingBin bin in farm.GetComponentsInChildren<FarmShippingBin>())
        {
            if (bin.hitbox == null) continue;
            bin.online = onlineState;
            bin.playerInventory = inventory;
            if (interaction ? bin.TryOpen(target, farmer, TileAhead(standing, facing)) : bin.TryDropHeld(target, farmer))
                return true;
        }
        return false;
    }

    private bool TryOpen(Vector2Int target, Vector2Int farmer, Vector2Int ahead)
    {
        // pressActionButton: a click more than a tile away acts on the tile ahead.
        if (Mathf.Abs(target.x - farmer.x) > 1 || Mathf.Abs(target.y - farmer.y) > 1) target = ahead;
        if (target.x < TileX || target.x > TileX + 1 || target.y != TileY) return false;
        openedFrame = Time.frameCount;
        openBin = this;
        GameAudio.Play("shwip");
        InputController.SuppressWorldUseAfterModal();
        return true;
    }

    private bool TryDropHeld(Vector2Int target, Vector2Int farmer)
    {
        // CanLeftClick: the bin's two tiles and the two its lid covers.
        if (target.x < TileX || target.x > TileX + 1 || target.y < TileY - 1 || target.y > TileY) return false;
        if (Vector2.Distance(farmer, new Vector2(TileX + 0.5f, TileY)) > 2f) return false;
        var held = playerInventory != null ? playerInventory.SelectedItem : null;
        if (held == null || !CanShip(held)) return false;
        if (busy) return true;
        busy = true;
        ShowShipment(held.itemData, true);
        online.Ship(playerInventory.SelectedIndex, held.itemData.itemId, held.amount, error => Finish(error, null));
        return true;
    }

    private void Update()
    {
        UpdateLid();
        // ItemGrabMenu.receiveKeyPress: the menu keys close it.
        if (openBin == this && Time.frameCount != openedFrame &&
            (Keyboard.current?.escapeKey.wasPressedThisFrame == true || GameKeys.Pressed(GameKey.Interact) ||
             Gamepad.current?.buttonEast.wasPressedThisFrame == true))
            Close();
    }

    // ------------------------------------------------------------------ the menu

    /// <summary>MenuWithInventory's size; snapToBottom leaves its last 96 pixels under the screen's edge.</summary>
    private const float MenuWidth = 880f, MenuTop = 584f;

    private void OnGUI()
    {
        if (openBin != this) return;
        GUI.depth = -50;
        // Room for the trash can and OK button right of the menu.
        float scale = Mathf.Clamp(Mathf.Min(Screen.width / (MenuWidth + 160f), Screen.height / 720f), 0.4f, 1.5f);
        var previous = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        try { DrawMenu(Screen.width / scale, Screen.height / scale); }
        finally { GUI.matrix = previous; }
    }

    private void DrawMenu(float screenWidth, float screenHeight)
    {
        float left = (screenWidth - MenuWidth) / 2f, top = screenHeight - MenuTop;
        Event evt = Event.current;
        bool canInteract = !busy && !NpcConversation.IsOpen && Time.frameCount != openedFrame;
        StardewUiAtlas.DrawTrashCan(new Rect(left + MenuWidth + 4f, top + 312f, 72f, 104f),
            online?.Snapshot?.trashCanLevel ?? 0, false);
        StardewUiAtlas.DrawGameMenuFrame(new Rect(left - 20f, top + 264f, MenuWidth, 288f));
        Rect ok = new(left + MenuWidth + 4f, top + 448f, 64f, 64f);
        bool overOk = ok.Contains(evt.mousePosition);
        StardewUiAtlas.DrawCursorsSprite(overOk ? Grow(ok, 1.1f) : ok, new Rect(128, 256, 64, 64));
        Rect close = new(left + MenuWidth - 36f, top - 8f, 48f, 48f);
        StardewUiAtlas.DrawCursorsSprite(close.Contains(evt.mousePosition) ? Grow(close, 1.125f) : close,
            StardewUiAtlas.UpperRightCloseButtonRect);
        if (evt.type == EventType.MouseDown && evt.button == 0 && Time.frameCount != openedFrame &&
            (overOk || close.Contains(evt.mousePosition)))
        {
            evt.Use();
            Close();
            return;
        }

        var last = online?.Snapshot?.LastShipped;
        ItemData hovered = null;
        OnlineBagPrice hoveredPrice = null;
        int hoveredAmount = 0;
        bool overLast = false;
        if (last != null)
        {
            // initializeShippingBin's lastShippedHolder and its four posts.
            Rect holder = new(left + MenuWidth / 2f - 48f, top + 196f, 96f, 96f);
            StardewUiAtlas.DrawCursorsSprite(holder, new Rect(293, 360, 24, 24));
            ItemData item = online.ResolveItem(last.itemId);
            Rect icon = new(holder.x + 16f, holder.y + 16f, 64f, 64f);
            DrawIcon(item?.GetIcon(), icon, Color.white);
            StardewUiAtlas.DrawStackCount(icon, last.amount, last.itemId);
            foreach (float x in new[] { holder.x - 8f, holder.x + 84f })
            {
                StardewUiAtlas.DrawCursorsSprite(new Rect(x, holder.yMax - 100f, 20f, 56f), new Rect(325, 448, 5, 14));
                StardewUiAtlas.DrawCursorsSprite(new Rect(x, holder.yMax - 44f, 20f, 52f), new Rect(325, 452, 5, 13));
            }
            overLast = holder.Contains(evt.mousePosition);
            if (overLast && canInteract && evt.type == EventType.MouseDown && evt.button == 0)
            {
                evt.Use();
                busy = true;
                online.RetrieveLastShipped(error => Finish(error, "coin"));
            }
        }

        for (int i = 0; i < InventoryModel.MaxCapacity; i++)
        {
            // InventoryMenu without the hotbar gap: rows 68 apart, the first 4 higher.
            Rect cell = new(left + 36f + i % 12 * 64f, top + 312f + i / 12 * 64f + (i / 12 - 1) * 4f, 64f, 64f);
            StardewUiAtlas.DrawMenuTilesSprite(cell, StardewUiAtlas.SlotNormalRect);
            if (i >= (playerInventory != null ? playerInventory.UnlockedSlots : 0))
            {
                // showGrayedOutSlots.
                StardewUiAtlas.DrawMenuTilesSprite(cell, StardewUiAtlas.SlotLockedRect, new Color(1f, 1f, 1f, 0.5f));
                continue;
            }
            var slot = playerInventory.GetSlot(i) as InventorySlot;
            if (slot == null || slot.IsEmpty || slot.itemData == null) continue;
            bool canShip = CanShip(slot);
            bool over = cell.Contains(evt.mousePosition);
            // InventoryMenu.hover lifts the item under the mouse.
            Rect icon = new(cell.x, cell.y, 64f, 64f);
            DrawIcon(slot.itemData.GetIcon(), over ? Grow(icon, 1.1f) : icon, canShip ? Color.white : new Color(1f, 1f, 1f, 0.25f));
            StardewUiAtlas.DrawStackCount(cell, slot.amount, slot.itemData.itemId);
            if (!over) continue;
            hovered = slot.itemData;
            hoveredPrice = canShip ? MarketPrices.Of(online.Snapshot, i) : null;
            hoveredAmount = slot.amount;
            if (!canShip || !canInteract || evt.type != EventType.MouseDown || evt.button is not (0 or 1)) continue;
            evt.Use();
            busy = true;
            // InventoryMenu: the left button takes the stack, the right one, Shift and right half.
            int amount = evt.button == 0 ? slot.amount : evt.shift ? Mathf.CeilToInt(slot.amount / 2f) : 1;
            var shipped = slot.itemData;
            ShowShipment(shipped, false);
            online.Ship(i, shipped.itemId, amount, error => Finish(error, null));
            break;
        }
        if (hovered != null)
            ItemTooltip.Draw(hovered, screenWidth, screenHeight, more: MarketPrices.Note(hoveredPrice),
                money: hoveredPrice is { price: > 0 } ? (int)Mathf.Min(int.MaxValue, (long)hoveredPrice.stackPrice * hoveredAmount) : -1);
        else if (overLast) GameText.DrawTooltip(null, "Món vừa gửi", screenWidth, screenHeight);
    }

    private static Rect Grow(Rect rect, float scale) => new(rect.center.x - rect.width * scale / 2f,
        rect.center.y - rect.height * scale / 2f, rect.width * scale, rect.height * scale);

    private bool CanShip(InventorySlot slot)
    {
        var eligible = online != null ? online.Snapshot?.shippableItems : null;
        return eligible != null && !slot.IsEmpty && slot.itemData != null &&
            System.Array.IndexOf(eligible, slot.itemData.itemId) >= 0;
    }

    private static void DrawIcon(Sprite icon, Rect bounds, Color tint)
    {
        if (icon == null || Event.current.type != EventType.Repaint) return;
        Color previous = GUI.color;
        GUI.color = tint;
        Rect rect = icon.textureRect;
        GUI.DrawTextureWithTexCoords(bounds, icon.texture, new Rect(rect.x / icon.texture.width,
            rect.y / icon.texture.height, rect.width / icon.texture.width, rect.height / icon.texture.height));
        GUI.color = previous;
    }

    private void Finish(string error, string sound)
    {
        busy = false;
        if (!string.IsNullOrEmpty(error)) NpcConversation.ShowNotice(error);
        else if (sound != null) GameAudio.Play(sound);
    }

    private void Close()
    {
        if (openBin != this) return;
        openBin = null;
        GameAudio.Play("bigDeSelect");
        InputController.SuppressWorldUseAfterModal();
    }

    private void OnDisable()
    {
        Close();
        // The coroutine stops with the farm: no half-shut mouth is left when it is shown again.
        foreach (var part in shipmentParts) Destroy(part);
        shipmentParts.Clear();
        lidFrame = 0;
        lidMotion = -1;
        if (lid != null) DrawLid();
    }

    private void OnDestroy()
    {
        if (sprite != null) Destroy(sprite);
    }
}
