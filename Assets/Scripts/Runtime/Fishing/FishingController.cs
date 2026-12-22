using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Complete Fishing Controller.
/// Controls casting charge, bobber trajectory, waiting for bites, "!" alert,
/// BobberBar slider minigame, stamina bar, and catching celebration rewards.
/// Uses clean Prefabs for world visuals and pixel-perfect UI rendering.
/// </summary>
public sealed class FishingController : MonoBehaviour, IFishingHudSource
{
    public enum FishingState
    {
        Inactive,
        Charging,
        Casting,
        Waiting,
        Biting,
        Minigame,
        Celebration,
        Reeling,
        LandingCatch
    }

    [Header("Component References")]
    [SerializeField] private CharacterMotor motor;
    [SerializeField] private PlayerInventory inventory;
    [SerializeField] private PlayerAnimationController playerAnimation;
    [SerializeField] private Texture2D cursorsTexture;
    [SerializeField] private WaterDetector waterDetector;
    [SerializeField] private NetworkCharacterStats characterStats;
    private PlayerAppearance appearance;

    [Header("Prefab References")]
    [SerializeField] private GameObject bobberPrefab;
    [SerializeField] private GameObject splashPrefab;
    [SerializeField] private GameObject linePrefab;

    /// <summary>FishingRod.maxTimeToNibble: 800 ms to strike once the fish nibbles.</summary>
    private const float BiteReactionWindow = 0.8f;
    /// <summary>The "HIT" sprite lasts 1500 ms; the minigame opens when it ends.</summary>
    private const float HitSeconds = 1.5f;
    private readonly System.Random random = new();

    public FishingState State { get; private set; } = FishingState.Inactive;
    public bool IsFishing => State != FishingState.Inactive;
    internal bool IsShowingCatch => State is FishingState.LandingCatch or FishingState.Celebration;

    // Casting
    private float chargeTimer;
    private float castingPower;
    private Vector2 originalFacing;

    // Bobber & Line instances (from Prefabs)
    private GameObject bobberObj;
    private SpriteRenderer bobberRenderer;
    private Sprite bobberSprite;
    private FishingSplashEffect splashEffect;
    private LineRenderer fishingLine;
    private Vector3 bobberTargetPos;
    private float nextBobTime;
    private bool pendingAction;

    // Bite & Hook
    private float biteTimer;
    private float biteReactionTimer;
    private float biteAlertStartedAt = -1f, hitStartedAt = -1f;
    private StartupApiClient.FishAttemptResult hookedAttempt;
    private AudioSource reelLoop;
    private int reelLoopKind;

    // Minigame
    private BobberBarMinigame minigame;
    private FishData targetFish;
    private string fishAttemptId;
    private int caughtFishSize;
    private bool wasPerfectCatch;
    private bool caughtLegendary;

    // Water, gear and treasure
    private int clearWaterDistance;
    /// <summary>The bobber's map tile and whether it fell in the bubbles, for the server's getFish.</summary>
    private Vector2Int bobberTile;
    private bool castInSplash;
    private int caughtAmount = 1;
    /// <summary>The Fish Pond the bobber landed in (FishPondView), or null in open water.</summary>
    private OnlineRanchHome castPond;
    private bool treasureCaught;
    private OnlineFishingTreasure pendingTreasure; // opened during the celebration, shown after it

    // Celebration
    private ItemData caughtItem;
    private float celebrationStartedAt;
    private bool wasNewRecord;
    private bool catchSaving;
    private string catchSaveMessage;
    // FishingRod.recastTimerMs: 200 ms of holding the use button after taking the fish casts again.
    private const float RecastSeconds = 0.2f;
    private float recastTimer;

    private FishingHud hud;

    private void Awake()
    {
        if (motor == null) motor = GetComponent<CharacterMotor>();
        if (inventory == null) inventory = GetComponent<PlayerInventory>();
        if (playerAnimation == null) playerAnimation = GetComponent<PlayerAnimationController>();
        if (characterStats == null) characterStats = GetComponent<NetworkCharacterStats>();
        appearance = GetComponent<PlayerAppearance>();

        if (waterDetector == null)
            waterDetector = (TryGetComponent<WaterDetector>(out var found) ? found : gameObject.AddComponent<WaterDetector>());

        ResolvePrefabs();
        InitializeInstances();
        hud = new FishingHud(this, cursorsTexture);
        FishDatabase.Initialize();
    }

    public void Configure(Texture2D cursors, Texture2D animations = null)
    {
        if (cursors != null) cursorsTexture = cursors;
        ResolvePrefabs();
        InitializeInstances();
        hud?.SetCursors(cursorsTexture);
    }

    private void ResolvePrefabs()
    {
        if (cursorsTexture == null) cursorsTexture = StardewUiAtlas.Cursors;
#if UNITY_EDITOR
        if (bobberPrefab == null)
            bobberPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Fishing/FishingBobber.prefab");
        if (splashPrefab == null)
            splashPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Fishing/FishingSplash.prefab");
        if (linePrefab == null)
            linePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Fishing/FishingLine.prefab");
#endif
    }

