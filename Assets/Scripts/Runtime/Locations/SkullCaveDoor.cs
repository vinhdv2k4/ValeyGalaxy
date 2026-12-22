using UnityEngine;

/// <summary>
/// GameLocation "SkullDoor" (SkullCave Buildings 3, 3): locked without the Skull Key from the floor
/// 120 chest; the first time the key turns ("You unlocked the door with the Skull Key."), afterwards
/// the door leads down to the cavern's first floor (mine level 121).
/// </summary>
internal static class SkullCaveDoor
{
    private const int DoorX = 3, DoorY = 3;
    private static bool pending;
    // A request cut off by a scene change (back to the title) never answers: start each scene unblocked.
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPendingOnSceneLoad() =>
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => pending = false;

    internal static bool TryInteract(Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        var locations = LocationManager.Instance;
        var location = locations?.CurrentLocation;
        if (location == null || location.LocationName != "SkullCave" ||
            !NpcShop.HitActionTile(pointer, standing, facing, DoorX, DoorY)) return false;
        var online = locations.LocalFarmer?.GetComponent<OnlineGameState>();
        var snapshot = online?.Snapshot;
        if (snapshot == null || pending) return true;
        if (!snapshot.HasClaimedMineChest(120))
        {
            NpcConversation.ShowNotice("Cánh cửa bị khóa.");
            return true;
        }
        if (snapshot.milestones?.HasSeen("skull_door") != true)
        {
            pending = true;
            online.ActOnMilestone(new StartupApiClient.MilestoneAction
            {
                action = "complete", id = "skull_door", location = location.LocationName,
                day = snapshot.gameDay, time = FarmDayClock.Instance?.TimeOfDay ?? 600
            }, error =>
            {
                pending = false;
                if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
                GameAudio.Play("openBox");
                NpcConversation.ShowNotice("Bạn đã mở khóa cánh cửa bằng Chìa khóa Đầu lâu.");
            });
            return true;
        }
        GameAudio.Play("doorClose");
        GameAudio.Play("stairsdown");
        MineManager.StairsUsedThisRun = 0;
        locations.WarpFarmerToMineFloor(MineManager.SkullCavernTop, false);
        return true;
    }
}
