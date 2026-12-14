using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// StrengthGame at the Stardew Valley Fair: the meter swings 0-100 by 3 or 4 points a frame. A
/// click turns the farmer right and swings the hammer (FarmerSprite.animateOnce(168, 80, 8)); the
/// meter keeps moving until the hammer lands (afterSwingAnimation, 640 ms), then "hammer" plays
/// and 99 or more rings the bell: "getNewSpecialItem" 500 ms later with an orange bar, and a star
/// token after 2 s (1 s for a miss).
/// </summary>
internal sealed class FairStrengthGame : MonoBehaviour
{
    internal static bool IsOpen => active != null;
    private static FairStrengthGame active;
    private void OnEnable() => active = this;
    private void OnDisable() { if (active == this) active = null; }

    private const float Frame = 1f / 60f, SwingSeconds = 8 * 0.08f;

    private float power, speed, frameTimer;
    private bool clicked, landed, victorySound;
    private float clickedAt, endTimer;
    private Action<bool> finished;
    private CharacterMotor farmer;

    internal static void Play(CharacterMotor farmer, Action<bool> onFinished)
    {
        var game = new GameObject("Strength Game").AddComponent<FairStrengthGame>();
        game.finished = onFinished;
        game.farmer = farmer;
        game.speed = UnityEngine.Random.Range(3, 5);
        GameAudio.Play("cowboy_monsterhit");
    }

    private bool Won => power >= 99f;

    private void Update()
    {
        if (landed)
        {
            endTimer -= Time.unscaledDeltaTime;
            if (Won && endTimer < 1.5f && !victorySound)
            {
                victorySound = true;
                GameAudio.Play("getNewSpecialItem");
            }
            if (endTimer > 0f) return;
            if (Won) GameAudio.Play("purchase");
            var done = finished;
            finished = null;
            Destroy(gameObject);
            done?.Invoke(Won);
            return;
        }
        // The original steps once per 60 fps frame, also while the hammer is in the air.
        for (frameTimer += Time.unscaledDeltaTime; frameTimer >= Frame; frameTimer -= Frame)
        {
            power += speed;
            if (power > 100f) { power = 100f; speed = -speed; }
            else if (power < 0f) { power = 0f; speed = -speed; }
        }
        if (clicked)
        {
            if (Time.unscaledTime - clickedAt < SwingSeconds) return;
            landed = true;
            endTimer = Won ? 2f : 1f;
            GameAudio.Play("hammer");
            return;
        }
        bool hit = Mouse.current?.leftButton.wasPressedThisFrame == true ||
                   Keyboard.current?.spaceKey.wasPressedThisFrame == true ||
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

    private void OnDestroy()
    {
        if (farmer != null && farmer.TryGetComponent(out PlayerAppearance appearance)) appearance.EmptyHanded = false;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        GUI.depth = -60;
        var frame = new Rect(Screen.width / 2f - 60f, Screen.height / 2f - 220f, 120f, 440f);
        StardewUiAtlas.DrawStardewDialogueBox(new Rect(frame.x - 40f, frame.y - 70f, frame.width + 80f, frame.height + 140f));
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.35f);
        GUI.DrawTexture(frame, Texture2D.whiteTexture);
        // Red at the bottom to green at the bell (barColor); orange once the bell rings.
        float t = power / 100f;
        GUI.color = victorySound ? new Color(1f, 0.65f, 0f) : Color.Lerp(Color.red, Color.green, t);
        GUI.DrawTexture(new Rect(frame.x + 8f, frame.yMax - 8f - (frame.height - 16f) * t, frame.width - 16f, (frame.height - 16f) * t),
            Texture2D.whiteTexture);
        GUI.color = previous;
        GameText.Draw(new Rect(frame.x - 40f, frame.y - 56f, frame.width + 80f, 40f),
            landed ? (Won ? "Reng! +1 Star Token" : $"Lực: {Mathf.FloorToInt(power)}") : "Bấm để đập búa!",
            GameText.Face.Dialogue, centered: true, shadow: false);
    }
}

/// <summary>
/// FishingGame at the fair: the farmer is taken to the FishingGame map at (14, 7) facing left,
/// 1 s to start, then 100 s of fishing (gameEndTimer 100000). Each fish adds its size + 5 points
/// (Event.caughtFish), each perfect reel 10 more at the end (Event.perfectFishing), and 3 fish
/// with 3 perfects double the score. A fish on the line when the whistle blows is still landed.
/// Then the farmer goes back to where they stood at the fair.
/// </summary>
internal sealed class FairFishingGame : MonoBehaviour
{
    internal const string MapName = "FishingGame";
    internal static bool IsRunning => active != null;
    private static FairFishingGame active;
    private void OnEnable() => active = this;
    private void OnDisable() { if (active == this) active = null; }

