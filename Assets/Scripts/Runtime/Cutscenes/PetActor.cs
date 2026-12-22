using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// The adopted cat or dog on the farm (Pet, Cat and Dog). The sheet is 32x32 frames, four a row:
/// walking down 0-3, right 4-7, up 8-11, left 12-15; then the sitting, lying and playing frames.
/// Behaviours follow Pet.OnNewBehavior / Cat.RunState / Dog.RunState: walk straight on, turning
/// at anything in the way; now and then (1% a tick) sit, lie down, flop, pounce or sprint; sleep
/// on frames 28-29 from 8 pm, waking 0.1% a tick before then.
/// </summary>
internal sealed class PetActor : MonoBehaviour
{
    private const float Tile = 64f;
    // NPC.speed 2 pixels a tick at 60 ticks a second; the dog sprints at 6.
    private const float WalkSpeed = 2f * 60f / Tile, SprintSpeed = 6f * 60f / Tile;
    // Cat.RunState behavior 56: xVelocity 4 while the leap is in the air.
    private const float LeapSpeed = 4f * 60f / Tile;
    // AnimatedSprite.interval.
    private const float WalkInterval = 0.175f;
    // Pet.GetBoundingBox: 96x32 pixels from Position + (16, 16).
    private static readonly Vector2 Footprint = new(1.2f, 0.45f);

    // Pet / Dog / Cat behaviours (Dog 50 sits sideways, Dog 55 gets up from it; Cat 55 flops).
    private enum Behavior { Walk = 0, Sleep = 1, SitDown = 2, LieDown = 50, Sprint = 51, StandUp = 54, Flop = 55, Pounce = 56 }

    private readonly struct Frame
    {
        internal readonly int Index;
        internal readonly float Seconds;
        // A cue name; "terrain" is GameLocation.playTerrainSound, "pant" Dog.pantSound (within 5
        // tiles), "leap" Cat.leap (Character.jump).
        internal readonly string Sound;
        internal readonly bool Flip;
        internal Frame(int index, float seconds, string sound = null, bool flip = false)
        { Index = index; Seconds = seconds; Sound = sound; Flip = flip; }
    }

    private GameLocation map;
    private Texture2D sheet;
    private bool isCat, indoors, onBed;
    private Vector2 home;
    private float roam;
    private SpriteRenderer body, emote;
    private BoxCollider2D solid;
    private float emoteStarted = -10f;
    private int emoteBase = 20;
    private float pantAgainAt = -1f;
    private float shakeUntil = -1f;
    private readonly Dictionary<(int, bool), Sprite> frames = new();

    private Behavior behavior = Behavior.Walk;
    private int facing = 2; // 0 up, 1 right, 2 down, 3 left
    private List<Frame> animation;
    private int animationIndex;
    private float animationTimer, walkTimer, sprintTimer;
    private int walkFrame, frame, frameBeforeAnimation;
    private bool loop, wagging, animationFlip;
    // Character.yJumpOffset / yJumpVelocity in pixels (the pounce's leap).
    private float jumpOffset, jumpVelocity, jumpTicks;

    internal void Setup(GameLocation location, Texture2D texture, bool cat, Vector2 standing, float roamRadius,
        bool inside = false, bool onBed = false)
    {
        map = location;
        indoors = inside;
        this.onBed = onBed;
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
        // kinematic, since it moves by its own steps. Asleep on the bed the farmer passes through.
        var rigidbody = gameObject.AddComponent<Rigidbody2D>();
        rigidbody.bodyType = RigidbodyType2D.Kinematic;
        rigidbody.useFullKinematicContacts = false;
        solid = gameObject.AddComponent<BoxCollider2D>();
        solid.size = Footprint;
        solid.enabled = !onBed;
        facing = 2;
        // Pet.warpToFarmHouse: indoors the pet arrives asleep (behavior 1). On the farm,
        // Pet.behaviorOnFarmerLocationEntry before 8 pm: asleep half the time.
        bool night = FarmDayClock.Instance != null && FarmDayClock.Instance.TimeOfDay >= 2000;
        SetBehavior(inside || night || Random.value < 0.5f ? Behavior.Sleep : Behavior.Walk);
        Draw();
    }

