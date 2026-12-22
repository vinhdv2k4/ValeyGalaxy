using UnityEngine;

/// <summary>
/// Two-by-two stump, log, or boulder from map markers, a meteorite that fell in the night, or a mine
/// boulder (ResourceClump 752 / 754, frozen 756 / 758).
/// </summary>
public sealed class FarmResourceClump : WorldResource
{
    private int requiredUpgrade;
    private int sourceIndex;
    private int dropCount;

    protected override void EnsureCollider()
    {
        if (GetComponent<Collider2D>() != null) return;
        var box = gameObject.AddComponent<BoxCollider2D>();
        box.size = new Vector2(2f, 2f);
    }

    public void Setup(int marker, Sprite sprite, ItemData hardwood, ItemData stone)
    {
        switch (marker)
        {
            case 19: // hollow log
                sourceIndex = 602;
                requiredToolKind = PlayerItemKind.Axe;
                requiredUpgrade = 2;
                maxHealth = 20;
                dropItem = hardwood;
                dropCount = 8;
                break;
            case 622: // meteorite (SoundInTheNightEvent): its iridium is dropped by the server
                sourceIndex = 622;
                requiredToolKind = PlayerItemKind.Pickaxe;
                requiredUpgrade = 3;
                maxHealth = 20;
                dropItem = null;
                dropCount = 0;
                break;
            case 752:
            case 754:
            case 756:
            case 758:
                // ResourceClump: a mine rock, 8 health, any pickaxe; 10 Stone.
                sourceIndex = marker;
                requiredToolKind = PlayerItemKind.Pickaxe;
                requiredUpgrade = 0;
                maxHealth = 8;
                dropItem = stone;
                dropCount = 10;
                break;
            case 20: // boulder
                sourceIndex = 672;
                requiredToolKind = PlayerItemKind.Pickaxe;
                requiredUpgrade = 2;
                maxHealth = 10;
                dropItem = stone;
                dropCount = 15;
                break;
            default: // large stump (21)
                sourceIndex = 600;
                requiredToolKind = PlayerItemKind.Axe;
                requiredUpgrade = 1;
                maxHealth = 10;
                dropItem = hardwood;
                dropCount = 2;
                break;
        }
        health = maxHealth;
        name = sourceIndex switch
        {
            600 => "Large Stump",
            602 => "Hollow Log",
            622 => "Meteorite",
            _ => "Boulder"
        };
        var renderer = gameObject.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y, -1.0f);
    }

    // The right tool kind always connects; when it is not upgraded enough the swing
    // bounces off with a sound and a message instead of doing damage.
    public override bool Hit(ItemUseContext context)
    {
        if (isBroken) return false;
        ItemData tool = context.Item?.itemData;
        PlayerItemKind kind = context.Item != null ? context.Item.kind : PlayerItemKind.Material;
        if (CanHarvest(tool, kind) && UpgradeLevel(tool) < requiredUpgrade)
        {
            if (requiredToolKind == PlayerItemKind.Axe) GameAudio.Play("axe");
            else
            {
                GameAudio.Play("clubhit");
                GameAudio.Play("clank");
            }
            Shake(0.04f, 0.12f);
            NpcConversation.ShowNotice(TooWeakMessage());
            // The blow shakes the farmer for the rest of the swing.
            if (context.User != null && context.User.TryGetComponent(out PlayerAnimationController farmer)) farmer.JitterStrength = 1f;
            return true;
        }
        bool hit = base.Hit(context);
        // A mine rock shakes for 500 ms with every blow.
        if (hit && sourceIndex is 752 or 754 or 756 or 758 && !isBroken) Shake(0.06f, 0.5f);
        // ResourceClump.performToolAction: every blow throws 4-8 wood (axe) or stone (pickaxe) chips.
        if (hit) RadialDebris.Spawn(transform.position, requiredToolKind == PlayerItemKind.Axe ? 12 : 14, Random.Range(4, 9));
        return hit;
    }

    private string TooWeakMessage()
    {
        string tier = requiredUpgrade switch { 1 => "Đồng", 2 => "Thép", 3 => "Vàng", _ => "Iridium" };
        return sourceIndex switch
        {
            600 => $"Rìu của bạn chưa đủ mạnh để chặt gốc cây này. Cần Rìu {tier} trở lên.",
            602 => $"Rìu của bạn chưa đủ mạnh để chặt khúc gỗ này. Cần Rìu {tier} trở lên.",
            672 => $"Cuốc chim của bạn chưa đủ mạnh để đập tảng đá này. Cần Cuốc chim {tier} trở lên.",
            622 => $"Cuốc chim của bạn chưa đủ mạnh để đập thiên thạch này. Cần Cuốc chim {tier} trở lên.",
            _ => $"Cuốc chim của bạn chưa đủ mạnh để đập vật này. Cần Cuốc chim {tier} trở lên."
        };
    }

    // ResourceClump: health -= Math.Max(1, (upgradeLevel + 1) * 0.75).
    protected override float ToolDamage(ItemData tool) => Mathf.Max(1f, (UpgradeLevel(tool) + 1) * 0.75f);

    protected override void OnBreak(Vector2 hitDirection)
    {
        GameAudio.Play(requiredToolKind == PlayerItemKind.Axe ? "stumpCrack" : "boulderBreak");
        PlayBreakEffects();
        int count = dropCount;
        if (sourceIndex is 600 or 602)
        {
            // The Forester (12): a hollow log gives 10 Hardwood, a stump one more at 50%;
            // 10% a Mahogany Seed (292).
            if (HitterHasProfession(12)) count = sourceIndex == 602 ? 10 : count + (Random.value < 0.5f ? 1 : 0);
            if (Random.value < 0.1f) SpawnResourceDrops("object_292", 1, transform.position, hitDirection);
        }
        if (dropItem != null)
            WorldItemDrop.Spawn(dropItem, count, transform.position, hitDirection);
        Destroy(gameObject);
    }

    /// <summary>
    /// ResourceClump.performToolAction when it breaks (the clump's tile is its top-left one):
    /// a stump or log: animations row 23 (four 128x128 frames at 140 ms) over the clump, the wood
    /// remains (385, 1522, 127x79) 49 pixels down on the ground fading by 0.016 a tick, and 4-8 chips
    /// of debris 34; a boulder: row 48 (five 128x128 frames at 180 ms, fading 0.01) and 6-11 chips of
    /// debris 32; the meteorite: five row-5 puffs on its four tiles (100, 110, 80 mirrored, 90 ms) and
    /// its middle (70 ms), and 6-11 chips of debris 32.
    /// </summary>
    private void PlayBreakEffects()
    {
        Vector3 centre = transform.position;
        // The top-left tile's top-left corner, and one tile's centre from it.
        Vector3 corner = centre + new Vector3(-1f, 1f, 0f);
        Vector3 TileCentre(int dx, int dy) => corner + new Vector3(dx + 0.5f, -dy - 0.5f, 0f);
        switch (sourceIndex)
        {
            case 600:
            case 602:
                SheetAnimationEffect.Play(centre, new RectInt(0, 23 * 64, 128, 128), 4, 0.14f, Color.white);
                // layerDepth 1E-05: on the ground, under everything standing on it.
                SheetAnimationEffect.PlayFading(corner + new Vector3(63.5f / 64f, -(49f + 39.5f) / 64f, 0f),
                    new RectInt(385, 1522, 127, 79), 1, 2f, Color.white, 0.016f, WorldSortOrder.LayerPaths + 1);
                RadialDebris.Spawn(TileCentre(0, 0), 34, Random.Range(4, 9));
                break;
            case 622:
                SheetAnimationEffect.Play(TileCentre(0, 0), 5, 8, 0.1f, Color.white);
                SheetAnimationEffect.Play(TileCentre(1, 0), 5, 8, 0.11f, Color.white);
                SheetAnimationEffect.Play(TileCentre(1, 1), 5, 8, 0.08f, Color.white, flip: true);
                SheetAnimationEffect.Play(TileCentre(0, 1), 5, 8, 0.09f, Color.white);
                SheetAnimationEffect.Play(centre, 5, 8, 0.07f, Color.white);
                RadialDebris.Spawn(TileCentre(0, 0), 32, Random.Range(6, 12));
                break;
            default:
                // Row 48 tinted by the rock: 752 (188, 119, 98), 754 (168, 120, 95), the frozen ones (67, 189, 238).
                Color tint = sourceIndex switch
                {
                    752 => new Color32(188, 119, 98, 255),
                    754 => new Color32(168, 120, 95, 255),
                    756 or 758 => new Color32(67, 189, 238, 255),
                    _ => Color.white
                };
                SheetAnimationEffect.PlayFading(centre, new RectInt(0, 48 * 64, 128, 128), 5, 0.18f, tint, 0.01f);
                RadialDebris.Spawn(TileCentre(0, 0), 32, Random.Range(6, 12));
                break;
        }
    }
}