    private void InitializeInstances()
    {
        // 1. Bobber
        if (bobberObj == null && bobberPrefab != null)
        {
            bobberObj = Instantiate(bobberPrefab);
            bobberObj.name = "FishingBobber";
            bobberRenderer = bobberObj.GetComponent<SpriteRenderer>();
            bobberSprite = bobberRenderer != null ? bobberRenderer.sprite : null;
            bobberObj.SetActive(false);
        }

        // 2. Splash (delicate, properly sized)
        if (splashEffect == null && splashPrefab != null)
        {
            var spGo = Instantiate(splashPrefab);
            spGo.name = "FishingSplash";
            splashEffect = spGo.GetComponent<FishingSplashEffect>();
            spGo.SetActive(false);
        }

        // 3. Line
        if (fishingLine == null && linePrefab != null)
        {
            var lineGo = Instantiate(linePrefab);
            lineGo.name = "FishingLine";
            fishingLine = lineGo.GetComponent<LineRenderer>();
            fishingLine.enabled = false;
        }
    }

    public void NotifyActionPressed() => pendingAction = true;

    public void StartCharging(Vector2? pointer, Vector2 facingBeforeCast)
    {
        if (State != FishingState.Inactive) return;
        // Submarine.canFishHere: only once the submarine is at the bottom with its curtains open.
        if (LocationManager.Instance?.CurrentLocation?.LocationName == "Submarine" && !SubmarineView.CanFish)
        {
            NpcConversation.ShowNotice("Hãy lặn xuống đáy biển trước khi câu cá.");
            return;
        }
        // FishingRod.beginUsing: no cast at 1 energy or less.
        if (characterStats != null && characterStats.ExactStamina <= 1f)
        {
            NpcConversation.ShowNotice("Bạn quá mệt để câu cá.");
            return;
        }

        State = FishingState.Charging;
        originalFacing = facingBeforeCast;
        chargeTimer = 0f;
        castingPower = 0f;
        if (motor != null) motor.IsMovementEnabled = false;
        playerAnimation?.HoldFishing(FishingPose.Charging);
    }

    private void Update()
    {
        if (recastTimer > 0f) UpdateRecast();
        switch (State)
        {
            case FishingState.Charging:
                UpdateCharging();
                break;
            case FishingState.Waiting:
                UpdateWaiting();
                break;
            case FishingState.Biting:
                UpdateBiting();
                break;
            case FishingState.Minigame:
                UpdateMinigame();
                break;
            case FishingState.Celebration:
                UpdateCelebration();
                break;
        }
    }

    // Cast power sweeps 0 -> 1 in one second and back, with a rising SinWave tone.
    private void UpdateCharging()
    {
        chargeTimer += Time.deltaTime;
        castingPower = Mathf.PingPong(chargeTimer, 1f);
        UpdateChargeTone(true);
        // FishingRod.tickUpdate: past half power the farmer shakes.
        if (playerAnimation != null) playerAnimation.JitterStrength = Mathf.Max(0f, castingPower - 0.5f);

        bool buttonHeld = Mouse.current != null &&
                (Mouse.current.leftButton.isPressed || Mouse.current.rightButton.isPressed)
            || GameKeys.Held(GameKey.UseTool)
            || Gamepad.current != null && Gamepad.current.buttonWest.isPressed;

        if (!buttonHeld)
        {
            StartCoroutine(ExecuteCast(castingPower));
        }
    }

    private AudioSource chargeTone;

    private void UpdateChargeTone(bool charging)
    {
        if (!charging)
        {
            if (chargeTone != null && chargeTone.isPlaying) chargeTone.Stop();
            return;
        }
        if (chargeTone == null)
        {
            AudioClip clip = GameAudio.Clip("SinWave");
            if (clip == null) return;
            chargeTone = gameObject.AddComponent<AudioSource>();
            chargeTone.clip = clip;
            chargeTone.loop = true;
            chargeTone.playOnAwake = false;
            chargeTone.spatialBlend = 0f;
        }
        chargeTone.volume = GameAudio.SoundVolume * 0.5f;
        // Pitch rises up to 2400 cents (two octaves) at full power.
        chargeTone.pitch = Mathf.Min(3f, Mathf.Pow(2f, 2400f * castingPower / 1200f));
        if (!chargeTone.isPlaying) chargeTone.Play();
    }

