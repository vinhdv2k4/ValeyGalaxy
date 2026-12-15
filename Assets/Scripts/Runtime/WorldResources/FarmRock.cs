using UnityEngine;

/// <summary>
/// Mining rock on the farm and in the mines.
/// A Paths stone: one basic pickaxe hit yields one Stone.
/// </summary>
public sealed class FarmRock : WorldResource
{
    [SerializeField] private SpriteRenderer spriteRenderer;

    protected override void Awake()
    {
        base.Awake();
        requiredToolKind = PlayerItemKind.Pickaxe;
        maxHealth = 1;
        health = maxHealth;
        minDropAmount = 1;
        maxDropAmount = 1;

        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null)
            spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
    }

    public void Setup(Sprite rockSprite, ItemData stoneItem, int hp = 1)
    {
        EnsureCollider();
        requiredToolKind = PlayerItemKind.Pickaxe;
        if (spriteRenderer == null)
            spriteRenderer = gameObject.AddComponent<SpriteRenderer>();

        spriteRenderer.sprite = rockSprite;
        spriteRenderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y, -0.5f);
        dropItem = stoneItem;
        maxHealth = hp;
        health = hp;
    }

    protected override void OnBreak(Vector2 hitDirection)
    {
        GameAudio.Play("hammer");
        // Pickaxe.DoFunction on a stone: row 47 in gray and row 46 in white, 10 frames at 80 ms.
        SheetAnimationEffect.Play(transform.position, 47, 10, 0.08f, new Color(128f / 255f, 128f / 255f, 128f / 255f));
        SheetAnimationEffect.Play(transform.position, 46, 10, 0.08f, Color.white);
        RadialDebris.Spawn(transform.position, 14, Random.Range(2, 5));
        base.OnBreak(hitDirection);
    }

    /// <summary>
    /// GameLocation.OnStoneDestroyed for a farm stone (343/450): after the first day 3.5% a Geode
    /// (Frozen Geode after day 60, Magma Geode after day 120, each 20%), 3.5% Coal (doubled for the
    /// Prospector), 1% one more Stone; then breakStone outdoors: one Stone. breakStone's two Coal rolls
    /// (the second with 5 Mining experience) are the server's (NaturalResources.BreakStoneForCoal): that
    /// coal lands by the stone, and its sparkle plays here once the server's answer shows it.
    /// </summary>
    protected override void SpawnDrops(Vector2 hitDirection)
    {
        base.SpawnDrops(hitDirection);
        Vector3 at = transform.position;
        var online = lastHitStats != null ? lastHitStats.GetComponent<OnlineGameState>() : null;
        int days = online != null && online.Snapshot != null ? online.Snapshot.gameDay : 1;
        bool prospector = HitterHasProfession(21);
        if (days > 1)
        {
            if (Random.value < 0.035f)
            {
                int geode = days > 60 && Random.value < 0.2f ? 536 : days > 120 && Random.value < 0.2f ? 537 : 535;
                SpawnResourceDrops("object_" + geode, 1, at, hitDirection);
            }
            if (Random.value < 0.035f * (prospector ? 2f : 1f)) SpawnResourceDrops("coal", 1, at, hitDirection);
            if (Random.value < 0.01f) SpawnResourceDrops("stone", 1, at, hitDirection);
        }
        if (online != null) online.StartCoroutine(SparkleIfCoal(online, CoalBy(online, at), at));
    }

    /// <summary>
    /// breakStone's coal roll: TemporaryAnimatedSprite(25) - eight 64x128 frames at 80 ms, randomly
    /// mirrored, from the stone tile's top-left corner. The server's answer lands right after the
    /// removal is confirmed, so look a frame later.
    /// </summary>
    private static System.Collections.IEnumerator SparkleIfCoal(OnlineGameState online, int before, Vector3 at)
    {
        yield return null;
        if (online == null || CoalBy(online, at) <= before) yield break;
        SheetAnimationEffect.Play(at + new Vector3(0f, -0.5f, 0f), new RectInt(0, 25 * 64, 64, 128), 8, 0.08f,
            Color.white, Random.value < 0.5f);
    }

    /// <summary>Coal the server dropped on the ground by this stone (FruitTreeDrops).</summary>
    private static int CoalBy(OnlineGameState online, Vector3 at)
    {
        GameLocation map = LocationManager.Instance?.CurrentLocation;
        var drops = online?.Snapshot?.fruitTreeDrops;
        if (map == null || drops == null) return 0;
        int coal = 0;
        foreach (var drop in drops)
            if (drop != null && drop.itemId == "coal" && drop.location == map.LocationName &&
                ((Vector2)map.TileCenter(drop.x, drop.y) - (Vector2)at).sqrMagnitude <= 1.21f)
                coal += drop.amount;
        return coal;
    }
}
