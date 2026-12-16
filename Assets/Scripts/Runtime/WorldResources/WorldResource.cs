using System.Collections;
using UnityEngine;

/// <summary>
/// Abstract base class for interactive world resources on the farm and in mines
/// (Trees, Stumps, Rocks, Twigs, Weeds).
/// Follows Single Responsibility and Open/Closed Principles.
/// </summary>
public abstract class WorldResource : MonoBehaviour
{
    [Header("Resource Settings")]
    [SerializeField] protected int health = 1;
    [SerializeField] protected int maxHealth = 1;
    [SerializeField] protected PlayerItemKind requiredToolKind = PlayerItemKind.Axe;
    [SerializeField] protected ItemData dropItem;
    [SerializeField] protected int minDropAmount = 1;
    [SerializeField] protected int maxDropAmount = 2;

    protected bool isBroken;
    protected Coroutine shakeCoroutine;
    protected Vector3 initialLocalPosition;
    protected NetworkCharacterStats lastHitStats;
    private System.Action<Transform, bool, System.Action<bool>> saveNaturalRemoval;
    private GameLocation resourceLocation;
    protected virtual Transform ShakeTarget => transform;

    public int Health => health;
    public int MaxHealth => maxHealth;
    public PlayerItemKind RequiredToolKind => requiredToolKind;
    public bool IsBroken => isBroken;

    protected virtual void Awake()
    {
        initialLocalPosition = transform.localPosition;
        EnsureCollider();
    }

    protected virtual void EnsureCollider()
    {
        if (GetComponent<Collider2D>() == null)
        {
            var box = gameObject.AddComponent<BoxCollider2D>();
            box.size = new Vector2(0.8f, 0.8f);
        }
    }

    /// <summary>
    /// Checks if the provided tool is valid to harvest or damage this resource.
    /// </summary>
    public virtual bool CanHarvest(ItemData tool, PlayerItemKind kind)
    {
        if (requiredToolKind == PlayerItemKind.Material) return true; // Any tool/weapon can cut weeds
        if (tool != null && tool.kind == requiredToolKind) return true;
        return kind == requiredToolKind;
    }

    public virtual bool CanHarvest(ItemData tool) => CanHarvest(tool, tool != null ? tool.kind : PlayerItemKind.Material);

    /// <summary>
    /// Called when the player strikes this resource with a tool.
    /// </summary>
    public virtual bool Hit(ItemUseContext context)
    {
        if (isBroken) return false;

        ItemData tool = context.Item?.itemData;
        PlayerItemKind kind = context.Item != null ? context.Item.kind : PlayerItemKind.Material;
        if (!CanHarvest(tool, kind)) return false;
        lastHitStats = context.User == null ? null : context.User.GetComponent<NetworkCharacterStats>();

        int damage = CalculateDamage(tool) + (kind == PlayerItemKind.Sword && lastHitStats != null
            ? Mathf.Max(0, lastHitStats.AttackBonus) : 0);
        int previousHealth = health;
        health -= damage;

        Shake(0.08f, 0.15f);

        if (health <= 0)
        {
            FinishRemoval(context.User, false, previousHealth, () => OnBreak(context.Facing));
        }
        else
        {
            if (requiredToolKind == PlayerItemKind.Pickaxe)
            {
                GameAudio.Play("hammer");
                // Pickaxe.DoFunction on a stone that holds: 2-4 stone chunks.
                if (this is FarmRock or MineRock) RadialDebris.Spawn(transform.position, 14, Random.Range(2, 5));
            }
            else if (requiredToolKind == PlayerItemKind.Axe)
                GameAudio.Play("axchop");
        }

        return true;
    }

    /// <summary>Bomb blast: breaks stones, ore and boulders outright.</summary>
    internal bool Explode(Transform user, Vector2 direction)
    {
        if (isBroken || requiredToolKind != PlayerItemKind.Pickaxe) return false;
        lastHitStats = user == null ? null : user.GetComponent<NetworkCharacterStats>();
        int previousHealth = health;
        health = 0;
        FinishRemoval(user, false, previousHealth, () => OnBreak(direction));
        return true;
    }

    internal void BindNaturalRemoval(GameLocation location, System.Action<Transform, bool, System.Action<bool>> save)
    {
        resourceLocation = location;
        saveNaturalRemoval = save;
    }

    protected void FinishRemoval(Transform user, bool stump, int previousHealth, System.Action finish)
    {
        isBroken = true;
        if (saveNaturalRemoval == null) { finish(); return; }
        saveNaturalRemoval(user, stump, saved =>
        {
            if (this == null) return;
            if (saved) finish();
            else
            {
                health = previousHealth;
                isBroken = false;
            }
        });
    }

    private float damageCarry;

