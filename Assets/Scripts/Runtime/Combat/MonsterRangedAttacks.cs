using UnityEngine;

/// <summary>
/// Khung chung cho quái tấn công tầm xa (Template Method): khi người chơi trong tầm, mỗi tick có
/// một xác suất bắt đầu vận chiêu; quái đứng yên trong lúc vận chiêu, rồi ra đòn và chờ hồi
/// chiêu. Lớp con chỉ khai báo số liệu và việc ra đòn.
/// </summary>
internal abstract class RangedMonsterAttack : MonoBehaviour
{
    // Bản gốc chạy 60 tick/giây.
    private const float TicksPerSecond = 60f;

    protected MineMonsterInstance Monster { get; private set; }
    private float firesAt = -1f, readyAt;

    /// <summary>Khoảng cách tối đa (ô) để quái nhắm người chơi.</summary>
    protected abstract float Range { get; }
    /// <summary>Xác suất bắt đầu vận chiêu trong một tick của bản gốc.</summary>
    protected abstract float ChancePerTick { get; }
    /// <summary>Thời gian vận chiêu (giây) trước khi ra đòn.</summary>
    protected abstract float WindUpSeconds { get; }
    /// <summary>Thời gian chờ sau khi ra đòn (giây).</summary>
    protected virtual float CooldownSeconds => 0f;
    protected virtual string WindUpSound => null;
    /// <summary>Whether it may start now (the original's spottedPlayer and line-of-sight checks).</summary>
    protected virtual bool CanStart(Vector2 toFarmer) => true;
    /// <summary>When the wind-up starts (Skeleton: shake(750)).</summary>
    protected virtual void OnWindUp() { }

    /// <summary>Ra đòn về phía <paramref name="toFarmer"/>.</summary>
    protected abstract void Fire(Vector2 toFarmer);

    private void Awake() => Monster = GetComponent<MineMonsterInstance>();

    private void Update()
    {
        if (Monster == null || Monster.Target == null || Monster.Hidden) return;
        Vector2 toFarmer = (Vector2)Monster.Target.StandingPosition - (Vector2)transform.position;
        if (firesAt >= 0f)
        {
            if (Time.time < firesAt) return;
            firesAt = -1f;
            Monster.SelfDriven = false;
            readyAt = Time.time + CooldownSeconds;
            Fire(toFarmer);
            return;
        }
        if (Time.time < readyAt || toFarmer.magnitude > Range || !CanStart(toFarmer)) return;
        // Quy xác suất mỗi tick ra xác suất trong khung hình này để không phụ thuộc FPS.
        float chance = 1f - Mathf.Pow(1f - ChancePerTick, Time.deltaTime * TicksPerSecond);
        if (Random.value >= chance) return;
        firesAt = Time.time + WindUpSeconds;
        Monster.SelfDriven = true;
        OnWindUp();
        if (!string.IsNullOrEmpty(WindUpSound)) GameAudio.Play(WindUpSound);
    }

    private void OnDisable()
    {
        if (Monster != null && firesAt >= 0f) Monster.SelfDriven = false;
        firesAt = -1f;
    }
}

/// <summary>
/// Skeleton.behaviorAtGameTick: thấy người chơi thì thỉnh thoảng (0.2% mỗi tick) đứng lại, lặng lẽ
/// vung tay 4 khung 150 ms rồi ném một khúc xương (kêu "skeletonStep") gây đúng sát thương va chạm của nó.
/// </summary>
internal sealed class SkeletonBoneThrow : RangedMonsterAttack
{
    protected override float Range => 8f;
    protected override float ChancePerTick => 0.002f;
    protected override float WindUpSeconds => 0.6f;

    // spottedPlayer and doesPointHaveLineOfSightInMine(8) at the moment of the throw.
    protected override bool CanStart(Vector2 toFarmer) => Monster.Spotted &&
        MineMonsterInstance.LineOfSight(transform.position, Monster.Target.StandingPosition, 8);

    protected override void OnWindUp() => Monster.Shake(750);

    protected override void Fire(Vector2 toFarmer) =>
        MonsterProjectile.Launch(MonsterProjectiles.Bone, transform.position, toFarmer, Monster.ContactDamage, Monster.Target);
}

/// <summary>
/// ShadowShaman: trong tầm 8 ô, hết hồi chiêu thì có 2% mỗi tick bắt đầu niệm phép (500 ms). Xong
/// thì 60% bắn phép "Xui xẻo" (-8 phòng thủ), còn lại hồi 60 máu cho con quái yếu nhất quanh
/// người chơi; sau đó nghỉ 1.5 giây.
/// </summary>
internal sealed class ShadowShamanSpell : RangedMonsterAttack
{
    private const float JinxChance = 0.6f, HealRadius = 6f;
    private const int HealAmount = 60;

    protected override float Range => 8f;
    protected override float ChancePerTick => 0.02f;
    protected override float WindUpSeconds => 0.5f;
    protected override float CooldownSeconds => 1.5f;

    // Only once it has spotted the farmer (peripheral vision and a clear line), and not fleeing.
    protected override bool CanStart(Vector2 toFarmer) => Monster.Spotted && Monster.Health >= 30;

    protected override void Fire(Vector2 toFarmer)
    {
        if (Random.value < JinxChance)
            MonsterProjectile.Launch(MonsterProjectiles.Jinx, transform.position, toFarmer, 0, Monster.Target);
        else HealWeakestMonster();
    }

    /// <summary>Chọn con quái có tỉ lệ máu thấp nhất trong bán kính 6 ô quanh người chơi.</summary>
    private void HealWeakestMonster()
    {
        MineMonsterInstance weakest = null;
        float lowest = float.MaxValue;
        foreach (Collider2D hit in Physics2D.OverlapCircleAll(Monster.Target.StandingPosition, HealRadius))
        {
            var monster = hit != null ? hit.GetComponentInParent<MineMonsterInstance>() : null;
            if (monster == null || !monster.isActiveAndEnabled || monster.HealthFraction > lowest) continue;
            weakest = monster;
            lowest = monster.HealthFraction;
        }
        if (weakest == null) return;
        weakest.Heal(HealAmount);
        GameAudio.Play("healSound");
        SheetAnimationEffect.Heal(weakest.transform.position);
        DamageNumbers.ShowHeal(weakest.transform.position, HealAmount);
    }
}
