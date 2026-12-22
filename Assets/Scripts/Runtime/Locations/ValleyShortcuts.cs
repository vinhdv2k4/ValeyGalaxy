using UnityEngine;

/// <summary>
/// "communityUpgradeShortcuts": the ways Robin opens between the maps, on the maps around the town (Beach, Forest,
/// Mountain.MakeMapModifications and GameLocation's Backwoods; TownCommunityCenterFacade has the town's own).
/// </summary>
internal sealed class ValleyShortcuts : MonoBehaviour
{
    internal const string Flag = "communityUpgradeShortcuts";
    private static readonly Vector2Int[] FilledWater =
        { new(81, 37), new(82, 37), new(83, 37), new(84, 37), new(85, 37), new(85, 38), new(85, 39), new(85, 40) };

    private GameLocation location;
    private MapOverride map;
    private bool open;
    private FarmBush bush;
    private float nextCheck;

    internal static void Attach(GameLocation map)
    {
        if (map.ContentMapName is not ("Beach" or "Beach-NightMarket" or "Forest" or "Mountain" or "Backwoods") ||
            map.GetComponent<ValleyShortcuts>() != null) return;
        var shortcuts = map.gameObject.AddComponent<ValleyShortcuts>();
        shortcuts.location = map;
        shortcuts.map = new MapOverride(map);
    }

    private void OnEnable() => nextCheck = 0f;

    private void Update()
    {
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 0.5f;
        var milestones = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot?.milestones;
        if (milestones == null) return;
        bool built = milestones.HasReceived(Flag);
        if (built && !open) Open();
        else if (!built && open) Close();
        if (open) CutBush();
    }

    private void Open()
    {
        open = true;
        switch (location.ContentMapName)
        {
            case "Forest":
                map.Remove("Buildings", 119, 36);
                AddWarp(120, 35, "Beach", 0, 6);
                AddWarp(120, 36, "Beach", 0, 6);
                break;
            case "Mountain":
                map.Apply("Mountain_Shortcuts");
                location.SetWater(FilledWater, false);
                break;
            case "Backwoods":
                map.Apply("Backwoods_Staircase");
                break;
            default:
                AddWarp(-1, 4, "Forest", 119, 35);
                AddWarp(-1, 5, "Forest", 119, 35);
                AddWarp(-1, 6, "Forest", 119, 36);
                AddWarp(-1, 7, "Forest", 119, 36);
                for (int x = 0; x < 5; x++)
                    for (int y = 4; y < 7; y++) map.Remove("Buildings", x, y);
                for (int x = 5; x < 8; x++) map.Remove("Buildings", x, 6);
                map.Set("Back", 3, 7, 107);
                for (int y = 0; y < 6; y++) map.Remove("Buildings", 67, y);
                map.Remove("Buildings", 66, 3);
                map.Remove("Buildings", 68, 3);
                break;
        }
        location.EnsureWarpTriggers();
        map.Refresh();
    }

    private void AddWarp(int x, int y, string target, int targetX, int targetY)
    {
        if (location.IsCollidingWithWarp(x, y) == null) location.AddWarp(new LocationWarp(x, y, target, targetX, targetY));
    }

    /// <summary>The progress was reset (admin testing).</summary>
    private void Close()
    {
        open = false;
        map.TakeBack();
        if (location.ContentMapName == "Mountain") location.SetWater(FilledWater, true);
        if (bush != null) bush.gameObject.SetActive(true);
        bush = null;
    }

    /// <summary>The bush in the new way is gone: (119, 35) in the forest, (37, 16) in the backwoods.</summary>
    private void CutBush()
    {
        if (bush != null || location.ContentMapName is not ("Forest" or "Backwoods")) return;
        Vector3 at = location.ContentMapName == "Forest" ? location.TileCenter(119, 35) : location.TileCenter(37, 16);
        foreach (var grown in GetComponentsInChildren<FarmBush>())
        {
            if (((Vector2)(grown.transform.position - at)).sqrMagnitude > 0.04f) continue;
            bush = grown;
            grown.gameObject.SetActive(false);
            return;
        }
    }
}
