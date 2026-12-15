using System;
using UnityEngine;

/// <summary>
/// The fishing minigame (Menus/BobberBar.cs), stepped at the original's 60 ticks a second with its own
/// numbers: track 548 px for the fish (bobberPosition, clamped to 532), 568 px for the green bar, motion types
/// mixed / dart / smooth / sinker / floater, catch progress +1/500 a tick in the bar and -3/1000 out of it,
/// the fade in and out, the shakes and the sounds.
/// </summary>
public sealed class BobberBarMinigame
{
    public const float TrackHeight = 548f;
    public const float BarTrackHeight = 568f;
    public const float MaxFishPos = 532f;
    private const float TickSeconds = 1f / 60f;
    private const int TickMs = 16;

    public const int Mixed = 0, Dart = 1, Smooth = 2, Sinker = 3, Floater = 4;

    public FishData Fish { get; }
    public float Difficulty { get; }
    public int MotionType { get; }
    public bool BossFish { get; }
    public float BarHeight { get; }
    /// <summary>bobberBarPos: the bar's top, 0 at the top of the track, 568 - height at the bottom.</summary>
    public float BarPos { get; private set; }
    public float BarSpeed { get; private set; }

    /// <summary>bobberPosition: the fish icon's centre less 24, 0 (top) to 548.</summary>
    public float FishPos { get; private set; } = 508f;
    public float FishTargetPos { get; private set; }
    public float FishSpeed { get; private set; }
    public float FloaterSinkerAcceleration { get; private set; }

    /// <summary>distanceFromCatching: 0 escaped, 1 caught.</summary>
    public float CatchProgress { get; private set; }
    public bool IsFishInBar { get; private set; }
    public bool IsPerfect { get; private set; } = true;
    /// <summary>The minigame has faded out and the result is final.</summary>
    public bool IsGameOver { get; private set; }
    public bool IsSuccess { get; private set; }
    /// <summary>The result is decided (the bar shakes, then fades out).</summary>
    public bool HandledResult { get; private set; }

    /// <summary>BobberBar.scale: 0 to 1 while fading in, back to 0 while fading out.</summary>
    public float Scale { get; private set; }
    public Vector2 BarShake { get; private set; }
    public Vector2 FishShake { get; private set; }
    public Vector2 EverythingShake { get; private set; }
    public float ReelRotation { get; private set; }
    /// <summary>Milliseconds left of the "Perfect!" sparkle text, 0 when not shown.</summary>
    public float SparkleMs { get; private set; }

    /// <summary>The fish's length: the rolled size, less one inch for every 800 ms out of the bar.</summary>
    public int FishSize { get; private set; }
    public int MinFishSize { get; }
    public int MaxFishSize { get; }
    /// <summary>The farmer has never caught a fish: the bar starts at 10% and the fish cannot escape.</summary>
    public bool FirstCatch { get; }

    /// <summary>The treasure chest swimming with this fish, or null.</summary>
    public FishingTreasureChest Treasure { get; }
    /// <summary>The tackle on the rod (BobberBar.whichBobber), or null.</summary>
    public string Tackle { get; }
    /// <summary>BobberBar.beginnersRod: the Training Rod (FishingRod upgrade level 1).</summary>
    public bool BeginnersRod { get; }

    /// <summary>Which reel loop plays: 1 "fastReel" while the fish is in the bar, 2 "slowReel" (pitch 600) out of it.</summary>
    public int ReelLoop { get; private set; }

    /// <summary>One-shot cues: fishingRodBend, shiny4, tinyWhip, fishEscape, jingle1, dwop, newArtifact.</summary>
    public event Action<string> Sound;

    private readonly System.Random random;
    private bool fadeIn = true, fadeOut, buttonPressed;
    private float everythingShakeTimer;
    private int fishSizeReductionTimer = 800;
    private float accumulator;

