using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// StrengthGame at the Stardew Valley Fair: the bar on the pole (world pixels 2008, 3624; 20 x 136) swings 0-100 by 3 or
/// 4 points a tick. A click turns the farmer right and swings the hammer (FarmerSprite.animateOnce(168, 80, 8)); the bar
/// keeps moving until the hammer lands (afterSwingAnimation, 640 ms), then "hammer" plays with a puff at (30, 56).
/// 99 or more rings the bell: "getNewSpecialItem" 500 ms later with an orange bar and sparkles, and a star token after
/// 2 s. A miss fades the bar and says how strong that was after 1 s ("dwop"); a hit under 2 is so weak it is paid too.
/// </summary>
internal sealed class FairStrengthGame : MonoBehaviour
{
    internal static bool IsOpen => active != null;
    private static FairStrengthGame active;
    private void OnEnable() => active = this;
    private void OnDisable() { if (active == this) active = null; }

    private const float Frame = 1f / 60f, SwingSeconds = 8 * 0.08f;
    private const float BarX = 2008f, BarBottom = 3624f, BarWidth = 20f, BarHeight = 136f;

    // StrengthGame.cs.11701 .. 11661, weakest first, each for the powers up to the number (the texts are not in this
    // repository: ours).
    private static readonly (int Most, string Like)[] Strengths =
    {
        (3, "con muỗi"), (5, "con kiến"), (7, "con ruồi"), (9, "con ốc sên"), (11, "con giun"), (13, "con sâu"), (15, "con nòng nọc"),
        (17, "con thạch sùng"), (19, "con ếch"), (21, "con chuột nhắt"), (23, "con chim sẻ"), (25, "con dơi"), (27, "con sóc"),
        (29, "con chuột đồng"), (31, "con gà con"), (33, "con vịt"), (35, "con quạ"), (37, "con thỏ"), (39, "con gà mái"),
        (41, "con mèo con"), (43, "con ngỗng"), (45, "con nhím"), (47, "con mèo"), (49, "con cáo"), (51, "con chó con"),
        (53, "con rái cá"), (55, "con gà tây"), (59, "con chó"), (63, "con dê"), (68, "con cừu"), (72, "con lợn"), (76, "con nai"),
        (79, "con lừa"), (81, "con sói"), (83, "con báo"), (86, "con bò"), (89, "con ngựa"), (90, "con hổ"), (92, "con sư tử"),
        (96, "con gấu"), (98, "con voi")
    };

    private static Sprite block;
    private GameLocation map;
    private SpriteRenderer bar;
    private float power, speed, frameTimer, alpha = 1f;
    private bool clicked, landed, victorySound;
    private float clickedAt, endTimer;
    private Action<bool> finished;
    private CharacterMotor farmer;

