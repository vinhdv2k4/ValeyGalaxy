using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// The adopted cat or dog on the farm (Pet, Cat and Dog). The sheet is 32x32 frames, four a row:
/// walking down 0-3, right 4-7, up 8-11, left 12-15; then the sitting, lying and playing frames.
/// Behaviours follow Pet.OnNewBehavior / Cat.RunState / Dog.RunState: walk straight on, turning
/// at anything in the way; now and then (1% a tick) sit, lie down, flop, pounce or sprint; sleep
/// on frames 28-29 from 8 pm.
/// </summary>
internal sealed class PetActor : MonoBehaviour
{
    private const float Tile = 64f;
    // NPC.speed 2 pixels a tick at 60 ticks a second; the dog sprints at 6.
    private const float WalkSpeed = 2f * 60f / Tile, SprintSpeed = 6f * 60f / Tile;
    // AnimatedSprite.interval.
    private const float WalkInterval = 0.175f;
    // Pet.GetBoundingBox: 96x32 pixels from Position + (16, 16).
    private static readonly Vector2 Footprint = new(1.2f, 0.45f);

    private enum Behavior { Walk = 0, Sleep = 1, SitDown = 2, LieDown = 50, Sprint = 51, StandUp = 54, Flop = 55, Pounce = 56 }

    private readonly struct Frame
    {
        internal readonly int Index;
        internal readonly float Seconds;
        internal readonly string Sound;
        internal Frame(int index, float seconds, string sound = null) { Index = index; Seconds = seconds; Sound = sound; }
    }

    private GameLocation map;
    private Texture2D sheet;
    private bool isCat, indoors;
    private Vector2 home;
    private float roam;
    private SpriteRenderer body, emote;
    private float emoteStarted = -10f;
    private float pantAgainAt = -1f;
    private readonly Dictionary<(int, bool), Sprite> frames = new();

    private Behavior behavior = Behavior.Walk;
    private int facing = 2; // 0 up, 1 right, 2 down, 3 left
    private List<Frame> animation;
    private int animationIndex;
    private float animationTimer, walkTimer, sprintTimer;
    private int walkFrame, frame;
    private bool loop;

    internal void Setup(GameLocation location, Texture2D texture, bool cat, Vector2 standing, float roamRadius,
        bool inside = false)
    {
        map = location;
        indoors = inside;
        sheet = texture;
        isCat = cat;
        home = standing;
        roam = roamRadius;
        var art = new GameObject("Sprite");
        art.transform.SetParent(transform, false);
        art.transform.localPosition = new Vector3(0f, 16f / Tile, 0f);
        body = art.AddComponent<SpriteRenderer>();
        transform.position = standing;
        // A solid body the farmer cannot walk through (a pet is an NPC to Farmer collisions);
        // kinematic, since it moves by its own steps.
        var rigidbody = gameObject.AddComponent<Rigidbody2D>();
        rigidbody.bodyType = RigidbodyType2D.Kinematic;
        rigidbody.useFullKinematicContacts = false;
        var solid = gameObject.AddComponent<BoxCollider2D>();
        solid.size = Footprint;
        facing = 2;
        // Pet.warpToFarmHouse: indoors the pet arrives asleep (behavior 1).
        SetBehavior(inside ? Behavior.Sleep : Behavior.Walk);
        Draw();
    }

    private static bool Chance(float perTick) => Random.value < 1f - Mathf.Pow(1f - perTick, Time.deltaTime * 60f);

    private void Update()
    {
        if (sheet == null) return;
        UpdateEmote();
        if (pantAgainAt > 0f && Time.time >= pantAgainAt) { pantAgainAt = -1f; GameAudio.Play("dog_pant"); }
        bool night = FarmDayClock.Instance != null && FarmDayClock.Instance.TimeOfDay >= 2000;
        if (night && behavior != Behavior.Sleep) SetBehavior(Behavior.Sleep);
        // Cat / Dog RunState for behavior 1: before 8 pm the pet gets up now and then (0.1% a
        // tick) to walk about the house; outdoors it is up at once.
        else if (!night && behavior == Behavior.Sleep && (!indoors || Chance(0.001f))) SetBehavior(Behavior.Walk);

        bool playing = animation != null;
        if (playing) Animate();

        switch (behavior)
        {
            case Behavior.Walk:
                if (!playing) Walk(WalkSpeed);
                if (!playing && Chance(0.01f)) PickRestingBehavior();
                break;
            case Behavior.Sprint:
                sprintTimer -= Time.deltaTime;
                Walk(SprintSpeed, animate: false);
                if (sprintTimer <= 0f) SetBehavior(Behavior.Walk);
                break;
            case Behavior.StandUp:
            case Behavior.Flop:
            case Behavior.Pounce:
                // Dog 55 is getting up from lying down; all of these walk on once played.
                if (animation == null) SetBehavior(Behavior.Walk);
                break;
            case Behavior.SitDown:
                if (animation == null && frame != 18) frame = 18;
                else if (animation == null && Chance(0.01f)) WhileSitting();
                break;
            case Behavior.LieDown:
                if (animation == null && frame != 23) frame = 23;
                else if (animation == null && Chance(0.01f)) WhileLying();
                break;
        }
        Draw();
    }

