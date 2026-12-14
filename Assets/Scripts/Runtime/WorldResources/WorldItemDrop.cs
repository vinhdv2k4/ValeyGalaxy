using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Collectible world item drop (debris).
/// Pops out when trees/rocks/weeds are broken, bounces on the ground,
/// magnetizes towards the player, and collects into PlayerInventory.
/// </summary>
public sealed class WorldItemDrop : MonoBehaviour
{
    private const int InitialPoolSize = 24;
    private const int MaxRetainedDrops = 256;
    private static readonly Stack<WorldItemDrop> Available = new();
    private static GameObject poolRoot;

    [SerializeField] private ItemData itemData;
    [SerializeField] private int amount = 1;
    [SerializeField] private SpriteRenderer spriteRenderer;

    private Vector2 velocity;
    private float groundY;
    private bool isGrounded;
    private int bounces;
    // px per tick (64 px a tile, 60 ticks a second) in tiles per second, and per tick squared.
    private const float PxPerTick = 60f / 64f;
    private const float PxPerTick2 = 3600f / 64f;
    private float spawnTime;
    private float magnetRadius = 2.0f;
    private Vector2 magnet;
    private Transform targetPlayer;
    private PlayerInventory playerInventory;
    private NetworkCharacterStats playerStats;
    private bool isPooled;
    private int fishCatchSize;
    private string fishAttemptId;
    private string spawnLocation;
    private int spawnTileX, spawnTileY;
    private bool collecting;
    // The server already handed this item over (bush berries): picking it up is only the animation.
    private bool alreadyGranted;
    private float nextCollectAttempt;

    public ItemData Item => itemData;
    public int Amount => amount;

    public void Initialize(ItemData data, int count, Vector2 popDirection, int caughtFishSize = 0,
                           string attemptId = null)
    {
        isPooled = false;
        itemData = data;
        amount = count;
        spawnTime = Time.time;
        magnet = Vector2.zero;
        targetPlayer = null;
        playerInventory = null;
        playerStats = null;
        fishCatchSize = caughtFishSize;
        fishAttemptId = attemptId;
        collecting = false;
        nextCollectAttempt = 0f;

        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null)
            spriteRenderer = gameObject.AddComponent<SpriteRenderer>();

        spriteRenderer.sprite = itemData != null ? itemData.GetIcon() : null;