    internal static void Play(CharacterMotor farmer, Action<bool> onFinished)
    {
        var game = new GameObject("Strength Game").AddComponent<FairStrengthGame>();
        game.finished = onFinished;
        game.farmer = farmer;
        game.map = LocationManager.Instance?.CurrentLocation;
        game.speed = UnityEngine.Random.Range(3, 5);
        game.bar = game.gameObject.AddComponent<SpriteRenderer>();
        if (block == null) block = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), Vector2.zero, 4f);
        game.bar.sprite = block;
        game.bar.sortingOrder = WorldSortOrder.LayerFront + 30;
        if (game.map != null) game.transform.position = WorldSprite.Corner(game.map) + new Vector3(BarX, -BarBottom, 0f) / 64f;
        game.DrawBar();
        GameAudio.Play("cowboy_monsterhit");
    }

    private bool Won => power >= 99f;

    private void DrawBar()
    {
        transform.localScale = new Vector3(BarWidth / 64f, power / 100f * BarHeight / 64f, 1f);
        // barColor: red, and orange once the bell rings.
        Color color = victorySound ? new Color(1f, 165f / 255f, 0f) : Color.red;
        color.a = alpha;
        bar.color = color;
    }

    private void Update()
    {
        if (landed)
        {
            endTimer -= Time.unscaledDeltaTime;
            if (Won && endTimer < 1.5f)
            {
                if (!victorySound)
                {
                    victorySound = true;
                    GameAudio.Play("getNewSpecialItem");
                }
                if (UnityEngine.Random.value < 0.08f * Time.unscaledDeltaTime * 60f &&
                    WorldSprite.AddRow(map, UnityEngine.Random.Range(10, 12), new Vector2(31f, 55f) * 64f +
                        new Vector2(UnityEngine.Random.Range(-64, 64), UnityEngine.Random.Range(-64, 64))) is { } sparkle)
                    sparkle.Tint = Color.yellow;
            }
            else if (!Won) alpha = Mathf.Max(0f, alpha - 0.02f * 60f * Time.unscaledDeltaTime);
            DrawBar();
            if (endTimer <= 0f) Finish();
            return;
        }
        // The original steps once per 60 fps frame, also while the hammer is in the air.
        for (frameTimer += Time.unscaledDeltaTime; frameTimer >= Frame; frameTimer -= Frame)
        {
            power += speed;
            if (power > 100f) { power = 100f; speed = -speed; }
            else if (power < 0f) { power = 0f; speed = -speed; }
        }
        DrawBar();
        if (clicked)
        {
            if (Time.unscaledTime - clickedAt < SwingSeconds) return;
            landed = true;
            endTimer = Won ? 2f : 1f;
            GameAudio.Play("hammer");
            WorldSprite.AddRow(map, 46, new Vector2(30f, 56f) * 64f);
            return;
        }
        bool hit = Mouse.current?.leftButton.wasPressedThisFrame == true ||
                   GameKeys.Pressed(GameKey.UseTool) ||
                   Keyboard.current?.enterKey.wasPressedThisFrame == true;
        if (!hit) return;
        clicked = true;
        clickedAt = Time.unscaledTime;
        if (farmer == null) return;
        farmer.SetMovement(Vector2.zero);
        farmer.FaceTowards(Vector2.right);
        // CurrentToolIndex 107 is past the inventory: the swing is drawn with empty hands.
        if (farmer.TryGetComponent(out PlayerAppearance appearance)) appearance.EmptyHanded = true;
        if (farmer.TryGetComponent(out PlayerAnimationController animation)) animation.Play(FarmerAnimationAction.Tool);
    }

    private void Finish()
    {
        bool token = Won || power < 2f;
        GameAudio.Play(token ? "purchase" : "dwop");
        string text = Won ? "Reng! Bạn thắng 1 Star Token."
            : power < 2f ? "Bạn... yếu đến mức khó tin! Thật là một thành tích. Đây, 1 Star Token an ủi."
            : "Sức mạnh: " + Array.Find(Strengths, band => power <= band.Most).Like + "!";
        var done = finished;
        finished = null;
        Destroy(gameObject);
        done?.Invoke(token);
        NpcConversation.ShowNotice(text);
    }

    private void OnDestroy()
    {
        if (farmer != null && farmer.TryGetComponent(out PlayerAppearance appearance)) appearance.EmptyHanded = false;
    }
}

/// <summary>
/// What the fishing and slingshot games show after they end: the lines come one after the other over a black screen, each
/// with its sound; a click brings the next one at once, and the last second fades. The reward is asked for at its line.
/// </summary>
internal sealed class FairGameResults : MonoBehaviour
{
    internal sealed class Line
    {
        internal float At, Down;
        internal string Text, Sound;
        internal Color Color = Color.white;
        internal bool Glows;
        internal Action Shown;
    }

    internal static bool IsOpen => active != null;
    private static FairGameResults active;

    private Line[] lines;
    private float timer;
    private int shown;
    private Action finished;

    /// <summary>showResultsTimer in ms; each line comes as the timer falls to its own.</summary>
    internal static void Show(float timer, Line[] lines, Action finished)
    {
        var results = new GameObject("Fair Results").AddComponent<FairGameResults>();
        active = results;
        results.timer = timer;
        results.lines = lines;
        results.finished = finished;
    }

    private void OnDestroy() { if (active == this) active = null; }