    /// <summary>Cat.RunState / Dog.RunState for a walking pet.</summary>
    private void PickRestingBehavior()
    {
        if (isCat)
        {
            if (Random.Range(0, 4) != 3) return;
            if (facing is 0 or 2) { facing = 2; SetBehavior(Behavior.SitDown); }
            else SetBehavior(Random.value < 0.85f ? Behavior.Flop : Behavior.Pounce);
            return;
        }
        switch (Random.Range(0, 8))
        {
            case 4:
            case 5:
                if (facing == 2) SetBehavior(Behavior.SitDown);
                else
                {
                    if (facing == 0) facing = Random.value < 0.5f ? 3 : 1;
                    SetBehavior(Behavior.LieDown);
                }
                break;
            case 6:
            case 7:
                SetBehavior(Behavior.Sprint);
                break;
        }
    }

    private void WhileSitting()
    {
        int roll = Random.Range(0, isCat ? 6 : 4);
        if (roll <= 1) { facing = 2; SetBehavior(Behavior.StandUp); return; }
        if (isCat)
        {
            if (roll <= 3) // lick
                Play(false, new Frame(19, 0.3f), new Frame(20, 0.2f), new Frame(21, 0.2f),
                    new Frame(22, 0.2f, "Cowboy_Footstep"), new Frame(23, 0.2f), new Frame(18, 0f));
            else // blink
                Play(false, new Frame(19, Random.value < 0.5f ? 0.2f : Random.Range(1f, 9f)), new Frame(18, 0f));
        }
        else if (roll == 2) // pant
            Play(false, new Frame(18, 0.2f, "dog_pant"), new Frame(19, 0.2f), new Frame(18, 0.2f, "dog_pant"),
                new Frame(19, 0.2f), new Frame(18, 0f));
        else // close eyes
            Play(false, new Frame(27, Random.value < 0.3f ? 0.5f : Random.Range(2f, 15f)), new Frame(18, 0f));
    }

    private void WhileLying()
    {
        switch (Random.Range(0, 7))
        {
            case 0: SetBehavior(Behavior.Flop); break; // Dog 55: gets up.
            case 1: GameAudio.Play("dog_bark"); break;
            case 2: Play(false, new Frame(31, 0.2f), new Frame(23, 0.2f), new Frame(31, 0.2f), new Frame(23, 0f)); break;
            case 3:
            case 4: Play(false, new Frame(26, 0.5f), new Frame(23, 0f)); break;
            default:
                Play(false, new Frame(24, 0.2f, "dog_pant"), new Frame(25, 0.2f), new Frame(24, 0.2f, "dog_pant"),
                    new Frame(25, 0.2f), new Frame(23, 0f));
                break;
        }
    }

    /// <summary>Pet.OnNewBehavior and the Cat / Dog overrides.</summary>
    private void SetBehavior(Behavior next)
    {
        behavior = next;
        animation = null;
        loop = false;
        switch (next)
        {
            case Behavior.Walk:
                facing = Random.Range(0, 4);
                walkFrame = 0;
                break;
            case Behavior.Sleep:
                Play(true, new Frame(28, 1f), new Frame(29, 1f));
                break;
            case Behavior.SitDown:
                Play(false, new Frame(16, 0.1f), new Frame(17, 0.1f), new Frame(18, 0.1f), new Frame(19, 0.1f));
                break;
            case Behavior.LieDown:
                Play(false, new Frame(20, 0.1f), new Frame(21, 0.1f), new Frame(22, 0.1f), new Frame(23, 0.1f));
                break;
            case Behavior.Sprint:
                facing = Random.value < 0.5f ? 3 : 1;
                sprintTimer = Random.Range(1f, 3.5f);
                GameAudio.Play("dog_bark");
                Play(true, new Frame(32, 0.1f), new Frame(33, 0.1f), new Frame(34, 0.1f, "thudStep"), new Frame(33, 0.1f));
                break;
            case Behavior.StandUp:
                Play(false, new Frame(17, 0.2f), new Frame(16, 0.2f), new Frame(0, 0.2f));
                break;
            case Behavior.Flop:
                if (isCat) Play(false, new Frame(24, 0.1f), new Frame(25, 0.1f), new Frame(26, 0.1f),
                    new Frame(27, Random.Range(8f, 30f), "thudStep"));
                else Play(false, new Frame(23, 0.1f), new Frame(22, 0.1f), new Frame(21, 0.1f), new Frame(20, 0.1f));
                break;
            case Behavior.Pounce:
                Play(false, new Frame(30, 0.3f), new Frame(31, 0.3f), new Frame(30, 0.3f), new Frame(31, 0.3f),
                    new Frame(30, 0.3f), new Frame(31, 0.5f), new Frame(24, 0.8f), new Frame(4, 0f));
                break;
        }
        if (isCat && next == Behavior.Walk && Random.value < 0.1f) GameAudio.Play("cat");
    }

