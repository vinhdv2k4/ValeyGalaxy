using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// TargetGame, the fair's slingshot gallery: the farmer stands at (8, 13) of the TargetGame map with a lent slingshot and
/// 999 stones; a second to start ("whistle", "tickTock"), then 50 s of targets crossing five lanes on the original's
/// schedule (basic 1 point, bonus 2, deluxe 5). A basic target lets the stone fly on, the others stop it. An accuracy of
/// 75% or more multiplies the score (x1.5 up to x4); 40 points and more pay star tokens.
/// </summary>
internal sealed class FairShootingGallery : FairMapGame
{
    internal const string MapName = "TargetGame";
    /// <summary>The gallery's slingshot is in hand: its stones cost nothing.</summary>
    internal static bool Lends => Active is FairShootingGallery;

    private const float TickSeconds = 1f / 60f;
    private const int TargetSize = 56;

    private sealed class Target
    {
        public int X, Lane, Type, Speed, PauseX = -1;
        public float Countdown, PauseTime;
        public bool Spawned, Paused, Gone;
        public SpriteRenderer Body;
    }

    private readonly List<Target> targets = new();
    private readonly List<(SlingshotShot Shot, bool[] Scored)> stones = new();
    private Action<int> finished;
    private float tick;
    private int score, shotsFired, successShots, accuracy = -1;
    private GameLocation map;

    protected override string Map => MapName;
    protected override Vector2Int Spot => new(8, 13);
    protected override Vector2 SpotFacing => Vector2.up;
    protected override Vector2Int Booth => new(24, 63);
    protected override float Seconds => 50f;
    protected override bool StandsStill => true;

    internal static void Play(CharacterMotor farmer, Action<int> onFinished) =>
        Begin<FairShootingGallery>(farmer, game => game.finished = onFinished);

    protected override void Lend()
    {
        map = LocationManager.Instance.CurrentLocation;
        GameAudio.PlayMusic("none");
        ItemData slingshot = SlingshotData.Create("weapon_32");
        Inventory.Loan = new InventorySlot { itemData = slingshot, amount = 1, displayName = slingshot.displayName, kind = slingshot.kind };
        AddTargets();
    }

    protected override void TakeBack()
    {
        ItemData slingshot = Inventory != null ? Inventory.Loan?.itemData : null;
        if (slingshot is not SlingshotData) return;
        Inventory.Loan = null;
        Destroy(slingshot);
    }

    protected override void Whistle() => GameAudio.PlayMusic("tickTock");

    /// <summary>A stone left the lent slingshot.</summary>
    internal static void Fired(SlingshotShot shot)
    {
        if (Active is not FairShootingGallery gallery || shot == null) return;
        gallery.shotsFired++;
        gallery.stones.Add((shot, new bool[1]));
    }