    private IEnumerator ExecuteCast(float power)
    {
        State = FishingState.Casting;
        UpdateChargeTone(false);
        // FishingRod.doStartCasting: "button1", then the 350 ms castingChosenCountdown before the throw.
        GameAudio.Play("button1");
        hud.ShowCastPower(power);
        if (power > 0.99f) StartCoroutine(PlayCritAfterDelay());
        float chosenPower = power;
        castingPower = 0f;

        yield return new WaitForSeconds(0.35f);
        GameAudio.Play("cast");
        float swing = playerAnimation == null ? 0f : playerAnimation.Play(FarmerAnimationAction.Fishing);

        Vector2 facing = motor != null ? motor.Facing : Vector2.down;
        int fishingLevel = characterStats?.FishingBonus ?? 0;
        int addedDistance = fishingLevel >= 15 ? 4 : fishingLevel >= 8 ? 3 : fishingLevel >= 4 ? 2 : fishingLevel >= 1 ? 1 : 0;
        Vector3 standing = motor != null ? motor.StandingPosition : transform.position;
        facing = Mathf.Abs(facing.x) > Mathf.Abs(facing.y)
            ? new Vector2(Mathf.Sign(facing.x), 0f)
            : new Vector2(0f, Mathf.Sign(facing.y));
        // FishingRod.tickUpdate: sideways max(128, power x (added + 4) x 64) - 8 px from the standing point,
        // up or down max(128, power x (added + 3) x 64) px.
        bool sideways = facing.x != 0f;
        float distance = sideways ? Mathf.Max(128f, chosenPower * (addedDistance + 4) * 64f) / 64f - 8f / 64f
            : Mathf.Max(128f, chosenPower * (addedDistance + 3) * 64f) / 64f;

        Vector3 start = GetRodTipWorldPosition();

        if (characterStats != null)
        {
            // FishingRod: 8 energy less 0.1 per Fishing level.
            if (!characterStats.TrySpendStamina(NetworkCharacterStats.ToolStaminaCost(8f, characterStats.FishingBonus)))
            {
                EndFishingSession();
                yield break;
            }
        }

        castPond = null;
        bool landsInWater = FishingCastTarget.TryFindWaterLanding(waterDetector, standing, facing, distance, out bobberTargetPos);
        if (!landsInWater)
        {
            bobberTargetPos = standing + (Vector3)(facing * distance);
        }

        // Show bobber and fishing line immediately during cast flight
        if (bobberObj != null)
        {
            bobberObj.SetActive(true);
            bobberObj.transform.position = start;
            if (bobberRenderer != null)
                bobberRenderer.sortingOrder = WorldSortOrder.GetOrder(bobberTargetPos.y, 0f, 10);
        }
        if (fishingLine != null) fishingLine.enabled = true;

        // The bobber's flight (FishingRod.tickUpdate): a time-based arc with gravity 0.005 px/ms^2.
        var (castDuration, launchSpeed) = CastFlight(distance * 64f, sideways, facing.y > 0f);
        float elapsed = 0f;
        while (elapsed < castDuration)
        {
            elapsed += Time.deltaTime;
            if (elapsed >= swing && playerAnimation != null && playerAnimation.Fishing == FishingPose.None)
                playerAnimation.HoldFishing(FishingPose.BobberOut);
            float t = Mathf.Clamp01(elapsed / castDuration);
            float ms = Mathf.Min(elapsed, castDuration) * 1000f;
            // Height above the straight line from the rod tip to the landing spot, in tiles.
            float rise = (launchSpeed * ms - 0.5f * 0.005f * ms * ms) / 64f;
            float straight = Mathf.Lerp(0f, (launchSpeed * castDuration * 1000f - 0.5f * 0.005f * castDuration * castDuration * 1e6f) / 64f, t);
            float arc = Mathf.Max(0f, rise - straight);
            if (bobberObj != null)
            {
                bobberObj.transform.position = Vector3.Lerp(start, bobberTargetPos, t) + Vector3.up * arc;
                if (bobberRenderer != null)
                    bobberRenderer.sortingOrder = WorldSortOrder.GetOrder(bobberObj.transform.position.y, 0f, 10);
            }
            yield return null;
        }

        if (bobberObj != null)
        {
            bobberObj.transform.position = bobberTargetPos;
            if (bobberRenderer != null)
                bobberRenderer.sortingOrder = WorldSortOrder.GetOrder(bobberTargetPos.y, 0f, 10);
        }

        if (!landsInWater)
        {
            // Hit dry ground: pause briefly, then reel in
            yield return new WaitForSeconds(0.25f);
            StartCoroutine(ReelIn());
            yield break;
        }

        // Hit water: Enter Waiting State
        State = FishingState.Waiting;
        playerAnimation?.HoldFishing(FishingPose.Waiting);
        // FishingRod: timePerBobberBob starts at 2000 ms; the cast lands with "dropItemInWater".
        nextBobTime = Time.time + 2f;
        GameAudio.Play("dropItemInWater");
        if (splashEffect != null) splashEffect.PlayAt(bobberTargetPos, WorldSortOrder.GetOrder(bobberTargetPos.y, 0f, 12));
        biteTimer = RollBiteWait(true);
        // FishingRod.calculateTimeUntilFishingBite: a Fish Pond with fish bites after a second.
        castPond = FishPondView.FishablePondAt(bobberTargetPos);
        if (FishPondView.BiteWait(castPond) is float pondBite) biteTimer = pondBite;
        var waterMap = LocationWaterMap.For(LocationManager.Instance?.CurrentLocation);
        clearWaterDistance = waterMap?.ClearWaterDistance(bobberTargetPos) ?? 0;
        bobberTile = waterMap?.TileAt(bobberTargetPos)
            ?? new Vector2Int(Mathf.FloorToInt(bobberTargetPos.x), Mathf.FloorToInt(-bobberTargetPos.y));
        // FishingRod: getFish is told one more tile of depth when the bobber is in the fish splash spot.
        castInSplash = FishSplashSpot.Covers(bobberTargetPos);
        if (castInSplash)
        {
            // FishingRod: a cast into the bubbles bites four times sooner, with a cyan splash.
            biteTimer /= 4f;
            SheetAnimation.PlayOnce(10, bobberTargetPos, Color.cyan,
                WorldSortOrder.GetOrder(bobberTargetPos.y, 0f, 11));
        }
    }