    public BobberBarMinigame(FishData fish, int fishingLevel = 0, FishingTreasureChest treasure = null,
        string tackle = null, bool beginnersRod = false, int fishSize = -1, bool firstCatch = false,
        System.Random random = null)
    {
        Fish = fish ?? throw new ArgumentNullException(nameof(fish));
        this.random = random ?? new System.Random();
        Treasure = treasure;
        Tackle = tackle;
        BeginnersRod = beginnersRod;
        FirstCatch = firstCatch;
        Difficulty = fish.difficulty;
        MotionType = fish.motionType;
        BossFish = fish.isBossFish;
        MinFishSize = fish.minSize;
        MaxFishSize = fish.maxSize;
        FishSize = fishSize > 0 ? fishSize : fish.minSize + 1;

        float bar = 96f + fishingLevel * 8f;
        if (fishingLevel < 5 && beginnersRod) bar += 40f - fishingLevel * 8f;
        if (tackle == FishingRodGear.CorkBobber) bar += 24f;
        BarHeight = bar;
        CatchProgress = firstCatch ? 0.1f : 0.3f;
        BarPos = BarTrackHeight - BarHeight;
        FishTargetPos = (100f - Difficulty) / 100f * TrackHeight;
        if (Treasure != null)
        {
            Treasure.Appeared += () => Sound?.Invoke("dwop");
            Treasure.Collected += () => Sound?.Invoke("newArtifact");
        }
    }

    /// <summary>Runs as many 60 Hz ticks as <paramref name="dt"/> covers.</summary>
    public void Update(float dt, bool isPulling)
    {
        if (IsGameOver) return;
        accumulator = Mathf.Min(accumulator + dt, 0.25f);
        while (accumulator >= TickSeconds && !IsGameOver)
        {
            accumulator -= TickSeconds;
            Tick(isPulling);
        }
    }

    /// <summary>BobberBar.emergencyShutDown (the menu key): the fish escapes.</summary>
    public void GiveUp()
    {
        if (HandledResult) return;
        Sound?.Invoke("fishEscape");
        HandledResult = true;
        fadeOut = true;
        everythingShakeTimer = 500f;
        CatchProgress = 0f;
        ReelLoop = 0;
    }

    private float NextFloat(int min, int max) => random.Next(min, max);

    private void Tick(bool isPulling)
    {
        if (SparkleMs > 0f) SparkleMs = Mathf.Max(0f, SparkleMs - TickMs);
        if (everythingShakeTimer > 0f)
        {
            everythingShakeTimer -= TickMs;
            EverythingShake = new Vector2(random.Next(-10, 11) / 10f, random.Next(-10, 11) / 10f);
            if (everythingShakeTimer <= 0f) EverythingShake = Vector2.zero;
        }
        if (fadeIn)
        {
            Scale += 0.05f;
            if (Scale >= 1f) { Scale = 1f; fadeIn = false; }
            return;
        }
        if (fadeOut)
        {
            if (everythingShakeTimer > 0f || SparkleMs > 0f) return;
            Scale -= 0.05f;
            if (Scale <= 0f)
            {
                Scale = 0f;
                fadeOut = false;
                IsSuccess = CatchProgress > 0.9f;
                IsGameOver = true;
            }
            return;
        }
        Play(isPulling);
        FishPos = Mathf.Clamp(FishPos, 0f, TrackHeight);
    }

