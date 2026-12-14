using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// TargetGame, the fair's slingshot gallery: 50 seconds of targets crossing five lanes on the
/// original schedule (basic 1 point, bonus 2, deluxe 5). Stones fly from the farmer towards the
/// click; a basic target lets the stone fly on, the others stop it. Accuracy of 75% or more
/// multiplies the score (x1.5 up to x4).
/// </summary>
internal sealed class FairShootingGallery : MonoBehaviour
{
    internal static bool IsOpen => active != null;
    private static FairShootingGallery active;
    private void OnEnable() => active = this;
    private void OnDisable() { if (active == this) active = null; }

    private const float Width = 1024f, Height = 960f, FrameSeconds = 1f / 60f;
    private const int TargetSize = 56, StoneSpeed = 22;
    private static readonly Vector2 Shooter = new(512f, 880f);

    private sealed class Target
    {
        public float X;
        public int Lane, Type, Speed, Countdown, PauseX = -1, PauseTime;
        public bool Spawned, Paused, Gone;
    }

    private sealed class Stone
    {
        public Vector2 Position, Velocity;
        public bool Scored;
    }

    private readonly List<Target> targets = new();
    private readonly List<Stone> stones = new();
    private readonly List<(Vector2 At, int Type, float Born)> shatters = new();
    private Action<int> finished;
    private float startTimer = 1f, gameTimer = 50f, frameTimer, resultsUntil = -1f;
    private int score, shotsFired, successShots;
    private float multiplier = 1f;
    private Sprite stoneSprite;

    internal static void Play(Action<int> onFinished)
    {
        var game = new GameObject("Slingshot Game").AddComponent<FairShootingGallery>();
        game.finished = onFinished;
        game.stoneSprite = ItemData.CreateAtlasSprite(Resources.Load<Texture2D>("Maps/springobjects"), 390);
        game.AddTargets();
    }

    // TargetGame.addTargets, with lanes (y) and speeds (pixels per frame) as in the original.
    private void AddTargets()
    {
        const int near = 448, middle = 320, far = 128, superNear = 576, behind = 832;
        const int medium = 4, slow = 2, fast = 5, basic = 0, bonus = 1, deluxe = 2;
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
        _ = basic;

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

        void Add(int delay, int lane, int type, int speed, bool fromRight, int pauseX, int pauseTime) =>
            targets.Add(new Target
            {
                X = fromRight ? 960 : 0, Lane = lane, Type = type, Speed = fromRight ? -speed : speed,
                Countdown = delay, PauseX = pauseX, PauseTime = pauseTime
            });
    }

    private void Update()
    {
        if (resultsUntil > 0f)
        {
            if (Time.unscaledTime < resultsUntil && Keyboard.current?.escapeKey.wasPressedThisFrame != true) return;
            var done = finished;
            finished = null;
            Destroy(gameObject);
            done?.Invoke(score);
            return;
        }
        if (startTimer > 0f)
        {
            startTimer -= Time.unscaledDeltaTime;
            if (startTimer <= 0f) GameAudio.Play("whistle");
            return;
        }
        gameTimer -= Time.unscaledDeltaTime;
        if (Mouse.current?.leftButton.wasPressedThisFrame == true) Shoot();
        for (frameTimer += Time.unscaledDeltaTime; frameTimer >= FrameSeconds; frameTimer -= FrameSeconds) Step();
        if (gameTimer <= 0f) ShowResults();
    }

    private void Shoot()
    {
        // Input System positions start at the bottom left; the GUI canvas starts at the top left.
        Vector2 screen = Mouse.current.position.ReadValue();
        Vector2 aim = ToCanvas(new Vector2(screen.x, Screen.height - screen.y));
        Vector2 direction = aim - Shooter;
        if (direction.sqrMagnitude < 1f) return;
        stones.Add(new Stone { Position = Shooter, Velocity = direction.normalized * StoneSpeed });
        shotsFired++;
        GameAudio.Play("slingshot");
    }

    // One 60 fps frame of TargetGame.Target.update and the stones in flight.
    private void Step()
    {
        int elapsed = Mathf.RoundToInt(FrameSeconds * 1000f);
        foreach (var target in targets)
        {
            if (target.Gone) continue;
            if (!target.Spawned)
            {
                target.Countdown -= elapsed;
                if (target.Countdown <= 0) target.Spawned = true;
                else continue;
            }
            if (target.Paused)
            {
                target.PauseTime -= elapsed;
                if (target.PauseTime <= 0) { target.Speed = -target.Speed; target.Paused = false; target.PauseX = -1; }
            }
            else
            {
                target.X += target.Speed;
                if (target.PauseX != -1 && Mathf.Abs(target.PauseX - target.X) <= Mathf.Abs(target.Speed)) target.Paused = true;
            }
            if (target.X < 0 || target.X + TargetSize > 960 + 64) target.Gone = true;
        }
        for (int i = stones.Count - 1; i >= 0; i--)
        {
            var stone = stones[i];
            stone.Position += stone.Velocity;
            bool stopped = stone.Position.x < -32 || stone.Position.x > Width + 32 || stone.Position.y < -32;
            foreach (var target in targets)
            {
                if (stopped || target.Gone || !target.Spawned) continue;
                if (!new Rect(target.X, target.Lane, TargetSize, TargetSize).Contains(stone.Position)) continue;
                target.Gone = true;
                score += target.Type switch { 1 => 2, 2 => 5, _ => 1 };
                if (!stone.Scored) { successShots++; stone.Scored = true; }
                shatters.Add((new Vector2(target.X - 4, target.Lane - 4), target.Type, Time.unscaledTime));
                GameAudio.Play(target.Type == 0 ? "breakingGlass" : "potterySmash");
                // A basic target shatters and lets the stone fly on; the others stop it.
                if (target.Type != 0) stopped = true;
            }
            if (stopped) stones.RemoveAt(i);
        }
    }