    /// <summary>
    /// Game1.warpCharacter puts Position on a tile; the pet's 96x32 box from Position + (16, 16)
    /// centres on the tile's right edge, 32 px below its top.
    /// </summary>
    internal static Vector3 StandingOnTile(GameLocation location, int x, int y) =>
        location.TileCenter(x, y) + new Vector3(0.5f, 0f, 0f);

    private static bool Chance(float perTick) => Random.value < 1f - Mathf.Pow(1f - perTick, Time.deltaTime * 60f);

    private void Update()
    {
        if (sheet == null) return;
        UpdateEmote();
        if (pantAgainAt > 0f && Time.time >= pantAgainAt) { pantAgainAt = -1f; Voice("dog_pant"); }
        bool night = FarmDayClock.Instance != null && FarmDayClock.Instance.TimeOfDay >= 2000;
        // Pet.RunState: from 8 pm a pet that is not playing an animation goes to sleep.
        if (night && behavior != Behavior.Sleep && animation == null) SetBehavior(Behavior.Sleep);

        bool playing = animation != null;
        if (playing) Animate();
        if (animation == null) wagging = false;

        switch (behavior)
        {
            case Behavior.Sleep:
                // Cat / Dog RunState for behavior 1: before 8 pm up now and then (0.1% a tick);
                // asleep, the "Zzz" emote (24) 0.2% a tick.
                if (!night && Chance(0.001f)) SetBehavior(Behavior.Walk);
                else if (Chance(0.002f)) ShowEmote(24);
                break;
            case Behavior.Walk:
                if (!playing) Walk(WalkSpeed);
                if (!playing && Chance(0.01f)) PickRestingBehavior();
                break;
            case Behavior.Sprint:
                sprintTimer -= Time.deltaTime;
                Walk(SprintSpeed, animate: false);
                if (sprintTimer <= 0f) SetBehavior(Behavior.Walk);
                break;
            case Behavior.Pounce:
                UpdateLeap();
                if (animation == null && jumpOffset == 0f) SetBehavior(Behavior.Walk);
                break;
            case Behavior.StandUp:
            case Behavior.Flop:
                // Dog 55 is getting up from lying down; all of these walk on once played.
                if (animation == null) SetBehavior(Behavior.Walk);
                break;
            case Behavior.SitDown:
                if (animation == null && frame != 18) frame = 18;
                else if (animation == null && frame == 18 && Chance(0.01f)) WhileSitting();
                break;
            case Behavior.LieDown:
                WhileLying();
                break;
        }
        // Pet.update: off the bed as soon as it is no longer asleep.
        if (onBed && behavior != Behavior.Sleep)
        {
            onBed = false;
            solid.enabled = true;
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
        // Dog: one more roll on the farm, so sprinting is less likely indoors.
        switch (Random.Range(0, indoors ? 7 : 8))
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

    /// <summary>Cat.RunState / Dog.RunState behavior 2, on frame 18 (1% a tick).</summary>
    private void WhileSitting()
    {
        int roll = Random.Range(0, isCat ? 6 : 4);
        if (roll <= 1) { facing = 2; SetBehavior(Behavior.StandUp); return; }
        if (isCat)
        {
            if (roll <= 3)
            {
                // Cat "lick": 19-23, then one to five more licks.
                var lick = new List<Frame> { new(19, 0.3f), new(20, 0.2f), new(21, 0.2f),
                    new(22, 0.2f, "Cowboy_Footstep"), new(23, 0.2f) };
                for (int i = Random.Range(1, 6); i > 0; i--)
                {
                    lick.Add(new Frame(21, 0.15f));
                    lick.Add(new Frame(22, 0.15f, "Cowboy_Footstep"));
                    lick.Add(new Frame(23, 0.15f));
                }
                lick.Add(new Frame(18, 0f));
                Play(false, lick.ToArray());
            }
            else
            {
                // Cat "blink": a short blink 45% of the time, and then 20% a meow with a shake.
                bool quick = Random.value < 0.45f;
                Play(false, new Frame(19, quick ? 0.2f : Random.Range(1f, 9f)), new Frame(18, 0f));
                if (quick && Random.value < 0.2f)
                {
                    Voice("cat");
                    Shake(0.2f);
                }
            }
        }
        else if (roll == 2) Pant(18, 19, Random.Range(7, 20));
        else // close eyes
            Play(false, new Frame(27, Random.value < 0.3f ? 0.5f : Random.Range(2f, 15f)), new Frame(18, 0f));
    }

    /// <summary>
    /// Dog.RunState behavior 50: wags while the farmer is within 2 tiles, otherwise on frame 23
    /// (1% a tick) gets up, barks, wags, sits on or pants.
    /// </summary>
    private void WhileLying()
    {
        if (FarmerWithin(2))
        {
            if (!wagging) Wag();
            return;
        }
        if (animation != null) return;
        if (frame != 23) { frame = 23; return; }
        if (!Chance(0.01f)) return;
        switch (Random.Range(0, 7))
        {
            case 0: SetBehavior(Behavior.Flop); break; // Dog 55: gets up.
            case 1:
                // Dog "bark": dog_bark and a shake, frame 26 for 500 ms.
                Voice("dog_bark");
                Shake(0.5f);
                Play(false, new Frame(26, 0.5f), new Frame(23, 0f));
                break;
            case 2: Wag(); break;
            case 3:
            case 4: Play(false, new Frame(23, Random.Range(2f, 6f)), new Frame(23, 0f)); break; // sit_animation
            default: Pant(24, 25, Random.Range(5, 15)); break;
        }
    }

    /// <summary>Dog "pant": the open mouth with dog_pant, then <paramref name="more"/> more pants.</summary>
    private void Pant(int open, int shut, int more)
    {
        var pant = new List<Frame> { new(open, 0.2f, "pant"), new(shut, 0.2f) };
        for (int i = 0; i < more; i++)
        {
            pant.Add(new Frame(open, 0.2f, "pant"));
            pant.Add(new Frame(shut, 0.2f));
        }
        Play(false, pant.ToArray());
    }

    /// <summary>Dog.wag: 31 and 23 (a thump on the ground), faster with the farmer close by.</summary>
    private void Wag()
    {
        float seconds = FarmerWithin(2) ? 0.12f : 0.2f;
        wagging = true;
        var wag = new List<Frame> { new(31, seconds), new(23, seconds, "terrain") };
        for (int i = Random.Range(2, 6); i > 0; i--)
        {
            wag.Add(new Frame(31, seconds));
            wag.Add(new Frame(23, seconds, "terrain"));
        }
        wag.Add(new Frame(23, 0.002f));
        Play(false, wag.ToArray());
    }

    /// <summary>Pet.withinPlayerThreshold: the local farmer within so many tiles on both axes.</summary>
    private bool FarmerWithin(int tiles)
    {
        CharacterMotor farmer = LocationManager.Instance != null ? LocationManager.Instance.LocalFarmer : null;
        if (farmer == null || LocationManager.Instance.CurrentLocation != map) return false;
        Vector2Int a = NpcPathfinder.WorldToTile(transform.position), b = NpcPathfinder.WorldToTile(farmer.StandingPosition);
        return Mathf.Abs(a.x - b.x) <= tiles && Mathf.Abs(a.y - b.y) <= tiles;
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
            {
                // Pet.OnNewBehavior 1: 28 and 29 a second each, flipped half the time.
                bool flip = Random.value < 0.5f;
                Play(true, new Frame(28, 1f, null, flip), new Frame(29, 1f, null, flip));
                break;
            }
            case Behavior.SitDown:
                Play(false, new Frame(16, 0.1f), new Frame(17, 0.1f), new Frame(18, 0.1f), new Frame(19, 0f));
                break;
            case Behavior.LieDown:
                Play(false, new Frame(20, 0.1f), new Frame(21, 0.1f), new Frame(22, 0.1f), new Frame(23, 0f));
                break;
            case Behavior.Sprint:
                facing = Random.value < 0.5f ? 3 : 1;
                sprintTimer = Random.Range(1f, 3.5f);
                Voice("dog_bark");
                Play(true, new Frame(32, 0.1f), new Frame(33, 0.1f), new Frame(34, 0.1f, "terrain"), new Frame(33, 0.1f));
                break;
            case Behavior.StandUp:
                Play(false, new Frame(17, 0.2f), new Frame(16, 0.2f), new Frame(0, 0.2f));
                break;
            case Behavior.Flop:
                if (isCat) Play(false, new Frame(24, 0.1f), new Frame(25, 0.1f), new Frame(26, 0.1f),
                    new Frame(27, Random.Range(8f, 30f), "thudStep"));
                else Play(false, new Frame(23, 0.1f), new Frame(22, 0.1f), new Frame(21, 0.1f), new Frame(20, 0f));
                break;
            case Behavior.Pounce:
                Play(false, new Frame(30, 0.3f), new Frame(31, 0.3f), new Frame(30, 0.3f), new Frame(31, 0.3f),
                    new Frame(30, 0.3f), new Frame(31, 0.5f), new Frame(24, 0.8f, "leap"), new Frame(4, 1f / 1000f));
                break;
        }
    }

    /// <summary>
    /// AnimatedSprite.setCurrentAnimation: the first frame shows at once (its frame action does not
    /// run); a frame of 0 seconds is Pet.hold (run as that frame starts), which keeps it.
    /// </summary>
    private void Play(bool repeat, params Frame[] sequence)
    {
        frameBeforeAnimation = frame;
        animation = new List<Frame>(sequence);
        animationIndex = 0;
        animationTimer = 0f;
        loop = repeat;
        frame = sequence[0].Index;
        animationFlip = sequence[0].Flip;
    }

    /// <summary>AnimatedSprite.animateOnce: a non-looping run that ends without a hold goes back to the old frame.</summary>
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
                    frame = frameBeforeAnimation;
                    animationFlip = false;
                    animation = null;
                    return;
                }
                animationIndex = 0;
            }
            Frame next = animation[animationIndex];
            frame = next.Index;
            animationFlip = next.Flip;
            if (next.Sound != null) FrameSound(next.Sound);
            if (next.Seconds <= 0f) { animation = null; animationFlip = false; return; }
        }
    }

    /// <summary>Cat and Dog are silent with Options.muteAnimalSounds.</summary>
    private static void Voice(string cue)
    {
        if (!GameOptions.Is(GameOptions.MuteAnimals)) GameAudio.Play(cue);
    }

    private void FrameSound(string sound)
    {
        switch (sound)
        {
            case "terrain":
                GameAudio.Play(map != null ? map.TerrainSoundAt(transform.position) : "thudStep");
                break;
            case "pant":
                if (FarmerWithin(5)) Voice("dog_pant");
                break;
            case "leap":
                // Character.jump: 8 px a tick up, 0.5 gravity, "dwop".
                jumpVelocity = 8f;
                jumpOffset = -1f;
                jumpTicks = 0f;
                GameAudio.Play("dwop");
                break;
            default:
                GameAudio.Play(sound);
                break;
        }
    }

    /// <summary>Character.update's jump and Cat.RunState 56: 4 px a tick sideways while in the air.</summary>
    private void UpdateLeap()
    {
        if (jumpOffset == 0f) return;
        jumpTicks += Time.deltaTime * 60f;
        while (jumpTicks >= 1f && jumpOffset != 0f)
        {
            jumpTicks -= 1f;
            jumpVelocity -= 0.5f;
            jumpOffset -= (int)jumpVelocity;
            if (jumpOffset >= 0f) { jumpOffset = 0f; jumpVelocity = 0f; }
        }
        if (facing is 1 or 3)
        {
            Vector2 next = (Vector2)transform.position + Directions[facing] * LeapSpeed * Time.deltaTime;
            if (Clear(next)) transform.position = next;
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
        emoteStarted = -10f;
        ShowEmote(20);
        if (isCat) Voice("cat");
        else
        {
            Voice("dog_pant");
            pantAgainAt = Time.time + 0.4f;
        }
    }

    private const float EmotePop = 0.02f, EmotePopIn = 4 * EmotePop, EmoteShown = 4 * 0.25f;
    private bool Emoting => Time.time - emoteStarted < EmotePopIn + EmoteShown + EmotePopIn;

    /// <summary>Character.doEmote: ignored while another emote is still showing.</summary>
    private void ShowEmote(int index)
    {
        if (Emoting) return;
        if (emote == null)
        {
            var go = new GameObject("Emote");
            go.transform.SetParent(transform, false);
            // Character.drawEmote: 64 px wide, its top 96 px (a dog 112) above Position, which is
            // 32 px above the standing point.
            go.transform.localPosition = new Vector3(0f, (isCat ? 64f : 80f) / Tile, 0f);
            emote = go.AddComponent<SpriteRenderer>();
        }
        emoteBase = index;
        emoteStarted = Time.time;
    }

    /// <summary>
    /// Character.updateEmote: the bubble pops in (cells 0-3, 20 ms each), the emote plays its four
    /// cells (250 ms each), then the bubble folds back (3-0, 20 ms each).
    /// </summary>
    private void UpdateEmote()
    {
        if (emote == null) return;
        float age = Time.time - emoteStarted;
        if (!Emoting) { emote.enabled = false; return; }
        Texture2D sheetOfEmotes = EmoteSheet();
        if (sheetOfEmotes == null) return;
        int cell = age < EmotePopIn ? Mathf.FloorToInt(age / EmotePop)
            : age < EmotePopIn + EmoteShown ? emoteBase + Mathf.Min(3, Mathf.FloorToInt((age - EmotePopIn) / 0.25f))
            : Mathf.Max(0, 3 - Mathf.FloorToInt((age - EmotePopIn - EmoteShown) / EmotePop));
        emote.sprite = AtlasSprites.Cell(sheetOfEmotes, cell, pivot: new Vector2(0.5f, 0f));
        emote.enabled = true;
        emote.sortingOrder = body.sortingOrder + 5;
    }

    private static Texture2D emotes;
    private static Texture2D EmoteSheet() => emotes != null ? emotes :
        emotes = Resources.Load<MilestoneSprites>("Cutscenes/MilestoneSprites")?.emotes;

    /// <summary>Character.shake: drawn up to a pixel off at random for a while.</summary>
    private void Shake(float seconds) => shakeUntil = Time.time + seconds;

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
                standing = StandingOnTile(house, tile.x, tile.y);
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
    /// standing point (the middle of the bounding box), raised by the jump; flipped facing left on
    /// frames 16 and up, or by the animation frame. Sorted at the standing point (112 px lower on
    /// the farmer's bed).
    /// </summary>
    private void Draw()
    {
        bool flip = frame >= 16 && facing == 3 || animation != null && animationFlip;
        if (!frames.TryGetValue((frame, flip), out Sprite sprite))
        {
            int columns = Mathf.Max(1, sheet.width / 32);
            sprite = AtlasSprites.FromTop(sheet, frame % columns * 32, frame / columns * 32, 32, 32,
                new Vector2(0.5f, 8f / 32f), 16f, false);
            frames[(frame, flip)] = sprite;
        }
        body.sprite = sprite;
        body.flipX = flip;
        Vector2 shake = Time.time < shakeUntil ? new Vector2(Random.Range(-1, 2), Random.Range(-1, 2)) / Tile : Vector2.zero;
        body.transform.localPosition = new Vector3(shake.x, (16f - jumpOffset) / Tile + shake.y, 0f);
        body.sortingOrder = WorldSortOrder.GetOrder(transform.position.y - (onBed ? 112f / Tile : 0f));
    }
}
