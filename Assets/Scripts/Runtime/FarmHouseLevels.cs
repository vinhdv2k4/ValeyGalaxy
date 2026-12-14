using UnityEngine;

/// <summary>
/// Farmer.houseUpgradeLevel on the client: which map the farmhouse uses (FarmHouse.updateMap:
/// level 0 FarmHouse, 1 FarmHouse1, 2 and 3 FarmHouse2), its entry and its floor, and Robin's prices.
/// </summary>
internal static class FarmHouseLevels
{
    /// <summary>GameLocation.houseUpgradeAccept: gold, material and amount for upgrades 1, 2 and 3.</summary>
    private static readonly (int Price, string Material, int Amount)[] Costs =
    {
        (10_000, "Gỗ", 450), (50_000, "Gỗ cứng", 150), (100_000, null, 0)
    };

    internal static int Level(OnlineGameSnapshot snapshot, int day)
    {
        if (snapshot == null) return 0;
        int level = snapshot.houseLevel;
        if (snapshot.houseUpgradeDay > snapshot.gameDay && day >= snapshot.houseUpgradeDay) level++;
        else if (level == 0 && snapshot.houseUpgradeDay > 0 && day >= snapshot.houseUpgradeDay) level = 1;
        return Mathf.Clamp(level, 0, 3);
    }

    internal static int CurrentLevel()
    {
        var state = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot;
        return Level(state, FarmDayClock.Instance?.Day ?? state?.gameDay ?? 0);
    }

    /// <summary>FarmHouse.updateMap (no marriage maps here).</summary>
    internal static string MapFor(int level) => level switch
    {
        0 => "FarmHouse",
        1 => "FarmHouse1",
        _ => "FarmHouse2"
    };

    internal static int MapLevel(GameLocation house) => house == null ? 0 : house.ContentMapName switch
    {
        "FarmHouse1" => 1,
        "FarmHouse2" => 2,
        _ => 0
    };

    /// <summary>FarmHouse.getEntryLocation, on this project's maps (FarmHouse2 is drawn 15 right, 10 down).</summary>
    internal static Vector2Int EntrySpot(GameLocation house) => MapLevel(house) switch
    {
        1 => new Vector2Int(9, 11),
        2 => new Vector2Int(27, 30),
        _ => new Vector2Int(3, 11)
    };

    /// <summary>The house floor where chests may stand (matches the server's ValidChestTile).</summary>
    internal static bool InRoom(GameLocation house, int x, int y) => MapLevel(house) switch
    {
        2 => x is >= 15 and <= 49 && y is >= 11 and <= 33,
        1 => x is >= 1 and <= 28 && y is >= 2 and <= 10,
        _ => x is >= 1 and <= 11 && y is >= 2 and <= 10
    };

    /// <summary>Robin's next upgrade for the farmer, or null at level 3.</summary>
    internal static (int Price, string Label)? NextUpgrade(OnlineGameSnapshot snapshot)
    {
        int level = snapshot?.houseLevel ?? 0;
        if (level == 0 && snapshot != null && snapshot.houseUpgradeDay > 0 && snapshot.gameDay >= snapshot.houseUpgradeDay)
            level = 1;
        if (level >= 3) return null;
        var cost = Costs[level];
        string label = cost.Material == null ? "Xác nhận (3 ngày)" : $"Xác nhận ({cost.Amount} {cost.Material}, 3 ngày)";
        return (cost.Price, label);
    }
}