    // TargetGame.addTargets, with lanes (y) and speeds (pixels per frame) as in the original.
    private void AddTargets()
    {
        const int near = 448, middle = 320, far = 128, superNear = 576, behind = 832;
        const int medium = 4, slow = 2, fast = 5, bonus = 1, deluxe = 2;
        Row(0, middle, 1500, 5, medium, false);
        Row(4000, near, 1000, 5, medium);
        Row(8000, far, 2000, 5, medium, false, bonus);
        Twins(8000, superNear, 384, 576, fast, 2000, bonus);
        Twins(15000, superNear, 128, 832, medium, 4000, bonus);
        Row(18000, middle, 1500, 5, medium, false);
        Row(21000, near, 1000, 5, medium);
        Twins(25000, behind, 128, 832, fast, 1500, deluxe);
        Row(27000, superNear, 500, 8, slow);
        Row(28000, near, 500, 8, slow);
        Row(29000, middle, 500, 8, slow);
        Row(30000, far, 500, 8, slow);
        Twins(36000, behind, 128, 832, fast, 2000, deluxe);
        Row(41000, middle, 1500, 5, medium, false);
        Row(42000, near, 1000, 5, medium);
        Row(43000, far, 1000, 4, medium, false);

        void Row(int delay, int lane, int between, int count, int speed, bool fromRight = true, int type = 0)
        {
            for (int i = 0; i < count; i++) Add(delay + i * between, lane, type, speed, fromRight, -1, 0);
        }

        // Two targets enter from both sides, wait at mirrored spots, then turn back.
        void Twins(int delay, int lane, int leftPause, int rightPause, int speed, int pause, int type)
        {
            Add(delay, lane, type, speed, false, leftPause, pause);
            Add(delay, lane, type, speed, true, rightPause, pause);
        }

        void Add(int delay, int lane, int type, int speed, bool fromRight, int pauseX, int pauseTime)
        {
            var body = new GameObject("Target").AddComponent<SpriteRenderer>();
            body.transform.SetParent(map.transform, false);
            // Drawn without a scale: 14 pixels of the sheet on 56 of the map.
            body.sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors, 289, 1184 + type * 16, 14, 14, new Vector2(0f, 1f));
            body.sortingOrder = WorldSortOrder.LayerFront - 1;
            body.enabled = false;
            targets.Add(new Target
            {
                X = fromRight ? 960 : 0, Lane = lane, Type = type, Speed = fromRight ? -speed : speed,
                Countdown = delay, PauseX = pauseX, PauseTime = pauseTime, Body = body
            });
        }
    }

    protected override void Play()
    {
        // TargetGame.receiveKeyPress: the menu key gives up, with nothing won.
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
        {
            GameAudio.Play("fishEscape");
            score = -1;
            GoBack();
            return;
        }
        for (tick += Time.unscaledDeltaTime; tick >= TickSeconds; tick -= TickSeconds) Step();
        Hit();
        Vector3 corner = WorldSprite.Corner(map);
        foreach (Target target in targets)
        {
            if (target.Body == null) continue;
            target.Body.enabled = target.Spawned && !target.Gone;
            target.Body.transform.position = corner + new Vector3(target.X, -target.Lane, 0f) / 64f;
        }
    }

    // TargetGame.Target.update.
    private void Step()
    {
        const float elapsed = 1000f / 60f;
        foreach (Target target in targets)
        {
            if (target.Gone) continue;
            if (!target.Spawned)
            {
                target.Countdown -= elapsed;
                if (target.Countdown > 0f) continue;
                target.Spawned = true;
            }
            if (target.Paused)
            {
                target.PauseTime -= elapsed;
                if (target.PauseTime <= 0f) { target.Speed = -target.Speed; target.Paused = false; target.PauseX = -1; }
            }
            else
            {
                target.X += target.Speed;
                if (target.PauseX != -1 && Mathf.Abs(target.PauseX - target.X) <= Mathf.Abs(target.Speed)) target.Paused = true;
            }
            if (target.X < 0 || target.X + TargetSize > 960 + 64) target.Gone = true;
        }
    }

    private void Hit()
    {
        Vector3 corner = WorldSprite.Corner(map);
        for (int i = stones.Count - 1; i >= 0; i--)
        {
            var (shot, scored) = stones[i];
            if (shot == null) { stones.RemoveAt(i); continue; }
            Vector3 from = shot.transform.position - corner;
            // Projectile.getBoundingBox: 29 px about the stone's middle.
            var box = new Rect(from.x * 64f - 14.5f, -from.y * 64f - 14.5f, 29f, 29f);
            foreach (Target target in targets)
            {
                if (target.Gone || !target.Spawned || !box.Overlaps(new Rect(target.X, target.Lane, TargetSize, TargetSize))) continue;
                Shatter(target);
                if (!scored[0]) { successShots++; scored[0] = true; }
                if (target.Type == 0) continue;
                shot.Stop();
                stones.RemoveAt(i);
                break;
            }
        }
    }

    private void Shatter(Target target)
    {
        target.Gone = true;
        int points = target.Type switch { 1 => 2, 2 => 5, _ => 1 };
        score += points;
        GameAudio.Play(target.Type == 0 ? "breakingGlass" : "potterySmash");
        var pieces = WorldSprite.Add(map, StardewUiAtlas.Cursors, new RectInt(304, 1183 + target.Type * 16, 16, 16), new Vector2(target.X - 4f, target.Lane - 4f));
        if (pieces != null) { pieces.Frames = 3; pieces.FrameMs = 60f; }
        DamageNumbers.Show(WorldSprite.Corner(map) + new Vector3(target.X + 28f, -target.Lane - 28f, 0f) / 64f, points, false);
    }

    /// <summary>The first shot is not counted, as in the original.</summary>
    private int Accuracy => shotsFired == 1 ? 0 : (int)(Mathf.Max(0f, (float)Math.Round(successShots / (float)(shotsFired - 1), 2)) * 100f);

    protected override void ShowResults()
    {
        GameAudio.RefreshLocationMusic();
        if (score < 0) { Destroy(gameObject); return; }
        accuracy = shotsFired == 0 ? 0 : Accuracy;
        float bonus = accuracy >= 100 ? 4f : accuracy >= 95 ? 3f : accuracy >= 90 ? 2.5f : accuracy >= 85 ? 2f : accuracy >= 75 ? 1.5f : 0f;
        int before = score;
        if (bonus > 0f) score = (int)(score * bonus);
        int tokens = score < 40 ? 0 : (int)((score * 2 - 30) / 10 * 2.5) * 2;
        if (tokens > 280) tokens = 500;
        var total = new FairGameResults.Line { At = 16000f, Text = $"Điểm: {before}", Sound = "smallSelect" };
        FairGameResults.Show(16100f, new[]
        {
            total,
            new FairGameResults.Line { At = 14000f, Down = 48f, Text = $"Độ chính xác: {accuracy}% ({successShots}/{shotsFired})", Sound = "smallSelect" },
            new FairGameResults.Line
            {
                At = 11000f, Down = 48f, Text = bonus > 1f ? $"Thưởng chính xác: x{bonus:0.#}" : "Không có thưởng chính xác.",
                Sound = bonus > 0f ? "newArtifact" : "smallSelect", Color = bonus > 1f ? Color.yellow : Color.red,
                Shown = () => { total.Text = $"Điểm: {score}"; if (bonus > 1f) total.Color = Color.green; }
            },
            FairGameResults.Tokens(9000f, tokens, () => finished?.Invoke(score))
        }, () => Destroy(gameObject));
    }

    protected override void OnDestroy()
    {
        TakeBack();
        foreach (Target target in targets) if (target.Body != null) Destroy(target.Body.gameObject);
        base.OnDestroy();
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || Now is not (Phase.Starting or Phase.Playing or Phase.Ending)) return;
        Matrix4x4 previous = HudCanvas.Begin(-10);
        float left = Now == Phase.Starting ? Seconds : Now == Phase.Ending ? 0f : Timer;
        FairGameResults.Border(new Vector2(32f, 32f), $"Điểm: {score}", Color.white, Color.black);
        FairGameResults.Border(new Vector2(32f, 64f), $"Thời gian: {(int)Mathf.Max(0f, left)}", Color.white, Color.black);
        if (shotsFired > 1) FairGameResults.Border(new Vector2(32f, 96f), $"Độ chính xác: {Accuracy}%", Color.white, Color.black);
        HudCanvas.End(previous);
    }
}

