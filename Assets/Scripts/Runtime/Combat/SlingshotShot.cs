using UnityEngine;

/// <summary>
/// A piece of ammo in flight (BasicProjectile): it spins along until it hits a monster, which
/// takes the shot's damage, or a wall, or runs out of range. Đạn nổ (Explosive Ammo) nổ tung
/// ở chỗ chạm (BasicProjectile.explodeOnImpact).
/// </summary>
internal sealed class SlingshotShot : MonoBehaviour
{
    private const float HitRadius = 0.35f;
    // Slingshot.PerformFire: 15 + 4..5 pixel mỗi tick, khoảng 18 ô mỗi giây.
    private const float Speed = 18f, Lifetime = 0.9f;
    private Vector2 velocity;
    private int damage;
    private float dieAt;
    private Transform shooter;
    private bool explosive;

    internal static void Fire(Vector2 from, Vector2 direction, int damage, Sprite ammo, Transform shooter, bool explosive)
    {
        var go = new GameObject("SlingshotShot");
        go.transform.position = from;
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = ammo;
        renderer.sortingOrder = WorldSortOrder.GetOrder(from.y - 1f);
        go.transform.localScale = Vector3.one * 0.6f;
        var shot = go.AddComponent<SlingshotShot>();
        shot.velocity = direction.normalized * Speed;
        shot.damage = damage;
        shot.dieAt = Time.time + Lifetime;
        shot.shooter = shooter;
        shot.explosive = explosive;
    }

    private void Update()
    {
        transform.position += (Vector3)(velocity * Time.deltaTime);
        transform.Rotate(0f, 0f, 720f * Time.deltaTime);
        foreach (Collider2D hit in Physics2D.OverlapCircleAll(transform.position, HitRadius))
        {
            if (hit == null || shooter != null && hit.transform.IsChildOf(shooter)) continue;
            var monster = hit.GetComponentInParent<MineMonsterInstance>();
            if (monster != null)
            {
                if (monster.Hidden || !monster.isActiveAndEnabled) continue;
                monster.TakeDamage(damage, velocity.normalized, false, false);
                Land(false);
                return;
            }
            // Walls and solid objects stop it; triggers (warps, pickups) and other farmers do not.
            if (!hit.isTrigger && hit.GetComponentInParent<CharacterMotor>() == null)
            {
                Land(true);
                return;
            }
        }
        if (Time.time >= dieAt) Destroy(gameObject);
    }

    /// <summary>
    /// Đạn dừng lại: đạn nổ thì nổ tung (GameLocation.explode, có làm người đứng gần bị thương),
    /// đạn thường chạm tường kêu "hammer" (collisionSound của bản gốc).
    /// </summary>
    private void Land(bool hitWall)
    {
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        if (explosive && map != null)
            BombBlast.Detonate(map, transform.position, SlingshotPouch.ExplosionRadius, shooter, sparesFarmer: false);
        else if (hitWall) GameAudio.Play("hammer");
        Destroy(gameObject);
    }
}
