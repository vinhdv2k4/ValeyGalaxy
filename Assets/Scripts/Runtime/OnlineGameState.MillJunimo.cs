using System;

/// <summary>Mill, Well and Junimo Hut requests (see FarmMillJunimoView).</summary>
public sealed partial class OnlineGameState
{
    /// <summary>Mill.doAction: puts the stack in a bag slot into the Mill's hopper.</summary>
    internal void LoadMill(string buildingId, int slot, string itemId, Action<string> done)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.LoadMill(buildingId, slot, itemId, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    /// <summary>Makes sure the building's chest exists on the server, then opens it in the chest menu.</summary>
    internal void OpenBuildingChest(string buildingId, Action<string> done = null)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.OpenBuildingChest(buildingId, (snapshot, error) =>
        {
            if (error == null)
            {
                ApplyResult(snapshot, null);
                chests?.OpenBuildingChest(buildingId);
            }
            done?.Invoke(error);
        }));
    }

    /// <summary>The hut chest menu's Junimo button: harvesting on or off (JunimoHut.noHarvest).</summary>
    internal void ToggleJunimoHarvest(string buildingId, Action<string> done = null)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.ToggleJunimoHarvest(buildingId, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
            done?.Invoke(error);
        }));
    }

    /// <summary>One trip of a Junimo Hut's Junimos; the farm's crops are reloaded after it.</summary>
    internal void JunimoHarvest(string buildingId, Action<string> done = null, int? tileX = null, int? tileY = null)
    {
        if (api == null || Snapshot == null) { done?.Invoke("Bạn cần đăng nhập."); return; }
        StartCoroutine(api.JunimoHarvest(buildingId, tileX, tileY, (snapshot, error) =>
        {
            if (error == null)
            {
                ApplyResult(snapshot, null);
                RefreshFarmCropsNow();
            }
            done?.Invoke(error);
        }));
    }
}