    private const float StartDelay = 1f, Seconds = 100f, RecastSeconds = 1.5f;
    private enum Phase { GoingIn, Fishing, GoingBack }

    private FishingController fishing;
    private CharacterMotor farmer;
    private Action<int> finished;
    private Phase phase;
    private string fairMap;
    private Vector2Int fairTile;
    private Vector2 fairFacing;
    private float startedAt, nextCast;
    private bool reeling;
    private int score, fishCaught, perfections;

    private float EndsAt => startedAt + StartDelay + Seconds;

    internal static void Play(FishingController fishing, CharacterMotor farmer, Action<int> onFinished)
    {
        var locations = LocationManager.Instance;
        var game = new GameObject("Fair Fishing Game").AddComponent<FairFishingGame>();
        DontDestroyOnLoad(game.gameObject);
        game.fishing = fishing;
        game.farmer = farmer;
        game.finished = onFinished;
        game.fairMap = locations?.CurrentLocation?.LocationName;
        if (farmer != null)
        {
            game.fairTile = NpcPathfinder.WorldToTile(farmer.StandingPosition);
            game.fairFacing = farmer.Facing;
        }
        game.phase = Phase.GoingIn;
        if (locations == null || game.fairMap == null) { game.BeginFishing(); return; }
        // FishingGame.startMe: the farmer stands at (14, 7) facing left.
        locations.WarpFarmer(MapName, 14, 7, Vector2.left);
    }

    private void BeginFishing()
    {
        phase = Phase.Fishing;
        startedAt = Time.unscaledTime;
        nextCast = startedAt + StartDelay;
    }

    private static bool Arrived(string map)
    {
        var locations = LocationManager.Instance;
        return locations != null && !locations.IsWarping && locations.CurrentLocation?.LocationName == map;
    }

    private void Update()
    {
        switch (phase)
        {
            case Phase.GoingIn:
                if (Arrived(MapName)) BeginFishing();
                return;
            case Phase.GoingBack:
                if (!Arrived(fairMap)) return;
                var done = finished;
                finished = null;
                Destroy(gameObject);
                done?.Invoke(score);
                return;
        }
        if (Time.unscaledTime >= EndsAt)
        {
            if (reeling) return;
            End();
            return;
        }
        if (!reeling && Time.unscaledTime >= nextCast && fishing != null && !NpcConversation.IsOpen &&
            fishing.StartFestivalCatch(OnCatch))
            reeling = true;
    }

    private void OnCatch(bool landed)
    {
        reeling = false;
        nextCast = Time.unscaledTime + RecastSeconds;
        if (!landed) return;
        int size = fishing.LastFestivalCatchSize;
        score += size > 0 ? size + 5 : 1;
        if (size > 0) fishCaught++;
        if (fishing.LastFestivalCatchPerfect) perfections++;
    }

    private void End()
    {
        // showResultsTimer 7000: the perfection bonus, doubled with 3 fish and 3 perfects.
        if (perfections > 0)
        {
            score += perfections * 10;
            if (fishCaught >= 3 && perfections >= 3) score *= 2;
            GameAudio.Play("newArtifact");
        }
        GameAudio.Play("whistle");
        phase = Phase.GoingBack;
        var locations = LocationManager.Instance;
        if (locations == null || fairMap == null || Arrived(fairMap)) { fairMap = locations?.CurrentLocation?.LocationName; return; }
        locations.WarpFarmer(fairMap, fairTile.x, fairTile.y, fairFacing);
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || phase != Phase.Fishing) return;
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.5f);
        GUI.DrawTexture(new Rect(32f, 32f, 300f, 160f), Texture2D.whiteTexture);
        GUI.color = previous;
        int seconds = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(Seconds, EndsAt - Time.unscaledTime)));
        GameText.Draw(new Rect(64f, 64f, 400f, 48f), $"Thời gian: {seconds / 60}:{seconds % 60:00}", GameText.Face.Dialogue, Color.white, shadow: true);
        GameText.Draw(new Rect(64f, 128f, 400f, 48f), $"Điểm: {score}", GameText.Face.Dialogue, Color.white, shadow: true);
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
        if (Event.current.type != EventType.Repaint || LocationManager.Instance?.CurrentLocation?.gameObject != gameObject) return;
        int tokens = online?.Snapshot?.dailyEvents?.starTokens ?? 0;
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(new Rect(16f, 16f, 128f + (tokens > 999 ? 16f : 0f), 64f), Texture2D.whiteTexture);
        GUI.color = previous;
        StardewUiAtlas.DrawCursorsSprite(new Rect(32f, 32f, 32f, 32f), StarToken);
        GameText.Draw(new Rect(72f, 26f, 120f, 44f), tokens.ToString(), GameText.Face.Dialogue, Color.white, shadow: false);
    }
}
