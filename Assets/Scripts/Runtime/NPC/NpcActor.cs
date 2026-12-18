using System;
using System.Collections.Generic;
using DailyEvents;
using Newtonsoft.Json;
using NpcSchedules;
using UnityEngine;

/// <summary>
/// A villager living the day's schedule (NPC.cs). NpcWalker moves them tick by tick, on every map; this shows
/// them on the farmer's map, with their animations and their manners towards the farmer.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
public sealed partial class NpcActor : MonoBehaviour, INpcSurroundings
{
    private static readonly string[] Weekdays = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
    private static readonly List<NpcActor> Everyone = new();
    private const int DayTicks = 120 * NpcWalker.TicksPerStep;
    // A clock that jumps further than this was set (a save resumed, the next day): the day is run again.
    private const int LongestCatchUp = 20 * 60;
    // Dialogue.exitCurrentDialogue: faceTowardFarmerForPeriod(4000, 3), half of it for one who was walking.
    private const float FaceSeconds = 4f, FaceRadius = 3f;
    // Farmer.Update: an NPC in the way trembles after 400 ms of pushing and lets the farmer by after 1500.
    private const float PushShakeAfter = 0.4f, PushPassAfter = 1.5f;

    [SerializeField] private NpcDefinition definition;

    private Rigidbody2D body;
    private BoxCollider2D hitbox;
    private SpriteRenderer spriteRenderer;
    private Dictionary<string, string> lines;
    private NpcDayPlan plan;
    private NpcWalker walker;
    private OnlineGameState online;
    private float nextOnlineSearch, waitedForSave;
    private int loadedKey = -1, lastTalkDay = -1;
    private static int lastLoadFrame = -1;
    private long simulatedTicks;
    private bool scheduleDue, isTalking, hiddenForCutscene, walkedBeforeTalk;
    private int? facingOverride;
    private float faceTimer, pauseTimer, pushTimer, shakeTimer;
    private bool letsFarmerBy;

    public string DisplayName => definition?.name ?? name;
    public Sprite Portrait => PortraitFor(0);
    /// <summary>Villagers take gifts; counter keepers (Marlon, Gunther) do not.</summary>
    internal bool AcceptsGifts => definition != null && (definition.schedule != null || definition.name == "Wizard");

    public Sprite PortraitFor(int index) => NpcSprites.PortraitFrame(definition?.portrait, index);
    public bool IsVisible => spriteRenderer != null && spriteRenderer.enabled;
    internal string LocationName => walker == null || FarmDayClock.Instance == null
        ? null : NpcSchedule.ShownMap(walker.Map, FarmDayClock.Instance);

    public bool ContainsPointer(Vector2 point)
    {
        if (spriteRenderer == null) return false;
        Bounds bounds = spriteRenderer.bounds;
        bounds.Expand(new Vector3(0.4f, 0.4f, 0f));
        return bounds.Contains(new Vector3(point.x, point.y, bounds.center.z));
    }

    public void SetTalking(bool talking)
    {
        if (talking && !isTalking) walkedBeforeTalk = walker != null && walker.IsMoving;
        isTalking = talking;
        if (talking || Busy) return;
        faceTimer = pauseTimer = walkedBeforeTalk ? FaceSeconds / 2f : FaceSeconds;
    }

    internal void SetCutsceneHidden(bool hidden)
    {
        hiddenForCutscene = hidden;
        RefreshVisibility();
    }

    /// <summary>Turns the villager until the talk is over; one who is busy with something keeps at it.</summary>
    public void FaceTowards(Vector2 direction)
    {
        if (direction.sqrMagnitude < 0.001f || Busy) return;
        facingOverride = Mathf.Abs(direction.x) > Mathf.Abs(direction.y) ? direction.x > 0f ? 1 : 3 : direction.y > 0f ? 0 : 2;
        faceTimer = Mathf.Max(faceTimer, FaceSeconds);
    }