    private int Accuracy => shotsFired > 1 ? Mathf.RoundToInt(Mathf.Max(0f, successShots / (float)(shotsFired - 1)) * 100f)
        : shotsFired == 1 ? successShots * 100 : 0;

    private void ShowResults()
    {
        int accuracy = Accuracy;
        multiplier = accuracy >= 100 ? 4f : accuracy >= 95 ? 3f : accuracy >= 90 ? 2.5f : accuracy >= 85 ? 2f : accuracy >= 75 ? 1.5f : 1f;
        score = (int)(score * multiplier);
        GameAudio.Play(multiplier > 1f ? "newArtifact" : "smallSelect");
        resultsUntil = Time.unscaledTime + 5f;
    }

    private float Scale => Mathf.Min(Screen.width / Width, Screen.height / Height);
    private Vector2 Origin => new((Screen.width - Width * Scale) / 2f, (Screen.height - Height * Scale) / 2f);
    private Vector2 ToCanvas(Vector2 gui) => (gui - Origin) / Scale;

    private void OnGUI()
    {
        GUI.depth = -70;
        if (Event.current.type != EventType.Repaint) return;
        Color previous = GUI.color;
        GUI.color = Color.black;
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        Matrix4x4 old = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Origin, Quaternion.identity, new Vector3(Scale, Scale, 1f));
        try
        {
            // The tent: a dark booth with five lane rails.
            GUI.color = new Color(0.32f, 0.18f, 0.12f);
            GUI.DrawTexture(new Rect(0, 0, Width, Height), Texture2D.whiteTexture);
            GUI.color = new Color(0.45f, 0.28f, 0.16f);
            foreach (int lane in new[] { 128, 320, 448, 576, 832 })
                GUI.DrawTexture(new Rect(0, lane + TargetSize + 2, Width, 6), Texture2D.whiteTexture);
            GUI.color = Color.white;
            foreach (var target in targets)
                if (target.Spawned && !target.Gone)
                    StardewUiAtlas.DrawCursorsSprite(new Rect(target.X, target.Lane, TargetSize, TargetSize),
                        new Rect(289, 1184 + target.Type * 16, 14, 14));
            foreach (var (at, type, born) in shatters)
            {
                int frame = Mathf.FloorToInt((Time.unscaledTime - born) / 0.06f);
                if (frame < 3)
                    StardewUiAtlas.DrawCursorsSprite(new Rect(at.x, at.y, 64, 64), new Rect(304 + frame * 16, 1183 + type * 16, 16, 16));
            }
            foreach (var stone in stones)
                DrawSprite(stoneSprite, new Rect(stone.Position.x - 12, stone.Position.y - 12, 24, 24));
            // The farmer's slingshot at the bottom centre.
            GUI.color = new Color(0.9f, 0.8f, 0.6f);
            GUI.DrawTexture(new Rect(Shooter.x - 10, Shooter.y - 10, 20, 40), Texture2D.whiteTexture);
            GUI.color = Color.white;

            if (resultsUntil > 0f) DrawResults();
            else
            {
                string time = startTimer > 0f ? "Chuẩn bị..." : $"Thời gian: {Mathf.CeilToInt(Mathf.Max(0f, gameTimer))}";
                DrawWithBorder($"Điểm: {score}", new Vector2(32, 32));
                DrawWithBorder(time, new Vector2(32, 80));
                if (shotsFired > 1) DrawWithBorder($"Độ chính xác: {Accuracy}%", new Vector2(32, 128));
            }
        }
        finally
        {
            GUI.matrix = old;
            GUI.color = previous;
        }
    }

    private void DrawResults()
    {
        var box = new Rect(Width / 2f - 300f, Height / 2f - 170f, 600f, 340f);
        StardewUiAtlas.DrawStardewDialogueBox(box);
        int tokens = 0;
        if (score >= 40)
        {
            tokens = (int)((score * 2 - 30) / 10 * 2.5f) * 2;
            if (tokens > 280) tokens = 500;
        }
        string text = $"Độ chính xác: {Accuracy}%\nHệ số: x{multiplier:0.#}\nĐiểm: {score}\n" +
                      (tokens > 0 ? $"Star Token: +{tokens}" : "Cần 40 điểm để nhận token.");
        GameText.Draw(new Rect(box.x + 40, box.y + 40, box.width - 80, box.height - 80), text, GameText.Face.Dialogue, shadow: false);
    }

    private static void DrawWithBorder(string text, Vector2 at)
    {
        var rect = new Rect(at.x, at.y, 500, 48);
        foreach (var offset in new[] { new Vector2(-2, 0), new Vector2(2, 0), new Vector2(0, -2), new Vector2(0, 2) })
            GameText.Draw(new Rect(rect.position + offset, rect.size), text, GameText.Face.Dialogue, Color.black, shadow: false);
        GameText.Draw(rect, text, GameText.Face.Dialogue, Color.white, shadow: false);
    }

    private static void DrawSprite(Sprite sprite, Rect destination)
    {
        if (sprite == null) return;
        Rect source = sprite.textureRect;
        Texture2D texture = sprite.texture;
        GUI.DrawTextureWithTexCoords(destination, texture, new Rect(source.x / texture.width, source.y / texture.height,
            source.width / texture.width, source.height / texture.height));
    }
}

