using UnityEngine;

/// <summary>
/// A piece of ammo in flight (BasicProjectile): it spins along until it hits a monster, which
/// takes the shot's damage, or a wall. Đạn nổ (Explosive Ammo) nổ tung ở chỗ chạm
/// (BasicProjectile.explodeOnImpact).
/// </summary>
internal sealed class SlingshotShot : MonoBehaviour
{
    // Projectile.getBoundingBox: boundingBoxWidth 21 + 8 for a shot that hurts monsters, centred.
    private static readonly Vector2 HitBox = new(29f / 64f, 29f / 64f);
    // Projectile.update: nothing is hit during the first 100 ms of travel (travelTime > 100).
    private const float GraceSeconds = 0.1f;
    // maxTravelDistance -1: a shot flies until it hits something or leaves the map; this is far
    // beyond the screen.
    private const float Lifetime = 3f;
    private Vector2 velocity;
    private int damage;
    private float born, dieAt, spinDegreesPerSecond;
    private Transform shooter;
    private bool explosive;
    private string collisionSound;

    /// <summary>
    /// Slingshot.PerformFire: (15 + Next(4, 6)) px a tick x (1 + weaponSpeedModifier) toward the aim,
    /// spinning PI / (64 + Next(-63, 64)) a tick; the collision sound is "hammer", "slimedead" for an
    /// egg, "explosion" for explosive ammo.
    /// </summary>
    internal static SlingshotShot Fire(Vector2 from, Vector2 direction, int damage, Sprite ammo, Transform shooter, bool explosive,
        float weaponSpeedModifier, string collisionSound)
    {
        var go = new GameObject("SlingshotShot");
        go.transform.position = from;
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = ammo;
        renderer.sortingOrder = WorldSortOrder.GetOrder(from.y - 1f);
        var shot = go.AddComponent<SlingshotShot>();
        float pxPerTick = (15 + Random.Range(4, 6)) * (1f + weaponSpeedModifier);
        shot.velocity = direction.normalized * pxPerTick * 60f / 64f;
        shot.spinDegreesPerSecond = 180f / (64 + Random.Range(-63, 64)) * 60f;
        shot.damage = damage;
        shot.born = Time.time;
        shot.dieAt = Time.time + Lifetime;
        shot.shooter = shooter;
        shot.explosive = explosive;
        shot.collisionSound = collisionSound;
        return shot;
    }

    /// <summary>behaviorOnCollisionWithOther: something that is no monster stops it.</summary>
    internal void Stop() => Land(null);

    private void Update()
    {
        transform.position += (Vector3)(velocity * Time.deltaTime);
        transform.Rotate(0f, 0f, -spinDegreesPerSecond * Time.deltaTime);
        if (Time.time >= dieAt)
        {
            Destroy(gameObject);
            return;
        }
        if (Time.time - born <= GraceSeconds) return;
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(transform.position, HitBox, 0f))
        {
            if (hit == null || shooter != null && hit.transform.IsChildOf(shooter)) continue;
            var monster = hit.GetComponentInParent<MineMonsterInstance>();
            if (monster != null)
            {
                if (monster.Hidden || !monster.isActiveAndEnabled) continue;
                Land(monster);
                return;
            }
            // NPC.getHitByPlayer: a villager in the way minds it (-30, an angry face, "hitEnemy").
            var villager = hit.GetComponentInParent<NpcActor>();
            if (villager != null && villager.IsVisible)
            {
                GameAudio.Play("hitEnemy");
                NpcEmote.Play(villager.transform, NpcEmote.Angry);
                var online = shooter != null ? shooter.GetComponent<OnlineGameState>() : null;
                if (online != null) online.ReportNpcHit(villager.DisplayName);
                NpcTalk.Hit(villager.DisplayName, online);
                Land(null);
                return;
            }
            // Walls and solid objects stop it; triggers (warps, pickups) and other farmers do not.
            if (!hit.isTrigger && hit.GetComponentInParent<CharacterMotor>() == null)
            {
                Land(null);
                return;
            }
        }
    }

    /// <summary>
    /// BasicProjectile.explosionAnimation then behaviorOnCollisionWithMonster: the collision sound on
    /// whatever it hits; a monster takes damageMonster(box, damage, damage + 1) from the farmer who
    /// shot (their attack, professions and knockback away from them, no invincibility); explosive
    /// ammo blows up (GameLocation.explode, which can hurt the farmer).
    /// </summary>
    private void Land(MineMonsterInstance monster)
    {
        if (!string.IsNullOrEmpty(collisionSound) && !explosive) GameAudio.Play(collisionSound);
        if (monster != null && !monster.IsInvincible)
        {
            CharacterMotor farmer = shooter != null ? shooter.GetComponent<CharacterMotor>() : null;
            if (farmer != null)
                MineMonsterSpawner.DamageMonstersInArea(farmer, MonsterArea(farmer, monster), MeleeHit.Projectile(damage),
                    shooter.GetComponent<NetworkCharacterStats>(), new System.Collections.Generic.HashSet<MineMonsterInstance>(),
                    0, 0, ignoreWalls: true);
            else monster.TakeDamage(damage, velocity.normalized, false, false);
        }
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        if (explosive && map != null)
            BombBlast.Detonate(map, transform.position, SlingshotPouch.ExplosionRadius, shooter, sparesFarmer: false);
        Destroy(gameObject);
    }

    /// <summary>The struck monster's box (n.GetBoundingBox()), in pixels from the farmer's standing point, y down.</summary>
    private static RectInt MonsterArea(CharacterMotor farmer, MineMonsterInstance monster)
    {
        Vector2 offset = ((Vector2)monster.transform.position - (Vector2)farmer.StandingPosition) * 64f;
        return new RectInt(Mathf.RoundToInt(offset.x) - 8, Mathf.RoundToInt(-offset.y) - 8, 16, 16);
    }
}
