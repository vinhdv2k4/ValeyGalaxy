using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>A breakable mine stone. Ore nodes and ordinary stones have different drops.</summary>
public sealed class MineRock : WorldResource
{
    private static readonly Dictionary<int, ItemData> DropItems = new();
    private int stoneIndex, mineLevel;
    private SpriteRenderer spriteRenderer;
    protected override Transform ShakeTarget => spriteRenderer.transform;

    protected override void Awake()
    {
        base.Awake();
        requiredToolKind = PlayerItemKind.Pickaxe;
        var visual = new GameObject("Stone Sprite");
        visual.transform.SetParent(transform, false);
        spriteRenderer = visual.AddComponent<SpriteRenderer>();
    }

    public void Setup(Sprite sprite, int index, int level, int hits)
    {
        spriteRenderer.sprite = sprite;
        spriteRenderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y, -0.5f);
        stoneIndex = index;
        mineLevel = level;
        maxHealth = health = hits;
    }

    protected override void OnBreak(Vector2 hitDirection)
    {
        // Pickaxe.DoFunction plays hammer on every hit and stoneCrack on destruction.
        // boulderBreak belongs to large boulders, not ordinary ore nodes.
        GameAudio.Play("hammer");
        GameAudio.Play("stoneCrack");
        // Pickaxe.DoFunction: row 47 in gray and row 46 in white, 10 frames at 80 ms.
        SheetAnimationEffect.Play(transform.position, 47, 10, 0.08f, new Color(128f / 255f, 128f / 255f, 128f / 255f));
        SheetAnimationEffect.Play(transform.position, 46, 10, 0.08f, Color.white);
        RadialDebris.Spawn(transform.position, 14, UnityEngine.Random.Range(2, 5));
        GetComponent<Collider2D>().enabled = false;
        RollDrops(hitDirection);
        MineManager.OnRockBroken(transform.position, lastHitStats == null ? 0 : lastHitStats.LuckBonus);
        Destroy(gameObject);
    }

    /// <summary>
    /// DustSpirit.behaviorAtGameTick: a stomp next to the stone, GameLocation.destroyObject(tile, null): it is
    /// simply gone (in the mines OnStoneDestroyed gives nothing without a farmer, and checkStoneForItems,
    /// which drops stonesLeftOnThisLevel and rolls the ladder, is not called). The server only marks the
    /// tile as broken for this visit.
    /// </summary>
    internal void Trample()
    {
        if (this == null || !isActiveAndEnabled) return;
        var collider = GetComponent<Collider2D>();
        if (collider != null) collider.enabled = false;
        int x = Mathf.FloorToInt(transform.position.x), y = Mathf.FloorToInt(-transform.position.y);
        var state = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        state?.BreakMineStone(mineLevel, x, y, stoneIndex, false, trampled: true);
        Destroy(gameObject);
    }

    // Farmer.professions: Miner (+1 ore), Geologist (second gem 50%), Prospector (coal x2), Excavator (geodes x2).
    private const int Miner = 18, Geologist = 19, Prospector = 21, Excavator = 22;

    /// <summary>
    /// MineShaft.checkStoneForItems and GameLocation.breakStone: the node's own drop (ore, gems, the mystic
    /// stone's riches), or for an ordinary stone a geode, an Omni Geode below floor 20, the ore roll and
    /// otherwise half the time a Stone. The server gives the Mining experience of the kind of stone.
    /// </summary>
    private void RollDrops(Vector2 direction)
    {
        int x = Mathf.FloorToInt(transform.position.x), y = Mathf.FloorToInt(-transform.position.y);
        var random = new System.Random(x * 1000 + y + mineLevel);
        random.NextDouble();
        int luck = lastHitStats == null ? 0 : lastHitStats.LuckBonus;
        var state = lastHitStats == null ? null : lastHitStats.GetComponent<OnlineGameState>();
        var snapshot = state?.Snapshot;
        int mining = lastHitStats != null ? lastHitStats.MiningLevel
            : snapshot?.skillLevels != null && snapshot.skillLevels.Length > 3 ? snapshot.skillLevels[3] : 0;
        int[] professions = snapshot?.professions;
        bool Has(int profession) => professions != null && System.Array.IndexOf(professions, profession) >= 0;
        int miner = Has(Miner) ? 1 : 0;
        int Quantity(int max, int miningDivisor = 100) => miner + random.Next(1, max + 1) +
            (random.NextDouble() < luck / 100d ? 1 : 0) + (random.NextDouble() < mining / (double)miningDivisor ? 1 : 0);
        bool bonus = false;
        int index = stoneIndex == 44 ? UnityEngine.Random.Range(1, 8) * 2 : stoneIndex;
        bool special = true;
        switch (index)
        {
            case 2: Drop(72, 1, direction); break;
            case 4: Drop(64, 1, direction); break;
            case 6: Drop(70, 1, direction); break;
            case 8: Drop(66, 1, direction); break;
            case 10: Drop(68, 1, direction); break;
            case 12: Drop(60, 1, direction); break;
            case 14: Drop(62, 1, direction); break;
            case 751: case 849: Drop(378, Quantity(3), direction); break;
            case 290: case 850: Drop(380, Quantity(3), direction); break;
            case 764: Drop(384, Quantity(3), direction); break;
            case 765:
                Drop(386, Quantity(3), direction);
                if (random.NextDouble() < 0.04) Drop(74, 1, direction);
                break;
            case 668: case 670: case 845: case 846: case 847:
                Drop(390, Quantity(2), direction);
                if (random.NextDouble() < 0.08) { Drop(382, 1 + miner, direction); bonus = true; }
                break;
            case 75: case 76: case 77: Drop(535 + index - 75, 1, direction); break;
            case 819: Drop(749, 1, direction); break;
            case 95: Drop(909, Quantity(2, 200), direction); break;
            case 843: case 844: Drop(848, Quantity(2, 200), direction); break;
            case 816: case 817: Drop(881, Quantity(2), direction); break;
            case 818: Drop(330, Quantity(2), direction); break;
            case 25: Drop(719, random.Next(2, 5), direction); break;
            case 46: break;
            default: special = false; break;
        }
        // breakStone's label_48: the Geologist finds a second gem in a gem node half the time.
        if (index is >= 2 and <= 14 && index % 2 == 0 && Has(Geologist) && random.NextDouble() < 0.5)
        {
            Drop(index switch { 2 => 72, 4 => 64, 6 => 70, 8 => 66, 10 => 68, 12 => 60, _ => 62 }, 1, direction);
            bonus = true;
        }
        if (index == 46)
        {
            Drop(386, random.Next(1, 4), direction);
            Drop(384, random.Next(1, 5), direction);
            if (random.NextDouble() < 0.25) Drop(74, 1, direction);
        }
        if (!special) bonus = RollOrdinaryStone(random, mining, luck, Has(Excavator), Has(Geologist), Has(Prospector), direction);
        state?.BreakMineStone(mineLevel, x, y, index, bonus);
    }

    /// <summary>checkStoneForItems after breakStone found nothing: true when the ore roll came up.</summary>
    private bool RollOrdinaryStone(System.Random random, int mining, int luck, bool excavator, bool geologist,
        bool prospector, Vector2 direction)
    {
        double bonus = (FarmDayClock.Instance?.DailyLuck ?? 0f) / 2d + mining * 0.005 + luck * 0.001;
        bool skull = MineManager.IsSkullCavern(mineLevel);
        if (random.NextDouble() < 0.022 * (1 + bonus) * (excavator ? 2 : 1))
        {
            int geode = skull ? 749 : mineLevel is >= 80 and <= 120 ? 537 : mineLevel is >= 40 and < 80 ? 536 : 535;
            if (geologist && random.NextDouble() < 0.5) Drop(geode, 1, direction);
            Drop(geode, 1, direction);
        }
        if (mineLevel > 20 && random.NextDouble() < 0.005 * (1 + bonus) * (excavator ? 2 : 1))
        {
            if (geologist && random.NextDouble() < 0.5) Drop(749, 1, direction);
            Drop(749, 1, direction);
        }
        double chance = 0.05 * (1 + bonus) * (stoneIndex == 40 || stoneIndex == 42 ? 1.2 : 0.8);
        if (random.NextDouble() < chance)
        {
            random.Next(1, 3);
            random.NextDouble();
            if (random.NextDouble() < 0.25 * (prospector ? 2 : 1)) Drop(382, 1, direction);
            Drop(OreIndexForLevel(random), 1, direction);
            return true;
        }
        if (random.NextDouble() < 0.5) Drop(390, 1, direction);
        return false;
    }

    /// <summary>MineShaft.getOreIndexForLevel.</summary>
    private int OreIndexForLevel(System.Random random)
    {
        if (mineLevel == 77377) return 380;
        if (mineLevel < 40) return mineLevel >= 20 && random.NextDouble() < 0.1 ? 380 : 378;
        if (mineLevel < 80)
            return mineLevel >= 60 && random.NextDouble() < 0.1 ? 384 : random.NextDouble() >= 0.75 ? 378 : 380;
        if (mineLevel < 120) return random.NextDouble() < 0.75 ? 384 : random.NextDouble() >= 0.75 ? 378 : 380;
        if (random.NextDouble() < 0.01 + (mineLevel - 120) / 2000d) return 386;
        return random.NextDouble() < 0.75 ? 384 : random.NextDouble() >= 0.75 ? 378 : 380;
    }

    private void Drop(int objectId, int count, Vector2 direction)
    {
        ItemData item = GetDropItem(objectId);
        if (item != null) WorldItemDrop.Spawn(item, count, transform.position, direction);
    }

    internal static ItemData ResolveSavedDrop(string itemId)
    {
        int objectId = itemId switch { "coal" => 382, "gold_ore" => 384, _ => -1 };
        if (objectId < 0 && (!itemId.StartsWith("object_", StringComparison.Ordinal) ||
            !int.TryParse(itemId.AsSpan(7), out objectId))) return null;

        ItemData item = GetDropItem(objectId);
        return item != null && item.itemId == itemId ? item : null;
    }

    /// <summary>The item a mine object drops, by its object index (Stone 390, the ores, gems, geodes).</summary>
    internal static ItemData DropItem(int objectId) => GetDropItem(objectId);

    private static ItemData GetDropItem(int objectId)
    {
        if (DropItems.TryGetValue(objectId, out var item) && item != null) return item;

        string name = objectId switch
        {
            60 => "Emerald", 62 => "Aquamarine", 64 => "Ruby", 66 => "Amethyst",
            68 => "Topaz", 70 => "Jade", 72 => "Diamond", 74 => "Prismatic Shard",
            330 => "Clay", 378 => "Copper Ore", 380 => "Iron Ore", 382 => "Coal",
            384 => "Gold Ore", 386 => "Iridium Ore", 390 => "Stone",
            535 => "Geode", 536 => "Frozen Geode", 537 => "Magma Geode",
            719 => "Mussel", 749 => "Omni Geode", 848 => "Cinder Shard",
            881 => "Bone Fragment", 909 => "Radioactive Ore",
            _ => null
        };
        if (name == null) return null;

        string assetName = objectId switch
        {
            378 => "Item_CopperOre", 380 => "Item_IronOre", 390 => "Item_Stone", _ => null
        };
        if (assetName != null) item = Resources.Load<ItemData>("OnlineItems/" + assetName);
        if (item == null)
        {
            Sprite icon = ItemData.CreateAtlasSprite(Resources.Load<Texture2D>("Maps/springobjects"), objectId);
            item = ScriptableObject.CreateInstance<ItemData>();
            item.itemId = objectId switch
            {
                378 => "copper_ore", 380 => "iron_ore", 382 => "coal", 384 => "gold_ore", 390 => "stone",
                _ => "object_" + objectId
            };
            item.displayName = name;
            item.icon = icon;
        }

        // Loot remains in inventory after the spawner and its node sprites are destroyed.
        DropItems[objectId] = item;
        return item;
    }
}
