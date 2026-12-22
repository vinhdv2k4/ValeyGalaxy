using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// JunimoHut on the farm: the bag shown while its chest holds something other than gems and minerals,
/// the window lit on some evenings (wasLit), and the Junimos it sends out
/// (updateWhenFarmNotCurrentLocation / performTenMinuteAction).
/// </summary>
internal sealed class JunimoHutDecor : MonoBehaviour
{
    private const int MaxJunimos = 3;
    internal const int Radius = 8;
    private GameLocation map;
    private OnlineRanchHome hut;
    private SpriteRenderer bag, light;
    private WorldLightSource lamp;
    private readonly List<JunimoActor> junimos = new();
    /// <summary>junimoSendOutTimer in seconds: nothing is sent while it is at or below zero.</summary>
    private float sendOutTimer;
    private int lastTime = -1, lastDay = -1;
    private bool wasLit;

    internal OnlineRanchHome Hut => hut;
    internal GameLocation Map => map;
    /// <summary>JunimoHut.lastKnownCropLocation; Point.Zero means none.</summary>
    internal Vector2Int LastKnownCrop { get; private set; }

    /// <summary>JunimoHut.noHarvest, read from the latest snapshot (the chest menu button flips it).</summary>
    internal bool NoHarvest
    {
        get
        {
            foreach (OnlineRanchHome home in FarmRanchView.Homes)
                if (home.id == hut.id) return home.noHarvest;
            return hut.noHarvest;
        }
    }

    internal void Setup(GameLocation location, OnlineRanchHome home)
    {
        map = location;
        hut = home;
        Texture2D art = FarmRanchAssets.Art(FarmRanchAssets.Plan(home.kind, 1)?.name);
        int order = WorldSortOrder.GetOrder(FarmRanchView.FootprintOrigin(map, home.x, home.y, home.height).y);
        if (art == null) return;
        // JunimoHut.draw: bagRect (208, 51, 15, 13) and lightInteriorRect (195, 0, 18, 17).
        bag = FarmMillJunimoView.Piece(transform, "Bag", AtlasSprites.FromTop(art, 208, 51, 15, 13, Vector2.up),
            FarmMillJunimoView.World(map, home.x + 140f / 64f, home.y + home.height - 0.5f), order + 1);
        light = FarmMillJunimoView.Piece(transform, "Light", AtlasSprites.FromTop(art, 195, 0, 18, 17, Vector2.up),
            FarmMillJunimoView.World(map, home.x + 1f, home.y + home.height - 1f), order + 1);
        // updateLightState: LightSource(4, the middle of tile (1, 1), 0.5).
        lamp = WorldLightSource.Create(transform, "Lamp", 4, 0.5f, Color.black, Vector3.zero);
        lamp.transform.position = FarmMillJunimoView.World(map, home.x + 1.5f, home.y + 1.5f);
        Update();
    }

    private void Update()
    {
        var clock = FarmDayClock.Instance;
        if (clock == null) return;
        OnlineChest chest = FarmMillJunimoView.ChestOf(FarmMillJunimoView.LocalOnline?.Snapshot, hut.id);
        if (bag != null)
        {
            // JunimoHut.draw: the bag shows for any item that is not a gem or mineral.
            bool goods = false;
            foreach (OnlineStack stack in chest?.slots ?? Array.Empty<OnlineStack>())
                if (stack != null && stack.amount > 0 && !JunimoColors.IsGemOrMineral(stack.itemId)) goods = true;
            bag.enabled = goods;
        }
        if (clock.Day != lastDay)
        {
            // JunimoHut.dayUpdate: the Junimos are cleared and the window goes dark.
            lastDay = clock.Day;
            lastTime = clock.TimeOfDay;
            wasLit = false;
            foreach (JunimoActor gone in junimos) if (gone != null) Destroy(gone.gameObject);
            junimos.Clear();
        }
        bool winter = clock.CurrentSeason == "winter";
        if (clock.TimeOfDay != lastTime)
        {
            lastTime = clock.TimeOfDay;
            TenMinuteAction(lastTime, winter);
        }
        if (light != null) light.enabled = wasLit && !winter && lastTime >= 2000 && lastTime < 2400;
        if (lamp != null && lamp.enabled != wasLit) lamp.enabled = wasLit;

        junimos.RemoveAll(junimo => junimo == null);
        // updateWhenFarmNotCurrentLocation: one Junimo a second while crops are ready nearby.
        if (sendOutTimer <= 0f) return;
        sendOutTimer -= Time.deltaTime;
        if (sendOutTimer > 0f || junimos.Count >= MaxJunimos || winter || clock.IsRainingToday ||
            !AreThereMatureCropsWithinRadius()) return;
        var go = new GameObject("Junimo");
        go.transform.SetParent(transform, false);
        var harvester = go.AddComponent<JunimoActor>();
        junimos.Add(harvester);
        harvester.Setup(this, UnusedJunimoNumber(harvester), JunimoColors.GemColor(chest, out bool prismatic), prismatic);
        sendOutTimer = 1f;
        if (OnScreen(map.TileCenter(hut.x + 1, hut.y + 1))) GameAudio.Play("junimoMeep1");
    }

