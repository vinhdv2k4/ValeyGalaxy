using System.Collections;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// A farm animal wandering inside its building or around it on the farm. The sheet holds four
/// walking frames per row: down, right, up, left.
/// </summary>
internal sealed class FarmAnimalActor : MonoBehaviour
{
    // Character.speed 2 px per tick at 60 ticks/s = 120 px/s = 1.875 tiles/s; frames every 175 ms
    // (AnimatedSprite.interval).
    private const float WalkSpeed = 1.875f, WalkFrameSeconds = 0.175f;
    // FarmAnimal.behaviors: a pig outside starts digging at 0.0002 a tick (one dig every 83 s on average).
    private const double DigChancePerTick = 0.0002;
    // FarmAnimal.updateWhenCurrentLocation: a grown animal makes its sound at 0.001 a tick; asleep it
    // shows the sleep emote (24) at 0.002 a tick.
    private const double SoundChancePerTick = 0.001, SleepEmoteChancePerTick = 0.002;
    private const int SleepEmote = 24;

    internal OnlineRanchAnimal Animal { get; private set; }
    internal RanchOfferView Species { get; private set; }
    internal Bounds Bounds => body != null ? body.bounds : new Bounds(transform.position, Vector3.one);
    internal bool IsMoving => walking;

    private GameLocation map;
    private Texture2D sheet;
    private int frameSize;
    private RectInt area;
    private bool outside;
    private SpriteRenderer body;
    private System.Random random;
    private Vector3 target;
    private int row;
    private float walkTime, idleUntil, eatUntil, eatStarted, nextGrassSearch, nextDig;
    private bool walking, grazed, requestPending, digging;
    private FarmGrass grassTarget;
    private static FarmGrass[] grassCache = System.Array.Empty<FarmGrass>();
    private static float grassCacheTime = -10f;

    internal void Setup(GameLocation location, OnlineRanchAnimal animal, RanchOfferView species, Texture2D art,
        int size, RectInt roamArea, int seed, bool grazing)
    {
        map = location;
        Animal = animal;
        Species = species;
        sheet = art;
        frameSize = size;
        area = roamArea;
        outside = grazing;
        random = new System.Random(seed);
        grazed = animal.grazed;
        nextGrassSearch = Time.time + 2f + (float)random.NextDouble() * 6f;
        nextDig = Time.time + NextDigDelay();
        body = gameObject.AddComponent<SpriteRenderer>();
        Vector2Int start = RandomTile(20) ?? new Vector2Int(area.x + area.width / 2, area.y + area.height / 2);
        transform.position = Standing(start);
        target = transform.position;
        row = 0;
        idleUntil = Time.time + (float)random.NextDouble() * 2f;
        ApplyFrame(0);
    }

    /// <summary>The server's latest copy of this animal (petted, produce, friendship), same look.</summary>
    internal void UpdateAnimal(OnlineRanchAnimal latest)
    {
        if (latest == null || latest.id != Animal.id) return;
        Animal = latest;
        grazed |= latest.grazed;
    }

    /// <summary>Seconds until the next dig at DigChancePerTick (a geometric wait in 60 Hz ticks).</summary>
    private float NextDigDelay() =>
        (float)(-System.Math.Log(1.0 - random.NextDouble()) / (DigChancePerTick * 60.0));

    private bool Chance(double perTick) =>
        random.NextDouble() < 1.0 - System.Math.Pow(1.0 - perTick, Time.deltaTime * 60f);

    private Vector3 Standing(Vector2Int tile) => map.TileCenter(tile.x, tile.y) + new Vector3(0f, -0.4f, 0f);

    private Vector2Int? RandomTile(int attempts)
    {
        for (int i = 0; i < attempts; i++)
        {
            var tile = new Vector2Int(area.x + random.Next(Mathf.Max(1, area.width)),
                area.y + random.Next(Mathf.Max(1, area.height)));
            if (Walkable(tile)) return tile;
        }
        return null;
    }