    private void Update()
    {
        if (Mouse.current?.leftButton.wasPressedThisFrame == true || GameKeys.Pressed(GameKey.UseTool))
        {
            if (shown < lines.Length) timer = Mathf.Min(timer, lines[shown].At + 1f);
            else if (timer > 1500f)
            {
                timer = 1500f;
                GameAudio.Play("smallSelect");
            }
        }
        timer -= Time.unscaledDeltaTime * 1000f;
        while (shown < lines.Length && timer <= lines[shown].At)
        {
            Line line = lines[shown++];
            GameAudio.Play(line.Sound);
            line.Shown?.Invoke();
        }
        if (timer > 0f) return;
        InputController.SuppressWorldUseAfterModal();
        Destroy(gameObject);
        finished?.Invoke();
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        Matrix4x4 previous = HudCanvas.Begin(-62);
        StardewUiAtlas.DrawFade(1f);
        var at = new Vector2(HudCanvas.Width / 2f - 128f, HudCanvas.Height / 2f - 64f);
        for (int i = 0; i < shown; i++)
        {
            Line line = lines[i];
            at.y += line.Down;
            Color edge = GameText.TextColor;
            if (line.Glows)
            {
                float strength = Mathf.Clamp01((timer - 2000f) / 4000f);
                for (int n = 0; n < 3; n++)
                    Border(at + new Vector2(UnityEngine.Random.Range(-1, 2), UnityEngine.Random.Range(-1, 2)) * 8f, line.Text,
                        line.Color, edge, 0.3f * strength);
            }
            Border(at, line.Text, line.Color, edge, 1f);
        }
        FairTokenHud.DrawCount();
        HudCanvas.End(previous);
    }

    /// <summary>Game1.drawWithBorder.</summary>
    internal static void Border(Vector2 at, string text, Color color, Color edge, float alpha = 1f)
    {
        GameText.DrawAt(at + Vector2.left * 2f, text, GameText.Face.Dialogue, edge, GameText.Shadow.None, 1f, alpha);
        GameText.DrawAt(at + Vector2.right * 2f, text, GameText.Face.Dialogue, edge, GameText.Shadow.None, 1f, alpha);
        GameText.DrawAt(at + Vector2.up * 2f, text, GameText.Face.Dialogue, edge, GameText.Shadow.None, 1f, alpha);
        GameText.DrawAt(at + Vector2.down * 2f, text, GameText.Face.Dialogue, edge, GameText.Shadow.None, 1f, alpha);
        GameText.DrawAt(at, text, GameText.Face.Dialogue, color, GameText.Shadow.None, 1f, alpha);
    }

    /// <summary>The last line of both games: the star tokens won, or none.</summary>
    internal static Line Tokens(float at, int tokens, Action claim) => new()
    {
        At = at, Down = 64f, Sound = tokens > 0 ? "reward" : "fishEscape", Color = tokens > 0 ? new Color32(135, 206, 235, 255) : Color.red,
        Text = tokens > 0 ? $"Star Token: +{tokens}" : "Không có Star Token.", Glows = tokens > 0, Shown = claim
    };
}

/// <summary>
/// The two games played on a map of their own (FishingGame, TargetGame): the farmer goes there behind a fade, the view
/// stands still on the map's middle, and afterwards they are back in front of the booth.
/// </summary>
internal abstract class FairMapGame : MonoBehaviour
{
    internal static FairMapGame Active { get; private set; }
    internal static bool IsRunning => Active != null;
    /// <summary>TargetGame.receiveKeyPress halts the farmer; the fishing game lets them walk along the tank.</summary>
    internal static bool HoldsFarmer => Active != null && Active.StandsStill;

    protected enum Phase { GoingIn, Starting, Playing, Ending, GoingBack, Results }

    protected CharacterMotor Farmer;
    protected PlayerInventory Inventory;
    protected Phase Now = Phase.GoingIn;
    protected float Timer = 1f;
    private string fairMap;
    private Transform view;

    protected abstract string Map { get; }
    protected abstract Vector2Int Spot { get; }
    protected abstract Vector2 SpotFacing { get; }
    /// <summary>The tile in front of the booth, facing down.</summary>
    protected abstract Vector2Int Booth { get; }
    protected abstract float Seconds { get; }
    protected virtual bool StandsStill => Now != Phase.Playing;

    /// <summary>The thing lent goes into the farmer's hands.</summary>
    protected abstract void Lend();
    protected abstract void TakeBack();
    protected virtual void Whistle() { }
    protected virtual void Play() { }
    /// <summary>The time is up: false while the game waits for a last fish.</summary>
    protected virtual bool CanEnd => true;
    protected abstract void ShowResults();