    /// <summary>JunimoHut.performTenMinuteAction.</summary>
    private void TenMinuteAction(int time, bool winter)
    {
        junimos.RemoveAll(junimo => junimo == null);
        for (int i = junimos.Count - 1; i >= 0; i--) junimos[i].PokeToHarvest();
        if (junimos.Count < MaxJunimos && time < 1900) sendOutTimer = 0.001f;
        if (time >= 2000 && time < 2400 && !winter && UnityEngine.Random.value < 0.2f) wasLit = true;
        else if (time == 2400 && !winter) wasLit = false;
    }

    /// <summary>JunimoHut.getUnusedJunimoNumber (the new Junimo is already in the list).</summary>
    private int UnusedJunimoNumber(JunimoActor added)
    {
        for (int number = 0; number < MaxJunimos; number++)
            if (!junimos.Exists(junimo => junimo != null && junimo != added && junimo.Number == number)) return number;
        return 2;
    }

    /// <summary>
    /// JunimoHut.areThereMatureCropsWithinRadius: x from X+1-8 to X+1+8, y from Y+1-8 to Y+1+8;
    /// the first ready crop found becomes lastKnownCropLocation.
    /// </summary>
    internal bool AreThereMatureCropsWithinRadius()
    {
        var ready = ReadyCrops(map);
        for (int x = hut.x + 1 - Radius; x < hut.x + 2 + Radius; x++)
        for (int y = hut.y - Radius + 1; y < hut.y + 2 + Radius; y++)
        {
            if (!ready.ContainsKey(new Vector2Int(x, y))) continue;
            LastKnownCrop = new Vector2Int(x, y);
            return true;
        }
        LastKnownCrop = Vector2Int.zero;
        return false;
    }

    /// <summary>Ready crops on the farm by map tile (HoeDirt.readyForHarvest).</summary>
    internal static Dictionary<Vector2Int, CropPlot> ReadyCrops(GameLocation map)
    {
        var ready = new Dictionary<Vector2Int, CropPlot>();
        foreach (CropPlot plot in map.GetComponentsInChildren<CropPlot>())
            if (plot != null && plot.IsReadyToHarvest) ready[NpcPathfinder.WorldToTile(plot.transform.position)] = plot;
        return ready;
    }

    /// <summary>Building.isTilePassable for the hut: only its door, (X+1, Y+1), is open.</summary>
    internal bool IsTilePassable(Vector2Int tile) =>
        !hut.Contains(tile.x, tile.y) || tile == new Vector2Int(hut.x + 1, hut.y + 1);

    /// <summary>Utility.isOnScreen, for the sounds.</summary>
    internal static bool OnScreen(Vector3 world)
    {
        Camera camera = Camera.main;
        if (camera == null) return false;
        Vector3 view = camera.WorldToViewportPoint(world);
        return view.x is > -0.1f and < 1.1f && view.y is > -0.1f and < 1.1f;
    }
}

