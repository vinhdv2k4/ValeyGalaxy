using System.Collections;
using UnityEngine;

/// <summary>
/// A mine barrel (BreakableContainer 118, frost 120, dark 122, desert 124; the next index half the time).
/// Any heavy hitter (a weapon, pickaxe, axe or hoe) knocks one point off its 3 health, a club two; it
/// shakes with "woodWhack" and wood chips, and breaks with "barrelBreak" and flying staves. What it
/// holds (releaseContents) is rolled by the server, which puts it in the bag.
/// </summary>
public sealed class MineBarrel : WorldResource
{
    private int containerType, mineLevel;
    private SpriteRenderer body;
    private bool breaking, platform;
    protected override Transform ShakeTarget => body.transform;

    protected override void Awake()
    {
        base.Awake();
        requiredToolKind = PlayerItemKind.Pickaxe; // bombs break barrels too (onExplosion)
        var visual = new GameObject("Barrel Sprite");
        visual.transform.SetParent(transform, false);
        body = visual.AddComponent<SpriteRenderer>();
    }

    internal void Setup(int type, int sheetIndex, int level, bool onPlatform = false)
    {
        platform = onPlatform;
        containerType = type;
        mineLevel = level;
        maxHealth = health = 3;
        // A big craftable: 16 x 32, its lower half on the tile.
        Texture2D craftables = Resources.Load<NpcCatalog>("NpcCatalog")?.craftablesAtlas;
        body.sprite = AtlasSprites.FromTop(craftables, sheetIndex % 8 * 16, sheetIndex / 8 * 32, 16, 32,
            new Vector2(0.5f, 0.25f));
        body.sortingOrder = WorldSortOrder.GetOrder(transform.position.y, -0.5f);
    }

    /// <summary>Tool.isHeavyHitter: melee weapons, the hoe, axe and pickaxe.</summary>
    public override bool CanHarvest(ItemData tool, PlayerItemKind kind) =>
        kind is PlayerItemKind.Sword or PlayerItemKind.Pickaxe or PlayerItemKind.Axe or PlayerItemKind.Hoe ||
        tool is MeleeWeaponData;

    public override bool Hit(ItemUseContext context)
    {
        if (isBroken || breaking) return false;
        ItemData tool = context.Item?.itemData;
        PlayerItemKind kind = context.Item != null ? context.Item.kind : PlayerItemKind.Material;
        if (!CanHarvest(tool, kind)) return false;
        lastHitStats = context.User == null ? null : context.User.GetComponent<NetworkCharacterStats>();
        health--;
        // MeleeWeapon type 2 (a club or hammer) takes two.
        if (tool is MeleeWeaponData { weaponType: MeleeWeaponType.Club }) health--;
        if (health <= 0) Break(context.Facing);
        else
        {
            GameAudio.Play("woodWhack");
            Shake(0.06f, 0.3f);
            RadialDebris.Spawn(transform.position, 12, Random.Range(4, 7));
        }
        return true;
    }

    protected override void OnBreak(Vector2 hitDirection) => Break(hitDirection);

    private void Break(Vector2 direction)
    {
        if (breaking) return;
        breaking = true;
        isBroken = true;
        var online = lastHitStats != null ? lastHitStats.GetComponent<OnlineGameState>() : null;
        if (online == null) online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        int x = Mathf.FloorToInt(transform.position.x), y = Mathf.FloorToInt(-transform.position.y);
        if (online == null) { Shatter(null); return; }
        online.MineObject("barrel", mineLevel, x, y, null, (finds, error) =>
        {
            if (this == null) return;
            if (error != null && !ApiErrorCodes.Is(error, ApiErrorCodes.ResourceCollected))
            {
                // Kept whole (a full bag): it can be broken again.
                NpcConversation.ShowNotice(error);
                breaking = false;
                isBroken = false;
                health = 1;
                return;
            }
            Shatter(finds);
        }, platform);
    }

    private void Shatter(OnlineArtifactDig[] finds)
    {
        GameAudio.Play("barrelBreak");
        Color color = containerType switch
        {
            120 => Color.white,
            122 => new Color32(109, 122, 80, 255),
            _ => new Color32(130, 80, 30, 255)
        };
        BarrelStaves.Spawn(transform.position, color);
        MineFinds.Show(finds, transform.position);
        Destroy(gameObject);
    }
}

/// <summary>A barrel's staves (Cursors 598, 1275, 13 x 4 and 611, 1275, 10 x 4) thrown up and falling.</summary>
internal sealed class BarrelStaves : MonoBehaviour
{
    private Vector2 velocity, acceleration = new(0f, -0.3f);
    private float spin, age;
    private const float PixelsPerTick = 60f / 64f;

    internal static void Spawn(Vector3 center, Color color)
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return;
        int count = Random.Range(4, 12);
        for (int i = 0; i < count; i++)
        {
            bool first = Random.value < 0.5f;
            var go = new GameObject("Barrel stave");
            go.transform.position = center;
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = first ? AtlasSprites.FromTop(cursors, 598, 1275, 13, 4, new Vector2(0.5f, 0.5f))
                : AtlasSprites.FromTop(cursors, 611, 1275, 10, 4, new Vector2(0.5f, 0.5f));
            renderer.color = color;
            renderer.flipY = Random.value < 0.5f;
            renderer.sortingOrder = WorldSortOrder.GetOrder(center.y) + 5;
            go.transform.rotation = Quaternion.Euler(0f, 0f, -Random.Range(-5, 6) * 180f / 8f);
            var stave = go.AddComponent<BarrelStaves>();
            // motion (Next(-30, 31) / 10, Next(-10, -7)) px a tick, falling 0.3 px a tick each tick.
            stave.velocity = new Vector2(Random.Range(-30, 31) / 10f, Random.Range(7, 11));
            stave.spin = -Random.Range(-5, 6) * Mathf.PI / 64f * Mathf.Rad2Deg * 60f;
        }
    }

    private void Update()
    {
        float ticks = Time.deltaTime * 60f;
        age += Time.deltaTime;
        velocity += acceleration * ticks;
        transform.position += (Vector3)(velocity * PixelsPerTick * Time.deltaTime);
        transform.Rotate(0f, 0f, spin * Time.deltaTime);
        if (age >= 0.999f) Destroy(gameObject);
    }
}

/// <summary>Shows what the server put in the bag from a mine object as items flying to the farmer.</summary>
internal static class MineFinds
{
    internal static void Show(OnlineArtifactDig[] finds, Vector3 position)
    {
        if (finds == null) return;
        var online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        foreach (var find in finds)
        {
            if (find == null || string.IsNullOrEmpty(find.itemId)) continue;
            // A lost book goes to the library, not the bag.
            if (find.itemId == "object_102") { HudToast.Show("Bạn đã tìm thấy một cuốn sách thất lạc!", null); continue; }
            ItemData item = online != null ? online.ResolveItem(find.itemId) : null;
            if (item != null)
                WorldItemDrop.Spawn(item, Mathf.Max(1, find.amount), position, Random.insideUnitCircle,
                    alreadyGranted: true);
        }
    }
}
