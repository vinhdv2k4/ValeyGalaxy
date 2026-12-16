using UnityEngine;

/// <summary>
/// Thông số một loại đạn của quái (Projectile/BasicProjectile/DebuffingProjectile bản gốc):
/// hình, tốc độ, xoay, lắc, sát thương, hiệu ứng xấu và âm thanh. Mỗi loại đạn là một bộ số,
/// nên thêm đạn mới chỉ cần khai báo thêm một Spec, không cần lớp mới.
/// </summary>
internal readonly struct MonsterProjectileSpec
{
    internal readonly Sprite Sprite;
    internal readonly float Speed, SpinDegreesPerSecond, Lifetime;
    internal readonly bool Wobbles;
    internal readonly int Debuff;
    internal readonly string LaunchSound, HitSound;

    internal MonsterProjectileSpec(Sprite sprite, float speed, float spinDegreesPerSecond, float lifetime, bool wobbles,
        int debuff, string launchSound, string hitSound)
    {
        Sprite = sprite;
        Speed = speed;
        SpinDegreesPerSecond = spinDegreesPerSecond;
        Lifetime = lifetime;
        Wobbles = wobbles;
        Debuff = debuff;
        LaunchSound = launchSound;
        HitSound = hitSound;
    }
}

/// <summary>Các loại đạn quái dùng, lấy đúng số liệu của game gốc (pixel mỗi tick quy ra ô mỗi giây).</summary>
internal static class MonsterProjectiles
{
    // Bản gốc chạy 60 tick/giây, 64 pixel một ô.
    private const float TilesPerSecondPerPixelTick = 60f / 64f;
    // rotationVelocity 0.1963495 rad mỗi tick.
    private const float ProjectileSpin = 0.1963495f * 60f * Mathf.Rad2Deg;
    // Ô 16x16 trong TileSheets/Projectiles.
    private const int BoneTile = 4, JinxTile = 7, ProjectileTile = 16;
    private const int NoDebuff = 0, JinxedDebuff = 14;

    private static Sprite fireball, bone, jinx, squidFireball;

    /// <summary>SquidKid: BasicProjectile(15, 10, ...) bay 8 pixel mỗi tick, ô 10 của TileSheets/Projectiles, kêu "fireball" khi bắn.</summary>
    internal static MonsterProjectileSpec SquidFireball =>
        new(squidFireball ??= ProjectileSprite(10), 8f * TilesPerSecondPerPixelTick, 0f, 2f, false, NoDebuff, "fireball", null);

    /// <summary>Lửa của Pepper Rex: bay thẳng, đốt người chơi chạm phải.</summary>
    internal static MonsterProjectileSpec Fireball =>
        new(fireball ??= MonsterSheets.Frames("Fireball", 32, 32, 0.5f)?[0], 5f, 0f, 0.7f, false, NoDebuff, null, null);

    /// <summary>Skeleton.behaviorAtGameTick: khúc xương bay 8 pixel mỗi tick, vừa bay vừa xoay.</summary>
    internal static MonsterProjectileSpec Bone =>
        new(bone ??= ProjectileSprite(BoneTile), 8f * TilesPerSecondPerPixelTick, ProjectileSpin, 1.6f, false,
            NoDebuff, "skeletonStep", "skeletonHit");

    /// <summary>ShadowShaman: phép "Xui xẻo" (Buff 14) bay 15 pixel mỗi tick, lắc vòng tròn như DebuffingProjectile.</summary>
    internal static MonsterProjectileSpec Jinx =>
        new(jinx ??= ProjectileSprite(JinxTile), 15f * TilesPerSecondPerPixelTick, ProjectileSpin, 1.2f, true,
            JinxedDebuff, "debuffSpell", "debuffHit");

    private static Sprite ProjectileSprite(int tile)
    {
        Texture2D sheet = Resources.Load<NpcCatalog>("NpcCatalog")?.ProjectilesAtlas;
        if (sheet == null) return null;
        int columns = sheet.width / ProjectileTile;
        return AtlasSprites.FromTop(sheet, tile % columns * ProjectileTile, tile / columns * ProjectileTile,
            ProjectileTile, ProjectileTile, new Vector2(0.5f, 0.5f), 16f);
    }
}

/// <summary>
/// Một viên đạn của quái đang bay: chạm người chơi thì gây sát thương và/hoặc hiệu ứng xấu (miễn
/// nhiễm thì bỏ qua), hết thời gian thì biến mất.
/// </summary>
internal sealed class MonsterProjectile : MonoBehaviour
{
    private const float HitRadius = 0.5f, SpawnOffset = 0.5f;
    // DebuffingProjectile.updatePosition: thêm sin/cos(ms * pi / 128) * 8 pixel mỗi tick.
    private const float WobblePeriodSeconds = 0.256f, WobblePixelsPerTick = 8f;

    private MonsterProjectileSpec spec;
    private Vector2 velocity;
    private int damage;
    private CharacterMotor target;
    private float dieAt;

    internal static void Launch(in MonsterProjectileSpec spec, Vector3 from, Vector2 direction, int damage,
        CharacterMotor target)
    {
        if (spec.Sprite == null || direction.sqrMagnitude < 0.0001f) return;
        direction.Normalize();
        var go = new GameObject("Monster Projectile");
        go.transform.position = from + (Vector3)(direction * SpawnOffset);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = spec.Sprite;
        renderer.sortingOrder = WorldSortOrder.GetOrder(from.y) + 5;
        var projectile = go.AddComponent<MonsterProjectile>();
        projectile.spec = spec;
        projectile.velocity = direction * spec.Speed;
        projectile.damage = damage;
        projectile.target = target;
        projectile.dieAt = Time.time + spec.Lifetime;
        if (!string.IsNullOrEmpty(spec.LaunchSound)) GameAudio.Play(spec.LaunchSound);
    }

    private void Update()
    {
        Vector2 step = velocity;
        if (spec.Wobbles)
        {
            float phase = Time.time * Mathf.PI * 2f / WobblePeriodSeconds;
            step += new Vector2(Mathf.Sin(phase), -Mathf.Cos(phase)) * (WobblePixelsPerTick * 60f / 64f);
        }
        transform.position += (Vector3)(step * Time.deltaTime);
        if (spec.SpinDegreesPerSecond != 0f) transform.Rotate(0f, 0f, -spec.SpinDegreesPerSecond * Time.deltaTime);
        if (target != null && Vector2.Distance(transform.position, target.StandingPosition) < HitRadius)
        {
            Hit();
            Destroy(gameObject);
            return;
        }
        if (Time.time >= dieAt) Destroy(gameObject);
    }

    /// <summary>
    /// BasicProjectile/DebuffingProjectile.behaviorOnCollisionWithPlayer: đạn có sát thương thì đánh
    /// như một cú va chạm (không có quái đứng sau nên không bị đỡ đòn hay phản đòn).
    /// </summary>
    private void Hit()
    {
        bool landed = false;
        if (spec.Debuff != 0)
        {
            var stats = target.GetComponent<NetworkCharacterStats>();
            landed = stats != null && stats.TryApplyDebuff(spec.Debuff);
        }
        if (damage > 0)
        {
            var controller = target.GetComponent<NetworkPlayerController>();
            if (controller != null) controller.TakeMineContactDamage(damage, false, transform.position);
            landed = true;
        }
        if (landed && !string.IsNullOrEmpty(spec.HitSound)) GameAudio.Play(spec.HitSound);
    }
}