/// <summary>
/// JunimoHarvester: comes out of the hut door, walks (PathFindController) to its first spot, harvests
/// a ready crop it stands on (2 s), looks for the next one with a 100-step search, wanders around the
/// hut when harvesting is off, and walks home after 19:00, fading out at the door.
/// Frames: down 0-7, right 16-23 (flipped for left), up 32-39 at 50 ms; harvest 0, 1, 2, then 44.
/// Standing idle it now and then plays 12-15 or 44-47 (200 ms), 28-31 (100 ms), or hops.
/// </summary>
internal sealed class JunimoActor : MonoBehaviour
{
    // JunimoHarvester.speed 3: pixels per frame at 60 fps on 64-pixel tiles.
    private const float Speed = 3f * 60f / 64f;
    private JunimoHutDecor home;
    private SpriteRenderer body;
    private Texture2D sheet;
    private Color color = Color.white;
    private bool prismatic, destroying;
    private float alpha = 1f, animTime, harvestTimer, shakeUntil, tickClock;
    private int frame;
    // AnimatedSprite.CurrentAnimation set by doAnimationEvent 6/7/8, cleared by 0 or by walking.
    private int[] idleFrames;
    private float idleInterval, idleStart;
    // Character.yJumpOffset / yJumpVelocity, in screen pixels (64 to a tile) per 60 Hz frame.
    private int jumpOffset;
    private float jumpVelocity;
    private readonly List<Vector2> path = new();
    private Action onArrive;
    private Vector3 lastStep;

    internal int Number { get; private set; }
    private Vector2Int Tile => NpcPathfinder.WorldToTile(transform.position);
    private bool HasController => path.Count > 0;

    internal void Setup(JunimoHutDecor hut, int number, Color? gemColor, bool isPrismatic)
    {
        home = hut;
        Number = number;
        prismatic = isPrismatic;
        color = gemColor ?? JunimoColors.Pick(hut.Hut, number);
        sheet = FarmRanchAssets.AnimalArt("Junimo");
        var sprite = new GameObject("Body");
        sprite.transform.SetParent(transform, false);
        body = sprite.AddComponent<SpriteRenderer>();
        // new JunimoHarvester((X+1, Y+1) * 64 + (0, 32)): at the hut's door.
        transform.position = hut.Map.TileCenter(hut.Hut.x + 1, hut.Hut.y + 1);
        OnlineRanchHome h = hut.Hut;
        Vector2Int first = number switch
        {
            0 => new Vector2Int(h.x + 1, h.y + h.height + 1),
            1 => new Vector2Int(h.x - 1, h.y),
            _ => new Vector2Int(h.x + h.width, h.y)
        };
        Vector2Int? open = JunimoPathfinder.FindOpenTile(this, first, 30);
        if (open == null || !PathTo(open.Value, 100, TryToHarvestHere))
        {
            PathfindToRandomSpotAroundHut();
            if (!HasController) destroying = true;
        }
        Draw();
    }

    internal bool Passable(Vector2Int tile, Dictionary<Vector2Int, bool> cache) =>
        JunimoPathfinder.IsPassable(home.Map, tile, cache);

    private bool PathTo(Vector2Int goal, int limit, Action arrive) =>
        Follow(JunimoPathfinder.FindPath(this, Tile, tile => tile == goal, goal, limit), arrive);

    private bool Follow(List<Vector2Int> tiles, Action arrive)
    {
        path.Clear();
        onArrive = null;
        if (tiles == null) return false;
        foreach (Vector2Int tile in tiles) path.Add(home.Map.TileCenter(tile.x, tile.y));
        if (path.Count == 0) arrive?.Invoke();
        else onArrive = arrive;
        return true;
    }

    /// <summary>JunimoHarvester.tryToHarvestHere.</summary>
    private void TryToHarvestHere()
    {
        if (IsHarvestable()) harvestTimer = 2000f;
        else PokeToHarvest();
    }

    private bool IsHarvestable() => JunimoHutDecor.ReadyCrops(home.Map).ContainsKey(Tile);

    /// <summary>JunimoHarvester.pokeToHarvest.</summary>
    internal void PokeToHarvest()
    {
        if (destroying) return;
        if (!home.IsTilePassable(Tile)) { destroying = true; return; }
        if (harvestTimer > 0f || UnityEngine.Random.value >= 0.7f) return;
        PathFindToNewCrop();
    }