    private void UpdateWaiting()
    {
        // FishingRod.tickUpdate: bobber.Y += 0.1 x sin(ms / 250) a tick, about 1.5 px either way.
        float bobberFloatOffset = Mathf.Cos(Time.time * 4f) * 1.5f / 64f;
        if (bobberObj != null)
        {
            bobberObj.transform.position = bobberTargetPos + Vector3.up * bobberFloatOffset;
            if (bobberRenderer != null)
                bobberRenderer.sortingOrder = WorldSortOrder.GetOrder(bobberTargetPos.y, 0f, 10);
        }

        if (Time.time >= nextBobTime)
        {
            // FishingRod.draw: a bob every 1.5-3.5 s with "waterSlosh" and a ripple, "bob" one time in ten.
            PlaySplash();
            if (random.NextDouble() < 0.1) GameAudio.Play("bob");
            nextBobTime = Time.time + random.Next(1500, 3500) / 1000f;
        }

        // Manual early reel back
        if (WasActionPressed())
        {
            StartCoroutine(ReelIn());
            return;
        }

        biteTimer -= Time.deltaTime;
        if (biteTimer <= 0f)
        {
            // Fish bites! Farmer.PlayFishBiteChime and the "!" above the farmer.
            State = FishingState.Biting;
            GameOptions.PlayBiteChime();
            biteReactionTimer = BiteReactionWindow;
            biteAlertStartedAt = Time.time;
            nextBobTime = Time.time;
        }
    }

    private void UpdateBiting()
    {
        // FishingRod.draw while nibbling: every 25-75 ms the bobber jumps up to 5 px and grows or shrinks by up to
        // a fifth; one jump in twenty splashes with "waterSlosh".
        if (Time.time >= nextBobTime)
        {
            nextBobTime = Time.time + random.Next(25, 75) / 1000f;
            if (random.NextDouble() < 0.05) PlaySplash();
            if (bobberObj != null)
            {
                bobberObj.transform.position = bobberTargetPos +
                    new Vector3(random.Next(-5, 5), -random.Next(-5, 5), 0f) / 64f;
                bobberObj.transform.localScale = Vector3.one * (1f + random.Next(-20, 20) / 100f / 4f);
                if (bobberRenderer != null)
                    bobberRenderer.sortingOrder = WorldSortOrder.GetOrder(bobberTargetPos.y, 0f, 10);
            }
        }

        biteReactionTimer -= Time.deltaTime;

        if (WasActionPressed())
        {
            if (bobberObj != null) bobberObj.transform.localScale = Vector3.one;
            StartMinigame();
            return;
        }

        if (biteReactionTimer <= 0f)
        {
            // The nibble passes: a new wait, without the first cast's 0.75.
            if (bobberObj != null) bobberObj.transform.localScale = Vector3.one;
            State = FishingState.Waiting;
            nextBobTime = Time.time + random.Next(1500, 3500) / 1000f;
            biteTimer = RollBiteWait(false);
        }
    }

    private void StartMinigame()
    {
        // The server's getFish decides first: junk comes straight up, a fish shows "HIT" and then the bar.
        State = FishingState.Minigame;
        hookedAttempt = null;
        hitStartedAt = -1f;
        var online = GetComponent<OnlineGameState>();
        if (online == null) { CancelFishing("Đăng nhập để câu cá."); return; }
        System.Action<StartupApiClient.FishAttemptResult, string> onAttempt = (attempt, error) =>
        {
            if (State != FishingState.Minigame || minigame != null || hitStartedAt >= 0f) return;
            // A non-fish catch (Submarine seaweed or a pearl, a pond's crab-pot creature or coral) comes up
            // at once, without the bobber bar; the server has already put it in the bag.
            if (string.IsNullOrEmpty(error) && attempt != null && (attempt.pulled ||
                attempt.fishItemId?.StartsWith("object_", System.StringComparison.Ordinal) == true))
            {
                ItemData pulled = online.ResolveItem(attempt.fishItemId);
                GameAudio.Play("pullItemFromWater");
                if (pulled != null) HudToast.ShowItem(pulled, 1);
                // SecretLostItemQuest.checkIfComplete: Caroline's necklace.
                if (attempt.fishItemId == "object_191") GameAudio.Play("jingle1");
                CancelFishing();
                return;
            }
            if (!string.IsNullOrEmpty(error) || attempt == null ||
                string.IsNullOrEmpty(attempt.fishItemId) ||
                !attempt.fishItemId.StartsWith("fish_", System.StringComparison.Ordinal) ||
                !int.TryParse(attempt.fishItemId.Substring(5), out int fishId))
            {
                CancelFishing(error ?? "Không thể bắt đầu lượt câu cá.");
                return;
            }
            targetFish = FishDatabase.GetFish(fishId);
            if (targetFish == null || targetFish.id != fishId)
            {
                CancelFishing("Loại cá không có trong dữ liệu trò chơi.");
                return;
            }
            fishAttemptId = attempt.attemptId;
            caughtFishSize = attempt.size;
            caughtAmount = Mathf.Max(1, attempt.amount);
            ShowGearMessages(attempt);
            hookedAttempt = attempt;
            // FishingRod.DoFunction: the "HIT" sprite and "FishHit"; the bar opens when the sprite ends.
            hitStartedAt = Time.time;
            GameAudio.Play("FishHit");
        };
        // Farm.getFish: in a Fish Pond the hooked fish is one of the pond's own (FishPond.CatchFish).
        if (castPond != null) FishPondView.BeginPondCatch(online, castPond, onAttempt);
        else online.BeginFishAttempt(LocationManager.Instance?.CurrentLocation?.LocationName, bobberTile,
            clearWaterDistance + (castInSplash ? 1 : 0), castInSplash, onAttempt);

        // Keep bobber & line active in water during minigame!
        if (bobberObj != null) bobberObj.SetActive(true);
        if (fishingLine != null) fishingLine.enabled = true;
    }

