using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Melee weapons (MeleeWeapon): the swing of each kind, and the special move the action button
/// triggers (animateSpecialMove) - a sword's block, a dagger's flurry of stabs, a club's smash.
/// </summary>
public sealed partial class NetworkPlayerController
{
    // FarmerSprite animations 232/240/248/256: the sword swipe's six frames start at these times
    // (55, 45, 25, 25, 25 ms); the last one is held for two swing intervals.
    private static readonly float[] SwipeFrameStarts = { 0f, 0.055f, 0.1f, 0.125f, 0.15f, 0.175f };
    // Animations 234/243/252/259: the block is one sword frame (28, 34 or 40, frame 5 of the
    // swipe) held for 500 ms.
    private const float BlockPoseTime = 0.16f, BlockSeconds = 0.5f;
    // quickStab: animations 272-278 at 15 ms a frame; doDaggerFunction stabs four times.
    private const float FlurryFrameSeconds = 0.015f;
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
        float swipeSpeed = Mathf.Max(0f, 400f - (weapon != null ? weapon.speed : 0f) * 40f - addedSpeed * 40f) *
            (1f - ringSpeed) / 1000f;
        var struck = new HashSet<MineMonsterInstance>();

        if (type == MeleeWeaponType.Dagger)
        {
            // Other farmers see it as a swing.
            playerAnimation?.Broadcast(FarmerAnimationAction.SwordSwipe, weapon != null ? weapon.itemId : null);
            GameAudio.Play("daggerswipe");
            MineMonsterSpawner.DamageMonstersInSwingArea(motor, weapon, characterStats, -1, struck);
            ApplyWeaponToTiles(behavior, item);
            yield return Stab(Mathf.Max(0.02f, swipeSpeed / 4f));
            yield break;
        }

        bool club = type == MeleeWeaponType.Club;
        float interval = swipeSpeed / (club ? 5f : 8f) * 1.3f;
        float total = SwipeFrameStarts[5] + interval * 2f;
        Vector2 forward = motor.Facing;
        float started = Time.time;
        playerAnimation?.Play(FarmerAnimationAction.SwordSwipe);
        playerAnimation?.ReturnToIdleAfter(total);
        GameAudio.Play(club ? "clubswipe" : "swordswipe");
        for (int i = 0; i < SwipeFrameStarts.Length; i++)
        {
            while (Time.time - started < SwipeFrameStarts[i]) yield return null;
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
        playerAnimation?.HoldActionFrame(FarmerAnimationAction.SwordSwipe, BlockPoseTime);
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
        playerAnimation?.Broadcast(FarmerAnimationAction.SwordSwipe, weapon.itemId);
        for (int stab = 0; stab < FlurryStabs; stab++)
        {
            GameAudio.Play("daggerswipe");
            yield return Stab(FlurryFrameSeconds);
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
        float swing = playerAnimation == null ? 0.475f : playerAnimation.Play(FarmerAnimationAction.Tool);
        yield return new WaitForSeconds(Mathf.Max(0.1f, swing));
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
    /// One stab (animations 272-278): two frames of the sword swipe held in turn, leaning in on
    /// the first and pulling back on the second (showSwordSwipe for a dagger).
    /// </summary>
    private IEnumerator Stab(float frameSeconds)
    {
        Vector2 forward = motor.Facing;
        // Animations 274/278 draw the sideways stab with the primary arm, reaching out with the
        // blade; facing up or down (272/276) the swipe's secondary arm is right.
        bool sideways = Mathf.Abs(forward.x) > Mathf.Abs(forward.y);
        // MeleeWeaponVisualStrategy draws the dagger's thrust below progress 0.5, its draw-back above.
        playerAnimation?.HoldActionFrame(FarmerAnimationAction.SwordSwipe, DaggerFrameTime(0), 0.25f, sideways);
        motor.Nudge(forward * 0.6f);
        yield return new WaitForSeconds(frameSeconds);
        playerAnimation?.HoldActionFrame(FarmerAnimationAction.SwordSwipe, DaggerFrameTime(1), 0.75f, sideways);
        motor.Nudge(forward * -0.5f);
        yield return new WaitForSeconds(frameSeconds);
        playerAnimation?.StopAction();
    }

    /// <summary>
    /// The sword swipe's frames that make the dagger stab: farmer frames 25 then 27 facing down,
    /// 40 then 38 facing up, 34 then 33 to the sides.
    /// </summary>
    private float DaggerFrameTime(int step)
    {
        Vector2 facing = motor.Facing;
        bool side = Mathf.Abs(facing.x) > Mathf.Abs(facing.y);
        if (side) return step == 0 ? 0.16f : 0.135f;
        if (facing.y > 0f) return step == 0 ? 0.16f : 0.11f;
        return step == 0 ? 0.065f : 0.135f;
    }

    /// <summary>MeleeWeapon.DoFunction: grass, crops and other things on the tiles the blade reaches.</summary>
    private void ApplyWeaponToTiles(IItemUseBehavior behavior, InventorySlot item) =>
        behavior.Apply(new ItemUseContext(transform, motor.Facing, item, inventory, farmingInteractor));
}
