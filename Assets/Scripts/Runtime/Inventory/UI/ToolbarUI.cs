using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Toolbar: the bag's first row at the bottom of the HUD (at the top while the farmer stands low on the
/// screen), its keys (1 to =), the mouse wheel and Tab. Drawn in HUD pixels (<see cref="HudCanvas"/>).
/// </summary>
public class ToolbarUI : MonoBehaviour
{
    internal const string PinPref = "GameMenu.PinToolbar", InvertScrollPref = "GameMenu.InvertScroll";
    private const int Slots = PlayerInventory.ToolbarCount;
    private const int SlotTile = 10, SelectedTile = 56; // Maps/MenuTiles
    private static readonly string[] KeyLabels = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=" };
    private static readonly Key[] Keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6,
        Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0, Key.Minus, Key.Equals };
    private static readonly Color DimGray = new(105f / 255f, 105f / 255f, 105f / 255f);

    private static ToolbarUI instance;

    [SerializeField] private PlayerInventory playerInventory;
    [SerializeField] private RectTransform toolbarPanel;

    private readonly float[] scales = new float[Slots];
    private CharacterMotor motor;
    private Camera worldCamera;
    private bool atTop, shiftPending;
    private float transparency = 1f, pendingTicks;

    private void Awake()
    {
        instance = this;
        for (int i = 0; i < Slots; i++) scales[i] = 1f;
        // The prefab's own panel is only a placeholder: everything is drawn in OnGUI.
        if (toolbarPanel != null)
            foreach (Graphic graphic in toolbarPanel.GetComponentsInChildren<Graphic>(true)) graphic.enabled = false;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    /// <summary>Toolbar.draw returns while a menu is open.</summary>
    private static bool IsMenuOpen => GameUi.IsMenuOrInventoryOpen ||
        LocationManager.LocalFarmerComponent<OnlineGameState>() is OnlineGameState online && online.IsChestInteractionOpen ||
        LocationManager.LocalFarmerComponent<FishingController>() is FishingController fishing &&
        fishing.State == FishingController.FishingState.Minigame;

    private static bool IsVisible => instance != null && instance.isActiveAndEnabled && instance.playerInventory != null &&
        HudCanvas.IsShown && !IsMenuOpen;

    /// <summary>Toolbar.isWithinBounds: the row of slots takes the mouse from the world.</summary>
    internal static bool IsPointerOver(Vector2 mouseScreen) => IsVisible && instance.SlotAt(mouseScreen) >= 0;

    /// <summary>The first slot's corner in HUD pixels.</summary>
    private Vector2 Origin => new(HudCanvas.Width / 2f - 384f, (atTop ? 112f : HudCanvas.Height) - 88f);

    private int SlotAt(Vector2 mouseScreen)
    {
        Vector2 at = new Vector2(mouseScreen.x, Screen.height - mouseScreen.y) / HudCanvas.Scale - Origin;
        return at.x >= 0f && at.x < Slots * 64f && at.y >= 0f && at.y < 64f ? (int)(at.x / 64f) : -1;
    }

    private void Update()
    {
        if (playerInventory == null) playerInventory = FindFirstObjectByType<PlayerInventory>();
        if (playerInventory == null) return;
        if (motor == null) motor = playerInventory.GetComponent<CharacterMotor>();
        Place();
        if (IsMenuOpen || HudCanvas.IsEventUp) return;
        HandleMouse();
        HandleKeys();
    }

    /// <summary>The bar's side and strength, and the slots' swelling, a 60th of a second at a time.</summary>
    private void Place()
    {
        if (worldCamera == null) worldCamera = Camera.main;
        float below = 0f, toBottom = float.PositiveInfinity;
        if (worldCamera != null && motor != null)
        {
            below = worldCamera.transform.position.y - motor.StandingPosition.y;
            toBottom = worldCamera.orthographicSize - below;
        }
        bool pinned = PlayerPrefs.GetInt(PinPref, 0) != 0;
        // Toolbar.draw: to the top once the farmer is more than a tile below the middle of the view.
        atTop = !pinned && below > 1f;
        Mouse mouse = Mouse.current;
        int hovered = mouse != null && IsVisible ? SlotAt(mouse.position.ReadValue()) : -1;
        pendingTicks = Mathf.Min(pendingTicks + Time.unscaledDeltaTime * 60f, 30f);
        for (; pendingTicks >= 1f; pendingTicks--)
        {
            if (!pinned) transparency = 1f;
            else
            {
                transparency = Mathf.Min(1f, transparency + 0.075f);
                if (toBottom < 3f) transparency = Mathf.Max(0.33f, transparency - 0.15f);
            }
            for (int i = 0; i < Slots; i++)
            {
                if (i != hovered) scales[i] = Mathf.Max(1f, scales[i] - 0.025f);
                else if (HasItem(i)) scales[i] = Mathf.Min(1.1f, scales[i] + 0.05f);
                scales[i] = Mathf.Max(1f, scales[i] - 0.025f);
            }
        }
    }

    private bool HasItem(int slot) => playerInventory.GetSlot(slot) is { IsEmpty: false };

    private void HandleMouse()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null || !IsVisible || playerInventory.IsLocked || !mouse.leftButton.wasPressedThisFrame) return;
        int slot = SlotAt(mouse.position.ReadValue());
        if (slot < 0) return;
        playerInventory.SelectSlot(slot);
        // An object is held up over the head; tools and an empty slot are not.
        InventorySlot item = playerInventory.SelectedItem;
        GameAudio.Play(item != null && !item.IsEmpty && !PlayerAppearance.IsTool(item) ? "pickUpItem" : "stoneStep");
    }

    private void HandleKeys()
    {
        // IsLocked is Farmer.UsingTool.
        if (playerInventory.IsLocked) return;
        Keyboard keyboard = Keyboard.current;
        Gamepad pad = Gamepad.current;
        if (keyboard != null)
            for (int i = 0; i < Slots; i++)
                if (keyboard[Keys[i]].wasPressedThisFrame)
                {
                    playerInventory.SelectSlot(i);
                    break;
                }
        if (motor != null && !motor.IsMovementEnabled) return;
        Mouse mouse = Mouse.current;
        float wheel = mouse == null || AuctionHallView.IsPointerOverPanel(mouse.position.ReadValue()) ? 0f : mouse.scroll.ReadValue().y;
        int step = wheel > 0.1f || pad?.leftTrigger.wasPressedThisFrame == true ? -1
            : wheel < -0.1f || pad?.rightTrigger.wasPressedThisFrame == true ? 1 : 0;
        if (step != 0) SwitchTool(PlayerPrefs.GetInt(InvertScrollPref, 0) != 0 ? -step : step);

        if (keyboard?.tabKey.wasPressedThisFrame == true) ShiftRow(!keyboard.leftCtrlKey.isPressed);
        else if (pad?.rightShoulder.wasPressedThisFrame == true) ShiftRow(true);
        else if (pad?.leftShoulder.wasPressedThisFrame == true) ShiftRow(false);
    }

    private bool IsBagEmpty()
    {
        for (int i = 0; i < playerInventory.UnlockedSlots; i++) if (HasItem(i)) return false;
        return true;
    }

    /// <summary>Game1.pressSwitchToolButton: one slot along, then on over the empty ones.</summary>
    private void SwitchTool(int step)
    {
        if (IsBagEmpty()) return;
        int slot = (playerInventory.SelectedIndex + step + Slots) % Slots;
        for (int i = 0; i < Slots && !HasItem(slot); i++) slot = (slot + step + Slots) % Slots;
        playerInventory.SelectSlot(slot);
        GameAudio.Play("toolSwap");
    }

    /// <summary>Farmer.shiftToolbar: the next row of the bag (or, with left Ctrl, the one before) comes to the toolbar.</summary>
    private void ShiftRow(bool right)
    {
        var online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        if (online == null || shiftPending || IsBagEmpty()) return;
        GameAudio.Play("shwip");
        for (int i = 0; i < Slots; i++) scales[i] = 1f + (right ? i : 11 - i) * 0.03f;
        if (playerInventory.UnlockedSlots <= Slots) return;
        shiftPending = true;
        online.ShiftToolbar(right, _ => shiftPending = false);
    }

    private void OnGUI()
    {
        GUI.depth = HudCanvas.ToolbarDepth;
        if (Event.current.type != EventType.Repaint || !IsVisible) return;
        Matrix4x4 previous = HudCanvas.Begin(HudCanvas.ToolbarDepth);
        Vector2 origin = Origin;
        var tint = new Color(1f, 1f, 1f, transparency);
        StardewUiAtlas.DrawTextureBox(new Rect(origin.x - 16f, origin.y - 16f, 800f, 96f), StardewUiAtlas.MenuTiles,
            StardewUiAtlas.MenuBoxSourceRect, tint, 1f, drawShadow: false);
        int selected = playerInventory.SelectedIndex;
        for (int i = 0; i < Slots; i++)
        {
            var slot = new Rect(origin.x + i * 64f, origin.y, 64f, 64f);
            StardewUiAtlas.DrawMenuTilesSprite(slot, StardewUiAtlas.MenuTileRect(i == selected ? SelectedTile : SlotTile), tint);
            // Game1.tinyFont is not in the content: the small font at half its size.
            GameText.Draw(new Rect(slot.x + 4f, slot.y - 8f, 32f, 16f), KeyLabels[i], GameText.Face.Small,
                new Color(DimGray.r, DimGray.g, DimGray.b, transparency), 0.5f, shadow: false);
        }
        for (int i = 0; i < Slots; i++)
            if (playerInventory.GetSlot(i) is { IsEmpty: false } item)
                ItemMenuDrawing.Draw(new Vector2(origin.x + i * 64f, origin.y), item.Data, item.Amount,
                    i == selected ? 0.9f : scales[i] * 0.8f, transparency);

        int hovered = Mouse.current != null ? SlotAt(Mouse.current.position.ReadValue()) : -1;
        if (hovered >= 0 && playerInventory.GetSlot(hovered) is { IsEmpty: false, Data: not null } shown)
            GameText.DrawTooltip(shown.Data.displayName,
                string.IsNullOrWhiteSpace(shown.Data.description) ? null : shown.Data.description,
                HudCanvas.Width, HudCanvas.Height, GameText.ItemRows(shown.Data), shown.Data);
        HudCanvas.End(previous);
    }
}
