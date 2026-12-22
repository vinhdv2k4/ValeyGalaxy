using System;
using System.Collections;
using System.Collections.Generic;
using AmbientCritters;
using UnityEngine;

/// <summary>TrainToday on the server: when the train is announced, its kind and nine numbers a car.</summary>
[Serializable]
public sealed class OnlineTrain
{
    public int time, type;
    public int[] cars;
}

/// <summary>
/// Railroad and Train: a message and the far whistle at the train's time wherever the farmer is outdoors, fifteen seconds
/// later the train itself, from the left to the right of the Railroad. It blocks the way, throws over who stands on the
/// rails, whistles, smokes, and loses some of its load (the server says what lies on the ground).
/// </summary>
internal sealed class TrainView : MonoBehaviour
{
    private const int CarNumbers = 9, CarWide = 512, Top = 2592;
    private const float TickMs = 1000f / 60f;

    private static readonly Color RodLight = new Color32(112, 98, 92, 255), RodDark = new Color32(53, 46, 43, 255);

    private int day = -1, count;
    private bool announced, running;
    private float comingMs, position, speed, wheel, smokeMs, ticks;
    private int[] cars, left;
    private OnlineTrain train;
    private AudioSource loop;
    private float loopVolume;

    private GameLocation shownOn;
    private Transform body;
    private readonly List<Transform> wheels = new();
    private Transform rod;
    private WorldSprite steam;
    private readonly List<(int Car, int X)> fallen = new();
    private float nextReport;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        var host = new GameObject("Train");
        DontDestroyOnLoad(host);
        host.AddComponent<TrainView>();
    }

    private void Update()
    {
        var clock = FarmDayClock.Instance;
        LocationManager locations = LocationManager.Instance;
        if (clock == null || locations == null) { Hide(); return; }
        if (clock.Day != day)
        {
            // Railroad.DayUpdate.
            day = clock.Day;
            announced = running = false;
            comingMs = 0f;
            train = null;
            Hide();
        }
        if (clock.IsChangingDay) return;
        if (!announced) Announce(clock, locations);
        if (!announced) return;

        GameLocation map = locations.CurrentLocation;
        bool here = map != null && map.LocationName == "Railroad" && !locations.IsWarping;
        for (ticks += Mathf.Min(Time.deltaTime, 0.25f) * 60f; ticks >= 1f; ticks--) Tick(map, here);
        Sound(here);
        if (here && running && !CritterWorld.EventRunning()) Draw(map);
        else Hide();
        Report(here);
    }

    private void Announce(FarmDayClock clock, LocationManager locations)
    {
        var snapshot = LocationManager.LocalFarmerComponent<OnlineGameState>()?.Snapshot;
        train = snapshot != null && snapshot.gameDay == day ? snapshot.train : null;
        if (train?.cars == null || train.cars.Length < CarNumbers || clock.TimeOfDay != train.time ||
            DailyEventAssets.Calendar != null && DailyEventAssets.Calendar.IsFestivalDay(clock.Date)) return;
        announced = true;
        comingMs = 15000f;
        // Railroad.PlayTrainApproach.
        GameLocation map = locations.CurrentLocation;
        if (map == null || !map.IsOutdoors || MineManager.IsMineFloor(map.LocationName)) return;
        HudToast.Show("Một đoàn tàu đang đi qua Thung lũng Stardew.");
        GameAudio.Play("distantTrain");
    }

    private void Tick(GameLocation map, bool here)
    {
        if (comingMs > 0f)
        {
            comingMs -= TickMs;
            if (comingMs <= 0f)
            {
                running = true;
                cars = train.cars;
                count = cars.Length / CarNumbers;
                left = new int[count];
                for (int i = 0; i < count; i++) left[i] = cars[i * CarNumbers + 6];
                // Passenger and prison trains are twice as fast.
                speed = train.type is 3 or 5 ? 0.4f : 0.2f;
                smokeMs = 400f;
                position = 0f;
                if (here) GameAudio.Play("trainWhistle");
            }
        }
        // The loop's volume, of 100: up while the train is near, down after it.
        if (running) loopVolume = Mathf.Min(100f, loopVolume + 0.5f);
        else if (comingMs > 0f && comingMs < 3500f) loopVolume = Mathf.Min(100f, loopVolume + 0.15f);
        else if (comingMs <= 0f) loopVolume = Mathf.Max(0f, loopVolume - 0.15f);
        if (!running) return;

        position += 16f * speed;
        wheel = (wheel + 16f * Mathf.PI / 256f) % (2f * Mathf.PI);
        bool seen = here && !CritterWorld.EventRunning();
        if (seen) Meet(map);
        if (here && UnityEngine.Random.value < 0.001f)
        {
            GameAudio.Play("trainWhistle");
            steam = WorldSprite.AddRow(map, 27, new Vector2(position - 250f, 2624f));
        }
        if (steam != null) steam.Position = new Vector2(position - 258f, 2592f);
        smokeMs -= 16f;
        if (smokeMs <= 0f)
        {
            smokeMs = speed * 2000f;
            if (here)
            {
                var smoke = WorldSprite.Add(map, SheetAnimation.Sheet, new RectInt(0, 25 * 64, 64, 128), new Vector2(position - 170f, 2496f));
                if (smoke != null) (smoke.Frames, smoke.Scale) = (8, 1f);
            }
        }
        if (seen) LoseLoad();
        if (position > count * CarWide + 4480f) running = false;
    }

    /// <summary>TrainCar.draw: a loaded car in the view of the map loses a piece one tick in fifty.</summary>
    private void LoseLoad()
    {
        for (int i = 0; i < count; i++)
        {
            float x = position - (i + 1) * CarWide;
            if (left[i] <= 0 || UnityEngine.Random.value >= 0.02f || x <= 320f || x >= shownWide - 256f) continue;
            left[i]--;
            fallen.Add((i, (int)x / 64 + 2));
        }
    }

    private float shownWide = 4480f;

    private void Report(bool here)
    {
        if (fallen.Count == 0 || Time.unscaledTime < nextReport) return;
        nextReport = Time.unscaledTime + 1f;
        if (here) LocationManager.LocalFarmerComponent<OnlineGameState>()?.TrainDrops(fallen);
        fallen.Clear();
    }

    /// <summary>Train.Update: 20 damage, not to be parried, and thrown clear of the rails.</summary>
    private void Meet(GameLocation map)
    {
        CharacterMotor farmer = LocationManager.Instance.LocalFarmer;
        if (farmer == null) return;
        Vector3 stands = farmer.StandingPosition - WorldSprite.Corner(map);
        Vector2 feet = new Vector2(stands.x, -stands.y) * 64f;
        if (feet.x + 24f <= position - count * CarWide || feet.x - 24f >= position + 4f || feet.y + 16f <= 2720f || feet.y - 16f >= 2848f) return;
        farmer.GetComponent<NetworkPlayerController>()?.TakeTrainHit(new Vector2(8f, (2784f - feet.y) / 4f));
    }

    private void Sound(bool here)
    {
        if (!here || loopVolume <= 0f)
        {
            // Railroad.cleanupBeforePlayerExit.
            if (!here) loopVolume = 0f;
            if (loop != null && loop.isPlaying) loop.Stop();
            return;
        }
        if (loop == null)
        {
            loop = gameObject.AddComponent<AudioSource>();
            loop.loop = true;
            loop.playOnAwake = false;
            loop.clip = GameAudio.Clip("trainLoop");
        }
        if (loop.clip == null) return;
        loop.volume = GameAudio.SoundVolume * loopVolume / 100f;
        if (!loop.isPlaying) loop.Play();
    }

    // ── Drawing ──────────────────────────────────────────────────────────────────────────────

    private void Hide()
    {
        if (body != null) Destroy(body.gameObject);
        body = rod = null;
        wheels.Clear();
        shownOn = null;
    }

    private void Draw(GameLocation map)
    {
        if (map != shownOn || body == null) Build(map);
        if (body == null) return;
        body.position = WorldSprite.Corner(map) + new Vector3(position / 64f, -Top / 64f, 0f);
        foreach (Transform turning in wheels) turning.localRotation = Quaternion.Euler(0f, 0f, -wheel * Mathf.Rad2Deg);
        rod.localPosition = new Vector3(24f * Mathf.Cos(wheel), -24f * Mathf.Sin(wheel), 0f) / 64f;
    }

    private void Build(GameLocation map)
    {
        Hide();
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return;
        shownOn = map;
        var back = map.transform.Find("Back");
        if (back != null && back.TryGetComponent(out UnityEngine.Tilemaps.Tilemap ground)) shownWide = ground.cellBounds.xMax * 64f;
        body = new GameObject("Train").transform;
        body.SetParent(map.transform, false);
        Material lit = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.litWorldMaterial;
        int order = WorldSortOrder.GetOrder(WorldSprite.Corner(map).y - (Top + 256f) / 64f);

        SpriteRenderer Piece(Transform parent, RectInt source, float x, float y, int above, bool centred = false)
        {
            var piece = new GameObject("Piece").AddComponent<SpriteRenderer>();
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = new Vector3(x, -y, 0f) / 64f;
            piece.sprite = AtlasSprites.FromTop(cursors, source, centred ? new Vector2(0.5f, 0.5f) : Vector2.up);
            piece.sortingOrder = order + above;
            if (lit != null) piece.sharedMaterial = lit;
            return piece;
        }

        for (int i = 0; i < count; i++)
        {
            int at = i * CarNumbers, kind = cars[at], decal = cars[at + 1], load = cars[at + 5], feature = cars[at + 8];
            float x = -(i + 1) * CarWide;
            Piece(body, new RectInt(192 + kind * 128, 512 - (cars[at + 7] != 0 ? 64 : 0), 128, 57), x, 0f, 0).color =
                new Color(cars[at + 2] / 255f, cars[at + 3] / 255f, cars[at + 4] / 255f);
            Piece(body, new RectInt(192 + kind * 128, 569, 128, 7), x, 228f, 0);
            if (kind == 1) Piece(body, new RectInt(448 + load * 128 % 256, 576 + load / 2 * 32, 128, 32), x, 0f, 2);
            if (kind == 0 && feature != -1) Piece(body, new RectInt(192, 608 + feature * 16, 16, 16), x + 64f, 20f, 2);
            if (decal != -1 && kind is 0 or 1)
                Piece(body, new RectInt(224 + decal * 32 % 224, 576 + decal * 32 / 224 * 32, 32, 32), x + 192f, 92f, 3);
            if (kind != 3) continue;
            foreach (float axle in new[] { 72f, 228f, 316f })
                wheels.Add(Piece(body, new RectInt(192, 576, 20, 20), x + axle, 208f, 2, centred: true).transform);
            // The rod between the first and the last wheel goes round with them.
            rod = new GameObject("Rod").transform;
            var hub = new GameObject("Hub").transform;
            hub.SetParent(body, false);
            hub.localPosition = new Vector3(x + 72f + 4f, -(208f + 4f), 0f) / 64f;
            rod.SetParent(hub, false);
            Bar(0f, RodLight);
            Bar(4f, RodDark);
            Piece(rod, new RectInt(192, 640, 24, 24), -8f, -8f, 6);
            Piece(rod, new RectInt(192, 640, 24, 24), 244f - 8f, -8f, 6);
        }

        void Bar(float y, Color color)
        {
            Texture2D white = Texture2D.whiteTexture;
            var bar = new GameObject("Bar").AddComponent<SpriteRenderer>();
            bar.transform.SetParent(rod, false);
            bar.transform.localPosition = new Vector3(0f, -y, 0f) / 64f;
            bar.transform.localScale = new Vector3(244f / 64f, 4f / 64f, 1f);
            bar.sprite = AtlasSprites.Get(white, new Rect(0f, 0f, white.width, white.height), Vector2.up, white.width, true);
            bar.color = color;
            bar.sortingOrder = order + 4;
            if (lit != null) bar.sharedMaterial = lit;
        }

        // Railroad.isCollidingPosition.
        var solid = body.gameObject.AddComponent<Rigidbody2D>();
        solid.bodyType = RigidbodyType2D.Kinematic;
        var box = body.gameObject.AddComponent<BoxCollider2D>();
        box.size = new Vector2(count * CarWide, 128f) / 64f;
        box.offset = new Vector2(-count * CarWide / 2f, -(2720f - Top + 64f)) / 64f;
    }
}

public sealed partial class OnlineGameState
{
    /// <summary>What the train lost while the farmer watched; the server puts it on the ground. Refusals are silent.</summary>
    internal void TrainDrops(List<(int Car, int X)> drops)
    {
        if (api == null || Snapshot == null) return;
        StartCoroutine(TrainDropsWithPresence(drops.ConvertAll(drop => new StartupApiClient.TrainDropBody { car = drop.Car, x = drop.X }).ToArray()));
    }

    private IEnumerator TrainDropsWithPresence(StartupApiClient.TrainDropBody[] drops)
    {
        yield return PushPresence();
        yield return api.TrainDrops(drops, (snapshot, error) =>
        {
            if (error == null) ApplyResult(snapshot, null);
        });
    }
}

public sealed partial class StartupApiClient
{
    [Serializable] internal sealed class TrainDropBody { public int car, x; }
    [Serializable] private sealed class TrainDropsBody { public string requestId; public TrainDropBody[] drops; }

    internal IEnumerator TrainDrops(TrainDropBody[] drops, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/train/drops", new TrainDropsBody { requestId = Guid.NewGuid().ToString(), drops = drops }, done);
}