    /// <summary>JunimoHarvester.pathFindToNewCrop_doWork.</summary>
    private void PathFindToNewCrop()
    {
        var clock = FarmDayClock.Instance;
        OnlineRanchHome hut = home.Hut;
        if (clock == null || clock.TimeOfDay > 1900)
        {
            if (!HasController) ReturnToJunimoHut();
            return;
        }
        if (UnityEngine.Random.value < 0.035f || home.NoHarvest)
        {
            PathfindToRandomSpotAroundHut();
            return;
        }
        // foundCropEndFunction, searched toward Point.Zero for at most 100 steps.
        var ready = JunimoHutDecor.ReadyCrops(home.Map);
        List<Vector2Int> tiles = JunimoPathfinder.FindPath(this, Tile, ready.ContainsKey, Vector2Int.zero, 100);
        Vector2Int end = tiles == null ? default : tiles.Count > 0 ? tiles[^1] : Tile;
        if (tiles == null || Mathf.Abs(end.x - (hut.x + 1)) > JunimoHutDecor.Radius ||
            Mathf.Abs(end.y - (hut.y + 1)) > JunimoHutDecor.Radius)
        {
            if (UnityEngine.Random.value < 0.5f && home.LastKnownCrop != Vector2Int.zero)
                PathTo(home.LastKnownCrop, 100, TryToHarvestHere);
            else if (UnityEngine.Random.value < 0.25f)
                ReturnToJunimoHut();
            else
                PathfindToRandomSpotAroundHut();
            return;
        }
        Follow(tiles, TryToHarvestHere);
    }

    /// <summary>JunimoHarvester.pathfindToRandomSpotAroundHut: a random tile within 8 of the door.</summary>
    private void PathfindToRandomSpotAroundHut()
    {
        OnlineRanchHome hut = home.Hut;
        var spot = new Vector2Int(hut.x + 1 + UnityEngine.Random.Range(-8, 9), hut.y + 1 + UnityEngine.Random.Range(-8, 9));
        PathTo(spot, 100, TryToHarvestHere);
    }

    /// <summary>JunimoHarvester.returnToJunimoHut: walk to the door and fade away there.</summary>
    private void ReturnToJunimoHut()
    {
        OnlineRanchHome hut = home.Hut;
        // Character.jump(): velocity 8 and "dwop", only when seen.
        if (JunimoHutDecor.OnScreen(transform.position))
        {
            Jump(8f);
            GameAudio.Play("dwop");
        }
        if (!PathTo(new Vector2Int(hut.x + 1, hut.y + 1), 10000, () => destroying = true)) destroying = true;
        if (JunimoHutDecor.OnScreen(transform.position)) GameAudio.Play("junimoMeep1");
    }

    private void Jump(float velocity)
    {
        jumpVelocity = velocity;
        jumpOffset = -1;
    }

    private void SetIdle(int[] frames, float intervalMs)
    {
        idleFrames = frames;
        idleInterval = intervalMs / 1000f;
        idleStart = Time.time;
    }

    /// <summary>
    /// One 60 Hz frame of JunimoHarvester.update: the jump (Character.update) and, for a Junimo standing
    /// with no path, a 0.2% chance of one of six idle behaviours.
    /// </summary>
    private void Tick()
    {
        if (jumpOffset != 0)
        {
            jumpVelocity += -0.5f;
            jumpOffset -= (int)jumpVelocity;
            if (jumpOffset >= 0) { jumpOffset = 0; jumpVelocity = 0f; }
        }
        if (destroying || harvestTimer > 0f || alpha <= 0f || HasController) return;
        if (UnityEngine.Random.value >= 0.002f) return;
        switch (UnityEngine.Random.Range(0, 6))
        {
            case 0: SetIdle(new[] { 12, 13, 14, 15 }, 200f); break;
            case 1: SetIdle(new[] { 44, 45, 46, 47 }, 200f); break;
            case 2: idleFrames = null; break;
            case 3:
                // jumpWithoutSound(), then yJumpVelocity /= 2.
                Jump(8f / 2f);
                idleFrames = null;
                break;
            case 4:
                if (!home.NoHarvest) PathFindToNewCrop();
                break;
            case 5: SetIdle(new[] { 28, 29, 30, 31 }, 100f); break;
        }
    }