    private void Play(bool repeat, params Frame[] sequence)
    {
        animation = new List<Frame>(sequence);
        animationIndex = 0;
        animationTimer = 0f;
        loop = repeat;
        frame = sequence[0].Index;
        if (sequence[0].Sound != null) GameAudio.Play(sequence[0].Sound);
    }

    private void Animate()
    {
        animationTimer += Time.deltaTime;
        while (animation != null && animationTimer >= animation[animationIndex].Seconds)
        {
            animationTimer -= animation[animationIndex].Seconds;
            animationIndex++;
            if (animationIndex >= animation.Count)
            {
                if (!loop)
                {
                    // Pet.hold: the last frame stays.
                    animation = null;
                    return;
                }
                animationIndex = 0;
            }
            frame = animation[animationIndex].Index;
            if (animation[animationIndex].Sound != null) GameAudio.Play(animation[animationIndex].Sound);
            if (animation[animationIndex].Seconds <= 0f) { animation = null; return; }
        }
    }

    private static readonly Vector2[] Directions = { Vector2.up, Vector2.right, Vector2.down, Vector2.left };

    /// <summary>NPC.MovePosition: on in the facing direction; Pet.update turns at a collision.</summary>
    private void Walk(float speed, bool animate = true)
    {
        Vector2 next = (Vector2)transform.position + Directions[facing] * speed * Time.deltaTime;
        if (!Clear(next))
        {
            facing = Random.Range(0, 4);
            return;
        }
        transform.position = next;
        if (!animate) return;
        walkTimer += Time.deltaTime;
        if (walkTimer > WalkInterval)
        {
            walkTimer = 0f;
            walkFrame = (walkFrame + 1) % 4;
        }
        frame = facing switch { 0 => 8, 1 => 4, 3 => 12, _ => 0 } + walkFrame;
    }

    /// <summary>
    /// Whether the farmer's click (or, without a pointer, the spot just ahead of them) is on the
    /// pet, within arm's reach.
    /// </summary>
    internal bool Touches(Vector2? pointer, Vector2 farmerStanding, Vector2 facing)
    {
        Vector2 feet = transform.position;
        if ((feet - farmerStanding).sqrMagnitude > 2.2f * 2.2f) return false;
        // Pet.GetBoundingBox is 1.5 x 0.5 tiles; the sprite stands 1.5 tiles above it.
        var area = new Rect(feet.x - 0.75f, feet.y - 0.3f, 1.5f, 1.8f);
        if (pointer.HasValue) return area.Contains(pointer.Value);
        return area.Contains(farmerStanding + facing.normalized * 0.9f);
    }

    /// <summary>
    /// Pet.checkAction: the heart emote (20) over its head and its content sound (a cat's
    /// "cat", a dog's "dog_pant" twice, 400 ms apart).
    /// </summary>
    internal void Petted()
    {
        if (emote == null)
        {
            var go = new GameObject("Emote");
            go.transform.SetParent(transform, false);
            // Character.drawEmote: 64 px wide, its top 96 px (a dog 112) above Position, which is
            // 32 px above the standing point.
            go.transform.localPosition = new Vector3(0f, (isCat ? 64f : 80f) / Tile, 0f);
            emote = go.AddComponent<SpriteRenderer>();
        }
        emoteStarted = Time.time;
        if (isCat) GameAudio.Play("cat");
        else
        {
            GameAudio.Play("dog_pant");
            pantAgainAt = Time.time + 0.4f;
        }
    }

