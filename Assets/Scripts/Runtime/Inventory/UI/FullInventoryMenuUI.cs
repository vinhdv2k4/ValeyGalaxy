using UnityEngine;

/// <summary>
/// Opens and closes the GameMenu (GameMenuPagesUI draws it) and keeps what the scene gives it: the inventory, the
/// atlases, the recipes and the farm's figures. The scene's old tabs, bag and sheet stay hidden.
/// </summary>
public class FullInventoryMenuUI : MonoBehaviour
{
    [Header("Dependencies")]
    [SerializeField] private PlayerInventory playerInventory;
    [SerializeField] private GameObject menuRoot;
    [SerializeField] private GameObject hudToolbar;

    [Header("Sub-Views (SOLID SRP)")]
    [SerializeField] private MenuTabStripUI tabStrip;
    [SerializeField] private BackpackGridUI backpackGrid;
    [SerializeField] private CharacterSheetUI characterSheet;
    [SerializeField] private Texture2D worldMap;
    [SerializeField] private Texture2D secondaryCursors;
    [SerializeField] private TextAsset fishDefinitions;
    [SerializeField] private TextAsset cookingRecipes;
    [SerializeField] private Texture2D craftablesAtlas;
    [SerializeField] private Texture2D objectsAtlas;
    [SerializeField] private TextAsset craftingRecipes;

    [Header("Sprite Assets")]
    [SerializeField] private Sprite normalSlotSprite;
    [SerializeField] private Sprite selectedSlotSprite;
    [SerializeField] private Sprite lockedSlotSprite;
    [SerializeField] private Sprite miniFarmerSprite;

    [Header("Profile Info (Matching Reference Photo)")]
    [SerializeField] private string playerName = "";
    [SerializeField] private string farmName = "";
    [SerializeField] private int currentFunds;
    public int CurrentFunds => currentFunds;
    public Texture2D CraftablesAtlas => craftablesAtlas;
    public Texture2D ObjectsAtlas => objectsAtlas;
    internal TextAsset CraftingRecipes => craftingRecipes;
    internal TextAsset CookingRecipes => cookingRecipes;
    public long TotalEarnings => totalEarnings;
    public string PlayerName => playerName;
    public string FarmName => farmName;
    internal Vector2Int? PlayerMapTile => playerInventory == null ? null :
        NpcPathfinder.WorldToTile(playerInventory.transform.position);
    /// <summary>GameMenu.readyToClose: false while an item is on the cursor.</summary>
    internal bool ReadyToClose => pages == null || pages.ReadyToClose;

    public static FullInventoryMenuUI Instance { get; private set; }
    public static bool IsOpen { get; private set; }

    [SerializeField] private long totalEarnings;
    [SerializeField] private string petName = "";

    private IReadOnlyInventory readOnlyInventory;
    private IInventoryController inventoryController;
    private GameMenuPagesUI pages;

    private void Awake()
    {
        Instance = this;
        currentFunds = 0;
    }

    public void SetServerFunds(long amount) => currentFunds = amount < 0 ? 0 : amount > int.MaxValue ? int.MaxValue : (int)amount;

    public void SetServerTotalEarnings(long amount) => totalEarnings = amount < 0 ? 0 : amount;

    private void Start()
    {
        CreatedFarmer farmer = StartupSession.Farmer;
        if (farmer != null)
        {
            playerName = farmer.name ?? "";
            farmName = farmer.farmName ?? "";
        }
        if (playerInventory == null) playerInventory = FindFirstObjectByType<PlayerInventory>();
        if (playerInventory != null) BindInventory(playerInventory, playerInventory);
        if (menuRoot == null) return;

        // The scene's own menu is not seen any more; its root still carries the pages.
        foreach (Transform child in menuRoot.transform)
        {
            if (!child.TryGetComponent(out CanvasGroup hidden)) hidden = child.gameObject.AddComponent<CanvasGroup>();
            hidden.alpha = 0f;
            hidden.blocksRaycasts = hidden.interactable = false;
        }
        if (menuRoot.TryGetComponent(out UnityEngine.UI.Graphic backdrop)) backdrop.enabled = false;
        pages = menuRoot.GetComponent<GameMenuPagesUI>();
        if (pages == null) pages = menuRoot.AddComponent<GameMenuPagesUI>();
        pages.Initialize(worldMap, objectsAtlas, secondaryCursors, fishDefinitions, cookingRecipes, readOnlyInventory, Close);
        menuRoot.SetActive(false);
        IsOpen = false;
    }

    public void BindInventory(IReadOnlyInventory readOnly, IInventoryController controller)
    {
        if (readOnlyInventory != null) readOnlyInventory.OpenChanged -= OnOpenChanged;
        readOnlyInventory = readOnly;
        inventoryController = controller;
        if (readOnlyInventory == null) return;
        readOnlyInventory.OpenChanged += OnOpenChanged;
        pages?.BindInventory(readOnlyInventory);
    }

    private void OnEnable() => LocationManager.ArrivedBehindFade += NoteArrival;

    private void OnDisable() => LocationManager.ArrivedBehindFade -= NoteArrival;

    private static void NoteArrival(GameLocation map) => GameMenuPagesUI.NoteArrival(map == null ? null : map.LocationName);

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        IsOpen = false;
        if (readOnlyInventory != null) readOnlyInventory.OpenChanged -= OnOpenChanged;
    }

    /// <summary>GameMenu's constructor: the menu opens on a tab, as new.</summary>
    internal void Open(int tab)
    {
        if (IsOpen || inventoryController == null) return;
        inventoryController.SetOpen(true);
        if (IsOpen && tab != 0) pages?.Opened(tab);
    }

    /// <summary>The menu key, Esc or B: closes what is open over the page first, then the menu if it can be left.</summary>
    internal void TryClose()
    {
        if (!IsOpen || pages != null && pages.CloseOpenProfile() || !ReadyToClose) return;
        Close();
    }

    private void Close()
    {
        if (inventoryController != null) inventoryController.SetOpen(false);
        else OnOpenChanged(false);
    }

    private void OnOpenChanged(bool isOpen)
    {
        if (IsOpen == isOpen) return;
        GameAudio.Play(isOpen ? "bigSelect" : "bigDeSelect");
        if (!isOpen)
        {
            InputController.SuppressWorldUseAfterModal();
            pages?.CloseCrafting();
        }
        IsOpen = isOpen;
        if (menuRoot != null) menuRoot.SetActive(isOpen);
        if (isOpen) pages?.Opened();
        RefreshHudToolbar();
    }

    internal void RefreshHudToolbar() =>
        hudToolbar?.SetActive(!IsOpen && !StartupSession.IsOpening);
}