    /// <summary>FishingRod.calculateTimeUntilFishingBite (a Fish Pond with fish overrides it).</summary>
    private float RollBiteWait(bool firstCast) =>
        FishingRodGear.BiteSeconds(GetComponent<OnlineGameState>()?.Snapshot?.fishingRod,
            characterStats == null ? 0 : characterStats.FishingBonus, firstCast, random);

    /// <summary>FishingRod.doDoneFishing: the bait ran out, or the tackle wore out (Strings 14085 / 14086).</summary>
    private void ShowGearMessages(StartupApiClient.FishAttemptResult attempt)
    {
        if (attempt.gear == null) return;
        if (!string.IsNullOrEmpty(attempt.gear.bait) && string.IsNullOrEmpty(attempt.rod?.bait))
            HudToast.Show("Bạn đã dùng hết mồi câu.");
        if (attempt.gear.tackleBroke) HudToast.Show("Phao câu của bạn đã mòn hỏng.");
    }

    /// <summary>Opens the bobber bar for the hooked fish once the "HIT" sprite has run its 1500 ms.</summary>
    private void OpenBobberBar()
    {
        var attempt = hookedAttempt;
        hookedAttempt = null;
        hitStartedAt = -1f;
        var online = GetComponent<OnlineGameState>();
        var caught = online?.Snapshot?.fishCaught;
        minigame = new BobberBarMinigame(targetFish,
            characterStats == null ? 0 : characterStats.FishingBonus,
            attempt.treasure ? new FishingTreasureChest(random) : null, attempt.gear?.tackle,
            online?.Snapshot?.fishingRod?.upgradeLevel == 1, attempt.size, caught == null || caught.Length == 0, random);
        minigame.Sound += cue => GameAudio.Play(cue);
        playerAnimation?.HoldFishing(FishingPose.Reeling);
    }

    /// <summary>BobberBar's reel loops: "fastReel" while the fish is in the bar, "slowReel" at pitch 600 out of it.</summary>
    private void UpdateReelLoop(int kind)
    {
        if (kind == reelLoopKind) return;
        reelLoopKind = kind;
        if (reelLoop != null) reelLoop.Stop();
        if (kind == 0) return;
        AudioClip clip = GameAudio.Clip(kind == 1 ? "fastReel" : "slowReel");
        if (clip == null) return;
        if (reelLoop == null)
        {
            reelLoop = gameObject.AddComponent<AudioSource>();
            reelLoop.loop = true;
            reelLoop.playOnAwake = false;
            reelLoop.spatialBlend = 0f;
        }
        reelLoop.clip = clip;
        reelLoop.volume = GameAudio.SoundVolume;
        reelLoop.pitch = kind == 2 ? Mathf.Pow(2f, 600f / 1200f) : 1f;
        reelLoop.Play();
    }

    private System.Action<bool> festivalCatch;
    private FishData festivalFish;

    /// <summary>The last festival catch: a perfect reel (Event.perfectFishing) and the fish's size in inches.</summary>
    internal bool LastFestivalCatchPerfect { get; private set; }
    internal int LastFestivalCatchSize { get; private set; }

    internal bool StartFestivalCatch(System.Action<bool> finished)
    {
        if (State != FishingState.Inactive) return false;
        FishData fish = FishDatabase.GetFish(145); // Sunfish, manageable with the festival's loaned rod.
        if (fish == null) return false;
        festivalFish = fish;
        if (motor != null) originalFacing = motor.Facing;
        festivalCatch = finished;
        minigame = new BobberBarMinigame(fish, characterStats?.FishingBonus ?? 0);
        minigame.Sound += cue => GameAudio.Play(cue);
        State = FishingState.Minigame;
        playerAnimation?.HoldFishing(FishingPose.Reeling);
        GameAudio.Play("FishHit");
        return true;
    }

    private void UpdateMinigame()
    {
        if (minigame == null)
        {
            if (hookedAttempt != null && hitStartedAt >= 0f && Time.time >= hitStartedAt + HitSeconds) OpenBobberBar();
            if (minigame == null) return;
        }

        // Bobber tugs in water during struggle
        if (bobberObj != null)
        {
            float tug = Mathf.Sin(Time.time * 12f) * 0.07f * (minigame.IsFishInBar ? 0.6f : 1.2f);
            bobberObj.transform.position = bobberTargetPos + Vector3.up * tug;
            if (bobberRenderer != null)
                bobberRenderer.sortingOrder = WorldSortOrder.GetOrder(bobberTargetPos.y, 0f, 10);
        }

        bool isPulling = Mouse.current != null && Mouse.current.leftButton.isPressed
            || GameKeys.Held(GameKey.UseTool)
            || Gamepad.current != null && Gamepad.current.buttonWest.isPressed;

        // BobberBar.receiveKeyPress: the menu key gives the fish up.
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) minigame.GiveUp();
        // FishingRod.tickUpdate: the farmer leans back on every click, and while the key is down.
        FishingPose pose = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame || GameKeys.Held(GameKey.UseTool) ||
            Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame ? FishingPose.ReelingHard : FishingPose.Reeling;
        if (playerAnimation != null && playerAnimation.Fishing != pose) playerAnimation.HoldFishing(pose);
        minigame.Update(Time.deltaTime, isPulling);
        UpdateReelLoop(minigame.ReelLoop);