/// <summary>
/// WheelSpinGame: a second, then the arrow spins and slows by the original's numbers to the colour the server drew (orange
/// from π/2 to 3π/2, green the rest), with a "Cowboy_gunshot" each quarter turn; the result sparkles over the wheel.
/// </summary>
internal sealed class FairWheelSpin : MonoBehaviour
{
    internal static bool IsOpen => active != null;
    private static FairWheelSpin active;
    private void OnEnable() => active = this;
    private void OnDisable() { if (active == this) active = null; }

    private const double Deceleration = 0.000628318530717959;
    private readonly MenuTicks clock = new();
    private double rotation, velocity;
    private float delay = 60f, pending;
    private bool won, done;
    private SparklingText result;
    private Action finished;

    /// <param name="green">Where the server's arrow stopped.</param>
    internal static void Play(bool green, bool won, Action onFinished)
    {
        var spin = new GameObject("Wheel Spin").AddComponent<FairWheelSpin>();
        spin.finished = onFinished;
        spin.won = won;
        // π/16 + 0-14 x π/256, and π/64 more half the time: one of the thirty that ends on the colour.
        var speeds = new List<double>();
        for (int i = 0; i < 30; i++)
        {
            double speed = Math.PI / 16 + i % 15 * Math.PI / 256 + (i >= 15 ? Math.PI / 64 : 0);
            if (StopsOnGreen(speed) == green) speeds.Add(speed);
        }
        spin.velocity = speeds.Count > 0 ? speeds[UnityEngine.Random.Range(0, speeds.Count)] : Math.PI / 16;
    }

    private static bool StopsOnGreen(double speed)
    {
        double angle = 0;
        for (speed -= Deceleration; speed > 0; speed -= Deceleration) angle = (angle + speed) % (2 * Math.PI);
        return !(angle > Math.PI / 2 && angle <= 3 * Math.PI / 2);
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        float ticks = clock.Next();
        Matrix4x4 previous = HudCanvas.Begin(-60);
        StardewUiAtlas.DrawFade(0.5f);
        float x = (int)(HudCanvas.Width / 2f) - 320f, y = (int)(HudCanvas.Height / 2f) - 224f;
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y, 640f, 448f), new Rect(128, 1184, 160, 112));
        Matrix4x4 matrix = GUI.matrix;
        GUI.matrix = matrix * Matrix4x4.TRS(new Vector3(x + 320f, y + 228f, 0f), Quaternion.Euler(0f, 0f, (float)rotation * Mathf.Rad2Deg), Vector3.one);
        StardewUiAtlas.DrawCursorsSprite(new Rect(-16f, -60f, 32f, 64f), new Rect(120, 1234, 8, 16));
        GUI.matrix = matrix;
        result?.Draw(new Vector2(x + 320f - result.Width, y - 64f));
        HudCanvas.End(previous);
        Advance(ticks);
    }

    private void Advance(float ticks)
    {
        if (delay > 0f)
        {
            delay -= ticks;
            if (delay <= 0f) GameAudio.Play("cowboy_monsterhit");
            return;
        }
        for (pending += ticks; pending >= 1f && !done; pending--)
        {
            velocity -= Deceleration;
            if (velocity <= 0)
            {
                done = true;
                GameAudio.Play(won ? "reward" : "fishEscape");
                result = won ? new SparklingText("Bạn thắng!", Color.green, Color.white) : new SparklingText("Bạn thua...", Color.red, Color.clear);
                break;
            }
            double before = rotation % (Math.PI / 2);
            rotation += velocity;
            if (before > rotation % (Math.PI / 2)) GameAudio.Play("Cowboy_gunshot");
            rotation %= 2 * Math.PI;
        }
        if (result == null || result.Advance(ticks)) return;
        result = null;
        InputController.SuppressWorldUseAfterModal();
        var end = finished;
        finished = null;
        Destroy(gameObject);
        end?.Invoke();
    }
}