    /// <summary>Damage of one strike. Stones lose upgradeLevel + 1 per pickaxe hit.</summary>
    protected virtual float ToolDamage(ItemData tool) =>
        tool is ToolData toolData ? 1 + toolData.upgradeLevel : 1;

    // Health is stored as whole points; keep the fraction so a Copper Axe (1.25) fells
    // a 10-health tree in exactly eight swings.
    protected int CalculateDamage(ItemData tool)
    {
        float total = ToolDamage(tool) + damageCarry;
        int whole = Mathf.FloorToInt(total);
        damageCarry = total - whole;
        return whole;
    }

    /// <summary>Upgrade level of the tool in hand, or -1 when it is not a tool.</summary>
    protected static int UpgradeLevel(ItemData tool) => tool is ToolData data ? data.upgradeLevel : -1;

    /// <summary>
    /// Shakes the resource back and forth upon being struck.
    /// </summary>
    public virtual void Shake(float intensity, float duration)
    {
        if (shakeCoroutine != null) StopCoroutine(shakeCoroutine);
        shakeCoroutine = StartCoroutine(DoShake(intensity, duration));
    }

    protected virtual IEnumerator DoShake(float intensity, float duration)
    {
        Transform target = ShakeTarget;
        Vector3 restPosition = target == transform ? initialLocalPosition : Vector3.zero;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float offset = Mathf.Sin(elapsed * 50f) * intensity * (1f - (elapsed / duration));
            target.localPosition = restPosition + new Vector3(offset, 0f, 0f);
            yield return null;
        }
        target.localPosition = restPosition;
        shakeCoroutine = null;
    }

    /// <summary>
    /// Spawns drop items and plays destruction behavior.
    /// </summary>
    protected virtual void OnBreak(Vector2 hitDirection)
    {
        GameAudio.Play(requiredToolKind switch
        {
            PlayerItemKind.Axe => "stumpCrack",
            PlayerItemKind.Pickaxe => "stoneCrack",
            PlayerItemKind.Sword => "cut",
            _ => "harvest"
        });
        SpawnDrops(hitDirection);
        Destroy(gameObject);
    }

    protected virtual void SpawnDrops(Vector2 hitDirection)
    {
        if (dropItem != null)
        {
            int count = Random.Range(minDropAmount, maxDropAmount + 1);
            for (int i = 0; i < count; i++)
            {
                Vector2 randomPop = hitDirection + Random.insideUnitCircle * 0.5f;
                SpawnResourceDrop(dropItem, transform.position, randomPop);
            }
        }
    }

    /// <summary>Farmer.ForagingLevel of whoever struck last (skill level plus buffs).</summary>
    protected int HitterForagingLevel => lastHitStats != null ? lastHitStats.ForagingLevel : 0;
    /// <summary>Farmer.getEffectiveSkillLevel(2) of whoever struck last: no buffs, no level still waiting for the night.</summary>
    protected int HitterEffectiveForaging => lastHitStats != null ? lastHitStats.EffectiveForagingSkill : 0;
    /// <summary>Farmer.MiningLevel of whoever struck last.</summary>
    protected int HitterMiningLevel => lastHitStats != null ? lastHitStats.MiningLevel : 0;
    /// <summary>Farmer.LuckLevel of whoever struck last (buffs and the Lucky Ring).</summary>
    protected int HitterLuckLevel => lastHitStats != null ? lastHitStats.LuckBonus : 0;
    protected bool HitterHasProfession(int profession) => lastHitStats != null && lastHitStats.HasProfession(profession);
    /// <summary>Farmer.DailyLuck, decided by the server.</summary>
    protected static float DailyLuck => FarmDayClock.Instance != null ? FarmDayClock.Instance.DailyLuck : 0f;

    /// <summary>An item by catalog id ("object_709"), or null when the catalog is not loaded.</summary>
    protected ItemData ResolveDrop(string itemId)
    {
        var online = lastHitStats != null ? lastHitStats.GetComponent<OnlineGameState>() : null;
        if (online == null) online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>();
        return online != null ? online.ResolveItem(itemId) : null;
    }

    protected void SpawnResourceDrops(string itemId, int count, Vector3 position, Vector2 direction)
    {
        if (count <= 0) return;
        ItemData item = ResolveDrop(itemId);
        if (item == null) return;
        for (int i = 0; i < count; i++)
            SpawnResourceDrop(item, position, direction + Random.insideUnitCircle * 0.8f);
    }

    protected void SpawnResourceDrop(ItemData item, Vector3 position, Vector2 direction) =>
        WorldItemDrop.Spawn(item, 1, position, direction,
            location: resourceLocation != null ? resourceLocation : GetComponentInParent<GameLocation>(true));
}