    private void Update()
    {
        tickClock += Time.deltaTime;
        for (int i = 0; tickClock >= 1f / 60f && i < 10; i++)
        {
            tickClock -= 1f / 60f;
            Tick();
        }
        if (tickClock > 1f / 60f) tickClock = 0f;
        if (destroying)
        {
            // destroy: alphaChange -0.05 a frame, gone at zero.
            alpha -= 0.05f * Time.deltaTime * 60f;
            if (alpha <= 0f) { Destroy(gameObject); return; }
        }
        if (harvestTimer > 0f)
        {
            float before = harvestTimer;
            harvestTimer -= Time.deltaTime * 1000f;
            if (harvestTimer > 1800f) frame = 0;
            else if (harvestTimer > 1600f) frame = 1;
            else if (harvestTimer > 1000f) { frame = 2; shakeUntil = Time.time + 0.05f; }
            else if (before >= 1000f)
            {
                frame = 0;
                if (!home.NoHarvest && IsHarvestable()) Harvest();
            }
            else if (harvestTimer <= 0f) PokeToHarvest();
            lastStep = Vector3.zero;
            Draw();
            return;
        }
        if (HasController)
        {
            Vector3 target = path[0];
            Vector3 step = Vector3.MoveTowards(transform.position, target, Speed * Time.deltaTime) - transform.position;
            transform.position += step;
            lastStep = step;
            if ((transform.position - target).sqrMagnitude < 0.0001f)
            {
                path.RemoveAt(0);
                if (path.Count == 0)
                {
                    Action arrive = onArrive;
                    onArrive = null;
                    arrive?.Invoke();
                }
            }
        }
        else lastStep = Vector3.zero;
        Draw();
    }

    /// <summary>Crop.harvest with a Junimo: the server puts the crop in the hut's chest.</summary>
    private void Harvest()
    {
        idleFrames = null;
        frame = 44;
        OnlineGameState online = FarmMillJunimoView.LocalOnline;
        var ready = JunimoHutDecor.ReadyCrops(home.Map);
        if (online == null || !ready.TryGetValue(Tile, out CropPlot crop)) return;
        Sprite icon = crop.HarvestItem != null ? crop.HarvestItem.GetIcon() : null;
        int tileX = Mathf.FloorToInt(crop.transform.position.x);
        int tileY = Mathf.FloorToInt(-crop.transform.position.y);
        online.JunimoHarvest(home.Hut.id, error =>
        {
            if (error != null || this == null) return;
            if (!JunimoHutDecor.OnScreen(transform.position)) return;
            GameAudio.Play("harvest");
            StartCoroutine(PlayLater("coin", 0.26f));
            if (icon != null) StartCoroutine(Popup(icon));
        }, tileX, tileY);
    }

    private static System.Collections.IEnumerator PlayLater(string cue, float delay)
    {
        yield return new WaitForSeconds(delay);
        GameAudio.Play(cue);
    }