    protected static void Begin<T>(CharacterMotor farmer, Action<T> set) where T : FairMapGame
    {
        var locations = LocationManager.Instance;
        if (Active != null || locations == null || farmer == null) return;
        var game = new GameObject(typeof(T).Name).AddComponent<T>();
        DontDestroyOnLoad(game.gameObject);
        Active = game;
        game.Farmer = farmer;
        game.Inventory = farmer.GetComponent<PlayerInventory>();
        game.fairMap = locations.CurrentLocation?.LocationName;
        set(game);
        locations.WarpFarmer(game.Map, game.Spot.x, game.Spot.y, game.SpotFacing);
    }

    private static bool Arrived(string map)
    {
        var locations = LocationManager.Instance;
        return locations != null && !locations.IsWarping && locations.CurrentLocation?.LocationName == map;
    }

    private void LateUpdate()
    {
        if (LocationManager.Instance == null || Farmer == null) { Destroy(gameObject); return; }
        switch (Now)
        {
            case Phase.GoingIn:
                if (!Arrived(Map)) return;
                Now = Phase.Starting;
                LookAtMiddle();
                Lend();
                return;
            case Phase.Starting:
                Timer -= Time.unscaledDeltaTime;
                if (Timer > 0f) return;
                GameAudio.Play("whistle");
                Whistle();
                Now = Phase.Playing;
                Timer = Seconds;
                return;
            case Phase.Playing:
                Timer -= Time.unscaledDeltaTime;
                Play();
                if (Now != Phase.Playing || Timer > 0f || !CanEnd) return;
                GameAudio.Play("whistle");
                TakeBack();
                Now = Phase.Ending;
                Timer = 1f;
                return;
            case Phase.Ending:
                Timer -= Time.unscaledDeltaTime;
                if (Timer <= 0f) GoBack();
                return;
            case Phase.GoingBack:
                if (!Arrived(fairMap)) return;
                Now = Phase.Results;
                ShowResults();
                return;
        }
    }

    private void LookAtMiddle()
    {
        GameLocation map = LocationManager.Instance.CurrentLocation;
        var back = map.transform.Find("Back")?.GetComponent<UnityEngine.Tilemaps.Tilemap>();
        if (back == null) return;
        view = new GameObject("Game View").transform;
        view.SetParent(map.transform, false);
        view.position = back.transform.TransformPoint(back.localBounds.center);
        LocationManager.Instance.SetCutsceneCameraTarget(view);
        LocationManager.Instance.SnapCutsceneCamera();
    }

    protected void GoBack()
    {
        TakeBack();
        Now = Phase.GoingBack;
        LocationManager.Instance.SetCutsceneCameraTarget(null);
        if (view != null) Destroy(view.gameObject);
        LocationManager.Instance.WarpFarmer(fairMap, Booth.x, Booth.y, Vector2.down);
    }

    protected virtual void OnDestroy()
    {
        if (Active == this) Active = null;
        if (view == null) return;
        LocationManager.Instance?.SetCutsceneCameraTarget(null);
        Destroy(view.gameObject);
    }
}

/// <summary>
/// FishingGame: from (14, 7) facing left, a second to start, then 100 s with a lent rod (bait and Dressed Spinner, no
/// energy spent) in the tank. Each fish adds its size + 5 points (Event.caughtFish), each perfect reel 10 more at the end
/// (Event.perfectFishing), and 3 fish with 3 perfects double it all. A fish on the bar when the whistle blows is still
/// landed. (score + 5) / 10 x 6 x 2 star tokens from 10 points on.
/// </summary>
internal sealed class FairFishingGame : FairMapGame
{
    internal const string MapName = "FishingGame";

    private FishingController fishing;
    private Action<int> finished;
    private int score, fishCaught, perfections;

    protected override string Map => MapName;
    protected override Vector2Int Spot => new(14, 7);
    protected override Vector2 SpotFacing => Vector2.left;
    protected override Vector2Int Booth => new(24, 71);
    protected override float Seconds => 100f;
    // FishingGame.tick: not while the bar is open, nor with the rod in use unless the line only lies in the water.
    protected override bool CanEnd => fishing == null || fishing.State is FishingController.FishingState.Inactive or
        FishingController.FishingState.Waiting or FishingController.FishingState.Biting;

