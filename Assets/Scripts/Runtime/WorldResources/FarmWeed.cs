using UnityEngine;

/// <summary>
/// Weeds on the farm.
/// Cut down with 1 hit from Scythe, Sword, or tools.
/// Drops mixed seeds or fiber.
/// </summary>
public sealed class FarmWeed : WorldResource
{
    [SerializeField] private SpriteRenderer spriteRenderer;
    private ItemData mixedSeedItem;
    private int weedIndex = 674;

    protected override void Awake()
    {
        base.Awake();
        requiredToolKind = PlayerItemKind.Material; // Any tool or weapon can cut weeds
        maxHealth = 1;
        health = 1;
        minDropAmount = 0;
        maxDropAmount = 1;

        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null)
            spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
    }

    protected override void EnsureCollider()
    {
        var box = GetComponent<BoxCollider2D>();
        if (box == null)
        {
            box = gameObject.AddComponent<BoxCollider2D>();
            box.size = new Vector2(0.8f, 0.8f);
        }
        box.isTrigger = false; // Weeds block player movement until cut down
    }

    public override bool CanHarvest(ItemData tool, PlayerItemKind kind) => true;

    public void Setup(Sprite weedSprite, ItemData fiber, ItemData mixedSeeds, int index = 674)
    {
        weedIndex = index;
        EnsureCollider();
        if (spriteRenderer == null)
            spriteRenderer = gameObject.AddComponent<SpriteRenderer>();

        spriteRenderer.sprite = weedSprite;
        spriteRenderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y, -0.5f);
        dropItem = fiber;
        mixedSeedItem = mixedSeeds;
    }

    protected override void OnBreak(Vector2 hitDirection)
    {
        GameAudio.Play("cut");
        // Object.cutWeed: row 50 in Color.Green (100 ms frames) on the tile, plus three at 0.75
        // scale and 0.75 strength scattered -16..16 / -48..48 px, the last two 50 and 100 ms late.
        // Object.cutWeed's colour: pink for 678, yellow for 679 (fall), Color.Green otherwise.
        var green = weedIndex switch
        {
            678 => new Color(228f / 255f, 109f / 255f, 159f / 255f),
            679 => new Color(253f / 255f, 191f / 255f, 46f / 255f),
            _ => new Color(0f, 128f / 255f, 0f)
        };
        Vector3 at = transform.position;
        SheetAnimationEffect.Play(at, 50, 8, 0.1f, green);
        for (int i = 0; i < 3; i++)
        {
            Vector3 offset = new Vector3(Random.Range(-16, 16) + 24f - 32f, -(Random.Range(-48, 48) + 24f - 32f), 0f) / 64f;
            SheetAnimationEffect.Play(at + offset, 50, 8, 0.1f, new Color(green.r, green.g, green.b, 0.75f),
                i != 1, i * 0.05f, 0.75f);
        }
        // Object.cutWeed: 50% Fiber, otherwise 5% Mixed Seeds.
        ItemData item = Random.value < 0.5f ? dropItem : Random.value < 0.05f ? mixedSeedItem : null;
        if (item != null) SpawnResourceDrop(item, transform.position, hitDirection);
        AmbientCritters.CritterWorld.AddJumperFrog(transform.position);
        Destroy(gameObject);
    }
}