/// <summary>
/// WheelSpinGame: the arrow spins over the green and orange wheel and slows to a stop on the colour
/// the server drew (green is the half from π/2 to 3π/2).
/// </summary>
internal sealed class FairWheelSpin : MonoBehaviour
{
    internal static bool IsOpen => active != null;
    private static FairWheelSpin active;
    private void OnEnable() => active = this;
    private void OnDisable() { if (active == this) active = null; }

    // timerBeforeStart 1000 ms; arrowRotationDeceleration per 60 fps frame.
    private const float StartDelay = 1f, Deceleration = 0.000628318530717959f, FramesPerSecond = 60f;
    private float startedAt, finalAngle, spinSeconds;
    private int lastQuarter;
    private Action finished;

    internal static void Play(bool green, Action onFinished)
    {
        var spin = new GameObject("Wheel Spin").AddComponent<FairWheelSpin>();
        spin.finished = onFinished;
        spin.startedAt = Time.unscaledTime;
        // The arrow starts at π/16 + 0-14 × π/256 (+ π/64 half the time) a frame and slows evenly;
        // the natural stopping angle is moved to the nearest spot of the colour the server drew.
        float velocity = Mathf.PI / 16f + UnityEngine.Random.Range(0, 15) * Mathf.PI / 256f;
        if (UnityEngine.Random.value < 0.5f) velocity += Mathf.PI / 64f;
        float natural = velocity * velocity / (2f * Deceleration);
        float landing = green ? UnityEngine.Random.Range(Mathf.PI / 2f + 0.15f, 3f * Mathf.PI / 2f - 0.15f)
                              : UnityEngine.Random.Range(-Mathf.PI / 2f + 0.15f, Mathf.PI / 2f - 0.15f);
        float turns = Mathf.Round((natural - landing) / (2f * Mathf.PI));
        spin.finalAngle = Mathf.Max(1f, turns) * 2f * Mathf.PI + landing;
        // Constant deceleration from that speed covers finalAngle in 2 × angle / speed frames.
        spin.spinSeconds = 2f * spin.finalAngle / velocity / FramesPerSecond;
    }

    private float Angle
    {
        get
        {
            float t = Mathf.Clamp01((Time.unscaledTime - startedAt - StartDelay) / spinSeconds);
            return finalAngle * (1f - (1f - t) * (1f - t)); // even deceleration (arrowRotationDeceleration)
        }
    }

    private void Update()
    {
        // "Cowboy_gunshot" each time the arrow passes a quarter turn.
        int quarter = Mathf.FloorToInt(Angle / (Mathf.PI / 2f));
        if (quarter != lastQuarter) { lastQuarter = quarter; GameAudio.Play("Cowboy_gunshot"); }
        if (Time.unscaledTime - startedAt < StartDelay + spinSeconds + 0.8f) return;
        var done = finished;
        finished = null;
        Destroy(gameObject);
        done?.Invoke();
    }

    private void OnGUI()
    {
        GUI.depth = -70;
        if (Event.current.type != EventType.Repaint) return;
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.5f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previous;
        float scale = Mathf.Min(1f, Screen.width / 700f, Screen.height / 500f);
        float w = 640f * scale, h = 448f * scale;
        float x = (Screen.width - w) / 2f, y = (Screen.height - h) / 2f;
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y, w, h), new Rect(128, 1184, 160, 112));
        Vector2 pivot = new(x + 320f * scale, y + 228f * scale);
        Matrix4x4 old = GUI.matrix;
        GUIUtility.RotateAroundPivot(Angle * Mathf.Rad2Deg, pivot);
        StardewUiAtlas.DrawCursorsSprite(new Rect(pivot.x - 16f * scale, pivot.y - 60f * scale, 32f * scale, 64f * scale),
            new Rect(120, 1234, 8, 16));
        GUI.matrix = old;
    }
}
