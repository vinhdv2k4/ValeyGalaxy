using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// SRP: Manages visual representation and user interactions for a single inventory slot.
/// Slot metrics (64x64 tile with icon, red active border, tiny count, and hover scale).
/// </summary>
public class InventorySlotUI : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [Header("UI References")]
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Image highlightBorder;
    [SerializeField] private Image iconImage;
    [SerializeField] private TextMeshProUGUI amountText;
    [SerializeField] private TextMeshProUGUI slotNumberText;
    [SerializeField] private GameObject waterGauge;
    [SerializeField] private RectTransform waterFillRect;

    [Header("Sprite Assets (MenuTiles)")]
    [SerializeField] private Sprite normalSlotSprite;
    [SerializeField] private Sprite selectedSlotSprite;
    [SerializeField] private Sprite lockedSlotSprite;

    private int slotIndex;
    private bool isSelected;
    private bool isLocked;
    private Vector3 baseScale = Vector3.one;
    private PlayerFarmingInteractor waterSource;
    private bool showsWater;
    private bool inventoryPageStyle;
    private readonly List<UnityEngine.UI.RawImage> amountDigits = new();
    private readonly List<UnityEngine.UI.RawImage> amountShadows = new();

    public int SlotIndex => slotIndex;

    public event Action<int> Clicked;
    /// <summary>Right clicks; views that do not listen keep treating them as clicks.</summary>
    public event Action<int> RightClicked;
    /// <summary>A left-button drag started on this slot.</summary>
    public event Action<int> DragStarted;
    /// <summary>The drag ended; the object under the pointer is where the item was dropped (or null).</summary>
    public event Action<int, GameObject> DragEnded;
    public event Action<int> Hovered;
    public event Action<int> Unhovered;

    public void UseInventoryPageStyle()
    {
        inventoryPageStyle = true;
    }

    private void Awake()
    {
        baseScale = transform.localScale;
        if (iconImage != null) iconScale = iconImage.rectTransform.localScale;
        if (amountText != null) amountText.enabled = false;
    }

    // MeleeWeapon.drawInMenu: a weapon whose special move is cooling down is covered from the
    // bottom by a red block for the share of the wait left, and swells once it is ready again.
    private MeleeWeaponType? cooldownWeapon;
    private UnityEngine.UI.RawImage cooldownBlock;
    private Vector3 iconScale = Vector3.one;

    // Slingshot.drawInMenu: ô chạc ná hiện số đạn đang nạp thay cho số lượng của chính nó.
    private bool showsPouch;
    private int shownPouchAmount = -1;

    private void Update()
    {
        if (showsPouch)
        {
            int amount = SlingshotPouch.Loaded?.amount ?? 0;
            if (amount != shownPouchAmount)
            {
                shownPouchAmount = amount;
                RenderStackCount(amount);
            }
        }
        if (cooldownWeapon == null)
        {
            if (cooldownBlock != null && cooldownBlock.enabled) cooldownBlock.enabled = false;
            return;
        }
        MeleeWeaponType type = cooldownWeapon.Value;
        float remaining = WeaponCooldowns.Remaining(type);
        if (remaining > 0f)
        {
            EnsureCooldownBlock();
            cooldownBlock.rectTransform.anchorMax = new Vector2(1f, remaining);
            cooldownBlock.enabled = true;
        }
        else if (cooldownBlock != null) cooldownBlock.enabled = false;
        if (iconImage != null) iconImage.rectTransform.localScale = iconScale * (1f + WeaponCooldowns.AddedScale(type));
    }

    private void EnsureCooldownBlock()
    {
        if (cooldownBlock != null) return;
        var view = new GameObject("Weapon Cooldown", typeof(RectTransform), typeof(UnityEngine.UI.RawImage));
        view.transform.SetParent(transform, false);
        cooldownBlock = view.GetComponent<UnityEngine.UI.RawImage>();
        cooldownBlock.raycastTarget = false;
        cooldownBlock.texture = Texture2D.whiteTexture;
        cooldownBlock.color = new Color(1f, 0f, 0f, 0.66f);
        RectTransform rect = cooldownBlock.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        // Over the icon, under the stack count and quality star.
        if (iconImage != null) view.transform.SetSiblingIndex(iconImage.transform.GetSiblingIndex() + 1);
    }

    private void OnDestroy()
    {
        if (waterSource != null) waterSource.WaterChanged -= OnWaterChanged;
    }

    public void Initialize(int index, Sprite normal, Sprite selected, Sprite locked, bool showNumber = true)
    {
        slotIndex = index;
        normalSlotSprite = normal;
        selectedSlotSprite = selected;
        lockedSlotSprite = locked;

        if (highlightBorder != null)
        {
            highlightBorder.sprite = selectedSlotSprite;
            highlightBorder.enabled = false;
        }

        UpdateSlotNumberLabel(showNumber);
    }

    private void UpdateSlotNumberLabel(bool showNumber = true)
    {
        if (slotNumberText == null) return;

        if (!showNumber)
        {
            slotNumberText.enabled = false;
            return;
        }

        // Toolbar slots 0..11 show keys 1..9, 0, -, =
        if (slotIndex < 12)
        {
            string label = slotIndex switch
            {
                9 => "0",
                10 => "-",
                11 => "=",
                _ => (slotIndex + 1).ToString()
            };
            slotNumberText.text = label;
            slotNumberText.enabled = true;
        }
        else
        {
            slotNumberText.enabled = false;
        }
    }

    public void Render(IReadOnlyItemSlot slot, bool selected, bool locked)
    {
        isSelected = selected;
        isLocked = locked;
        showsWater = !locked && slot != null && !slot.IsEmpty &&
            slot.Data != null && slot.Data.kind == PlayerItemKind.WateringCan;
        if (showsWater) EnsureWaterSource();
        if (waterGauge != null) waterGauge.SetActive(showsWater);

        // 1. Background Frame
        if (backgroundImage != null)
        {
            if (isLocked && !inventoryPageStyle)
            {
                backgroundImage.sprite = lockedSlotSprite;
                backgroundImage.color = new Color(1f, 1f, 1f, 0.6f);
            }
            else
            {
                backgroundImage.sprite = normalSlotSprite;
                backgroundImage.color = Color.white;
            }
        }

        // 2. Selection Border (Tile 56 red border)
        if (highlightBorder != null)
        {
            bool lockOverlay = inventoryPageStyle && isLocked;
            highlightBorder.sprite = lockOverlay ? lockedSlotSprite : selectedSlotSprite;
            highlightBorder.color = lockOverlay ? new Color(1f, 1f, 1f, 0.5f) : Color.white;
            highlightBorder.enabled = lockOverlay || isSelected && !isLocked;
        }

        // A weapon with a special move shows its cooldown (a scythe has none).
        cooldownWeapon = !isLocked && slot != null && !slot.IsEmpty &&
            slot.Data is MeleeWeaponData weapon && !weapon.IsScythe() ? weapon.weaponType : null;
        if (cooldownWeapon == null && iconImage != null) iconImage.rectTransform.localScale = iconScale;

        // 3. Item Content
        if (isLocked || slot == null || slot.IsEmpty)
        {
            showsPouch = false;
            if (iconImage != null) iconImage.enabled = false;
            RenderStackCount(0);
            RenderQuality(null);
        }
        else
        {
            if (iconImage != null)
            {
                iconImage.sprite = slot.Data.GetIcon();
                iconImage.enabled = iconImage.sprite != null;
            }

            showsPouch = SlingshotPouch.IsSlingshot(slot);
            shownPouchAmount = showsPouch ? SlingshotPouch.Loaded?.amount ?? 0 : -1;
            RenderStackCount(showsWater ? 0 : showsPouch ? shownPouchAmount : slot.Amount);
            RenderQuality(slot.Data?.itemId);
        }
        RefreshWaterVisuals();
    }

    private UnityEngine.UI.RawImage qualityStar;

    private void RenderQuality(string itemId)
    {
        Rect? source = ItemQuality.StarSource(itemId);
        if (source == null)
        {
            if (qualityStar != null) qualityStar.enabled = false;
            return;
        }
        if (qualityStar == null)
        {
            var view = new GameObject("Quality Star", typeof(RectTransform), typeof(UnityEngine.UI.RawImage));
            view.transform.SetParent(transform, false);
            qualityStar = view.GetComponent<UnityEngine.UI.RawImage>();
            qualityStar.raycastTarget = false;
            RectTransform rect = qualityStar.rectTransform;
            // Object.drawInMenu: the 8x8 star at 3x, centred on (12, 52) of the 64 px slot: flush with its bottom-left corner.
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(24f / 64f, 24f / 64f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        qualityStar.texture = StardewUiAtlas.Cursors;
        qualityStar.uvRect = StardewUiAtlas.ToUvCursors(source.Value);
        qualityStar.enabled = true;
        qualityStar.transform.SetAsLastSibling();
    }

    private void RenderStackCount(int amount)
    {
        string digits = StardewUiAtlas.StackDigits(amount);
        Texture2D atlas = digits.Length > 0 ? StardewUiAtlas.Cursors : null;
        int count = atlas != null ? digits.Length : 0;
        while (amountDigits.Count < count)
        {
            // The count is drawn over everything else in the slot (icon, quality star) on its own
            // canvas, the shadow just under the digit.
            amountShadows.Add(CreateDigitImage("Stack Digit Shadow", 2));
            amountDigits.Add(CreateDigitImage("Stack Digit", 3));
        }

        Vector2 shadowOffset = StardewUiAtlas.StackShadowOffset;
        for (int i = 0; i < amountDigits.Count; i++)
        {
            bool visible = i < count;
            amountDigits[i].enabled = amountShadows[i].enabled = visible;
            if (!visible) continue;
            Rect bounds = StardewUiAtlas.StackDigitBounds(new Rect(0, 0, 64, 64), count, i);
            Rect source = StardewUiAtlas.TinyDigitSource(digits[i]);
            PlaceDigit(amountShadows[i], atlas, source, new Rect(bounds.position + shadowOffset, bounds.size),
                StardewUiAtlas.StackShadowColor);
            PlaceDigit(amountDigits[i], atlas, source, bounds, Color.white);
        }
    }

    private UnityEngine.UI.RawImage CreateDigitImage(string name, int order)
    {
        var view = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.RawImage));
        view.transform.SetParent(transform, false);
        var image = view.GetComponent<UnityEngine.UI.RawImage>();
        image.raycastTarget = false;
        var parentCanvas = GetComponentInParent<Canvas>();
        var layer = view.AddComponent<Canvas>();
        layer.overrideSorting = true;
        if (parentCanvas != null)
        {
            layer.sortingLayerID = parentCanvas.sortingLayerID;
            layer.sortingOrder = parentCanvas.sortingOrder + order;
        }
        return image;
    }

    private static void PlaceDigit(UnityEngine.UI.RawImage image, Texture2D atlas, Rect source, Rect bounds, Color color)
    {
        image.texture = atlas;
        image.uvRect = StardewUiAtlas.ToUvCursors(source);
        image.color = color;
        RectTransform rect = image.rectTransform;
        rect.anchorMin = new Vector2(bounds.xMin / 64f, 1f - bounds.yMax / 64f);
        rect.anchorMax = new Vector2(bounds.xMax / 64f, 1f - bounds.yMin / 64f);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private void EnsureWaterSource()
    {
        if (waterSource != null) return;
        waterSource = FindFirstObjectByType<PlayerFarmingInteractor>();
        if (waterSource != null) waterSource.WaterChanged += OnWaterChanged;
    }

    private void OnWaterChanged(int remaining, int capacity)
    {
        RefreshWaterVisuals();
    }

    private void RefreshWaterVisuals()
    {
        if (waterFillRect != null && waterSource != null)
            waterFillRect.sizeDelta = new Vector2(48f *
                (waterSource.WaterCapacity <= 0 ? 0f : Mathf.Clamp01((float)waterSource.WaterLeft / waterSource.WaterCapacity)), 8f);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (isLocked) return;
        if (eventData.button == PointerEventData.InputButton.Right && RightClicked != null)
            RightClicked.Invoke(slotIndex);
        else Clicked?.Invoke(slotIndex);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (isLocked || eventData.button != PointerEventData.InputButton.Left) return;
        DragStarted?.Invoke(slotIndex);
    }

    // Required for the drag events; the held item itself is drawn under the cursor by the menu.
    public void OnDrag(PointerEventData eventData) { }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        DragEnded?.Invoke(slotIndex, eventData.pointerCurrentRaycast.gameObject);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (isLocked) return;
        // Hover scaling (Toolbar.cs performHoverAction scale = 1.1f)
        transform.localScale = baseScale * 1.08f;
        Hovered?.Invoke(slotIndex);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        transform.localScale = baseScale;
        Unhovered?.Invoke(slotIndex);
    }
}
