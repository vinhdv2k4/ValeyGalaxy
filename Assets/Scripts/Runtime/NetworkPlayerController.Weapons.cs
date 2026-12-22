using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Melee weapons (MeleeWeapon): the swing of each kind, and the special move the action button
/// triggers (animateSpecialMove) - a sword's block, a dagger's flurry of stabs, a club's smash.
/// </summary>
public sealed partial class NetworkPlayerController
{
    // Animations 234/243/252/259: the block is one frame held for 500 ms.
    private const float BlockSeconds = 0.5f;
    // quickStab: animations 272-278 at 15 ms a frame; doDaggerFunction stabs four times.
    private const int FlurryFrameMs = 15;
    private const int FlurryStabs = 4;

    private float parryUntil;
    private readonly HashSet<MineMonsterInstance> parriedThisBlock = new();

    /// <summary>MeleeWeapon.isOnSpecial for a sword: a monster's blow is parried while the block lasts.</summary>
    internal bool IsParrying => Time.time < parryUntil;

    /// <summary>
    /// MeleeWeapon.setFarmerAnimating, by weapon type. The swing speed is
    /// (400 - 40 * speed - 40 * the farmer's added speed (buffs: coffee, Savage Ring, slime)) ms,
    /// less 10% per Emerald Ring.
    /// Swords and clubs swipe (doSwipe): six frames, each checking the area that frame covers
    /// (Farmer.showSwordSwipe calls DoDamage at every frame), the last frame held for
    /// 2 x speed / 8 x 1.3 (swords) or 2 x speed / 5 x 1.3 (clubs, heavier and slower). A club's
    /// swing sounds "clubswipe" and its hits "clubhit".
    /// Daggers stab: two frames of speed / 4 each, the damage dealt at once, in a narrower,
    /// longer area.
    /// </summary>
    private IEnumerator SwingWeapon(IItemUseBehavior behavior, InventorySlot item)
    {
        var weapon = item.itemData as MeleeWeaponData;
        MeleeWeaponType type = weapon != null ? weapon.weaponType : MeleeWeaponType.Sword;
        float ringSpeed = characterStats != null ? characterStats.Rings.WeaponSpeed : 0f;
        int addedSpeed = characterStats != null ? characterStats.SpeedBonus : 0;
        FarmerFrame[] swing = SwingFrames(weapon, StardewFacing(motor.Facing), addedSpeed, ringSpeed);
        var struck = new HashSet<MineMonsterInstance>();

        if (type == MeleeWeaponType.Dagger)
        {
            GameAudio.Play("daggerswipe");
            MineMonsterSpawner.DamageMonstersInSwingArea(motor, weapon, characterStats, -1, struck);
            ApplyWeaponToTiles(behavior, item);
            yield return Stab(swing);
            yield break;
        }

        bool club = type == MeleeWeaponType.Club;
        float total = FarmerFrames.Seconds(swing);
        Vector2 forward = motor.Facing;
        float started = Time.time;
        playerAnimation?.Play(FarmerAnimationAction.SwordSwipe, swing);
        GameAudio.Play(club ? "clubswipe" : "swordswipe");
        for (int i = 0; i < swing.Length; i++)
        {
            while (Time.time - started < FarmerFrames.StartOf(swing, i)) yield return null;
            // showSwordSwipe: a step forward on frame 1, back a little on frame 5.
            if (i == 1) motor.Nudge(forward * 0.5f);
            if (i == 5) motor.Nudge(forward * -0.3f);
            int hits = MineMonsterSpawner.DamageMonstersInSwingArea(motor, weapon, characterStats, i, struck);
            if (hits > 0 && club) GameAudio.Play("clubhit");
            // Grass, crops and other things on the tiles take the blade as it passes the front.
            if (i == 2) ApplyWeaponToTiles(behavior, item);
        }
        while (Time.time - started < total) yield return null;
    }

    /// <summary>The frames of a weapon's swing (232-256, the last one held for two swing intervals) or stab (272-278), facing 0 up to 3 left.</summary>
    internal static FarmerFrame[] SwingFrames(MeleeWeaponData weapon, int facing, int addedSpeed = 0, float ringSpeed = 0f)
    {
        float swipeSpeed = Mathf.Max(0f, 400f - (weapon != null ? weapon.speed : 0f) * 40f - addedSpeed * 40f) * (1f - ringSpeed);
        MeleeWeaponType type = weapon != null ? weapon.weaponType : MeleeWeaponType.Sword;
        if (type == MeleeWeaponType.Dagger) return StabFrames(facing, (int)(swipeSpeed / 4f));
        return FarmerFrames.With(FarmerFrames.Of(FarmerAnimationAction.SwordSwipe, facing), 5,
            (int)(swipeSpeed / (type == MeleeWeaponType.Club ? 5f : 8f) * 1.3f) * 2);
    }

    private static FarmerFrame[] StabFrames(int facing, int milliseconds) =>
        System.Array.ConvertAll(FarmerFrames.Of(FarmerAnimationAction.Punch, facing), frame => frame.Lasting(milliseconds));

    /// <summary>
    /// Game1.pressActionButton with a melee weapon in hand: its special move, if it has cooled
    /// down (a scythe has none). True when the press was the weapon's, even on cooldown.
    /// </summary>
    private bool TryWeaponSpecial(InventorySlot item)
    {
        if (item?.itemData is not MeleeWeaponData weapon || weapon.IsScythe()) return false;
        if (isUsingItem || !WeaponCooldowns.IsReady(weapon.weaponType)) return true;
        WeaponCooldowns.Start(weapon.weaponType, characterStats);
        StartCoroutine(UseWeaponSpecial(weapon, item));
        return true;
    }

