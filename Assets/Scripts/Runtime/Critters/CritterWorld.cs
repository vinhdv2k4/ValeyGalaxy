using System.Collections.Generic;
using DailyEvents;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace AmbientCritters
{
    /// <summary>
    /// The current location's critters (GameLocation.critters), seen only by this player as in the
    /// original: spawned when the farmer arrives outdoors (resetLocalState -> tryToAddCritters and the
    /// map's own additions) and every ten minutes at the screen edges (performTenMinuteUpdate ->
    /// tryToAddCritters(true)), updated at 60 ticks a second in global pixels (64 to a tile), and all
    /// removed when the map changes, a new day starts or a cutscene/festival begins.
    /// </summary>
    internal sealed class CritterWorld : MonoBehaviour
    {
        private const float TickMilliseconds = 1000f / 60f;
        internal const int CloudOrder = WorldSortOrder.LayerAlwaysFront - 500;
        private const int AboveFrontBase = WorldSortOrder.LayerFront + 2000;

        private static CritterWorld instance;
        private static Sprite whitePixel;

        internal readonly System.Random Random = new();
        private readonly List<Critter> critters = new();
        private readonly Dictionary<Vector2Int, bool> clearTiles = new();
        private readonly List<Collider2D> hits = new();
        private readonly List<Vector2> farmerTiles = new(), characterTiles = new();
        private readonly List<float> farmerX = new(), characterX = new();
        private readonly Dictionary<Vector2Int, FarmTree> trees = new();
        private readonly List<FarmTree> treeList = new();
        private readonly List<(FarmBush Bush, Rect Box)> bushes = new();
        private int grassCount;

        private LocationManager subscribedLocations;
        private FarmDayClock subscribedClock;
        private GameLocation location;
        private Tilemap back, buildings, collision;
        private Transform root;
        private Vector3 origin;
        private float accumulator, charactersAge = float.MaxValue, featuresAge = float.MaxValue;
        private int lastTime = -1, lastDay = -1;
        private GameLocation seenLocation;
        private Rect viewport, previousViewport;

        internal int MapWidth { get; private set; }
        internal int MapHeight { get; private set; }
        internal int Season => FarmDayClock.Instance != null ? FarmDayClock.Instance.SeasonIndex : 0;
        internal Texture2D Sheet { get; private set; }
        internal Sprite ShadowSprite { get; private set; }
        internal double TotalMilliseconds { get; private set; }
        internal Vector2 ViewportDelta => viewport.position - previousViewport.position;
        internal Vector2 LocalFarmerPixels { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;
            var host = new GameObject("Ambient Critters");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<CritterWorld>();
        }

        /// <summary>Object.cutWeed: 2% of cut weeds let a frog jump out (GameLocation.addJumperFrog).</summary>
        internal static void AddJumperFrog(Vector3 weedWorldPosition)
        {
            if (instance == null || instance.location == null || instance.Random.NextDouble() >= 0.02) return;
            Vector2 pixels = instance.ToPixels(weedWorldPosition);
            instance.Add(new Frog(instance, new Vector2(Mathf.Floor(pixels.x / 64f), Mathf.Floor(pixels.y / 64f))));
        }

        private void Awake()
        {
            root = transform;
        }

        private void OnDestroy()
        {
            if (subscribedLocations != null) subscribedLocations.LocationChanged -= OnLocationChanged;
            if (subscribedClock != null)
            {
                subscribedClock.TimeTick -= OnTimeTick;
                subscribedClock.DayStarted -= OnDayStarted;
            }
            if (instance == this) instance = null;
        }

        // ---------------------------------------------------------------- lifecycle

        private void Update()
        {
            LocationManager locations = LocationManager.Instance;
            if (locations != subscribedLocations)
            {
                if (subscribedLocations != null) subscribedLocations.LocationChanged -= OnLocationChanged;
                subscribedLocations = locations;
                if (locations != null) locations.LocationChanged += OnLocationChanged;
            }
            FarmDayClock clock = FarmDayClock.Instance;
            if (clock != subscribedClock)
            {
                if (subscribedClock != null)
                {
                    subscribedClock.TimeTick -= OnTimeTick;
                    subscribedClock.DayStarted -= OnDayStarted;
                }
                subscribedClock = clock;
                if (clock != null)
                {
                    clock.TimeTick += OnTimeTick;
                    clock.DayStarted += OnDayStarted;
                    lastTime = clock.TimeOfDay;
                    lastDay = clock.Day;
                }
            }

            GameLocation current = locations != null ? locations.CurrentLocation : null;
            bool warping = locations != null && locations.IsWarping;
            if (warping && location != null && current != location)
            {
                // Game1.warpFarmer: the old map's critters go with it.
                Clear();
                location = null;
            }
            if (!warping && current != seenLocation) OnLocationChanged();

            // Event.cs start: the critters are cleared and none are added while it runs.
            if (EventRunning())
            {
                if (critters.Count > 0) Clear();
                return;
            }
            if (location == null) return;

            accumulator = Mathf.Min(accumulator + Time.deltaTime * 1000f, TickMilliseconds * 6f);
            while (accumulator >= TickMilliseconds)
            {
                accumulator -= TickMilliseconds;
                Tick(TickMilliseconds);
            }
            for (int i = 0; i < critters.Count; i++) critters[i].Render(this);
        }

        private void OnLocationChanged()
        {
            LocationManager locations = subscribedLocations;
            GameLocation next = locations != null ? locations.CurrentLocation : null;
            if (next == seenLocation && (next == null || location != null)) return;
            seenLocation = next;
            Clear();
            location = null;
            if (next == null || !next.IsOutdoors && next.LocationName != "Sunroom" ||
                MineManager.IsMineFloor(next.LocationName)) return;
            if (!Bind(next)) return;
            if (!EventRunning()) ResetLocalState();
        }

        // GameLocation.DayUpdate clears every location's critters.
        private void OnDayStarted(int day)
        {
            if (day == lastDay) return;
            lastDay = day;
            Clear();
            if (location != null && !EventRunning()) ResetLocalState();
        }

        // GameLocation.performTenMinuteUpdate: tryToAddCritters(true) on the farmer's own location.
        private void OnTimeTick()
        {
            FarmDayClock clock = subscribedClock;
            if (clock == null) return;
            int time = clock.TimeOfDay;
            if (time == lastTime) return;
            lastTime = time;
            clearTiles.Clear();
            featuresAge = float.MaxValue;
            if (location == null || !location.IsOutdoors || EventRunning()) return;
            RefreshViewport();
            TryToAddCritters(true);
        }

        private bool Bind(GameLocation next)
        {
            Tilemap Layer(string name) => next.transform.Find(name)?.GetComponent<Tilemap>();
            back = Layer("Back");
            if (back == null) return false;
            buildings = Layer("Buildings");
            collision = Layer("MapCollision");
            BoundsInt bounds = back.cellBounds;
            MapWidth = Mathf.Max(1, bounds.xMax);
            MapHeight = Mathf.Max(1, -bounds.yMin + 1);
            origin = back.GetCellCenterWorld(Vector3Int.zero) + new Vector3(-0.5f, 0.5f, 0f);
            origin.z = 0f;
            location = next;
            NpcCatalog catalog = Resources.Load<NpcCatalog>("NpcCatalog");
            Sheet = catalog != null ? catalog.crittersAtlas : null;
            Texture2D shadow = catalog != null ? catalog.shadowTexture : null;
            ShadowSprite = shadow != null ? AtlasSprites.FromTop(shadow, 0, 0, shadow.width, shadow.height, new Vector2(0.5f, 0.5f)) : null;
            clearTiles.Clear();
            featuresAge = charactersAge = float.MaxValue;
            RefreshViewport();
            previousViewport = viewport;
            return true;
        }

        private void Clear()
        {
            foreach (Critter critter in critters)
                if (critter.View != null && critter.View.Root != null) Destroy(critter.View.Root);
            critters.Clear();
        }

        private void Tick(float ms)
        {
            TotalMilliseconds += ms;
            previousViewport = viewport;
            RefreshViewport();
            charactersAge += ms;
            featuresAge += ms;
            if (charactersAge >= 200f && critters.Count > 0) RefreshCharacters();
            for (int i = critters.Count - 1; i >= 0; i--)
            {
                Critter critter = critters[i];
                bool done;
                try { done = critter.Update(ms, this); }
                catch (System.Exception error)
                {
                    Debug.LogException(error);
                    done = true;
                }
                if (!done) continue;
                if (critter.View != null && critter.View.Root != null) Destroy(critter.View.Root);
                critters.RemoveAt(i);
            }
        }

        internal static bool EventRunning()
        {
            if (StartupSession.IsOpening || CommunityRewardScenes.IsPlaying ||
                FestivalSceneRunner.IsPlaying || WinterStarScene.IsPlaying) return true;
            if (DailyEventPlayer.Active != null && DailyEventPlayer.Active.AtFestival) return true;
            CharacterMotor farmer = LocationManager.Instance != null ? LocationManager.Instance.LocalFarmer : null;
            return farmer != null && farmer.TryGetComponent(out CutsceneDirector director) && director.Service != null &&
                   director.Service.IsBusy;
        }

        private void Add(Critter critter)
        {
            if (critter == null || location == null) return;
            critter.View = new CritterView(root, critter.Name);
            critters.Add(critter);
        }

        internal void AddEffect(Critter effect) => Add(effect);

        /// <summary>Farm.doSpawnCrow: this morning's crows, each only once.</summary>
        private void AddCrows()
        {
            while (FarmPestView.TakeCrow(out int x, out int y)) Add(new Crow(this, x, y));
        }

        /// <summary>The server's list came while the Farm was already in view.</summary>
        internal static void CrowsLanded()
        {
            if (instance != null && instance.Is("Farm") && !EventRunning()) instance.AddCrows();
        }

        /// <summary>
        /// Tree.shake, for a grown tree a squirrel climbed: 1% in spring and summer for butterflies
        /// (80% for each more) one or two tiles right of the trunk and about two tiles up.
        /// </summary>
        internal void ShakeTreeButterflies(Vector2Int treeTile)
        {
            if (Season > 1 || Random.NextDouble() >= 0.01) return;
            while (Random.NextDouble() < 0.8)
                Add(new Butterfly(this, new Vector2(treeTile.x + Random.Next(1, 3), treeTile.y - 2f + Random.Next(-1, 2))));
        }

        /// <summary>The same butterflies for a grown tree the farmer shook (FarmTree.ShakeTree).</summary>
        internal static void ShakeTreeButterfliesAt(Vector3 treePosition)
        {
            if (instance == null || instance.location == null || !instance.location.IsOutdoors) return;
            Vector2 tile = instance.TileOf(treePosition);
            instance.ShakeTreeButterflies(new Vector2Int((int)tile.x, (int)tile.y));
        }

        /// <summary>Tree.shake: the server drops the tree's seed by it if it has one today (CritterShakes.cs).</summary>
        internal void ShakeTreeSeed(FarmTree tree, Vector2Int treeTile)
        {
            var online = LocationManager.LocalFarmerComponent<OnlineGameState>();
            if (online == null || location == null || tree == null) return;
            // The tile the way vegetation is keyed on the server (FarmResourceSpawner.RegisterVegetation),
            // so a felled or regrowing tree is recognised.
            Vector3 at = tree.transform.position;
            online.CritterTreeShake(location.LocationName, Mathf.FloorToInt(at.x), Mathf.FloorToInt(-at.y), (int)tree.Type);
        }

        // ---------------------------------------------------------------- spawning (GameLocation)

        /// <summary>resetLocalState for an outdoor location: tryToAddCritters, then the map's own critters.</summary>
        private void ResetLocalState()
        {
            if (!location.IsOutdoors)
            {
                // GameLocation.resetLocalState, "SunRoom" (Caroline's sunroom): unless it rains, a butterfly
                // kept inside the room, and 50% for each more.
                if (subscribedClock != null && subscribedClock.IsRainingToday) return;
                do Add(new Butterfly(this, RandomTile()) { StayInbounds = true });
                while (Random.NextDouble() < 0.5);
                return;
            }
            TryToAddCritters(false);
            switch (location.LocationName)
            {
                case "Farm": AddCrows(); break;
                case "Beach": AddSeagulls(); break;
                case "Forest":
                case "Mountain": AddFrog(); break;
                case "BoatTunnel":
                    // BoatTunnel.resetLocalState: 10% each, a crab at (128, 640) and at (576, 672).
                    if (Random.NextDouble() < 0.1) Add(new CrabCritter(new Vector2(128f, 640f)));
                    if (Random.NextDouble() < 0.1) Add(new CrabCritter(new Vector2(576f, 672f)));
                    break;
            }
        }

        /// <summary>Game1.IsRainingHere: the valley's weather, the Desert's too.</summary>
        private bool IsRaining =>
            subscribedClock != null && subscribedClock.IsRainingToday;

        private int TimeOfDay => subscribedClock != null ? subscribedClock.TimeOfDay : 600;

        /// <summary>Game1.getStartingToGetDarkTime: 18:00 spring/summer, 17:00 fall, 16:00 winter.</summary>
        private int StartingToGetDarkTime => Season == 3 ? 1600 : Season == 2 ? 1700 : 1800;
        private bool IsStartingToGetDarkOut => TimeOfDay >= StartingToGetDarkTime;
        private bool IsDarkOut => TimeOfDay >= StartingToGetDarkTime + 200;
        private bool Is(string name) => location != null && location.LocationName == name;

        /// <summary>GameLocation.tryToAddCritters.</summary>
        private void TryToAddCritters(bool onlyIfOnScreen)
        {
            if (location == null || location.LocationName.StartsWith("Island")) return;
            double size = Mathf.Max(0.15f, Mathf.Min(0.5f, MapWidth * MapHeight / 15000f));
            double birdChance = size, butterflyChance = size, bunnyChance = size / 2.0, squirrelChance = size / 2.0;
            double woodpeckerChance = size / 8.0, cloudChance = size * 2.0;
            if (IsRaining) return;
            AddClouds(cloudChance / (onlyIfOnScreen ? 2.0 : 1.0), onlyIfOnScreen);
            if (Is("Beach") || critters.Count > (Season == 1 ? 20 : 10)) return;
            AddBirdies(birdChance, onlyIfOnScreen);
            AddButterflies(butterflyChance, onlyIfOnScreen);
            AddBunnies(bunnyChance, onlyIfOnScreen);
            AddSquirrels(squirrelChance, onlyIfOnScreen);
            AddWoodpecker(woodpeckerChance, onlyIfOnScreen);
            if (!IsDarkOut || Random.NextDouble() >= 0.01) return;
            AddOwl();
        }

        private Vector2 RandomTile() => new(Random.Next(MapWidth), Random.Next(MapHeight));

        /// <summary>GameLocation.addClouds: summer only, dry, before an hour ahead of dusk.</summary>
        private void AddClouds(double chance, bool onlyIfOnScreen)
        {
            if (Season != 1 || IsRaining || TimeOfDay >= StartingToGetDarkTime - 100) return;
            while (Random.NextDouble() < Mathf.Min(0.9f, (float)chance))
            {
                Vector2 tile = RandomTile();
                if (onlyIfOnScreen)
                    tile = Random.NextDouble() < 0.5 ? new Vector2(MapWidth, Random.Next(MapHeight))
                        : new Vector2(Random.Next(MapWidth), MapHeight);
                if (!onlyIfOnScreen && IsOnScreen(tile * 64f, 1280)) continue;
                var cloud = new Cloud(this, tile);
                Rect box = cloud.BoundingBox(0, 0);
                bool free = true;
                foreach (Critter critter in critters)
                    if (critter is Cloud && critter.BoundingBox(0, 0).Overlaps(box)) { free = false; break; }
                if (free) Add(cloud);
            }
        }

        /// <summary>GameLocation.addOwl: somewhere along the top edge, above the map.</summary>
        private void AddOwl() => Add(new Owl(new Vector2(Random.Next(64, MapWidth * 64 - 64), -128f)));

        /// <summary>GameLocation.addWoodpecker: three picks among the terrain features for a grown non-maple tree.</summary>
        private void AddWoodpecker(double chance, bool onlyIfOnScreen)
        {
            if (IsStartingToGetDarkOut || onlyIfOnScreen || Is("Town") || Is("Desert") || Random.NextDouble() >= chance) return;
            RefreshFeatures();
            int features = treeList.Count + grassCount;
            for (int i = 0; i < 3; i++)
            {
                int pick = Random.Next(features);
                if (features <= 0 || pick >= treeList.Count) continue;
                FarmTree tree = treeList[pick];
                // Tree.treeType 2 (leafyTree) never gets one; the enum keeps the original numbers.
                if (tree == null || (int)tree.Type == 2 || !(tree.IsMature || tree.IsStump)) continue;
                Add(new Woodpecker(this, tree, TileOf(tree.transform.position)));
                break;
            }
        }

        /// <summary>GameLocation.addSquirrels: beside a grown tree, 4-6 clear tiles to one side (not on the farm, in town or the desert).</summary>
        private void AddSquirrels(double chance, bool onlyIfOnScreen)
        {
            if (IsStartingToGetDarkOut || onlyIfOnScreen || Is("Farm") || Is("Town") || Is("Desert") ||
                Random.NextDouble() >= chance) return;
            RefreshFeatures();
            int features = treeList.Count + grassCount;
            for (int i = 0; i < 3; i++)
            {
                int pick = Random.Next(features);
                if (features <= 0 || pick >= treeList.Count) continue;
                FarmTree tree = treeList[pick];
                if (tree == null || !tree.IsMature) continue;
                Vector2 key = TileOf(tree.transform.position);
                int distance = Random.Next(4, 7);
                bool flip = Random.NextDouble() < 0.5;
                bool clear = true;
                for (int step = 0; step < distance; step++)
                {
                    key.x += flip ? 1f : -1f;
                    if (!IsClear((int)key.x, (int)key.y)) { clear = false; break; }
                }
                if (!clear) continue;
                Add(new Squirrel(this, key, flip));
                break;
            }
        }

        /// <summary>GameLocation.addBunnies: 5-11 tiles beside a bush (not on the farm or in the desert).</summary>
        private void AddBunnies(double chance, bool onlyIfOnScreen)
        {
            if (onlyIfOnScreen || Is("Farm") || Is("Desert") || Random.NextDouble() >= chance) return;
            RefreshFeatures();
            if (bushes.Count == 0) return;
            for (int i = 0; i < 3; i++)
            {
                var (bush, box) = bushes[Random.Next(bushes.Count)];
                if (bush == null) continue;
                Vector2 tile = new(box.x / 64f, box.y / 64f);
                int distance = Random.Next(5, 12);
                bool flip = Random.NextDouble() < 0.5;
                bool clear = true;
                for (int step = 0; step < distance; step++)
                {
                    tile.x += flip ? 1f : -1f;
                    var area = new Rect(tile.x * 64f, tile.y * 64f, 64f, 64f);
                    if (!box.Overlaps(area) && !IsClear((int)tile.x, (int)tile.y)) { clear = false; break; }
                }
                if (!clear) continue;
                Add(new Rabbit(this, tile, flip));
                break;
            }
        }

        /// <summary>
        /// GameLocation.addButterflies: spring and summer before 15:00, in clusters (40% for each more);
        /// on summer nights fireflies instead.
        /// </summary>
        private void AddButterflies(double chance, bool onlyIfOnScreen)
        {
            bool fireflies = Season == 1 && IsDarkOut;
            if (TimeOfDay >= 1500 && !fireflies || Season > 1) return;
            chance = System.Math.Min(0.8, chance * 1.5);
            while (Random.NextDouble() < chance)
            {
                Vector2 tile = RandomTile();
                if (onlyIfOnScreen && IsOnScreen(tile * 64f, 64)) continue;
                Add(fireflies ? new Firefly(this, tile) : new Butterfly(this, tile));
                while (Random.NextDouble() < 0.4)
                {
                    Vector2 near = tile + new Vector2(Random.Next(-2, 3), Random.Next(-2, 3));
                    Add(fireflies ? new Firefly(this, near) : new Butterfly(this, near));
                }
            }
        }

        /// <summary>
        /// GameLocation.addBirdies: before 15:00, not in summer, nor on the farm, railroad or desert; flocks
        /// of 1-3 where a 5x5 area is clear. Brown birds, blue in fall (the green/red Farm_Eternal birds
        /// need perfection, which this game does not track).
        /// </summary>
        private void AddBirdies(double chance, bool onlyIfOnScreen)
        {
            if (TimeOfDay >= 1500 || Is("Desert") || Is("Railroad") || Is("Farm") || Season == 1) return;
            while (Random.NextDouble() < chance)
            {
                int flock = Random.Next(1, 4);
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    Vector2 tile = RandomTile();
                    if (onlyIfOnScreen && IsOnScreen(tile * 64f, 64)) continue;
                    if (!IsAreaClear((int)tile.x - 2, (int)tile.y - 2, 5, 5)) continue;
                    int index = Season == 2 ? Birdie.BlueBird : Birdie.BrownBird;
                    var birds = new List<Critter>();
                    for (int i = 0; i < flock; i++) birds.Add(new Birdie(this, -100, -100, index));
                    AddCrittersStartingAtTile(tile, birds);
                    break;
                }
            }
        }

        /// <summary>GameLocation.addCrittersStartingAtTile: a random walk from the tile, placing one on each clear tile.</summary>
        private void AddCrittersStartingAtTile(Vector2 tile, List<Critter> toAdd)
        {
            var visited = new HashSet<Vector2>();
            for (int steps = 0; toAdd.Count > 0 && steps < 20; steps++)
            {
                if (visited.Contains(tile)) tile = Translate(tile, Random.Next(4));
                else
                {
                    if (IsClear((int)tile.x, (int)tile.y))
                    {
                        Critter last = toAdd[^1];
                        last.Position = tile * 64f;
                        last.StartingPosition = tile * 64f;
                        Add(last);
                        toAdd.RemoveAt(toAdd.Count - 1);
                    }
                    tile = Translate(tile, Random.Next(4));
                    visited.Add(tile);
                }
            }
        }

        private static Vector2 Translate(Vector2 tile, int direction) => direction switch
        {
            0 => new Vector2(tile.x, tile.y - 1f),
            1 => new Vector2(tile.x + 1f, tile.y),
            2 => new Vector2(tile.x, tile.y + 1f),
            3 => new Vector2(tile.x - 1f, tile.y),
            _ => tile
        };

        /// <summary>
        /// GameLocation.addFrog (Forest and Mountain on arrival): on rainy days outside winter, three tries
        /// for water with water above it, then up to 10 tiles to one side for the bank.
        /// </summary>
        private void AddFrog()
        {
            if (!IsRaining || Season == 3) return;
            for (int i = 0; i < 3; i++)
            {
                Vector2 tile = RandomTile();
                int x = (int)tile.x, y = (int)tile.y;
                if (!IsWater(x, y) || !IsWater(x, y - 1)) continue;
                bool forceFlip = Random.NextDouble() < 0.5;
                for (int step = 0; step < 10; step++)
                {
                    tile.x += forceFlip ? 1f : -1f;
                    if (IsOnMap((int)tile.x, (int)tile.y) && !IsWater((int)tile.x, (int)tile.y))
                    {
                        Add(new Frog(this, tile, true, forceFlip));
                        return;
                    }
                }
            }
        }

        /// <summary>
        /// Beach.resetLocalState: 0-5 gulls in a cluster round a random tile below row 12, standing on
        /// clear sand or swimming (half of those on water are skipped).
        /// </summary>
        private void AddSeagulls()
        {
            int number = Random.Next(6);
            var start = new Vector2(Random.Next(MapWidth), Random.Next(12, Mathf.Max(13, MapHeight)));
            foreach (Vector2 tile in Cluster(start, number))
            {
                int x = (int)tile.x, y = (int)tile.y;
                if (!IsOnMap(x, y)) continue;
                bool water = IsWater(x, y);
                if (!water && !IsClear(x, y)) continue;
                int state = 3;
                if (water)
                {
                    state = 2;
                    if (Random.NextDouble() < 0.5) continue;
                }
                Add(new Seagull(this, tile * 64f + new Vector2(32f, 32f), state));
            }
        }

        /// <summary>Utility.getPositionsInClusterAroundThisTile.</summary>
        private static List<Vector2> Cluster(Vector2 start, int number)
        {
            var queue = new Queue<Vector2>();
            var result = new List<Vector2>();
            queue.Enqueue(start);
            while (result.Count < number && queue.Count > 0)
            {
                Vector2 tile = queue.Dequeue();
                result.Add(tile);
                foreach (Vector2 next in new[]
                         {
                             new Vector2(tile.x + 1f, tile.y), new Vector2(tile.x - 1f, tile.y),
                             new Vector2(tile.x, tile.y + 1f), new Vector2(tile.x, tile.y - 1f)
                         })
                    if (!result.Contains(next)) queue.Enqueue(next);
            }
            return result;
        }

        // ---------------------------------------------------------------- the map, as the critters see it

        internal Vector3 ToWorld(Vector2 pixels) => origin + new Vector3(pixels.x / 64f, -pixels.y / 64f, 0f);

        internal Vector2 ToPixels(Vector3 world) => new((world.x - origin.x) * 64f, (origin.y - world.y) * 64f);

        private Vector2 TileOf(Vector3 world)
        {
            Vector2 pixels = ToPixels(world);
            return new Vector2(Mathf.Floor(pixels.x / 64f), Mathf.Floor(pixels.y / 64f));
        }

        /// <summary>The layer depth y / 10000 as a sorting order among the map's characters.</summary>
        internal int Order(float pixelY) => WorldSortOrder.GetOrder(origin.y - pixelY / 64f);

        /// <summary>drawAboveFrontLayer: over the Front layer, still in depth order among themselves.</summary>
        internal int AboveFrontOrder(float pixelY) => AboveFrontBase + Mathf.Clamp(Order(pixelY) - Order(0f), 0, 4000);

        internal bool IsOffMap(Vector2 pixels) =>
            pixels.x < -128f || pixels.y < -128f || pixels.x > MapWidth * 64f || pixels.y > MapHeight * 64f;

        internal bool IsOnMap(int x, int y) => x >= 0 && y >= 0 && x < MapWidth && y < MapHeight;

        internal float RandomFloat(float min, float max) => (float)(Random.NextDouble() * (max - min) + min);

        /// <summary>doesTileHaveProperty(x, y, "Water", "Back").</summary>
        internal bool IsWater(int x, int y) =>
            location != null && location.WaterMask != null && IsOnMap(x, y) && location.WaterMask.Contains(x, y);

        private bool HasBuildingTile(int x, int y)
        {
            var cell = new Vector3Int(x, -y, 0);
            return buildings != null && buildings.HasTile(cell) || collision != null && collision.HasTile(cell);
        }

        /// <summary>isTilePassable: a floor tile with nothing solid on it and no water.</summary>
        internal bool IsPassable(int x, int y) => IsClear(x, y);

        /// <summary>
        /// isTileLocationTotallyClearAndPlaceable: on the map, with floor, no Buildings/collision tile,
        /// no water and nothing solid standing on it (trees, bushes, rocks, objects, buildings).
        /// </summary>
        internal bool IsClear(int x, int y)
        {
            if (!IsOnMap(x, y) || back == null) return false;
            var tile = new Vector2Int(x, y);
            if (clearTiles.TryGetValue(tile, out bool clear)) return clear;
            clear = back.HasTile(new Vector3Int(x, -y, 0)) && !HasBuildingTile(x, y) && !IsWater(x, y) &&
                    !(LandSlots.IsFarmland(location.LocationName) && FarmRanchView.ReservesCell(x, y)) && !SolidAt(x, y);
            clearTiles[tile] = clear;
            return clear;
        }

        private bool SolidAt(int x, int y)
        {
            Vector3 center = ToWorld(new Vector2(x * 64f + 32f, y * 64f + 32f));
            hits.Clear();
            Physics2D.OverlapBox(center, new Vector2(0.8f, 0.8f), 0f, ContactFilter2D.noFilter, hits);
            foreach (Collider2D hit in hits)
            {
                if (hit == null || hit.isTrigger || !hit.enabled) continue;
                if (hit.GetComponentInParent<CharacterMotor>() != null || hit.GetComponentInParent<NpcActor>() != null ||
                    hit.GetComponentInParent<PetActor>() != null || hit.GetComponentInParent<FarmAnimalActor>() != null)
                    continue;
                return true;
            }
            return false;
        }

        private bool IsAreaClear(int left, int top, int width, int height)
        {
            for (int x = left; x < left + width; x++)
            for (int y = top; y < top + height; y++)
                if (!IsClear(x, y)) return false;
            return true;
        }

        /// <summary>isCollidingPosition for a critter's bounding box (in pixels): any tile under it not passable.</summary>
        internal bool IsColliding(Rect box)
        {
            int left = Mathf.FloorToInt(box.xMin / 64f), right = Mathf.FloorToInt((box.xMax - 1f) / 64f);
            int top = Mathf.FloorToInt(box.yMin / 64f), bottom = Mathf.FloorToInt((box.yMax - 1f) / 64f);
            for (int x = left; x <= right; x++)
            for (int y = top; y <= bottom; y++)
                if (!IsClear(x, y)) return true;
            return false;
        }

        /// <summary>Utility.isOnScreen: the pixel position within the view, widened by the distance.</summary>
        internal bool IsOnScreen(Vector2 pixels, int distance) =>
            pixels.x > viewport.xMin - distance && pixels.x < viewport.xMax + distance &&
            pixels.y > viewport.yMin - distance && pixels.y < viewport.yMax + distance;

        private void RefreshViewport()
        {
            Camera camera = Camera.main;
            if (camera == null || !camera.orthographic) return;
            float height = camera.orthographicSize * 2f, width = height * camera.aspect;
            Vector3 center = camera.transform.position;
            Vector2 topLeft = ToPixels(new Vector3(center.x - width / 2f, center.y + height / 2f, 0f));
            viewport = new Rect(topLeft.x, topLeft.y, width * 64f, height * 64f);
        }

        /// <summary>
        /// Utility.isThereAFarmerOrCharacterWithinDistance: a character (NPC, pet) within the distance
        /// in tiles, or a farmer within it on both axes. Gives that one's x in pixels.
        /// </summary>
        internal bool FarmerOrCharacterWithin(Vector2 tile, int tiles, out float x)
        {
            for (int i = 0; i < characterTiles.Count; i++)
                if (Vector2.Distance(characterTiles[i], tile) <= tiles) { x = characterX[i]; return true; }
            return FarmerWithin(tile, tiles, out x);
        }

        /// <summary>Utility.isThereAFarmerWithinDistance.</summary>
        internal bool FarmerWithin(Vector2 tile, int tiles, out float x)
        {
            for (int i = 0; i < farmerTiles.Count; i++)
                if (Mathf.Abs(tile.x - farmerTiles[i].x) <= tiles && Mathf.Abs(tile.y - farmerTiles[i].y) <= tiles)
                {
                    x = farmerX[i];
                    return true;
                }
            x = 0f;
            return false;
        }

        private void RefreshCharacters()
        {
            charactersAge = 0f;
            farmerTiles.Clear(); farmerX.Clear(); characterTiles.Clear(); characterX.Clear();
            CharacterMotor local = subscribedLocations != null ? subscribedLocations.LocalFarmer : null;
            if (local != null)
            {
                // Farmer.Position is 32 left of and 16 above the spot the farmer stands on.
                LocalFarmerPixels = ToPixels(local.StandingPosition) - new Vector2(32f, 16f);
                AddFarmer(local.StandingPosition);
            }
            foreach (RemotePlayerPuppet puppet in RemotePlayerPuppet.Live)
                if (OnThisMap(puppet.transform)) AddFarmer(puppet.StandingPosition);
            foreach (NpcActor npc in FindObjectsByType<NpcActor>(FindObjectsSortMode.None))
                if (npc.isActiveAndEnabled && OnThisMap(npc.transform)) AddCharacter(npc.transform.position);
            foreach (PetActor pet in FindObjectsByType<PetActor>(FindObjectsSortMode.None))
                if (pet.isActiveAndEnabled && OnThisMap(pet.transform)) AddCharacter(pet.transform.position);
        }

        private void AddFarmer(Vector3 feet)
        {
            Vector2 pixels = ToPixels(feet);
            farmerTiles.Add(new Vector2(Mathf.Floor(pixels.x / 64f), Mathf.Floor(pixels.y / 64f)));
            farmerX.Add(pixels.x - 32f);
        }

        private void AddCharacter(Vector3 feet)
        {
            Vector2 pixels = ToPixels(feet);
            characterTiles.Add(new Vector2(Mathf.Floor(pixels.x / 64f), Mathf.Floor(pixels.y / 64f)));
            characterX.Add(pixels.x - 32f);
        }

        /// <summary>Objects of another map (kept loaded but hidden, or a different scene branch) do not count.</summary>
        private bool OnThisMap(Transform target)
        {
            GameLocation owner = target.GetComponentInParent<GameLocation>();
            if (owner != null) return owner == location;
            Vector2 pixels = ToPixels(target.position);
            return !IsOffMap(pixels);
        }

        /// <summary>The location's trees (terrainFeatures), grass (counted for the picks) and bushes (largeTerrainFeatures).</summary>
        private void RefreshFeatures()
        {
            if (featuresAge < 1000f) return;
            featuresAge = 0f;
            trees.Clear(); treeList.Clear(); bushes.Clear();
            foreach (FarmTree tree in FindObjectsByType<FarmTree>(FindObjectsSortMode.None))
            {
                if (!tree.isActiveAndEnabled || !OnThisMap(tree.transform)) continue;
                Vector2 tile = TileOf(tree.transform.position);
                treeList.Add(tree);
                trees[new Vector2Int((int)tile.x, (int)tile.y)] = tree;
            }
            grassCount = 0;
            foreach (FarmGrass grass in FindObjectsByType<FarmGrass>(FindObjectsSortMode.None))
                if (grass.isActiveAndEnabled && OnThisMap(grass.transform)) grassCount++;
            foreach (FarmBush bush in FindObjectsByType<FarmBush>(FindObjectsSortMode.None))
            {
                if (!bush.isActiveAndEnabled || !OnThisMap(bush.transform)) continue;
                Vector2 tile = TileOf(bush.transform.position);
                // Bush.getBoundingBox: the bush's width in tiles (1, 2 or 3) by one tile.
                var box2D = bush.GetComponent<BoxCollider2D>();
                int width = box2D == null ? 1 : Mathf.Clamp(Mathf.RoundToInt(box2D.size.x + 0.2f), 1, 3);
                bushes.Add((bush, new Rect(tile.x * 64f, tile.y * 64f, width * 64f, 64f)));
            }
        }

        internal FarmTree TreeAt(Vector2Int tile)
        {
            RefreshFeatures();
            return trees.TryGetValue(tile, out FarmTree tree) && tree != null ? tree : null;
        }

        internal FarmBush BushTouching(Rect lane)
        {
            RefreshFeatures();
            foreach (var (bush, box) in bushes)
                if (bush != null && box.Overlaps(lane)) return bush;
            return null;
        }

        /// <summary>The splash of a frog or crab reaching water: animations row 28, two frames at 50 ms, and "dropItemInWater".</summary>
        internal void Splash(Vector2 pixels)
        {
            AddEffect(new CritterEffect(Animation(0, 28 * 64, 2), pixels + new Vector2(32f, 32f), 50f, 1, false, 0f, 0f, false));
            GameAudio.Play("dropItemInWater");
        }

        internal static Sprite[] Animation(int x, int y, int count) =>
            SheetAnimationEffect.Frames(new RectInt(x, y, 64, 64), count);

        /// <summary>Game1.staminaRect: one white pixel, drawn 4x4 for a firefly.</summary>
        internal static Sprite WhitePixel => whitePixel != null ? whitePixel
            : whitePixel = AtlasSprites.Get(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
    }
}