    /// <summary>NPC.checkAction: one who sleeps only mumbles (emote 24), to a present too.</summary>
    internal bool MumblesAsleep()
    {
        if (walker?.Behavior == null || !walker.Behavior.EndsWith("_sleep", StringComparison.Ordinal)) return false;
        NpcEmote.Play(transform, 24);
        shakeTimer = 0.25f;
        return true;
    }

    /// <summary>Asleep, or with the flute or the cards ("silent", isOnSilentTemporaryMessage): no talk.</summary>
    internal bool IgnoresFarmer() => MumblesAsleep() || NpcSchedule.AnimationOf(walker?.Behavior)?.Silent == true;

    /// <summary>Sprite.CurrentAnimation: an end-of-route animation is playing.</summary>
    private bool Busy => walker != null && !walker.IsMoving && NpcSchedule.AnimationOf(walker.Behavior ?? walker.Ending) != null;

    public void Configure(NpcDefinition npc)
    {
        definition = npc;
        name = npc.name;
        Initialize();
    }

    private void Awake() => Initialize();
    private void OnEnable() => Everyone.Add(this);
    private void OnDisable() => Everyone.Remove(this);

    private void Initialize()
    {
        body = GetComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.gravityScale = 0f;
        body.freezeRotation = true;
        // Character.GetBoundingBox: 48 x 32 px round the standing point.
        hitbox = GetComponent<BoxCollider2D>();
        hitbox.size = new Vector2(0.75f, 0.5f);
        hitbox.enabled = false;
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (definition == null) return;
        InitializeSprites();
        try
        {
            lines = definition.dialogue == null ? null :
                JsonConvert.DeserializeObject<Dictionary<string, string>>(definition.dialogue.text);
        }
        catch (JsonException error)
        {
            Debug.LogWarning($"[NPC] Invalid dialogue {DisplayName}: {error.Message}");
            lines = null;
        }
    }

    private void Update()
    {
        FarmDayClock clock = FarmDayClock.Instance;
        if (definition == null || clock == null) return;
        if (!LoadDay(clock) || walker == null) return;
        long target = (long)(clock.DayProgress * DayTicks);
        if (target < simulatedTicks || target > simulatedTicks + LongestCatchUp) StartDay(target);
        bool visible = IsVisible;
        UpdateManners(visible);
        for (; simulatedTicks < target; Step(visible)) simulatedTicks++;
        Place();
        RefreshVisibility();
        Draw();
    }

    private void Step(bool visible)
    {
        if (simulatedTicks % NpcWalker.TicksPerStep == 0)
        {
            scheduleDue = true;
            if (visible) SayAmbientLine();
        }
        if (isTalking || pauseTimer > 0f) return;
        if (scheduleDue)
        {
            walker.CheckSchedule(NpcWalker.TimeAt(simulatedTicks));
            scheduleDue = false;
        }
        walker.Tick(visible ? this : null);
        if (walker.IsMoving && !isTalking) facingOverride = null;
    }

    /// <summary>
    /// NPC.dayUpdate: the schedule is chosen in the morning, once the save is there to choose by. One villager a
    /// frame, for the paths of a new day take a moment to find.
    /// </summary>
    private bool LoadDay(FarmDayClock clock)
    {
        if (online == null && Time.unscaledTime >= nextOnlineSearch)
        {
            nextOnlineSearch = Time.unscaledTime + 1f;
            online = FindFirstObjectByType<OnlineGameState>();
        }
        int key = NpcSchedule.MorningKey(clock, online) * 2 + (IsBuilding(clock) ? 1 : 0);
        if (key == loadedKey) return true;
        if ((online == null || online.Snapshot == null || !online.FriendshipsLoaded) && waitedForSave < 5f)
        {
            waitedForSave += Time.unscaledDeltaTime;
            return false;
        }
        if (lastLoadFrame == Time.frameCount) return loadedKey >= 0;
        lastLoadFrame = Time.frameCount;
        loadedKey = key;
        walker = null;
        plan = NpcHome.IsInTown(definition.name, clock.Day) && !IsBuilding(clock) ? NpcSchedule.Plan(definition, clock, online) : null;
        facingOverride = null;
        faceTimer = pauseTimer = 0f;
        if (plan == null) RefreshVisibility();
        else StartDay((long)(clock.DayProgress * DayTicks));
        return true;
    }