        if (minigame.IsGameOver)
        {
            UpdateReelLoop(0);
            if (festivalCatch != null)
            {
                var finished = festivalCatch;
                bool caught = minigame.IsSuccess;
                LastFestivalCatchPerfect = caught && minigame.IsPerfect;
                LastFestivalCatchSize = caught && festivalFish != null ? festivalFish.GetRandomSize() : 0;
                festivalCatch = null;
                CancelFishing();
                finished(caught);
                return;
            }
            if (minigame.IsSuccess)
            {
                OnCatchSuccess();
            }
            else
            {
                // BobberBar already played "fishEscape"; the rod is put away without a word.
                CancelFishing();
            }
        }
    }

    private void OnCatchSuccess()
    {
        State = FishingState.LandingCatch;
        // FishingRod.doPullFishFromWater: "pullItemFromWater" and "dwop" as the fish flies out.
        GameAudio.Play("pullItemFromWater");
        GameAudio.Play("dwop");
        wasPerfectCatch = minigame != null && minigame.IsPerfect;
        treasureCaught = minigame?.Treasure?.IsCaught == true;
        if (minigame != null) caughtFishSize = minigame.FishSize;
        caughtLegendary = targetFish != null && targetFish.isBossFish;
        pendingAction = false;

        caughtItem = FishDatabase.CreateFishItem(targetFish, caughtFishSize, wasPerfectCatch);
        playerAnimation?.HoldFishing(FishingPose.Pulling);
        StartCoroutine(AnimateCatch(caughtItem.GetIcon()));
    }

    private Vector3 CatchPosition => (motor != null ? motor.StandingPosition : transform.position + Vector3.down * 0.75f)
        + PlayerAppearance.CatchOffsetFromFeet;

    private IEnumerator AnimateCatch(Sprite fish)
    {
        Vector3 start = bobberTargetPos;
        Vector3 end = CatchPosition;
        float duration = Mathf.Lerp(0.65f, 1f, Mathf.InverseLerp(2f, 4f, Vector2.Distance(start, end)));
        float height = Mathf.Abs(originalFacing.x) > 0.5f ? 1.8f : 2.8f;
        if (bobberRenderer != null && fish != null) bobberRenderer.sprite = fish;

        // The catch follows an arc back to the farmer while the rod stays in the pull pose.
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            if (State != FishingState.LandingCatch) yield break;
            // Half a second on the farmer turns to the front with both arms up (frame 57), the rod and line gone.
            if (elapsed >= 0.5f && playerAnimation != null && playerAnimation.Fishing != FishingPose.None)
            {
                motor?.FaceTowards(Vector2.down);
                playerAnimation.HoldReward();
                if (fishingLine != null) fishingLine.enabled = false;
            }
            float t = elapsed / duration;
            if (bobberObj != null)
            {
                Vector3 position = Vector3.Lerp(start, end, t) + Vector3.up * (4f * height * t * (1f - t));
                bobberObj.transform.position = position;
                if (bobberRenderer != null)
                    bobberRenderer.sortingOrder = WorldSortOrder.GetOrder(Mathf.Min(start.y, end.y), 0f, 10);
            }
            yield return null;
        }

        if (State != FishingState.LandingCatch) yield break;
        if (bobberObj != null) bobberObj.SetActive(false);
        if (bobberRenderer != null) bobberRenderer.sprite = bobberSprite;
        if (fishingLine != null) fishingLine.enabled = false;
        GameAudio.Play("tinyWhip");
        ShowCatchResult();
    }

    private void ShowCatchResult()
    {
        State = FishingState.Celebration;
        celebrationStartedAt = Time.unscaledTime;
        pendingAction = false;
        var item = caughtItem;
        appearance?.ShowCatchPose(item.GetIcon(), targetFish.id, item.itemId);
        int size = caughtFishSize;
        string attempt = fishAttemptId;
        bool openTreasure = treasureCaught;
        bool perfect = wasPerfectCatch;
        int waterDistance = clearWaterDistance;
        wasNewRecord = false;
        var onlineGame = GetComponent<OnlineGameState>();
        if (onlineGame != null)
        {
            catchSaving = true;
            catchSaveMessage = "Đang lưu cá...";
            onlineGame.SaveFishCatch(item, attempt, size, perfect, openTreasure, error =>
            {
                bool inventoryFull = ApiErrorCodes.Is(error, ApiErrorCodes.BagFull);
                FinishCatch(error, inventoryFull);
            });
        }
        else FinishCatch(null, inventory == null || !inventory.AddItem(item));

        void FinishCatch(string error, bool inventoryFull)
        {
            // The chest opens after the fish is saved, so the two requests never race.
            if (openTreasure && onlineGame != null) OpenTreasure(onlineGame, attempt, waterDistance);
            bool received = !inventoryFull && string.IsNullOrEmpty(error);
            // Farmer.caughtFish keeps the longest of each fish on the server; beating it is a record.
            var landed = onlineGame?.LastFishCatch;
            if (received && landed != null && !string.IsNullOrEmpty(landed.itemId))
            {
                wasNewRecord = landed.newRecord;
                caughtFishSize = landed.size;
                if (onlineGame.ResolveItem(landed.itemId) is { } withQuality) caughtItem = withQuality;
            }

            if (State != FishingState.Celebration || fishAttemptId != attempt) return;
            catchSaving = false;
            catchSaveMessage = inventoryFull ? "Túi đầy. Cá rơi gần bạn." : error;
            if (inventoryFull)
                WorldItemDrop.Spawn(item, caughtAmount, transform.position, Vector2.up, size, attempt);
            if (received)
            {
                // FishingRod.playerCaughtFishEndFunction: a legendary is announced, a record sparkles with
                // "newRecord", anything else lands with "fishSlap".
                if (caughtLegendary) HudToast.Show("Bạn đã câu được một con cá huyền thoại!");
                else GameAudio.Play(wasNewRecord ? "newRecord" : "fishSlap");
                if (caughtAmount > 1) HudToast.ShowItem(item, caughtAmount); // Wild Bait's double catch
            }
        }
    }

    private void OpenTreasure(OnlineGameState online, string attempt, int waterDistance)
    {
        online.OpenFishingTreasure(attempt, waterDistance, (treasure, error) =>
        {
            if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
            // Like the original, the chest is shown once the catch banner is dismissed.
            if (State == FishingState.Celebration && fishAttemptId == attempt) pendingTreasure = treasure;
            else FishingTreasureReveal.Show(treasure, online);
        });
    }

    private void UpdateCelebration()
    {
        bool actionPressed = WasActionPressed();
        if (catchSaving || Time.unscaledTime < celebrationStartedAt + 0.35f) return;

        var keyboard = Keyboard.current;
        if (!actionPressed && keyboard?.escapeKey.wasPressedThisFrame != true &&
            keyboard?.enterKey.wasPressedThisFrame != true && Gamepad.current?.buttonSouth.wasPressedThisFrame != true)
            return;
        InputController.SuppressWorldUseAfterModal();
        var treasure = pendingTreasure;
        EndFishingSession();
        if (treasure != null) FishingTreasureReveal.Show(treasure, GetComponent<OnlineGameState>());
        // FishingRod.tickUpdate: taking the fish with the use button (no chest to open) arms the recast.
        else if (actionPressed) recastTimer = RecastSeconds;
    }

    /// <summary>
    /// FishingRod.tickUpdate: while the use button stays down the timer runs; at zero, with no menu open,
    /// the farmer begins casting again. Letting go cancels it.
    /// </summary>
    private void UpdateRecast()
    {
        bool held = Mouse.current != null && Mouse.current.leftButton.isPressed
            || GameKeys.Held(GameKey.UseTool)
            || Gamepad.current != null && Gamepad.current.buttonWest.isPressed;
        if (State != FishingState.Inactive || !held)
        {
            recastTimer = 0f;
            return;
        }
        recastTimer -= Time.deltaTime;
        if (recastTimer > 0f) return;
        recastTimer = 0f;
        var item = inventory != null ? inventory.SelectedItem : null;
        if (GameUi.IsModalOpen || item == null || item.kind != PlayerItemKind.FishingRod) return;
        StartCharging(null, motor != null ? motor.Facing : originalFacing);
    }

    public void CancelFishing(string message = "")
    {
        if (!string.IsNullOrEmpty(message)) NpcConversation.ShowNotice(message);
        if (bobberObj != null) bobberObj.SetActive(false);
        if (fishingLine != null) fishingLine.enabled = false;
        minigame = null;
        EndFishingSession();
    }

    private void EndFishingSession()
    {
        UpdateChargeTone(false);
        UpdateReelLoop(0);
        hookedAttempt = null;
        hitStartedAt = -1f;
        if (bobberObj != null) bobberObj.transform.localScale = Vector3.one;
        if (State == FishingState.Celebration) appearance?.ClearDisplayedItem();
        State = FishingState.Inactive;
        festivalCatch = null;
        pendingAction = false;
        minigame = null;
        caughtItem = null;
        catchSaving = false;
        catchSaveMessage = null;
        fishAttemptId = null;
        treasureCaught = false;
        pendingTreasure = null;
        caughtAmount = 1;
        if (bobberObj != null) bobberObj.SetActive(false);
        if (bobberRenderer != null) bobberRenderer.sprite = bobberSprite;
        if (fishingLine != null) fishingLine.enabled = false;
        if (motor != null) motor.IsMovementEnabled = true;
        if (motor != null) motor.FaceTowards(originalFacing);
        if (playerAnimation != null) playerAnimation.StopAction();
    }

    /// <summary>
    /// Calculates the exact world position of the fishing rod tip based directly on the
    /// FishingRod formulas across all animation frames and states
    /// (casting swing frames 0-4, waiting/fishing hold pose, and reeling).
    /// </summary>
    public Vector3 GetRodTipWorldPosition()
    {
        Vector3 standing = motor != null ? motor.StandingPosition : (transform.position + new Vector3(0f, -0.75f, 0f));
        Vector2 facing = motor != null ? motor.Facing : (originalFacing != Vector2.zero ? originalFacing : Vector2.down);

        int frame = 4;
        if (playerAnimation != null)
        {
            frame = Mathf.Clamp(ToolAnimationTimeline.FishingFrame(playerAnimation.ActionProgress), 0, 4);
        }
        // Farmer.armOffset.Y: the tip moves with the arms.
        return FishingRodTip.World(State, standing, facing, frame, playerAnimation == null ? 0f : playerAnimation.ArmOffset.y);
    }

    /// <summary>A bobber and a line of another farmer's own.</summary>
    internal void MakeTackle(out SpriteRenderer bobber, out LineRenderer line)
    {
        bobber = bobberPrefab == null ? null : Instantiate(bobberPrefab).GetComponent<SpriteRenderer>();
        line = linePrefab == null ? null : Instantiate(linePrefab).GetComponent<LineRenderer>();
        if (bobber != null) bobber.gameObject.SetActive(false);
        if (line != null) line.enabled = false;
    }

    private void LateUpdate()
    {
        UpdateFishingLine();
        if (playerAnimation != null && IsFishing)
            playerAnimation.HeldPoint = fishingLine != null && fishingLine.enabled && bobberObj != null && bobberObj.activeSelf
                ? bobberObj.transform.position : Vector2.zero;
    }

    private void UpdateFishingLine()
    {
        if (fishingLine == null || !fishingLine.enabled || bobberObj == null || !bobberObj.activeSelf) return;
        FishingLineView.Draw(fishingLine, GetRodTipWorldPosition(), bobberObj.transform.position, State,
            motor != null ? motor.StandingPosition.y : transform.position.y, motor != null && motor.Facing.y > 0.5f);
    }

    private bool WasActionPressed()
    {
        bool pressed = pendingAction;
        pendingAction = false;
        return pressed || Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame
            || GameKeys.Pressed(GameKey.UseTool)
            || Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame;
    }

    private IEnumerator ReelIn()
    {
        State = FishingState.Reeling;
        // FishingRod.DoFunction with nothing on the line: "pullItemFromWater".
        GameAudio.Play("pullItemFromWater");
        playerAnimation?.HoldFishing(FishingPose.Pulling);
        Vector3 start = bobberObj != null ? bobberObj.transform.position : bobberTargetPos;
        Vector3 rodTip = GetRodTipWorldPosition();

        float elapsed = 0f;
        const float reelDuration = 0.35f;
        while (elapsed < reelDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / reelDuration);
            if (bobberObj != null)
            {
                bobberObj.transform.position = Vector3.Lerp(start, rodTip, t);
                if (bobberRenderer != null)
                    bobberRenderer.sortingOrder = WorldSortOrder.GetOrder(bobberObj.transform.position.y, 0f, 10);
            }
            yield return null;
        }

        EndFishingSession();
    }

    /// <summary>A bob of the float: "waterSlosh" and the ripple (TileSheets/animations row 0).</summary>
    private void PlaySplash()
    {
        GameAudio.Play("waterSlosh");
        if (splashEffect != null)
        {
            splashEffect.PlayAt(bobberTargetPos, WorldSortOrder.GetOrder(bobberTargetPos.y, 0f, 12));
        }
    }

    private void OnDestroy()
    {
        if (bobberObj != null) Destroy(bobberObj);
        if (fishingLine != null) Destroy(fishingLine.gameObject);
        if (splashEffect != null) Destroy(splashEffect.gameObject);
    }

    /// <summary>
    /// FishingRod.tickUpdate's cast: the flight time in seconds and the launch speed (px/ms upward) for a throw of
    /// <paramref name="distancePx"/>, sideways or up/down, under gravity 0.005 px/ms^2.
    /// </summary>
    internal static (float Seconds, float Speed) CastFlight(float distancePx, bool sideways, bool facingUp)
    {
        const float gravity = 0.005f;
        if (sideways)
        {
            float speed = distancePx * Mathf.Sqrt(gravity / (2f * (distancePx + 96f)));
            float ms = 2f * (speed / gravity) + (Mathf.Sqrt(speed * speed + 2f * gravity * 96f) - speed) / gravity;
            return (ms / 1000f, speed);
        }
        float offset = facingUp ? distancePx : -distancePx;
        float rise = Mathf.Abs(offset - 64f) + (facingUp ? 64f : 0f);
        float launch = Mathf.Sqrt(2f * gravity * rise);
        float time = (Mathf.Sqrt(2f * (rise - offset) / gravity) + launch / gravity) * 1.05f;
        if (facingUp) time *= 1.05f;
        return (time / 1000f, launch);
    }

    private IEnumerator PlayCritAfterDelay()
    {
        yield return new WaitForSeconds(0.2f);
        GameAudio.Play("crit");
    }

    private void OnGUI() => hud?.Draw();

    // What the HUD reads (IFishingHudSource); the state itself stays private to the rod.
    float IFishingHudSource.CastingPower => castingPower;
    float IFishingHudSource.BiteAlertAge => biteAlertStartedAt < 0f ? -1f : Time.time - biteAlertStartedAt;
    float IFishingHudSource.HitAge => hitStartedAt < 0f ? -1f : Time.time - hitStartedAt;
    Vector3 IFishingHudSource.BobberPosition => bobberTargetPos;
    BobberBarMinigame IFishingHudSource.Minigame => minigame;
    ItemData IFishingHudSource.CaughtItem => caughtItem;
    int IFishingHudSource.CaughtFishSize => caughtFishSize;
    FishData IFishingHudSource.TargetFish => targetFish;
    bool IFishingHudSource.WasNewRecord => wasNewRecord;
    bool IFishingHudSource.WasPerfectCatch => wasPerfectCatch;
    string IFishingHudSource.CatchSaveMessage => catchSaveMessage;
    Vector3 IFishingHudSource.CatchPosition => CatchPosition;
    Vector3 IFishingHudSource.FeetPosition => motor != null ? motor.StandingPosition : transform.position;
    Vector2 IFishingHudSource.Facing => motor != null ? motor.Facing : originalFacing;
    Vector3 IFishingHudSource.Position => transform.position;
}