        // Debris(item, origin, playerPosition): knocked sideways it pops 220-250/40 px a tick up and
        // 20-140/40 px sideways and lands level with where it started; knocked down (farmer above),
        // 150-200/40 up, -50..50/40 sideways, landing half a tile lower; knocked up (farmer below),
        // 350-400/40 up, landing a tile and a half higher.
        Vector2 dir = popDirection.sqrMagnitude > 0.0001f ? popDirection.normalized : Vector2.zero;
        float y = transform.position.y;
        if (Mathf.Abs(dir.y) <= Mathf.Abs(dir.x))
        {
            float side = dir.x < 0f ? -1f : dir.x > 0f ? 1f : (Random.value < 0.5f ? -1f : 1f);
            velocity = new Vector2(side * Random.Range(20, 140), Random.Range(220, 250)) / 40f * PxPerTick;
            groundY = y;
        }
        else if (dir.y < 0f)
        {
            velocity = new Vector2(Random.Range(-50, 50), Random.Range(150, 200)) / 40f * PxPerTick;
            groundY = y - 0.5f;
        }
        else
        {
            velocity = new Vector2(Random.Range(-50, 50), Random.Range(350, 400)) / 40f * PxPerTick;
            groundY = y + 1.5f;
        }
        spriteRenderer.sortingOrder = WorldSortOrder.GetOrder(groundY, 0f, 1);
        bounces = 0;
        isGrounded = false;
    }

    private void Start()
    {
        FindPlayer();
    }

    private void FindPlayer()
    {
        // The local farmer first: other farmers' avatars are clones that carry the Player tag too.
        CharacterMotor local = LocationManager.Instance != null ? LocationManager.Instance.LocalFarmer : null;
        GameObject playerObj = local != null ? local.gameObject : GameObject.FindWithTag("Player");
        if (playerObj == null)
        {
            var p = Object.FindAnyObjectByType<PlayerInventory>();
            if (p != null) playerObj = p.gameObject;
        }

        if (playerObj != null)
        {
            targetPlayer = playerObj.transform;
            playerInventory = playerObj.GetComponent<PlayerInventory>();
            playerStats = playerObj.GetComponent<NetworkCharacterStats>();
        }
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        // 1. Arc bounce physics
        if (!isGrounded)
        {
            // Debris.updateChunks: 0.4 px a tick of gravity; each landing keeps 2/3 of the rise and
            // half the sideways speed, with shiny4; it rests after the third.
            velocity.y -= 0.4f * PxPerTick2 * dt;
            transform.position += (Vector3)(velocity * dt);

            if (transform.position.y <= groundY && velocity.y < 0f)
            {
                transform.position = new Vector3(transform.position.x, groundY, transform.position.z);
                GameAudio.Play("shiny4");
                bounces++;
                if (bounces <= 2)
                {
                    velocity.y = Mathf.Abs(velocity.y) * 2f / 3f;
                    velocity.x -= velocity.x / 2f;
                }
                else
                {
                    isGrounded = true;
                    velocity = Vector2.zero;
                }
            }
        }

        // 2. Magnetism: objects start toward a farmer in range 600 ms after they spawn.
        if (Time.time - spawnTime > 0.6f)
        {
            if (targetPlayer == null || playerInventory == null)
            {
                FindPlayer();
            }

            if (!collecting && targetPlayer != null && playerInventory != null &&
                (alreadyGranted || playerInventory.CanAccept(itemData, amount)))
            {
                Vector3 standing = targetPlayer.position;
                float dist = Vector3.Distance(transform.position, standing);

                float effectiveRadius = magnetRadius + (playerStats == null ? 0 : playerStats.MagneticRadiusBonus) / 16f;
                if (dist <= effectiveRadius)
                {
                    // Each axis speeds up 0.8 px a tick toward the farmer (12 px dead zone), up to 8.
                    isGrounded = true;
                    float accel = 0.8f * PxPerTick2 * dt, cap = 8f * PxPerTick, dead = 12f / 64f;
                    Vector3 at = transform.position;
                    if (at.x < standing.x - dead) magnet.x = Mathf.Min(magnet.x + accel, cap);
                    else if (at.x > standing.x + dead) magnet.x = Mathf.Max(magnet.x - accel, -cap);
                    if (at.y > standing.y + dead) magnet.y = Mathf.Max(magnet.y - accel, -cap);
                    else if (at.y < standing.y - dead) magnet.y = Mathf.Min(magnet.y + accel, cap);
                    transform.position += (Vector3)(magnet * dt);

                    // Picked up once within a tile of the farmer's standing point on both axes.
                    if (Mathf.Abs(transform.position.x - standing.x) <= 1f &&
                        Mathf.Abs(transform.position.y - standing.y) <= 1f && playerInventory != null)
                    {
                        Collect();
                    }
                }
                else magnet = Vector2.zero;
            }
            else magnet = Vector2.zero;
        }
    }

    private void Collect()
    {
        if (playerInventory == null || itemData == null || Time.time < nextCollectAttempt) return;
        if (alreadyGranted)
        {
            GameAudio.Play("pickUpItem");
            HudToast.ShowItem(itemData, amount);
            Recycle();
            return;
        }
        var online = targetPlayer == null ? null : targetPlayer.GetComponent<OnlineGameState>();
        if (online != null && !string.IsNullOrEmpty(fishAttemptId))
        {
            collecting = true;
            online.SaveFishCatch(itemData, fishAttemptId, error =>
            {
                collecting = false;
                if (string.IsNullOrEmpty(error)) { GameAudio.Play("pickUpItem"); HudToast.ShowItem(itemData, amount); Recycle(); }
                else if (ApiErrorCodes.Is(error, ApiErrorCodes.FishCatchInvalid) ||
                         ApiErrorCodes.Is(error, ApiErrorCodes.InvalidRequest))
                {
                    NpcConversation.ShowNotice(error);
                    Recycle();
                }
                else nextCollectAttempt = Time.time + 2f;
            });
            return;
        }
        if (online == null)
        {
            if (playerInventory.AddItem(itemData, amount)) { GameAudio.Play("pickUpItem"); HudToast.ShowItem(itemData, amount); Recycle(); }
            return;
        }
        collecting = true;
        ItemData picked = itemData;
        int count = amount;
        online.CollectResource(spawnLocation, spawnTileX, spawnTileY, itemData, amount, error =>
        {
            collecting = false;
            if (string.IsNullOrEmpty(error))
            {
                GameAudio.Play("pickUpItem");
                HudToast.ShowItem(picked, count);
                Recycle();
            }
            else if (ApiErrorCodes.Is(error, ApiErrorCodes.ResourceCollected) ||
                     ApiErrorCodes.Is(error, ApiErrorCodes.ResourceClaimInvalid) ||
                     ApiErrorCodes.Is(error, ApiErrorCodes.DailyResourceLimit) ||
                     ApiErrorCodes.Is(error, ApiErrorCodes.InvalidRequest))
                Recycle();
            // The daily mine caps (gems, floors): retrying cannot help, so say why and drop it.
            else if (ApiErrorCodes.Is(error, ApiErrorCodes.MineFloorLimit) ||
                     ApiErrorCodes.Is(error, ApiErrorCodes.MineGemLimit))
            {
                NpcConversation.ShowNotice(error);
                Recycle();
            }
            else nextCollectAttempt = Time.time + 2f;
        });
    }

    public static WorldItemDrop Spawn(ItemData data, int count, Vector3 position, Vector2 popDirection,
        int caughtFishSize = 0, string attemptId = null, GameLocation location = null, bool alreadyGranted = false)
    {
        if (data == null || count <= 0) return null;
        EnsurePool();
        WorldItemDrop drop = null;
        while (Available.Count > 0 && drop == null) drop = Available.Pop();
        drop ??= CreateDrop();

        location ??= LocationManager.Instance?.CurrentLocation;
        drop.transform.SetParent(location != null ? location.transform : null, false);
        drop.transform.position = position;
        drop.transform.rotation = Quaternion.identity;
        drop.transform.localScale = Vector3.one;
        drop.gameObject.name = $"Drop_{data.itemId}";
        drop.Initialize(data, count, popDirection, caughtFishSize, attemptId);
        drop.alreadyGranted = alreadyGranted;
        drop.spawnLocation = location != null ? location.LocationName : "Farm";
        drop.spawnTileX = Mathf.FloorToInt(position.x);
        drop.spawnTileY = Mathf.FloorToInt(-position.y);
        drop.gameObject.SetActive(true);
        return drop;
    }

    private void Recycle()
    {
        if (isPooled) return;
        isPooled = true;
        gameObject.SetActive(false);
        itemData = null;
        amount = 0;
        velocity = Vector2.zero;
        targetPlayer = null;
        playerInventory = null;
        fishCatchSize = 0;
        fishAttemptId = null;
        spawnLocation = null;
        collecting = false;
        if (spriteRenderer != null) spriteRenderer.sprite = null;
        EnsurePool();
        transform.SetParent(poolRoot.transform, false);
        gameObject.name = "Pooled World Item Drop";
        if (Available.Count < MaxRetainedDrops) Available.Push(this);
        else Destroy(gameObject);
    }

    private static void EnsurePool()
    {
        if (poolRoot != null) return;
        Available.Clear();
        poolRoot = new GameObject("World Item Drop Pool");
        for (int i = 0; i < InitialPoolSize; i++)
        {
            WorldItemDrop drop = CreateDrop();
            Available.Push(drop);
        }
    }

    private static WorldItemDrop CreateDrop()
    {
        var go = new GameObject("Pooled World Item Drop");
        go.SetActive(false);
        go.transform.SetParent(poolRoot.transform, false);
        go.AddComponent<SpriteRenderer>();
        WorldItemDrop drop = go.AddComponent<WorldItemDrop>();
        drop.isPooled = true;
        return drop;
    }
}
