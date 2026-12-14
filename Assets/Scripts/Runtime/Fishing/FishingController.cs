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

    [Header("Fishing Settings")]
    [SerializeField] private float minCastDistance = 2f;
    [SerializeField] private float maxCastDistance = 3.5f;
    [SerializeField] private float biteWaitMin = 0.5f;
    [SerializeField] private float biteWaitMax = 12f;
    [SerializeField] private float biteReactionWindow = 1.0f;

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
    private bool biteAlertActive;

    // Minigame
    private BobberBarMinigame minigame;
    private FishData targetFish;
    private string fishAttemptId;
    private int caughtFishSize;
    private bool wasPerfectCatch;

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
        if (playerAnimation != null) playerAnimation.HoldFishingCast();
    }

    private void Update()
    {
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

        bool buttonHeld = Mouse.current != null &&
                (Mouse.current.leftButton.isPressed || Mouse.current.rightButton.isPressed)
            || Keyboard.current != null && Keyboard.current.spaceKey.isPressed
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
        hud.ShowCastPower(power);
        if (power > 0.99f) StartCoroutine(PlayCritAfterDelay());
        GameAudio.Play("cast");
        float chosenPower = power;
        castingPower = 0f;

        if (playerAnimation != null)
            playerAnimation.Play(FarmerAnimationAction.Fishing);

        yield return new WaitForSeconds(0.22f);

        Vector2 facing = motor != null ? motor.Facing : Vector2.down;
        int fishingLevel = characterStats?.FishingBonus ?? 0;
        int addedDistance = fishingLevel >= 15 ? 4 : fishingLevel >= 8 ? 3 : fishingLevel >= 4 ? 2 : fishingLevel >= 1 ? 1 : 0;
        float distance = Mathf.Lerp(minCastDistance, maxCastDistance + addedDistance, chosenPower);

        Vector3 standing = motor != null ? motor.StandingPosition : transform.position;
        facing = Mathf.Abs(facing.x) > Mathf.Abs(facing.y)
            ? new Vector2(Mathf.Sign(facing.x), 0f)
            : new Vector2(0f, Mathf.Sign(facing.y));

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

        // Parabolic arc flight
        float elapsed = 0f;
        const float castDuration = 0.55f;
        while (elapsed < castDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / castDuration);
            float arc = Mathf.Sin(t * Mathf.PI) * 1.6f;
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
        if (playerAnimation != null) playerAnimation.HoldFishingCast(true);
        nextBobTime = Time.time + Random.Range(2.0f, 4.0f);
        PlaySplash();
        biteTimer = RollBiteWait();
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
        // Gentle bobbing on water
        float bobberFloatOffset = Mathf.Sin(Time.time * 3.5f) * 0.06f;
        if (bobberObj != null)
        {
            bobberObj.transform.position = bobberTargetPos + Vector3.up * bobberFloatOffset;
            if (bobberRenderer != null)
                bobberRenderer.sortingOrder = WorldSortOrder.GetOrder(bobberTargetPos.y, 0f, 10);
        }

        if (Time.time >= nextBobTime)
        {
            PlaySplash();
            nextBobTime = Time.time + Random.Range(2.5f, 4.5f);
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
            // Fish bites!
            State = FishingState.Biting;
            GameAudio.Play("fishBite");
            biteReactionTimer = biteReactionWindow;
            biteAlertActive = true;
            PlaySplash();
            nextBobTime = Time.time + 0.65f;
        }
    }

    private void UpdateBiting()
    {
        // Jerking bobber animation
        float jerk = (Mathf.PingPong(Time.time * 15f, 1f) - 0.5f) * 0.14f;
        if (bobberObj != null)
        {
            bobberObj.transform.position = bobberTargetPos + Vector3.up * (-0.08f + jerk);
            if (bobberRenderer != null)
                bobberRenderer.sortingOrder = WorldSortOrder.GetOrder(bobberTargetPos.y, 0f, 10);
        }

        if (Time.time >= nextBobTime)
        {
            PlaySplash();
            nextBobTime = Time.time + 0.65f;
        }

        biteReactionTimer -= Time.deltaTime;

        if (WasActionPressed())
        {
            // Hooked successfully! Start minigame!
            biteAlertActive = false;
            StartMinigame();
            return;
        }

        if (biteReactionTimer <= 0f)
        {
            biteAlertActive = false;
            State = FishingState.Waiting;
            biteTimer = RollBiteWait();
        }
    }

    private void StartMinigame()
    {
        State = FishingState.Minigame;
        playerAnimation?.HoldFishingReel();
        GameAudio.Play("FishHit");
        var online = GetComponent<OnlineGameState>();
        if (online == null) { CancelFishing("Đăng nhập để câu cá."); return; }
        System.Action<StartupApiClient.FishAttemptResult, string> onAttempt = (attempt, error) =>
        {
            if (State != FishingState.Minigame) return;
            // A non-fish catch (Submarine seaweed or a pearl, a pond's crab-pot creature or coral) comes up
            // at once, without the bobber bar; the server has already put it in the bag.
            if (string.IsNullOrEmpty(error) && attempt != null && (attempt.pulled ||
                attempt.fishItemId?.StartsWith("object_", System.StringComparison.Ordinal) == true))
            {
                ItemData pulled = online.ResolveItem(attempt.fishItemId);
                GameAudio.Play("pullItemFromWater");
                if (pulled != null) HudToast.ShowItem(pulled, 1);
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
            if (attempt.gear != null && attempt.gear.tackleBroke)
                HudToast.Show("Phao câu đã hỏng.", null);
            minigame = new BobberBarMinigame(targetFish,
                characterStats == null ? 0 : characterStats.FishingBonus,
                attempt.treasure ? CreateTreasureChest() : null, attempt.gear?.tackle,
                online?.Snapshot?.fishingRod?.upgradeLevel == 1);
        };
        // Farm.getFish: in a Fish Pond the hooked fish is one of the pond's own (FishPond.CatchFish).
        if (castPond != null) FishPondView.BeginPondCatch(online, castPond, onAttempt);
        else online.BeginFishAttempt(LocationManager.Instance?.CurrentLocation?.LocationName, bobberTile,
            clearWaterDistance + (castInSplash ? 1 : 0), onAttempt);

        // Keep bobber & line active in water during minigame!
        if (bobberObj != null) bobberObj.SetActive(true);
        if (fishingLine != null) fishingLine.enabled = true;
    }

    /// <summary>The wait for a bite, shortened by the rod's bait and spinners.</summary>
    private float RollBiteWait()
    {
        var (min, max) = FishingRodGear.BiteWindow(GetComponent<OnlineGameState>()?.Snapshot?.fishingRod,
            biteWaitMin, biteWaitMax);
        return Random.Range(min, max);
    }

    private static FishingTreasureChest CreateTreasureChest()
    {
        var chest = new FishingTreasureChest();
        chest.Appeared += () => GameAudio.Play("dwop");
        chest.Collected += () => GameAudio.Play("newArtifact");
        return chest;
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
        State = FishingState.Minigame;
        playerAnimation?.HoldFishingReel();
        GameAudio.Play("FishHit");
        return true;
    }

    private void UpdateMinigame()
    {
        if (minigame == null) return;

        // Bobber tugs in water during struggle
        if (bobberObj != null)
        {
            float tug = Mathf.Sin(Time.time * 12f) * 0.07f * (minigame.IsFishInBar ? 0.6f : 1.2f);
            bobberObj.transform.position = bobberTargetPos + Vector3.up * tug;
            if (bobberRenderer != null)
                bobberRenderer.sortingOrder = WorldSortOrder.GetOrder(bobberTargetPos.y, 0f, 10);
        }

        bool isPulling = Mouse.current != null && Mouse.current.leftButton.isPressed
            || Keyboard.current != null && Keyboard.current.spaceKey.isPressed
            || Gamepad.current != null && Gamepad.current.buttonWest.isPressed;

        minigame.Update(Time.deltaTime, isPulling);

        if (minigame.IsGameOver)
        {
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
                GameAudio.Play("fishEscape");
                CancelFishing("Cá đã thoát mất!");
            }
        }
    }

    private void OnCatchSuccess()
    {
        State = FishingState.LandingCatch;
        GameAudio.Play("pullItemFromWater");
        wasPerfectCatch = minigame != null && minigame.IsPerfect;
        treasureCaught = minigame?.Treasure?.IsCaught == true;
        if (wasPerfectCatch)
            GameAudio.Play("shiny4");
        pendingAction = false;

        caughtItem = FishDatabase.CreateFishItem(targetFish, caughtFishSize, wasPerfectCatch);
        playerAnimation?.HoldFishingPull();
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
        appearance?.ShowCatchPose(item.GetIcon(), targetFish.id);
        string playerKey = StartupSession.Api == null ? "local" : StartupSession.Api.UserName ?? "local";
        string recordKey = $"FishRecord.{playerKey}.{targetFish.id}";
        int previousSize = PlayerPrefs.GetInt(recordKey, 0);
        int size = caughtFishSize;
        string attempt = fishAttemptId;
        bool openTreasure = treasureCaught;
        int waterDistance = clearWaterDistance;
        wasNewRecord = previousSize > 0 && size > previousSize;
        var onlineGame = GetComponent<OnlineGameState>();
        if (onlineGame != null)
        {
            catchSaving = true;
            catchSaveMessage = "Đang lưu cá...";
            onlineGame.SaveFishCatch(item, attempt, error =>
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
            if (received && size > previousSize)
            {
                PlayerPrefs.SetInt(recordKey, size);
                PlayerPrefs.Save();
            }

            if (State != FishingState.Celebration || fishAttemptId != attempt) return;
            catchSaving = false;
            catchSaveMessage = inventoryFull ? "Túi đầy. Cá rơi gần bạn." : error;
            if (inventoryFull)
                WorldItemDrop.Spawn(item, caughtAmount, transform.position, Vector2.up, size, attempt);
            if (received)
            {
                GameAudio.Play(wasNewRecord ? "newRecord" : "fishSlap");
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
    }

    public void CancelFishing(string message = "")
    {
        if (!string.IsNullOrEmpty(message)) NpcConversation.ShowNotice(message);
        if (bobberObj != null) bobberObj.SetActive(false);
        if (fishingLine != null) fishingLine.enabled = false;
        biteAlertActive = false;
        minigame = null;
        EndFishingSession();
    }

    private void EndFishingSession()
    {
        UpdateChargeTone(false);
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

        Vector2 sdvOffset = FishingRodTip.Offset(State, facing, frame);

        // Offsets are 4x screen pixels (y down) from the farmer's Position; the standing point
        // (bounding box centre) is Position + (32, 16). 64 pixels make one world unit.
        float unityX = (sdvOffset.x - 32f) / 64f;
        float unityY = -(sdvOffset.y - 16f) / 64f;

        return standing + new Vector3(unityX, unityY, 0f);
    }

    private void LateUpdate()
    {
        UpdateFishingLine();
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
            || Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame
            || Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame;
    }

    private IEnumerator ReelIn()
    {
        State = FishingState.Reeling;
        if (playerAnimation != null) playerAnimation.Play(FarmerAnimationAction.FishingDone);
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

    private void PlaySplash()
    {
        GameAudio.Play("dropItemInWater");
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

    private IEnumerator PlayCritAfterDelay()
    {
        yield return new WaitForSeconds(0.2f);
        GameAudio.Play("crit");
    }

    private void OnGUI() => hud?.Draw();

    // What the HUD reads (IFishingHudSource); the state itself stays private to the rod.
    float IFishingHudSource.CastingPower => castingPower;
    bool IFishingHudSource.BiteAlertActive => biteAlertActive;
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