    /// <summary>The harvested item over the Junimo for a second, fading (0.02) and shrinking (0.01) each frame.</summary>
    private System.Collections.IEnumerator Popup(Sprite icon)
    {
        var go = new GameObject("Harvested");
        go.transform.SetParent(transform.parent, false);
        go.transform.position = transform.position + new Vector3(0f, 40f / 64f, 0f);
        // TemporaryAnimatedSprite motion (0.08, -0.25) pixels a frame: drifting right and up.
        var motion = new Vector3(0.08f, 0.25f, 0f) / 64f;
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = icon;
        renderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y) + 2;
        float fade = 1f, scale = 4f, elapsed = 0f;
        while (elapsed < 1f && fade > 0f && go != null)
        {
            elapsed += Time.deltaTime;
            fade -= 0.02f * Time.deltaTime * 60f;
            scale -= 0.01f * Time.deltaTime * 60f;
            go.transform.position += motion * (Time.deltaTime * 60f);
            renderer.color = new Color(1f, 1f, 1f, Mathf.Clamp01(fade));
            go.transform.localScale = Vector3.one * Mathf.Max(0.1f, scale / 4f);
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    private void Draw()
    {
        if (sheet == null || body == null) return;
        bool flip = body.flipX;
        if (harvestTimer <= 0f)
        {
            animTime += Time.deltaTime;
            if (lastStep.sqrMagnitude < 1e-10f)
            {
                if (idleFrames != null)
                    frame = idleFrames[(int)((Time.time - idleStart) / idleInterval) % idleFrames.Length];
                // With no animation the sprite keeps the frame it was on (AnimatedSprite.currentFrame).
            }
            else
            {
                idleFrames = null;
                int first;
                if (Mathf.Abs(lastStep.x) > Mathf.Abs(lastStep.y)) { first = 16; flip = lastStep.x < 0f; }
                else { first = lastStep.y > 0f ? 32 : 0; flip = false; }
                frame = first + (int)(animTime / 0.05f) % 8;
            }
        }
        // Scale 0.75: 16 source pixels make 0.75 of a tile.
        body.sprite = AtlasSprites.Cell(sheet, frame, 16, 16, new Vector2(0.5f, 0.25f), 16f / 0.75f);
        body.flipX = flip;
        Color tint = prismatic ? JunimoColors.Prismatic(Number) : color;
        tint.a = Mathf.Clamp01(alpha);
        body.color = tint;
        body.sortingOrder = WorldSortOrder.GetOrder(transform.position.y);
        // shake(50): a jitter of a pixel while the Junimo tugs at the crop.
        Vector3 offset = new(0f, -jumpOffset / 64f, 0f);
        if (Time.time < shakeUntil)
            offset += new Vector3(UnityEngine.Random.Range(-1, 2), UnityEngine.Random.Range(-1, 2), 0f) / 64f;
        body.transform.localPosition = offset;
    }
}

/// <summary>
/// PathFindController.findPath for a Junimo: four directions, priority steps + distance to the end
/// point, giving up after <c>limit</c> expanded nodes; a tile is blocked as Character collisions are on
/// the farm (map collision and Buildings layers, water, buildings, placed objects, trees, fences).
/// </summary>
internal static class JunimoPathfinder
{
    // PathFindController.Directions: up, right, down, left.
    private static readonly Vector2Int[] Directions = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };

    internal static List<Vector2Int> FindPath(JunimoActor junimo, Vector2Int start, Func<Vector2Int, bool> isAtEnd,
        Vector2Int endPoint, int limit)
    {
        var cache = new Dictionary<Vector2Int, bool>();
        var previous = new Dictionary<Vector2Int, Vector2Int>();
        var closed = new HashSet<Vector2Int>();
        var open = new SortedSet<(int Priority, int Sequence, Vector2Int Tile, int Steps)>(
            Comparer<(int Priority, int Sequence, Vector2Int Tile, int Steps)>.Create((a, b) =>
                a.Priority != b.Priority ? a.Priority.CompareTo(b.Priority) : a.Sequence.CompareTo(b.Sequence)));
        int sequence = 0, expanded = 0;
        open.Add((Distance(start, endPoint), sequence++, start, 0));
        while (open.Count > 0)
        {
            var node = open.Min;
            open.Remove(node);
            if (isAtEnd(node.Tile)) return Reconstruct(previous, start, node.Tile);
            closed.Add(node.Tile);
            foreach (Vector2Int direction in Directions)
            {
                Vector2Int next = node.Tile + direction;
                if (!closed.Add(next)) continue;
                if (!junimo.Passable(next, cache)) continue;
                previous[next] = node.Tile;
                open.Add((node.Steps + 1 + Distance(next, endPoint), sequence++, next, node.Steps + 1));
            }
            if (++expanded >= limit) return null;
        }
        return null;
    }