    /// <summary>NPC.updateConstructionAnimation: Robin is out on the farm (RobinConstructionView), but not on festival days.</summary>
    private bool IsBuilding(FarmDayClock clock) => definition.name == "Robin" && NpcShop.RobinBusy(online != null ? online.Snapshot : null) &&
        !DailyEventAssets.Calendar.IsFestivalDay(clock.Date);

    /// <summary>The day from 6:00 to the clock, walked in one go.</summary>
    private void StartDay(long ticks)
    {
        walker = new NpcWalker(plan, NpcSchedule.World, behavior => NpcSchedule.AnimationOf(behavior)?.Outro.Length ?? 0,
            UnityEngine.Random.Range(0, int.MaxValue));
        walker.RunAhead(ticks);
        simulatedTicks = ticks;
        scheduleDue = false;
        walker.Emoted += emote => { if (IsVisible) NpcEmote.Play(transform, emote); };
        walker.DoorClosed += (map, tile) =>
        {
            GameLocation here = LocationManager.Instance?.CurrentLocation;
            if (here != null && here.LocationName == NpcSchedule.ShownMap(map, FarmDayClock.Instance))
                PlayAt("doorClose", NpcPathfinder.TileToWorld(new Vector2Int(tile.X, tile.Y)));
        };
        walker.Warped += SayEntryLine;
        Place();
        RefreshVisibility();
    }

    // ── The farmer's company ─────────────────────────────────────────────────────────────────

    private static CharacterMotor Farmer => LocationManager.Instance?.LocalFarmer;

    private void UpdateManners(bool visible)
    {
        shakeTimer = Mathf.Max(0f, shakeTimer - Time.deltaTime);
        if (isTalking) return;
        pauseTimer = Mathf.Max(0f, pauseTimer - Time.deltaTime);
        faceTimer = Mathf.Max(0f, faceTimer - Time.deltaTime);
        CharacterMotor farmer = Farmer;
        // updateFaceTowardsFarmer: the look follows the farmer, until the time is up or the farmer has gone.
        if (facingOverride.HasValue)
        {
            Vector2 offset = visible && farmer != null ? (Vector2)(farmer.StandingPosition - transform.position) : Vector2.positiveInfinity;
            if (faceTimer <= 0f || Mathf.Abs(offset.x) > FaceRadius + 0.5f || Mathf.Abs(offset.y) > FaceRadius + 0.5f)
                facingOverride = null;
            else facingOverride = Mathf.Abs(offset.x) > Mathf.Abs(offset.y) ? offset.x > 0f ? 1 : 3 : offset.y > 0f ? 0 : 2;
        }
        UpdatePushing(visible ? farmer : null);
    }

    private void UpdatePushing(CharacterMotor farmer)
    {
        bool pushing = false, touching = false;
        if (farmer != null)
        {
            Vector2 ahead = farmer.Movement.sqrMagnitude > 0.01f ? farmer.Facing * 0.1f : Vector2.zero;
            Vector2 offset = (Vector2)(farmer.StandingPosition - transform.position) + ahead;
            touching = Mathf.Abs(offset.x) < 0.75f && Mathf.Abs(offset.y) < 0.5f;
            pushing = touching && ahead != Vector2.zero && !farmer.Mounted;
        }
        pushTimer = pushing ? pushTimer + Time.deltaTime : 0f;
        if (pushTimer > PushShakeAfter && !letsFarmerBy) shakeTimer = Mathf.Max(shakeTimer, 0.05f);
        if (pushTimer >= PushPassAfter) letsFarmerBy = true;
        else if (!touching) letsFarmerBy = false;
    }

    bool INpcSurroundings.FarmerInTheWay(int left, int top, int width, int height)
    {
        CharacterMotor farmer = Farmer;
        if (farmer == null) return false;
        float x = farmer.StandingPosition.x * 64f - 24f, y = (1f - farmer.StandingPosition.y) * 64f - 16f;
        return x < left + width && x + 48f > left && y < top + height && y + 32f > top;
    }