    private IEnumerator UseWeaponSpecial(MeleeWeaponData weapon, InventorySlot item)
    {
        BeginItemAction();
        switch (weapon.weaponType)
        {
            case MeleeWeaponType.Dagger: yield return DaggerFlurry(weapon, item); break;
            case MeleeWeaponType.Club: yield return ClubSmash(weapon); break;
            default: yield return SwordBlock(); break;
        }
        EndItemAction();
    }

    /// <summary>
    /// The defense sword's block: the blocking pose for 500 ms with a "batFlap"; a monster that
    /// runs into the farmer meanwhile is parried (see <see cref="TakeMineContactDamage"/>).
    /// </summary>
    private IEnumerator SwordBlock()
    {
        GameAudio.Play("batFlap");
        // 234 down, 243 right, 252 up, 259 left.
        int facing = StardewFacing(motor.Facing);
        playerAnimation?.HoldFrame(FarmerAnimationAction.Block, new FarmerFrame(facing == 0 ? 40 : facing == 2 ? 28 : 34,
            secondaryArm: facing is 0 or 2, flip: facing == 3));
        parriedThisBlock.Clear();
        parryUntil = Time.time + BlockSeconds;
        yield return new WaitForSeconds(BlockSeconds);
        parryUntil = 0f;
        playerAnimation?.StopAction();
    }

    /// <summary>
    /// The dagger's special: four quick stabs (quickStab), each dealing its own blow as it ends
    /// (doDaggerFunction), so one monster can be struck by all four: while more than one stab is
    /// left a hit sets no invincibility and stuns 50 ms; the last one sets the dagger's 150 ms.
    /// </summary>
    private IEnumerator DaggerFlurry(MeleeWeaponData weapon, InventorySlot item)
    {
        IItemUseBehavior behavior = ItemUseCatalog.Resolve(item);
        for (int stab = 0; stab < FlurryStabs; stab++)
        {
            GameAudio.Play("daggerswipe");
            yield return Stab(StabFrames(StardewFacing(motor.Facing), FlurryFrameMs));
            MineMonsterSpawner.DamageMonstersInSwingArea(motor, weapon, characterStats, -1,
                new HashSet<MineMonsterInstance>(), FlurryStabs - stab);
            if (behavior != null) ApplyWeaponToTiles(behavior, item);
        }
    }

    /// <summary>
    /// The club's special: the farmer raises it overhead and slams it down (the tool swing,
    /// "clubswipe"), then triggerClubFunction: "clubSmash", every monster around the farmer hit
    /// with the club's own damage, the view jolted and dust thrown up in front.
    /// </summary>
    private IEnumerator ClubSmash(MeleeWeaponData weapon)
    {
        GameAudio.Play("clubswipe");
        yield return new WaitForSeconds(playerAnimation == null ? 0.475f : playerAnimation.Play(FarmerAnimationAction.Tool));
        GameAudio.Play("clubSmash");
        // damageMonster(..., triggerMonsterInvincibleTimer: false).
        MineMonsterSpawner.DamageMonstersInArea(motor, MineMonsterSpawner.ClubSmashArea, MeleeHit.ClubSmash(weapon),
            characterStats, new HashSet<MineMonsterInstance>(), 0);
        // Game1.viewport.Y -= 21; viewport.X += random(-32, 32).
        CameraFollow view = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        if (view != null) view.Jolt(new Vector2(Random.Range(-32, 32) / 64f, 21f / 64f));
        SheetAnimationEffect.ClubSmash(SmashDustCenter(), motor.Facing.x > 0.5f);
    }

    /// <summary>
    /// The smash's dust: 64 pixels out from the farmer's box (getUniformPositionAwayFromBox),
    /// shifted as triggerClubFunction places it for each facing.
    /// </summary>
    private Vector3 SmashDustCenter()
    {
        Vector2 facing = motor.Facing;
        Vector2 offset = Mathf.Abs(facing.x) > Mathf.Abs(facing.y)
            ? new Vector2(facing.x > 0f ? 78f : -56f, 0f)
            : new Vector2(0f, facing.y > 0f ? 80f : -80f);
        return motor.StandingPosition + (Vector3)(offset / 64f);
    }

    /// <summary>
    /// One stab (animations 272-278): out on the first frame and back on the second, leaning in and
    /// pulling back with it (showSwordSwipe for a dagger).
    /// </summary>
    private IEnumerator Stab(FarmerFrame[] stab)
    {
        Vector2 forward = motor.Facing;
        playerAnimation?.Play(FarmerAnimationAction.Punch, stab);
        motor.Nudge(forward * 0.6f);
        yield return new WaitForSeconds(FarmerFrames.StartOf(stab, 1));
        motor.Nudge(forward * -0.5f);
        yield return new WaitForSeconds(FarmerFrames.Seconds(stab) - FarmerFrames.StartOf(stab, 1));
        playerAnimation?.StopAction();
    }

    /// <summary>MeleeWeapon.DoFunction: grass, crops and other things on the tiles the blade reaches.</summary>
    private void ApplyWeaponToTiles(IItemUseBehavior behavior, InventorySlot item) =>
        behavior.Apply(new ItemUseContext(transform, motor.Facing, item, inventory, farmingInteractor));
}