    internal static void Play(FishingController fishing, CharacterMotor farmer, Action<int> onFinished) =>
        Begin<FairFishingGame>(farmer, game =>
        {
            game.fishing = fishing;
            game.finished = onFinished;
        });

    protected override void Lend() => fishing.BeginLoan("object_690", FishingRodGear.DressedSpinner, true, OnCatch);
    protected override void TakeBack() { if (fishing != null) fishing.EndLoan(); }

    protected override void Play()
    {
        // The menu key gives a hooked fish up (BobberBar); with none it ends the game.
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true && fishing.State != FishingController.FishingState.Minigame) Timer = 0f;
    }

    private void OnCatch(int size, bool perfect)
    {
        score += size > 0 ? size + 5 : 1;
        if (size > 0) fishCaught++;
        if (perfect) perfections++;
    }

    protected override void ShowResults()
    {
        int before = score, bonus = perfections * 10;
        score += bonus;
        if (bonus > 0 && fishCaught >= 3 && perfections >= 3)
        {
            bonus += score;
            score *= 2;
        }
        int tokens = score >= 10 ? (score + 5) / 10 * 6 * 2 : 0;
        var total = new FairGameResults.Line { At = 11000f, Text = $"Điểm: {before}", Sound = "smallSelect" };
        FairGameResults.Show(11100f, new[]
        {
            total,
            new FairGameResults.Line { At = 9000f, Down = 48f, Text = $"Số cá: {fishCaught}", Sound = "smallSelect" },
            new FairGameResults.Line
            {
                At = 7000f, Down = 48f, Text = bonus > 1 ? $"Thưởng câu hoàn hảo: +{bonus}" : "Không có điểm thưởng hoàn hảo.",
                Sound = bonus > 0 ? "newArtifact" : "smallSelect", Color = bonus > 1 ? Color.yellow : Color.red,
                Shown = () => { total.Text = $"Điểm: {score}"; if (bonus > 0) total.Color = Color.green; }
            },
            FairGameResults.Tokens(5000f, tokens, () => finished?.Invoke(score))
        }, () => Destroy(gameObject));
    }

    protected override void OnDestroy()
    {
        TakeBack();
        base.OnDestroy();
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || Now is not (Phase.Starting or Phase.Playing or Phase.Ending)) return;
        Matrix4x4 previous = HudCanvas.Begin(-10);
        int seconds = (int)Mathf.Max(0f, Now == Phase.Starting ? Seconds : Now == Phase.Ending ? 0f : Timer);
        GameText.DrawAt(new Vector2(16f, 64f), $"Thời gian: {seconds / 60}:{seconds % 60:00}", GameText.Face.Dialogue, Color.white, GameText.Shadow.None);
        GameText.DrawAt(new Vector2(16f, 32f), $"Điểm: {score}", GameText.Face.Dialogue, Color.white, GameText.Shadow.None);
        HudCanvas.End(previous);
    }
}

/// <summary>The star token count in the corner while at the fair (Event.drawAfterMap for "fair").</summary>
internal sealed class FairTokenHud : MonoBehaviour
{
    private static readonly Rect StarToken = new(338, 400, 8, 8);
    private OnlineGameState online;

    internal static void Show(GameLocation fair)
    {
        if (fair == null || fair.GetComponent<FairTokenHud>() != null) return;
        fair.gameObject.AddComponent<FairTokenHud>().online = UnityEngine.Object.FindFirstObjectByType<OnlineGameState>();
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || FairGameResults.IsOpen || LocationManager.Instance?.CurrentLocation?.gameObject != gameObject) return;
        Matrix4x4 previous = HudCanvas.Begin(HudCanvas.BarsDepth);
        DrawCount(online);
        HudCanvas.End(previous);
    }

    internal static void DrawCount() => DrawCount(LocationManager.LocalFarmerComponent<OnlineGameState>());

    private static void DrawCount(OnlineGameState online)
    {
        int tokens = online?.Snapshot?.dailyEvents?.starTokens ?? 0;
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(new Rect(16f, 16f, 128f + (tokens > 999 ? 16f : 0f), 64f), Texture2D.whiteTexture);
        GUI.color = previous;
        StardewUiAtlas.DrawCursorsSprite(new Rect(32f, 32f, 32f, 32f), StarToken);
        FairGameResults.Border(new Vector2(72f, 29f), tokens.ToString(), Color.white, Color.black);
    }
}