    /// <summary>Utility.recursiveFindOpenTileForCharacter: the nearest open tile, looking at most <c>limit</c> tiles.</summary>
    internal static Vector2Int? FindOpenTile(JunimoActor junimo, Vector2Int from, int limit)
    {
        var cache = new Dictionary<Vector2Int, bool>();
        var queue = new Queue<Vector2Int>();
        var seen = new HashSet<Vector2Int> { from };
        queue.Enqueue(from);
        for (int i = 0; i < limit && queue.Count > 0; i++)
        {
            Vector2Int tile = queue.Dequeue();
            if (junimo.Passable(tile, cache)) return tile;
            foreach (Vector2Int direction in Directions)
                if (seen.Add(tile + direction)) queue.Enqueue(tile + direction);
        }
        return null;
    }

    internal static bool IsPassable(GameLocation map, Vector2Int tile, Dictionary<Vector2Int, bool> cache)
    {
        if (cache.TryGetValue(tile, out bool passable)) return passable;
        cache[tile] = passable = Check(map, tile);
        return passable;
    }

    private static bool Check(GameLocation map, Vector2Int tile)
    {
        var cell = new Vector3Int(tile.x, -tile.y, 0);
        Tilemap Layer(string name) => map.transform.Find(name)?.GetComponent<Tilemap>();
        Tilemap back = Layer("Back");
        if (back == null || !back.HasTile(cell)) return false;
        // shouldCollideWithBuildingLayer: true for Junimos.
        if (Layer("Buildings")?.HasTile(cell) == true || Layer("MapCollision")?.HasTile(cell) == true) return false;
        if (map.WaterMask != null && map.WaterMask.Contains(tile.x, tile.y)) return false;
        // Building.isTilePassable: a Junimo Hut's door, (X+1, Y+1), is open.
        foreach (OnlineRanchHome home in FarmRanchView.Homes)
            if (home.kind == FarmMillJunimoView.JunimoHutKind && tile == new Vector2Int(home.x + 1, home.y + 1)) return true;
        Vector2 center = map.TileCenter(tile.x, tile.y);
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(center, new Vector2(62f / 64f, 62f / 64f), 0f))
        {
            if (hit == null || hit.isTrigger || !hit.gameObject.activeInHierarchy || !hit.transform.IsChildOf(map.transform))
                continue;
            // HoeDirt is passable (trellis crops too, for Junimos); farm animals are characters.
            if (hit.GetComponentInParent<CropPlot>() != null || hit.GetComponentInParent<FarmAnimalActor>() != null) continue;
            return false;
        }
        return true;
    }

    private static List<Vector2Int> Reconstruct(Dictionary<Vector2Int, Vector2Int> previous, Vector2Int start, Vector2Int end)
    {
        var tiles = new List<Vector2Int>();
        for (Vector2Int tile = end; tile != start; tile = previous[tile]) tiles.Add(tile);
        tiles.Reverse();
        return tiles;
    }

    private static int Distance(Vector2Int a, Vector2Int b) => Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y);
}

/// <summary>Junimo colours: JunimoHarvester.pickColor, JunimoHut.getGemColor, Utility.GetPrismaticColor.</summary>
internal static class JunimoColors
{
    // Category -2 (gems) and -12 (minerals): Data/ObjectInformation 60-86 and 538-578 (as Professions.cs).
    private static readonly HashSet<int> Gems = new() { 60, 62, 64, 66, 68, 70, 72, 74, 80, 82, 84, 86 };

    /// <summary>
    /// TailoringMenu.GetDyeColor by each gem's colour tag. Data/ObjectContextTags is not in this project
    /// (Game1 loads it, but no copy of the data exists anywhere in the repository): these are the 1.5 tags
    /// as far as they could be reconstructed; gems and minerals without one give no colour.
    /// </summary>
    private static readonly Dictionary<int, Color32> DyeColors = new()
    {
        [60] = new Color32(10, 143, 0, 255),    // Emerald: color_green
        [62] = new Color32(127, 255, 212, 255), // Aquamarine: color_aquamarine
        [64] = new Color32(220, 0, 0, 255),     // Ruby: color_red
        [66] = new Color32(115, 41, 181, 255),  // Amethyst: color_purple
        [68] = new Color32(255, 230, 0, 255),   // Topaz: color_yellow
        [70] = new Color32(130, 158, 93, 255),  // Jade: color_jade
        [72] = new Color32(255, 255, 255, 255), // Diamond: color_white
        [74] = new Color32(255, 255, 255, 255), // Prismatic Shard: White (and prismatic)
        [80] = new Color32(255, 255, 255, 255), // Quartz: color_white
        [84] = new Color32(180, 255, 255, 255), // Frozen Tear: color_light_cyan
    };

