using UnityEngine;

/// <summary>
/// MineShaft.enterMineShaft: jumping down a Skull Cavern shaft drops three to eight floors (one fall
/// in ten nearly twice that), never past level 220 on the way there, and costs three health a floor.
/// </summary>
internal static class SkullCavernShaft
{
    internal static void Enter(LocationManager locations, int floor)
    {
        if (locations == null || !MineManager.IsSkullCavern(floor)) return;
        int day = FarmDayClock.Instance?.Day ?? 1;
        var random = new System.Random(unchecked(floor + day * 31));
        int down = random.Next(3, 9);
        if (random.NextDouble() < 0.1) down = down * 2 - 1;
        if (floor < 220 && floor + down > 220) down = 220 - floor;
        int target = Mathf.Min(MineManager.SkullCavernBottom, floor + down);
        var stats = locations.LocalFarmer?.GetComponent<NetworkCharacterStats>();
        stats?.LoseHealth(down * 3);
        GameAudio.Play("fallDown");
        locations.WarpFarmerDownShaft(target);
        // Strings/Locations: Mines_Fallen and Mines_FallenFar.
        NpcConversation.ShowNotice(down > 7 ? $"Bạn rơi xuống tận {down} tầng!" : $"Bạn rơi xuống {down} tầng.");
    }
}
