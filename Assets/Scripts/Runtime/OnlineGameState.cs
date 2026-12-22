using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The farmer's server-side game: loads and applies snapshots, keeps the bag in sync and is the
/// one place gameplay sends requests through. Requests are grouped by system in the partial
/// files OnlineGameState.Farm / Inventory / Economy / Progress / Ranch / Objects; item ids are
/// resolved by <see cref="OnlineItemCatalog"/> and farmhouse chests live in <see cref="FarmhouseChests"/>.
/// </summary>
public sealed partial class OnlineGameState : MonoBehaviour
{
    private StartupApiClient api;
    private PlayerInventory inventory;
    private FullInventoryMenuUI inventoryUi;
    private readonly OnlineItemCatalog catalog = new();
    private FarmhouseChests chests;
    // The crop map (Farm or Greenhouse) whose crops were last loaded on arrival.
    private string cropMapLoaded;
    private bool clockSubscribed;

    public OnlineGameSnapshot Snapshot { get; private set; }
    internal OnlinePlayerSession SavedSession { get; private set; }
    internal event Action SnapshotApplied;
    public string LastError { get; private set; }
    internal bool IsSettlingDay => shippingSettlementInProgress;
    internal FullInventoryMenuUI InventoryUi => inventoryUi;
    public bool IsChestInteractionOpen => (chests != null && chests.IsInteracting) || JunimoNoteMenu.IsOpen ||
        CommunityCenterRooms.IsCelebrating || AdminPanel.IsOpen;
    internal StartupApiClient Api => api;
    /// <summary>Applies a snapshot returned by an admin command.</summary>
    internal void ApplyAdminSnapshot(OnlineGameSnapshot snapshot, string error) => ApplyResult(snapshot, error);
    internal void ReloadFriendships() => RefreshNpcFriendships();

    internal ItemData ResolveItem(string id) => catalog.Resolve(id);
    internal static ItemData ResolveAnimalTool(string id) => OnlineItemCatalog.ResolveAnimalTool(id);
    /// <summary>Places a chest on the clicked tile or the one in front (farmhouse only).</summary>
    internal bool TryPlaceChest(Vector2? pointer, Vector2 standing, Vector2 facing) =>
        chests != null && chests.TryPlaceAt(pointer, standing, facing);
    internal bool CanPlaceChest(Vector2Int tile) => chests != null && chests.CanPlaceAt(tile.x, tile.y);
    public bool TryOpenChest(Vector2? pointer, Vector3 playerPosition) =>
        chests != null && chests.TryOpenChest(pointer, playerPosition);

    public void Initialize(StartupApiClient client, OnlineGameSnapshot initialSnapshot = null)
    {
        api = client;
        ItemCatalogInfo.EnsureLoaded(this, api);
        inventory = GetComponent<PlayerInventory>();
        inventoryUi = FindFirstObjectByType<FullInventoryMenuUI>();
        catalog.InventoryUi = inventoryUi;
        catalog.LoadBundled();
        chests = new FarmhouseChests(this, inventory);
        if (inventory != null) inventory.IsLocked = true;
        if (inventoryUi != null) inventoryUi.SetServerFunds(0);
        if (FarmDayClock.Instance != null)
        {
            FarmDayClock.Instance.DayStarted += OnDayStarted;
            clockSubscribed = true;
        }
        if (GetComponent<NetworkPlayerController>() != null && GetComponent<CutsceneDirector>() == null)
            gameObject.AddComponent<CutsceneDirector>().Initialize(this);
        if (initialSnapshot != null) ApplyResult(initialSnapshot, null);
        else StartCoroutine(api.LoadGameState(ApplyResult));
        RefreshNpcFriendships();
        StartCoroutine(MonitorServer());
    }

    private IEnumerator MonitorServer()
    {
        bool wasConnected = true;
        while (api != null && api.IsSignedIn)
        {
            yield return api.Probe(error =>
            {
                if (wasConnected && error != null)
                    Debug.LogWarning("Game server connection lost: " + error);
                else if (!wasConnected && error == null)
                    Debug.Log("Game server connection restored. Players online: " + api.OnlinePlayers);
                wasConnected = error == null;
                // The first load failed (server down while entering): the bag stays locked until a
                // snapshot arrives, so fetch it again once the server answers.
                if (error == null && Snapshot == null) Reload();
                if (error == null && !shippingSettlementInProgress && Snapshot != null &&
                    FarmDayClock.Instance != null && FarmDayClock.Instance.Day > Snapshot.gameDay)
                    StartCoroutine(SettleShippingDay(Snapshot.gameDay + 1));
            });
            yield return new WaitForSecondsRealtime(15f);
        }
    }

    private void Update()
    {
        if (Snapshot == null) return;
        TickLeaderRewards();
        var location = LocationManager.Instance;
        if (location != null && !location.IsWarping &&
            int.TryParse(location.CurrentLocation?.LocationName, out int floor))
            RecordMineArrival(floor);
        if (FarmDayClock.Instance?.IsChangingDay == true)
        {
            chests?.CloseAll();
            JunimoNoteMenu.Shut();
            return;
        }
        string here = LocationManager.Instance?.CurrentLocation?.LocationName;
        bool cropMap = IsCropMap(here);
        if (cropMap && cropMapLoaded != here)
        {
            cropMapLoaded = here;
            RefreshFarmCrops();
        }
        else if (!cropMap) cropMapLoaded = null;
        chests?.Tick();
    }