    // Utility.PRISMATIC_COLORS.
    private static readonly Color32[] PrismaticColors =
    {
        new(255, 0, 0, 255), new(255, 120, 0, 255), new(255, 217, 0, 255),
        new(0, 255, 0, 255), new(0, 255, 255, 255), new(238, 130, 238, 255)
    };

    private static int Index(string itemId)
    {
        string id = ItemQuality.BaseId(itemId ?? "");
        return id.StartsWith("object_", StringComparison.Ordinal) && int.TryParse(id.Substring(7), out int index) ? index : -1;
    }

    internal static bool IsGemOrMineral(string itemId)
    {
        int index = Index(itemId);
        return Gems.Contains(index) || index is >= 538 and <= 578;
    }

    /// <summary>JunimoHut.getGemColor: a random dye colour among the gems and minerals in the chest.</summary>
    internal static Color? GemColor(OnlineChest chest, out bool prismatic)
    {
        prismatic = false;
        var colors = new List<Color>();
        foreach (OnlineStack stack in chest?.slots ?? Array.Empty<OnlineStack>())
        {
            if (stack == null || stack.amount <= 0 || !IsGemOrMineral(stack.itemId)) continue;
            int index = Index(stack.itemId);
            if (index == 74) prismatic = true;
            if (DyeColors.TryGetValue(index, out Color32 color)) colors.Add(color);
        }
        return colors.Count > 0 ? colors[UnityEngine.Random.Range(0, colors.Count)] : null;
    }

    /// <summary>JunimoHarvester.pickColor, seeded by the hut's tile and the Junimo's number.</summary>
    internal static Color Pick(OnlineRanchHome hut, int number)
    {
        var random = new System.Random(hut.x + hut.y * 777 + number);
        if (random.NextDouble() < 0.25)
        {
            Color32 rare = random.Next(8) switch
            {
                0 => new Color32(255, 0, 0, 255),       // Red
                1 => new Color32(218, 165, 32, 255),    // Goldenrod
                2 => new Color32(255, 255, 0, 255),     // Yellow
                3 => new Color32(0, 255, 0, 255),       // Lime
                4 => new Color32(0, 255, 180, 255),
                5 => new Color32(0, 100, 255, 255),
                6 => new Color32(147, 112, 219, 255),   // MediumPurple
                _ => new Color32(250, 128, 114, 255)    // Salmon
            };
            return random.NextDouble() < 0.01 ? Color.white : (Color)rare;
        }
        return random.Next(8) switch
        {
            0 => new Color32(50, 205, 50, 255),     // LimeGreen
            1 => new Color32(255, 165, 0, 255),     // Orange
            2 => new Color32(144, 238, 144, 255),   // LightGreen
            3 => new Color32(210, 180, 140, 255),   // Tan
            4 => new Color32(173, 255, 47, 255),    // GreenYellow
            5 => new Color32(124, 252, 0, 255),     // LawnGreen
            6 => new Color32(152, 251, 152, 255),   // PaleGreen
            _ => new Color32(64, 224, 208, 255)     // Turquoise
        };
    }

    /// <summary>Utility.GetPrismaticColor(offset, speed): 1.5 s per colour at speed 1, blended into the next.</summary>
    internal static Color Prismatic(int offset, float speed = 1f)
    {
        float ms = Time.time * 1000f * speed;
        int first = ((int)(ms / 1500f) + offset) % PrismaticColors.Length;
        int second = (first + 1) % PrismaticColors.Length;
        return Color.Lerp(PrismaticColors[first], PrismaticColors[second], ms / 1500f % 1f);
    }
}
