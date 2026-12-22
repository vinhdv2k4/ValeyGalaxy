using System.Collections;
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
        if (stats != null) FarmerHop.Begin(stats.gameObject, 8f, -1);
        locations.WarpFarmerDownShaft(target);
        locations.StartCoroutine(Fall(locations, target, down));
    }

    // afterFall: the farmer lies face down (frame 5) on the floor below until the message is read.
    private static IEnumerator Fall(LocationManager locations, int target, int down)
    {
        locations.StartCoroutine(PlayAfter("fallDown", 1.2f));
        locations.StartCoroutine(PlayAfter("clubSmash", 2.2f));
        while (locations.IsWarping && MineManager.CurrentFloor != target) yield return null;
        if (MineManager.CurrentFloor != target) yield break;
        CharacterMotor farmer = locations.LocalFarmer;
        PlayerAnimationController pose = farmer == null ? null : farmer.GetComponent<PlayerAnimationController>();
        if (pose != null) pose.LoopFrames(new FarmerFrame(5));
        while (locations.IsWarping) yield return null;
        if (farmer != null) farmer.FaceTowards(Vector2.down);
        // Strings/Locations: Mines_Fallen and Mines_FallenFar.
        NpcConversation.ShowNotice(down > 7 ? $"Bạn rơi xuống tận {down} tầng!" : $"Bạn rơi xuống {down} tầng.");
        while (NpcConversation.IsOpen) yield return null;
        if (pose != null) pose.StopFrames();
    }

    private static IEnumerator PlayAfter(string cue, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        GameAudio.Play(cue);
    }
}
