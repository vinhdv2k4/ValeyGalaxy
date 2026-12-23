using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Farm requests: crops, soil, watering, natural resources and forage.</summary>
public sealed partial class OnlineGameState
{
    private int farmCropRefreshVersion;
    private readonly Queue<(string Location, int X, int Y, string Kind, bool Stump, string Tool, Action<bool> Done)>
        naturalRemovals = new();
    private bool savingNaturalRemovals;

    /// <summary>The maps with crops: the Farm, the farmer's other land areas and the Greenhouse.</summary>
    internal static bool IsCropMap(string location) => LandSlots.IsFarmland(location) || location == GreenhouseSoil.Location;

    // The tiles of the Greenhouse and of the land areas are stored shifted (GreenhouseSoil, LandSlots): requests made
    // while one of them is shown name the stored tile, so the server can tell them from the farm's fields.
    private static string ShownMap => LocationManager.Instance?.CurrentLocation?.LocationName;
    private static int StoredX(int x) => ShownMap == GreenhouseSoil.Location
        ? GreenhouseSoil.ToStoredX(x) : x + LandSlots.OffsetX(LandSlots.SlotOf(ShownMap));
    private static int StoredY(int y) => ShownMap == GreenhouseSoil.Location
        ? GreenhouseSoil.ToStoredY(y) : y + LandSlots.OffsetY(LandSlots.SlotOf(ShownMap));

    /// <summary>A charged tool's map tiles as the server's soil tiles, which sit one row above the map's.</summary>
    private static IReadOnlyList<Vector2Int> StoredTiles(IReadOnlyList<Vector2Int> tiles)
    {
        var stored = new List<Vector2Int>(tiles.Count);
        foreach (var tile in tiles) stored.Add(new Vector2Int(StoredX(tile.x), StoredY(tile.y - 1)));
        return stored;
    }

    /// <summary>Reloads the crops of the map shown now (the fairy just ripened some, a menu looks at a field).</summary>
    internal void RefreshFarmCropsNow(Action loaded = null) => RefreshFarmCrops(_ => loaded?.Invoke());

    private void RefreshFarmCrops(Action<string> done = null)
    {
        if (api == null || !api.IsSignedIn)
        {
            done?.Invoke("Bạn chưa đăng nhập.");
            return;
        }
        int refreshVersion = ++farmCropRefreshVersion;
        GameLocation farm = LocationManager.Instance?.CurrentLocation;
        var farming = GetComponent<PlayerFarmingInteractor>();
        StartCoroutine(api.LoadFarmCrops((response, error) =>
        {
            if (!string.IsNullOrEmpty(error)) LastError = error;
            else if (refreshVersion == farmCropRefreshVersion && farm != null &&
                IsCropMap(farm.LocationName) && LocationManager.Instance?.CurrentLocation == farm)
            {
                farming?.RestoreServerCrops(response, ResolveItem);
                if (farm.LocationName == "Farm")
                    FarmResourceSpawner.Instance?.RestoreVegetation(farm, Snapshot, cropsLoaded: true);
            }
            done?.Invoke(error);
        }));
    }

    public void CollectResource(string location, int tileX, int tileY, ItemData item,
                                int amount, Action<string> done = null)
    {
        if (api == null || Snapshot == null || item == null)
        { done?.Invoke(ApiErrorCodes.Tag("Không nhặt được vật phẩm này.", ApiErrorCodes.InvalidRequest)); return; }
        catalog.Register(item);
        StartCoroutine(CollectWithFreshPresence(location, tileX, tileY, item.itemId, amount, done));
    }

    private IEnumerator CollectWithFreshPresence(string location, int tileX, int tileY, string itemId,
                                                 int amount, Action<string> done)
    {
        // The server checks the claim against the last presence sync and drops any presence
        // older than 8 seconds. One slow or failed background sync was enough to reject a
        // pickup made right next to the resource, so push the current position first.
        yield return PushPresence();
        yield return api.CollectResource(location, tileX, tileY, itemId, amount,
            (snapshot, error) =>
            {
                // A refused pickup is normal play (already collected, bag full); not an error to log.
                if (error == null) ApplyResult(snapshot, null);
                else LastError = error;
                done?.Invoke(error);
            });
    }