    /// <summary>
    /// Character.updateEmote: the bubble pops in (cells 0-3, 20 ms each), the heart plays cells
    /// 20-23 (250 ms each), then the bubble folds back (3-0, 20 ms each).
    /// </summary>
    private void UpdateEmote()
    {
        if (emote == null) return;
        float age = Time.time - emoteStarted;
        const float pop = 0.02f, popIn = 4 * pop, shown = 4 * 0.25f;
        if (age >= popIn + shown + popIn) { emote.enabled = false; return; }
        Texture2D sheetOfEmotes = EmoteSheet();
        if (sheetOfEmotes == null) return;
        int cell = age < popIn ? Mathf.FloorToInt(age / pop)
            : age < popIn + shown ? 20 + Mathf.Min(3, Mathf.FloorToInt((age - popIn) / 0.25f))
            : Mathf.Max(0, 3 - Mathf.FloorToInt((age - popIn - shown) / pop));
        emote.sprite = AtlasSprites.Cell(sheetOfEmotes, cell, pivot: new Vector2(0.5f, 0f));
        emote.enabled = true;
        emote.sortingOrder = body.sortingOrder + 5;
    }

    private static Texture2D emotes;
    private static Texture2D EmoteSheet() => emotes != null ? emotes :
        emotes = Resources.Load<MilestoneSprites>("Cutscenes/MilestoneSprites")?.emotes;

    /// <summary>
    /// Pet.warpToFarmHouse: 30% of the time two tiles below the bed, otherwise a random spot in
    /// the room (2 .. width - 3, 3 .. height - 5) clear for two tiles side by side; up to 50 tries.
    /// </summary>
    internal static bool TryFindHouseSpot(GameLocation house, Vector2Int bedSpot, out Vector3 standing)
    {
        standing = default;
        var back = house.transform.Find("Back")?.GetComponent<Tilemap>();
        if (back == null) return false;
        BoundsInt bounds = back.cellBounds;
        int width = bounds.xMax, height = -bounds.yMin + 1;
        Vector2Int tile = Random.value <= 0.3f ? bedSpot + new Vector2Int(0, 2)
            : new Vector2Int(Random.Range(2, width - 3), Random.Range(3, height - 5));
        for (int tries = 0; tries < 50; tries++)
        {
            if (SpotClear(house, back, tile) && SpotClear(house, back, tile + Vector2Int.right))
            {
                standing = house.TileCenter(tile.x, tile.y);
                return true;
            }
            tile = new Vector2Int(Random.Range(2, width - 3), Random.Range(3, height - 4));
        }
        return false;
    }

    private static bool SpotClear(GameLocation house, Tilemap back, Vector2Int tile)
    {
        if (!back.HasTile(new Vector3Int(tile.x, -tile.y, 0))) return false;
        Tilemap Layer(string name) => house.transform.Find(name)?.GetComponent<Tilemap>();
        var cell = new Vector3Int(tile.x, -tile.y, 0);
        if (Layer("Buildings")?.HasTile(cell) == true || Layer("MapCollision")?.HasTile(cell) == true) return false;
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(house.TileCenter(tile.x, tile.y), new Vector2(0.9f, 0.9f), 0f))
            if (!hit.isTrigger) return false;
        return true;
    }

    private bool Clear(Vector2 standing)
    {
        if ((standing - home).sqrMagnitude > roam * roam) return false;
        var back = map.transform.Find("Back")?.GetComponent<Tilemap>();
        if (back != null && !back.HasTile(back.WorldToCell(standing))) return false;
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(standing, Footprint, 0f))
            if (!hit.isTrigger && !hit.transform.IsChildOf(transform)) return false;
        return true;
    }

    /// <summary>
    /// Pet.draw: the frame's pixel (16, 24) at Position + (64, 16), which is 16 pixels above the
    /// standing point (the middle of the bounding box); sorted at the standing point.
    /// </summary>
    private void Draw()
    {
        bool flip = frame >= 16 && facing == 3;
        if (!frames.TryGetValue((frame, flip), out Sprite sprite))
        {
            int columns = Mathf.Max(1, sheet.width / 32);
            sprite = AtlasSprites.FromTop(sheet, frame % columns * 32, frame / columns * 32, 32, 32,
                new Vector2(0.5f, 8f / 32f), 16f, false);
            frames[(frame, flip)] = sprite;
        }
        body.sprite = sprite;
        body.flipX = flip;
        body.sortingOrder = WorldSortOrder.GetOrder(transform.position.y);
    }
}