    public void Reload(Action<string> done = null)
    {
        if (api == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.LoadGameState((snapshot, error) => { ApplyResult(snapshot, error); done?.Invoke(error); }));
    }

    /// <summary>Sends the current position now, for a position-checked claim that was refused.</summary>
    internal void RefreshPresence(Action done) => StartCoroutine(PushPresenceThen(done));

    private IEnumerator PushPresenceThen(Action done)
    {
        yield return PushPresence();
        done?.Invoke();
    }

    private IEnumerator PushPresence()
    {
        var motor = GetComponent<CharacterMotor>();
        string here = LocationManager.Instance?.CurrentLocation?.LocationName;
        if (motor == null || string.IsNullOrEmpty(here)) yield break;
        Vector3 position = motor.StandingPosition;
        Vector2 facing = motor.Facing;
        yield return api.SyncWorldPresence(position.x, position.y, facing.x, facing.y, here, (_, error) =>
        {
            if (error != null) Debug.LogWarning("Presence sync before collecting failed: " + error);
        });
    }

    private void ApplyResult(OnlineGameSnapshot snapshot, string error)
    {
        LastError = error;
        if (!string.IsNullOrEmpty(error))
        {
            // A refusal ("not enough money", "too far away"...) is the server doing its job, not a
            // bug: a warning, so the editor's Error Pause does not stop play mode over it.
            Debug.LogWarning("Server refused the request: " + error);
            return;
        }
        // Only /api/game/state carries the saved session; keep it before later snapshots replace it.
        if (SavedSession == null && snapshot?.session != null && snapshot.session.day > 0)
            SavedSession = snapshot.session;
        if (snapshot == null || Snapshot != null && snapshot.version < Snapshot.version) return;
        if (Snapshot != null && snapshot != null && snapshot.achievements != null)
        {
            foreach (int id in snapshot.achievements)
                if (Snapshot.achievements == null ||
                    Array.IndexOf(Snapshot.achievements, id) < 0)
                {
                    // Game1.getAchievement: HUDMessage(title, achievement: true).
                    GameAudio.Play("achievement");
                    HudToast.ShowTyped("Thành tựu: " + (GameMenuPagesUI.AchievementTitle(id) ?? id.ToString()), HudToast.Achievement);
                }
        }
        bool vegetationDayChanged = Snapshot == null || Snapshot.gameDay != snapshot.gameDay;
        if (Snapshot != null && !vegetationDayChanged && snapshot.piecesOfHay > Snapshot.piecesOfHay)
            // Grass.performToolAction: HUDMessage("Hay", 1, true, LightGoldenrodYellow, Object 178) per piece.
            HudToast.ShowItem(ResolveItem("object_178"), snapshot.piecesOfHay - Snapshot.piecesOfHay);
        // A lost book found by this change went to the library: name it (not on the first load).
        if (Snapshot != null && snapshot.lostBooksFound > Snapshot.lostBooksFound)
            LibraryBooks.Announce(Snapshot.lostBooksFound, snapshot.lostBooksFound);
        bool firstSnapshot = Snapshot == null;
        Snapshot = snapshot;
        // The game was closed with an item on the crafting page's cursor or in a bundle's slot: back into the bag.
        if (firstSnapshot && (snapshot.crafting?.Held != null || snapshot.bundles?.Partial != null)) MoveHeldItem("stow", -1, false, null);
        SlingshotPouch.Observe(snapshot, ResolveItem);
        var stats = GetComponent<NetworkCharacterStats>();
        stats?.ApplyMineStardrop(snapshot.HasClaimedMineChest(100));
        stats?.ApplyEatenStardrops(snapshot.stardropsEaten);
        stats?.ApplySkillProgress(snapshot);
        stats?.ApplyEquipment(snapshot.equipment);
        FarmDayClock.Instance?.RestoreDay(snapshot.gameDay, snapshot.weather, snapshot.dailyLuck, snapshot.songIndex);
        if (inventory != null)
        {
            inventory.SetUnlockedSlots(snapshot.bagSize);
            inventory.ReplaceFromServer(snapshot.inventory, ResolveItem);
            inventory.IsLocked = false;
        }
        if (inventoryUi != null)
        {
            inventoryUi.SetServerFunds(snapshot.money);
            inventoryUi.SetServerTotalEarnings(snapshot.totalEarnings);
        }
        chests?.Sync(snapshot);
        FarmRanchView.Refresh(LocationManager.Instance?.CurrentLocation, snapshot);
        PlacedObjectsView.Refresh(LocationManager.Instance?.CurrentLocation, snapshot);
        FruitTreeView.Refresh(LocationManager.Instance?.CurrentLocation, snapshot);
        FarmPestView.Refresh(LocationManager.Instance?.CurrentLocation, snapshot);
        if (vegetationDayChanged)
            FarmResourceSpawner.Instance?.RestoreVegetation(LocationManager.Instance?.CurrentLocation, snapshot);
        chests?.RefreshOpenPanel();
        SnapshotApplied?.Invoke();
    }

    private void OnDestroy()
    {
        if (clockSubscribed && FarmDayClock.Instance != null)
            FarmDayClock.Instance.DayStarted -= OnDayStarted;
        chests?.Dispose();
    }
}