    public void PlantFarmCrop(int tileX, int tileY, int seedSlot, string seedItemId, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.PlantFarmCrop(StoredX(tileX), StoredY(tileY), seedSlot, seedItemId,
            (snapshot, error) =>
            {
                if (!string.IsNullOrEmpty(error)) { done?.Invoke(error); return; }
                ApplyResult(snapshot, null);
                RefreshFarmCrops(done);
            }));
    }

    internal void ChangeFarmSoil(int tileX, int tileY, bool clear, Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Đăng nhập để canh tác."); return; }
        StartCoroutine(api.ChangeFarmSoil(StoredX(tileX), StoredY(tileY), clear, (snapshot, error) =>
        {
            if (error != null) { done(error); return; }
            ApplyResult(snapshot, null);
            RefreshFarmCrops(done);
        }));
    }

    /// <summary>Charged Hoe: tills every eligible tile of the area in one request.</summary>
    internal void ChangeFarmSoilArea(int power, IReadOnlyList<Vector2Int> tiles, Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Đăng nhập để canh tác."); return; }
        StartCoroutine(api.ChangeFarmSoilArea(power, StoredTiles(tiles), (snapshot, error) =>
        {
            if (error != null) { done(error); return; }
            ApplyResult(snapshot, null);
            RefreshFarmCrops(done);
        }));
    }

    /// <summary>Charged Watering Can: waters every tile of the area in one request.</summary>
    internal void WaterFarmArea(int power, IReadOnlyList<Vector2Int> tiles, Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.WaterFarmArea(power, StoredTiles(tiles), (snapshot, error) =>
        {
            ApplyResult(snapshot, error);
            done?.Invoke(error);
        }));
    }

    internal void PayBaseFarmRentDebt(Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Đăng nhập để thanh toán."); return; }
        StartCoroutine(api.PayBaseFarmRentDebt((snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done(error);
        }));
    }

    public void WaterFarmCrop(int tileX, int tileY, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.WaterFarmCrop(StoredX(tileX), StoredY(tileY),
            (snapshot, error) => { ApplyResult(snapshot, error); done?.Invoke(error); }));
    }

    /// <summary>Whether the last crop harvest was doubled by the luck roll ("dwoop").</summary>
    internal bool LastHarvestDoubled { get; private set; }

    public void HarvestFarmCrop(int tileX, int tileY, Action<string> done = null)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.HarvestFarmCrop(StoredX(tileX), StoredY(tileY), (snapshot, error) =>
        {
            LastHarvestDoubled = error == null && snapshot != null && snapshot.harvestDoubled;
            ApplyResult(snapshot, error);
            done?.Invoke(error);
        }));
    }

    /// <summary>Pulls up a withered crop; the tile goes back to untilled ground.</summary>
    internal void ClearDeadCrop(int tileX, int tileY, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn chưa đăng nhập."); return; }
        StartCoroutine(api.HarvestFarmCrop(StoredX(tileX), StoredY(tileY), (snapshot, error) =>
        {
            if (error != null) { done?.Invoke(error); return; }
            ApplyResult(snapshot, null);
            RefreshFarmCrops(done);
        }));
    }

    internal void ClearNaturalResource(string location, int tileX, int tileY, string kind, bool stump,
        Action<bool> done)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null)
        {
            done(false);
            return;
        }
        // Grass.performToolAction: only a scythe sends hay to the silos, so the server is told the blade.
        string tool = kind == "grass" ? GetComponent<PlayerInventory>()?.SelectedItem?.itemData?.itemId : null;
        naturalRemovals.Enqueue((location, tileX, tileY, kind, stump, tool, done));
        if (!savingNaturalRemovals)
            StartCoroutine(SaveNaturalResources());
    }

    private IEnumerator SaveNaturalResources()
    {
        // A scythe can clear several markers with one swing. Save them in order.
        savingNaturalRemovals = true;
        while (naturalRemovals.Count > 0)
        {
            var removal = naturalRemovals.Dequeue();
            yield return SaveNaturalResource(removal.Location, removal.X, removal.Y,
                removal.Kind, removal.Stump, removal.Tool, removal.Done);
        }
        savingNaturalRemovals = false;
    }

    private IEnumerator SaveNaturalResource(string location, int tileX, int tileY, string kind, bool stump,
        string tool, Action<bool> done)
    {
        string requestId = Guid.NewGuid().ToString();
        string error = null;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            OnlineGameSnapshot saved = null;
            yield return api.ClearNaturalResource(requestId, location, tileX, tileY, kind, stump, tool,
                (snapshot, failure) => { saved = snapshot; error = failure; });
            if (saved != null && error == null)
            {
                done(true);
                ApplyResult(saved, null);
                yield break;
            }
            if (error == null || !(ApiErrorCodes.Is(error, ApiErrorCodes.Offline) ||
                ApiErrorCodes.Is(error, ApiErrorCodes.StateChanged) ||
                ApiErrorCodes.Is(error, ApiErrorCodes.AlreadyProcessed))) break;
        }
        LastError = error;
        Debug.LogWarning("Could not save vegetation: " + error);
        done(false);
        if (ApiErrorCodes.Is(error, ApiErrorCodes.VegetationChanged))
            Reload(_ => FarmResourceSpawner.Instance?.RestoreVegetation(LocationManager.Instance?.CurrentLocation, Snapshot));
    }

    /// <summary>Hoes the ground off the farm; what comes up falls on the ground.</summary>
    internal void HoeGround(string location, int power, IReadOnlyList<Vector2Int> tiles, Action<string> done)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(HoeWithFreshPresence(location, power, tiles, done));
    }

    private IEnumerator HoeWithFreshPresence(string location, int power, IReadOnlyList<Vector2Int> tiles, Action<string> done)
    {
        // The server checks that the farmer stands next to the ground.
        yield return PushPresence();
        yield return api.HoeGround(location, power, tiles, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        });
    }

    /// <summary>Picks a piece of the day's forage; the server checks the farmer stands next to it.</summary>
    internal void PickForage(string location, int x, int y, Action<string> done)
    {
        if (api == null || !api.IsSignedIn || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(PushThenForage(location, x, y, done));
    }

    private IEnumerator PushThenForage(string location, int x, int y, Action<string> done)
    {
        yield return PushPresence();
        yield return api.PickForage(location, x, y, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        });
    }

    internal void Fertilize(int tileX, int tileY, string itemId, Action<string> done)
    {
        if (api == null || Snapshot == null) { done("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.Fertilize(StoredX(tileX), StoredY(tileY), itemId, (snapshot, error) =>
        {
            if (error == null)
            {
                ApplyResult(snapshot, null);
                RefreshFarmCrops();
            }
            done(error);
        }));
    }
}