    private bool Walkable(Vector2Int tile)
    {
        var cell = new Vector3Int(tile.x, -tile.y, 0);
        Tilemap Layer(string name) => map.transform.Find(name)?.GetComponent<Tilemap>();
        Tilemap back = Layer("Back");
        if (back == null || !back.HasTile(cell)) return false;
        if (Layer("MapCollision")?.HasTile(cell) == true || Layer("Buildings")?.HasTile(cell) == true) return false;
        if (!outside) return true;
        if (FarmRanchView.ReservesCell(tile.x, tile.y)) return false;
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(map.TileCenter(tile.x, tile.y), new Vector2(0.8f, 0.8f), 0f))
            if (!hit.isTrigger && hit is not TilemapCollider2D && hit is not CompositeCollider2D &&
                hit.GetComponentInParent<CharacterMotor>() == null)
                return false;
        return true;
    }

    private bool OnScreen()
    {
        Camera camera = Camera.main;
        if (camera == null) return false;
        Vector3 point = camera.WorldToViewportPoint(transform.position);
        // Utility.isOnScreen(position, 192): the screen and three tiles around it.
        return point.x > -0.2f && point.x < 1.2f && point.y > -0.2f && point.y < 1.2f;
    }

    private void Update()
    {
        if (body == null) return;
        int time = FarmDayClock.Instance != null ? FarmDayClock.Instance.TimeOfDay : 600;
        // FarmAnimal.SleepIfNecessary: from 20:00 the animal lies still, facing down (coop frame 16, barn 12).
        if (time >= 2000)
        {
            walking = false;
            row = 2;
            ApplyAbsolute(frameSize >= 32 ? 12 : 16, false);
            if (Chance(SleepEmoteChancePerTick)) NpcEmote.Play(transform, SleepEmote, EmoteHeight);
            return;
        }
        if (Animal.age >= Species.mature && Chance(SoundChancePerTick) && OnScreen()) PlaySound();
        if (outside && UpdateFieldWork()) return;
        if (!walking)
        {
            if (Time.time < idleUntil) { ApplyFrame(0); return; }
            Vector2Int here = NpcPathfinder.WorldToTile(transform.position + Vector3.up * 0.4f);
            Vector2Int step = random.Next(4) switch { 0 => Vector2Int.up, 1 => Vector2Int.right, 2 => Vector2Int.down, _ => Vector2Int.left };
            int distance = 1 + random.Next(3);
            Vector2Int goal = here;
            for (int i = 0; i < distance; i++)
            {
                Vector2Int next = goal + step;
                if (!area.Contains(next) || !Walkable(next)) break;
                goal = next;
            }
            row = step == Vector2Int.down ? 2 : step == Vector2Int.right ? 1 : step == Vector2Int.up ? 0 : 3;
            if (goal == here) { idleUntil = Time.time + 0.5f + (float)random.NextDouble() * 2f; return; }
            target = Standing(goal);
            walking = true;
        }
        transform.position = Vector3.MoveTowards(transform.position, target, WalkSpeed * Time.deltaTime);
        walkTime += Time.deltaTime;
        ApplyFrame(Mathf.FloorToInt(walkTime / WalkFrameSeconds) % 4);
        if ((transform.position - target).sqrMagnitude < 0.0001f)
        {
            walking = false;
            idleUntil = Time.time + 1f + (float)random.NextDouble() * 4f;
        }
    }

    private static FarmGrass[] Grass()
    {
        if (Time.time - grassCacheTime > 3f)
        {
            grassCache = FindObjectsByType<FarmGrass>(FindObjectsSortMode.None);
            grassCacheTime = Time.time;
        }
        return grassCache;
    }

    /// <summary>Walks to a nearby grass tuft and eats it; grown pigs sometimes root up truffles.</summary>
    private bool UpdateFieldWork()
    {
        if (Time.time < eatUntil)
        {
            float elapsed = Time.time - eatStarted;
            if (digging)
            {
                // FarmAnimal.behaviors (truffle dig): frames 1/3 down, 5/7 right (flipped left), 9/11 up, 250 ms.
                int pair = row == 2 ? 9 : row == 0 ? 1 : 5;
                ApplyAbsolute(pair + (Mathf.FloorToInt(elapsed / 0.25f) % 2 == 0 ? 0 : 2), row == 3);
            }
            else
            {
                // FarmAnimal.updateWhenCurrentLocation: eating plays frames 16-19 (barn) or 24-27 (coop) at
                // 100 ms once, then the animal faces down (frame 0).
                int eatFrame = Mathf.FloorToInt(elapsed / 0.1f);
                row = 0;
                if (eatFrame < 4) ApplyAbsolute((frameSize >= 32 ? 16 : 24) + eatFrame, false);
                else ApplyFrame(0);
            }
            return true;
        }
        if (requestPending) { ApplyFrame(0); return true; }
        bool adult = Animal.age >= Species.mature;
        // FarmAnimal.behaviors: a grown pig digs while it still holds the truffle rolled overnight
        // (currentProduce); each find may end it (findTruffle: friendship / 1500 to go on).
        if (Species.harvest == "dig" && adult && !string.IsNullOrEmpty(Animal.produce) &&
            !walking && Time.time >= nextDig)
        {
            nextDig = Time.time + 1.5f + NextDigDelay();
            Vector2Int here = NpcPathfinder.WorldToTile(transform.position + Vector3.up * 0.4f);
            // findTruffle: the truffle comes up on the tile the pig faces.
            Vector2Int ahead = here + (row switch { 0 => new Vector2Int(0, -1), 1 => Vector2Int.right, 3 => Vector2Int.left, _ => new Vector2Int(0, 1) });
            requestPending = true;
            digging = true;
            eatStarted = Time.time;
            eatUntil = Time.time + 1.5f;
            StartCoroutine(DigSounds());
            FarmRanchView.RequestDig(this, ahead, ok =>
            {
                requestPending = false;
                // A refused tile: dig where the pig stands instead next time.
                if (!ok) nextDig = Mathf.Min(nextDig, Time.time + 5f);
            });
            return true;
        }
        if (grazed) return false;
        if (grassTarget == null && Time.time >= nextGrassSearch)
        {
            nextGrassSearch = Time.time + 4f + (float)random.NextDouble() * 4f;
            float best = 7f * 7f;
            foreach (FarmGrass grass in Grass())
            {
                if (grass == null || !grass.isActiveAndEnabled) continue;
                float distance = ((Vector2)(grass.transform.position - transform.position)).sqrMagnitude;
                if (distance < best) { best = distance; grassTarget = grass; }
            }
        }
        if (grassTarget == null) return false;
        if (!grassTarget.isActiveAndEnabled) { grassTarget = null; return false; }
        Vector3 goal = grassTarget.transform.position + new Vector3(0f, -0.4f, 0f);
        Vector3 delta = goal - transform.position;
        if (delta.sqrMagnitude > 0.04f)
        {
            row = Mathf.Abs(delta.x) > Mathf.Abs(delta.y) ? (delta.x > 0 ? 1 : 3) : (delta.y > 0 ? 2 : 0);
            transform.position = Vector3.MoveTowards(transform.position, goal, WalkSpeed * Time.deltaTime);
            walkTime += Time.deltaTime;
            ApplyFrame(Mathf.FloorToInt(walkTime / WalkFrameSeconds) % 4);
            return true;
        }
        Vector3 tuft = grassTarget.transform.position;
        var vegetationTile = new Vector2Int(Mathf.FloorToInt(tuft.x), Mathf.FloorToInt(-tuft.y));
        grassTarget = null;
        requestPending = true;
        digging = false;
        eatStarted = Time.time;
        eatUntil = Time.time + 2f;
        FarmRanchView.RequestGraze(this, vegetationTile, ok =>
        {
            requestPending = false;
            if (ok) grazed = true;
        });
        return true;
    }

    /// <summary>FarmAnimal.behaviors: "dirtyHit" at 450, 900 and 1350 ms of the dig.</summary>
    private IEnumerator DigSounds()
    {
        for (int i = 0; i < 3; i++)
        {
            yield return new WaitForSeconds(0.45f);
            GameAudio.Play("dirtyHit");
        }
    }

    // AnimatedSprite.AnimateDown/Right/Up use rows 0, 1 and 2; walking left is the right row drawn
    // flipped (FarmAnimal.draw flips when FacingDirection == 3). Row 3 holds the sleep/idle frames.
    private void ApplyFrame(int frame) => ApplyAbsolute((row == 3 ? 1 : row) * 4 + frame % 4, row == 3);

    private void ApplyAbsolute(int index, bool flip)
    {
        int columns = Mathf.Max(1, sheet.width / frameSize);
        body.sprite = AtlasSprites.FromTop(sheet, index % columns * frameSize, index / columns * frameSize, frameSize, frameSize,
            new Vector2(0.5f, 0f), 16f, false);
        body.flipX = flip;
        body.sortingOrder = WorldSortOrder.GetOrder(transform.position.y);
    }

    // FarmAnimal.draw: the emote is drawn 96 px (coop) or 64 px (barn) above Position: its middle is
    // 1.625 or 2.125 tiles above the sprite's bottom edge.
    private float EmoteHeight => frameSize >= 32 ? 2.125f : 1.625f;

    /// <summary>
    /// Petting or harvesting: FarmAnimal.pet's doEmote(20) heart, 32 when the Auto-Petter came first,
    /// 12 when the animal went hungry last night; the milk pail and shears show the heart.
    /// </summary>
    internal void ShowEmote(int emote = NpcEmote.Heart)
    {
        NpcEmote.Play(transform, emote, EmoteHeight);
        walking = false;
        idleUntil = Time.time + 1.5f;
    }

    internal void ShowHeart() => ShowEmote(NpcEmote.Heart);

    /// <summary>FarmAnimal.makeSound: the species' cue at pitch 1200 +- 200.</summary>
    internal void PlaySound() => PlaySpeciesSound(Species.id);

    internal static void PlaySpeciesSound(string species)
    {
        string cue = SoundOf(species);
        if (cue == null || GameOptions.Is(GameOptions.MuteAnimals)) return;
        GameAudio.PlayPitched(cue, 1200 + Random.Range(-200, 201));
    }

    /// <summary>Data\FarmAnimals sound: the Dinosaur makes none ("none"), the Ostrich has its own cue.</summary>
    private static string SoundOf(string species) => species switch
    {
        "dinosaur" => null,
        "ostrich" => "Ostrich",
        "duck" => "Duck",
        "rabbit" => "rabbit",
        "cow" => "cow",
        "goat" => "goat",
        "sheep" => "sheep",
        "pig" => "pig",
        _ => "cluck"
    };
}
