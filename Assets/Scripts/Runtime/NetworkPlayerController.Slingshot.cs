using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Slingshot.beginUsing / tickUpdate / DoFunction: hold the use button to pull back (aimed at the
/// mouse, or straight ahead), release to shoot one piece of ammo from the bag. The farmer stands
/// still in the pull pose, facing the aim; the band is fully drawn after 0.3 s with a "slingshot",
/// and only a fully drawn band shoots.
/// </summary>
public sealed partial class NetworkPlayerController
{
    // Slingshot.GetRequiredChargeTime.
    private const float FullPullSeconds = 0.3f;
    // GetShootOrigin: 40 pixels above the standing point (the collider centre).
    private const float HandHeight = 40f / 64f;

    private bool TryStartSlingshot()
    {
        if (isUsingItem || inventory.IsLocked || inventory.SelectedItem?.itemData is not SlingshotData slingshot)
            return false;
        StartCoroutine(AimSlingshot(slingshot));
        return true;
    }

    private IEnumerator AimSlingshot(SlingshotData slingshot)
    {
        isUsingItem = true;
        inventory.IsLocked = true;
        motor.SetMovement(Vector2.zero);
        motor.IsMovementEnabled = false;
        var appearance = GetComponent<PlayerAppearance>();
        SlingshotPullView pullView = SlingshotPullView.For(gameObject);
        float started = Time.time;
        Vector2 aim = motor.Facing;
        Vector2 poseFacing = Vector2.zero;
        float power = 0f;
        bool drawn = false, legacy = GameOptions.Is(GameOptions.LegacySlingshot);
        Vector2? pressedAt = legacy ? Mouse.current?.position.ReadValue() : null;

        while (inputSourceBehaviour != null && inputSourceBehaviour.IsUseHeld && !endingDay)
        {
            aim = AimDirection(legacy ? -aim : aim);
            // Options.useLegacySlingshotFiring: pulled back with the mouse, it shoots the other way.
            if (legacy) aim = -aim;
            motor.FaceTowards(aim);
            if (motor.Facing != poseFacing)
            {
                poseFacing = motor.Facing;
                // Frames 42-44.
                playerAnimation?.HoldUseStart(FarmerAnimationAction.Slingshot);
            }
            float pull = legacy ? LegacyPull() : Pull(started);
            if (!drawn && (legacy ? pressedAt is { } start && (Mouse.current.position.ReadValue() - start).magnitude > 8f : pull >= 1f))
            {
                drawn = true;
                GameAudio.Play("slingshot");
            }
            // For the others: the aim, longer the further the band is drawn.
            if (playerAnimation != null) playerAnimation.HeldPoint = aim.normalized * (1f + pull);
            if (pullView.CanShow) pullView.Show(StardewFacing(motor.Facing), aim, (int)(20f * pull));
            else
            {
                float angle = Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg - 45f;
                appearance?.ShowHeldAt(slingshot.GetIcon(), new Vector2(0f, HandHeight) + aim * (0.45f - 0.2f * pull), 0.15f, angle);
            }
            if (!legacy) pullView.ShowReticle(ShootOrigin(), aim);
            power = pull;
            yield return null;
        }

        pullView.Hide();
        playerAnimation?.StopAction();
        appearance?.ClearDisplayedItem();
        motor.IsMovementEnabled = true;
        inventory.IsLocked = false;
        isUsingItem = false;
        if (endingDay) yield break;
        // TargetGame's own slingshot, with 999 stones that are nobody's.
        if (FairShootingGallery.Lends)
        {
            if (drawn && (!legacy || power * 20f > 4f))
                FairShootingGallery.Fired(SlingshotShot.Fire(ShootOrigin(), aim, 1, SlingshotPouch.ProjectileSprite("stone", null), transform, false,
                    0f, SlingshotPouch.CollisionSound("stone")));
            yield break;
        }
        // Slingshot.PerformFire on every release: an empty slingshot shows the red message, drawn or not.
        OnlineStack loaded = onlineGame?.Snapshot?.LoadedAmmo;
        if (loaded == null)
        {
            HudToast.ShowError("Chạc ná chưa nạp đạn.");
            yield break;
        }
        // It shoots only once the band was fully drawn (canPlaySound is cleared by the "slingshot" sound).
        if (!drawn || legacy && power * 20f <= 4f) yield break;
        ItemData ammo = onlineGame.ResolveItem(loaded.itemId);
        int damage = SlingshotPouch.ShotDamage(slingshot, loaded.itemId,
            characterStats != null ? characterStats.Rings.Attack : 0f);
        SlingshotShot.Fire(ShootOrigin(), aim, damage,
            SlingshotPouch.ProjectileSprite(loaded.itemId, ammo != null ? ammo.GetIcon() : null), transform,
            SlingshotPouch.IsExplosive(loaded.itemId), characterStats != null ? characterStats.Rings.WeaponSpeed : 0f,
            SlingshotPouch.CollisionSound(loaded.itemId));
        onlineGame.FireSlingshot(loaded.itemId);
    }

    private Vector2 ShootOrigin() => (Vector2)motor.StandingPosition + Vector2.up * HandHeight;

    private static float Pull(float started) => Mathf.Clamp01((Time.time - started) / FullPullSeconds);

    /// <summary>GetBackArmDistance of the old way: 20 px from the farmer for each of its 20 steps.</summary>
    private float LegacyPull()
    {
        if (Mouse.current == null || Camera.main == null) return 0f;
        Vector2 mouse = Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());
        return Mathf.Min(20, (int)(Vector2.Distance(motor.StandingPosition, mouse) * 64f / 20f)) / 20f;
    }

    /// <summary>Farmer.FacingDirection: 0 up, 1 right, 2 down, 3 left.</summary>
    private static int StardewFacing(Vector2 facing) =>
        Mathf.Abs(facing.x) > Mathf.Abs(facing.y) ? (facing.x > 0f ? 1 : 3) : (facing.y > 0f ? 0 : 2);

    private Vector2 AimDirection(Vector2 previous)
    {
        if (Mouse.current == null || Camera.main == null) return motor.Facing;
        Vector2 mouse = Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());
        Vector2 toMouse = mouse - ShootOrigin();
        return toMouse.sqrMagnitude > 0.01f ? toMouse.normalized : previous;
    }
}