    private void Play(bool isPulling)
    {
        // The fish picks a new target now and then: harder fish more often, smooth fish only once at rest.
        if (random.NextDouble() < Difficulty * (MotionType == Smooth ? 20.0 : 1.0) / 4000.0 &&
            (MotionType != Smooth || FishTargetPos == -1f))
        {
            float below = TrackHeight - FishPos;
            float above = FishPos;
            float spread = Mathf.Min(99f, Difficulty + random.Next(10, 45)) / 100f;
            FishTargetPos = FishPos + random.Next((int)Mathf.Min(-above, below), (int)below) * spread;
        }
        if (MotionType == Floater) FloaterSinkerAcceleration = Mathf.Max(FloaterSinkerAcceleration - 0.01f, -1.5f);
        else if (MotionType == Sinker) FloaterSinkerAcceleration = Mathf.Min(FloaterSinkerAcceleration + 0.01f, 1.5f);
        if (Mathf.Abs(FishPos - FishTargetPos) > 3f && FishTargetPos != -1f)
        {
            float acceleration = (FishTargetPos - FishPos) / (random.Next(10, 30) + (100f - Mathf.Min(100f, Difficulty)));
            FishSpeed += (acceleration - FishSpeed) / 5f;
        }
        else
        {
            FishTargetPos = MotionType == Smooth || random.NextDouble() >= Difficulty / 2000.0 ? -1f
                : FishPos + (random.NextDouble() < 0.5 ? NextFloat(-100, -51) : NextFloat(50, 101));
        }
        if (MotionType == Dart && random.NextDouble() < Difficulty / 1000.0)
            FishTargetPos = FishPos + (random.NextDouble() < 0.5
                ? NextFloat(-100 - (int)Difficulty * 2, -51)
                : NextFloat(50, 101 + (int)Difficulty * 2));
        FishTargetPos = Mathf.Max(-1f, Mathf.Min(FishTargetPos, TrackHeight));
        FishPos += FishSpeed + FloaterSinkerAcceleration;
        if (FishPos > MaxFishPos) FishPos = MaxFishPos;
        else if (FishPos < 0f) FishPos = 0f;

        IsFishInBar = FishPos + 12f <= BarPos - 32f + BarHeight && FishPos - 16f >= BarPos - 32f;
        if (FishPos >= TrackHeight - BarHeight && BarPos >= BarTrackHeight - BarHeight - 4f) IsFishInBar = true;

        bool wasPressed = buttonPressed;
        buttonPressed = isPulling;
        if (!wasPressed && buttonPressed) Sound?.Invoke("fishingRodBend");
        float gravity = buttonPressed ? -0.25f : 0.25f;
        if (buttonPressed && (BarPos == 0f || BarPos == BarTrackHeight - BarHeight)) BarSpeed = 0f;
        if (IsFishInBar)
        {
            bool barbed = Tackle == FishingRodGear.BarbedHook;
            gravity *= barbed ? 0.3f : 0.6f;
            if (barbed) BarSpeed += FishPos + 16f < BarPos + (int)(BarHeight / 2f) ? -0.2f : 0.2f;
        }
        float oldBarPos = BarPos;
        BarSpeed += gravity;
        BarPos += BarSpeed;
        if (BarPos + BarHeight > BarTrackHeight)
        {
            BarPos = BarTrackHeight - BarHeight;
            // The Lead Bobber all but stops the bounce off the bottom.
            BarSpeed = -BarSpeed * 2f / 3f * (Tackle == FishingRodGear.LeadBobber ? 0.1f : 1f);
            if (oldBarPos + BarHeight < BarTrackHeight) Sound?.Invoke("shiny4");
        }
        else if (BarPos < 0f)
        {
            BarPos = 0f;
            BarSpeed = -BarSpeed * 2f / 3f;
            if (oldBarPos > 0f) Sound?.Invoke("shiny4");
        }

        bool treasureInBar = Treasure != null && Treasure.Tick(TickMs, BarPos, BarHeight, random);
        if (IsFishInBar)
        {
            CatchProgress += 1f / 500f;
            ReelRotation += Mathf.PI / 8f;
            FishShake = new Vector2(random.Next(-10, 11) / 10f, random.Next(-10, 11) / 10f);
            BarShake = Vector2.zero;
            ReelLoop = 1;
        }
        // The Treasure Hunter holds the fish while the chest is being reeled in.
        else if (!treasureInBar || Treasure.IsCaught || Tackle != FishingRodGear.TreasureHunter)
        {
            if (FishShake != Vector2.zero)
            {
                Sound?.Invoke("tinyWhip");
                IsPerfect = false;
            }
            fishSizeReductionTimer -= TickMs;
            if (fishSizeReductionTimer <= 0)
            {
                FishSize = Math.Max(MinFishSize, FishSize - 1);
                fishSizeReductionTimer = 800;
            }
            // The very first fish cannot get away; the Trap Bobber and the Training Rod slow its escape.
            if (!FirstCatch)
                CatchProgress -= Tackle == FishingRodGear.TrapBobber || BeginnersRod ? 1f / 500f : 3f / 1000f;
            ReelRotation -= Mathf.PI / Mathf.Max(10f, 200f - Mathf.Abs(FishPos - (BarPos + (int)(BarHeight / 2f))));
            BarShake = new Vector2(random.Next(-10, 11) / 10f, random.Next(-10, 11) / 10f);
            FishShake = Vector2.zero;
            ReelLoop = 2;
        }
        CatchProgress = Mathf.Clamp01(CatchProgress);
        if (CatchProgress <= 0f)
        {
            fadeOut = true;
            everythingShakeTimer = 500f;
            Sound?.Invoke("fishEscape");
            HandledResult = true;
            ReelLoop = 0;
        }
        else if (CatchProgress >= 1f)
        {
            everythingShakeTimer = 500f;
            Sound?.Invoke("jingle1");
            fadeOut = true;
            HandledResult = true;
            ReelLoop = 0;
            if (IsPerfect) SparkleMs = 1500f;
            else if (FishSize == MaxFishSize) FishSize--;
        }
    }
}
