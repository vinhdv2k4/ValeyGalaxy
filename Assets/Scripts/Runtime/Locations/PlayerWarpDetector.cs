using UnityEngine;

/// <summary>
/// Continuous tile-based warp detection.
/// Every frame, checks if the farmer is stepping onto a warp tile in the current location.
/// </summary>
public sealed class PlayerWarpDetector : MonoBehaviour
{
    [SerializeField] private CharacterMotor motor;

    private void Awake()
    {
        if (motor == null) motor = GetComponent<CharacterMotor>();
    }

    private static float lastNoticeTime;

    private void Update()
    {
        var manager = LocationManager.Instance;
        if (manager == null || manager.IsWarping || manager.CurrentLocation == null ||
            !manager.IsLocalFarmer(motor) || !motor.IsMovementEnabled || motor.Movement.sqrMagnitude < 0.001f ||
            MineManager.IsMineFloor(manager.CurrentLocation.LocationName))
            return;

        // A festival has no warps: its map's edge asks about leaving (Event.checkForCollision).
        if (DailyEventPlayer.Active?.AtFestival == true)
        {
            DailyEventPlayer.Active.CheckFestivalEdge();
            return;
        }
        // Submarine.ignoreWarps: nobody gets out under water.
        if (SubmarineView.Current?.Submerged == true) return;
        Vector2 pos = motor.StandingPosition;
        Vector2 movement = motor.Movement;
        foreach (LocationWarp warp in manager.CurrentLocation.Warps)
        {
            if (warp.npcOnly || !warp.Touches(pos, movement)) continue;
            // Town buildings use Buildings-layer door actions instead of Warp properties; walking
            // north into the doorway opens them too.
            if (warp.fromMapAction && !(warp.isDoor && movement.y > 0.05f)) continue;
            if (!warp.IsOpenAtCurrentTime())
            {
                if ((movement.y > 0.05f || motor.Facing.y > 0.05f) && Time.unscaledTime - lastNoticeTime >= 1.5f)
                {
                    lastNoticeTime = Time.unscaledTime;
                    NpcConversation.ShowNotice(warp.GetLockedMessage());
                }
                return;
            }
            // A house door takes a farmer walking in or out through it, not one passing alongside.
            if (!warp.fromMapAction && !warp.CanPass(movement, motor.Facing)) continue;
            manager.WarpFarmer(warp);
            return;
        }
    }
}