    /// <summary>PathFindController.moveCharacter: of two who meet, the one first in the alphabet walks on.</summary>
    bool INpcSurroundings.MustWait()
    {
        foreach (NpcActor other in Everyone)
        {
            if (other == this || other.walker == null || !other.walker.IsMoving || other.walker.Map != walker.Map ||
                string.CompareOrdinal(other.DisplayName, DisplayName) >= 0) continue;
            if (Math.Abs(other.walker.X - walker.X) < 48 && Math.Abs(other.walker.Y - walker.Y) < 32) return true;
        }
        return false;
    }

    // ── On the map ───────────────────────────────────────────────────────────────────────────

    private void Place() =>
        transform.position = new Vector3((walker.X + 32) / 64f, 1f - (walker.Y + 32) / 64f, transform.position.z);

    private void RefreshVisibility()
    {
        GameLocation here = LocationManager.Instance?.CurrentLocation;
        bool visible = walker != null && !hiddenForCutscene && here != null &&
            string.Equals(here.LocationName, LocationName, StringComparison.OrdinalIgnoreCase);
        if (spriteRenderer != null)
        {
            // Back on screen: the sprite of this moment, not the one the farmer left behind.
            bool appears = visible && !spriteRenderer.enabled;
            spriteRenderer.enabled = visible;
            if (appears) Draw();
        }
        if (hitbox != null) hitbox.enabled = visible && !letsFarmerBy && !walker.IsCharging;
        ShowGameScreen(visible);
    }

    private static void PlayAt(string cue, Vector2 position)
    {
        CharacterMotor farmer = Farmer;
        float volume = farmer == null ? 1f : Mathf.Clamp01(1.2f - Vector2.Distance(farmer.StandingPosition, position) / 14f);
        if (volume > 0.05f) GameAudio.Play(cue, volume);
    }

    /// <summary>NPC.arriveAt: every other time a line for the map entered ("SeedShop_Entry").</summary>
    private void SayEntryLine(string map)
    {
        if (UnityEngine.Random.value >= 0.5f || lines == null || !lines.TryGetValue(map + "_Entry", out string text)) return;
        GameLocation here = LocationManager.Instance?.CurrentLocation;
        if (here == null || here.LocationName != map) return;
        string[] choices = text.Split('/');
        FestivalActorFx.TextAboveHead(transform, DisplayName, choices[UnityEngine.Random.Range(0, choices.Length)]);
    }

    /// <summary>NPC.performTenMinuteUpdate: one time in ten a line for the place ("Saloon_Ambient").</summary>
    private void SayAmbientLine()
    {
        if (UnityEngine.Random.value >= 0.1f || lines == null || !lines.TryGetValue(walker.Map + "_Ambient", out string text)) return;
        string[] choices = text.Split('/');
        FestivalActorFx.TextAboveHead(transform, DisplayName, choices[UnityEngine.Random.Range(0, choices.Length)]);
    }

    public List<NpcDialoguePage> Talk(int day)
    {
        if (lines == null || lines.Count == 0)
            return new List<NpcDialoguePage> { new NpcDialoguePage("...", 0) };
        string weekday = Weekdays[(Math.Max(1, day) - 1) % Weekdays.Length];
        string key = day == 1 && lastTalkDay < 0 && lines.ContainsKey("Introduction")
            ? "Introduction" : lastTalkDay == day ? weekday + "2" : weekday;
        if (!lines.TryGetValue(key, out string text) &&
            !lines.TryGetValue(weekday, out text) &&
            !lines.TryGetValue("Introduction", out text))
            return new List<NpcDialoguePage> { new NpcDialoguePage("...", 0) };

        lastTalkDay = day;
        string farmerName = StartupSession.Farmer?.name ?? "farmer";
        bool male = StartupSession.Farmer == null || StartupSession.Farmer.gender != 1;
        List<NpcDialoguePage> pages = NpcDialogue.Parse(text, farmerName, male);
        if (pages.Count == 0) pages.Add(new NpcDialoguePage("...", 0));
        return pages;
    }
}
