using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FarmCutscenes;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

internal sealed class StartupIntroScript
{
    public float fade;
    public string yearsLater, letter;
    public SpeechLine[] grandpaSpeech;
    public EventScript arrival, farm;

    internal sealed class SpeechLine
    {
        public float at;
        public string text, femaleText;
    }

    internal static StartupIntroScript Load() =>
        JsonConvert.DeserializeObject<StartupIntroScript>(Resources.Load<TextAsset>("Cutscenes/StartupIntro").text);

    internal (EventDefinition Arrival, EventDefinition Farm) CompileWorldScenes()
    {
        var commands = new EventCommandFactory();
        commands.Register("guide", UnityCutsceneStage.CreateGuideCommand);
        var repository = new EventRepository(new EventScriptFile { events = new[] { arrival, farm } },
            new EventConditionFactory(), commands);
        return (repository.Events[0], repository.Events[1]);
    }

    // Only Escape skips: the action key and the mouse move the dialogue on.
    internal static bool SkipPressed =>
        Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
        Gamepad.current?.startButton.wasPressedThisFrame == true;
}

/// <summary>Title-canvas presentation. The in-world arrival uses the regular event commands.</summary>
internal sealed class StartupIntroPresentation
{
    private static readonly Vector2 FrameSize = new(960, 540);
    private static readonly Color Sky = new Color32(64, 136, 248, 255);
    private static readonly Color Ink = new Color32(62, 32, 26, 255);

    private readonly RectTransform canvas;
    private readonly Image curtain;
    private readonly StartupIntroScript script;
    private readonly CancellationToken token;
    private readonly List<Sprite> sprites = new();
    private RectTransform backdrop;
    private RectTransform frame;

    internal StartupIntroPresentation(RectTransform canvas, Image curtain, StartupIntroScript script,
        CancellationToken token)
    {
        this.canvas = canvas;
        this.curtain = curtain;
        this.script = script;
        this.token = token;
    }

    /// <summary><paramref name="story"/>: GrandpaStory.backgroundFade, 0.0003 a millisecond.</summary>
    internal Task FadeToBlack(Action<float> fadeClouds, bool story = false) =>
        Fade(curtain.color.a, 1, progress: fadeClouds, duration: story ? 1f / 0.3f : null);

    /// <summary>Minigames/GrandpaStory.cs, scene by scene.</summary>
    internal async Task PlayGrandpaAsync(CreatedFarmer farmer)
    {
        Texture2D atlas = BeginScene("jojacorps", Color.black);
        IntroOfficeFarmer officeFarmer = null;
        Texture2D letterAtlas = null;
        Color end = Color.black;
        try
        {
            GameAudio.PlayMusic(null);
            GameAudio.PlayAmbience(null);
            await PlayGrandpaSpeech(atlas, farmer.gender == 1);
            ClearFrame();

            // Scene 3: "Years later", without a fade.
            var years = Label(frame, Vector2.zero, FrameSize, 37, Color.white);
            years.alignment = TextAnchor.MiddleCenter;
            years.text = script.yearsLater;
            curtain.color = Color.clear;
            GameAudio.PlayMusic(null);
            await Animate(2.6f);
            GameAudio.PlayAmbience("jojaOfficeSoundscape");
            await Animate(1.4f);
            ClearFrame();

            officeFarmer = await PlayOffice(atlas, farmer);
            officeFarmer.Dispose();
            officeFarmer = null;
            ClearFrame();

            letterAtlas = Resources.Load<Texture2D>("Cutscenes/letterBG");
            await PlayDesk(atlas, letterAtlas, farmer);
            // onLetterExit: into the sky of the bus ride.
            end = Sky;
            GameAudio.Play("newRecipe");
            await Fade(0, 1, duration: 1f / 0.3f, tint: Sky);
        }
        finally
        {
            officeFarmer?.Dispose();
            EndScene(atlas, end);
            if (letterAtlas != null) Resources.UnloadAsset(letterAtlas);
        }
    }

    /// <summary>Scenes 0 and 1, in the pixels of a 1920x1080 screen, where the room is a stage of 1294x730 in the middle.</summary>
    private async Task PlayGrandpaSpeech(Texture2D atlas, bool female)
    {
        const float unit = 0.5f, left = (1920f - 1294f) / 2f, top = (1080f - 730f) / 2f;
        var room = IntroSheet.Create(frame, atlas, unit);
        var caption = Label(frame, new Vector2(64, (top + 672f) * unit), new Vector2(832, 92), 23, Color.white);
        caption.alignment = TextAnchor.UpperCenter;
        var shadow = caption.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(1, 1, 1, 0.25f);
        shadow.effectDistance = new Vector2(-1.5f, 0);
        float clock = 0f, envelopeClock = -1f;
        bool landed = false;

        void Draw(float timer)
        {
            clock += Time.unscaledDeltaTime * 1000f;
            int now = (int)clock, spoken = (int)timer;
            void Put(float x, float y, RectInt source) => room.Draw(left + x * 3f, top + y * 3f, source, 3f);
            room.Begin();
            Put(0, 0, new RectInt(427, now % 300 < 150 ? 240 : 0, 427, 240));
            Put(317, 74, new RectInt(427 + 74 * (now % 400 / 100), 480, 74, 42));
            Put(320, 75, new RectInt(427, 522, 70, 32));
            // His mouth, in the first half of every ten seconds.
            if (spoken > 8000 && spoken % 10000 < 5000) Put(189, 69, new RectInt(497 + 18 * (now % 400 / 200), 523, 18, 18));
            if (envelopeClock >= 0f)
            {
                // The hand that gave the letter, and later its beckoning.
                Put(157, 113, new RectInt(463, 556, 37, 17));
                if (spoken % 10000 is > 7000 and < 9000 && now % 600 < 300) Put(157, 113, new RectInt(500, 556, 37, 17));
                float t = envelopeClock;
                float y = 345f - 0.6f * t + 0.0005f * t * t;
                if (y <= 1080f) room.Draw(left + 477f + 0.01f * t, top + y, new RectInt(729, 524, 131, 63), 0.5f + t / 800f);
                else if (!landed)
                {
                    landed = true;
                    GameAudio.Play("coin");
                }
            }
            room.End();
        }

        await Fade(1, 0, () => Draw(0f), duration: 2f);
        GameAudio.PlayMusic("grandpas_theme");
        int nextLine = 0;
        void Speak(float seconds)
        {
            while (nextLine < script.grandpaSpeech.Length && seconds >= script.grandpaSpeech[nextLine].at)
            {
                var line = script.grandpaSpeech[nextLine++];
                caption.text = female ? line.femaleText ?? line.text : line.text;
            }
            if (seconds >= 17f)
            {
                if (envelopeClock < 0f) GameAudio.Play("newRecipe");
                envelopeClock = (seconds - 17f) * 1000f;
            }
            Draw(seconds * 1000f);
        }
        await Animate(60f, t => Speak(t * 60f));
        await Fade(0, 1, duration: 2f, progress: t => Speak(60f + t * 2f));
    }

    /// <summary>Scenes 4 and 5, on a screen of 1280x720: the office from above, then along the desks to the farmer's.</summary>
    private async Task<IntroOfficeFarmer> PlayOffice(Texture2D atlas, CreatedFarmer farmer)
    {
        const float unit = 0.75f, desk = 4f * unit;
        var above = IntroSheet.Create(frame, atlas, unit);
        var office = Node(frame, Vector2.zero, new Vector2(IntroOfficeFarmer.PixelsWide * desk, FrameSize.y), "Office");
        var behind = IntroSheet.Create(office, atlas, unit);
        var people = Node(office, Vector2.zero, office.sizeDelta, "Farmer");
        var farmerView = new IntroOfficeFarmer(farmer, people, desk);
        people.gameObject.SetActive(false);
        var before = IntroSheet.Create(office, atlas, unit);
        float clock = 0f;

        void Draw(float timer, float pan)
        {
            clock += Time.unscaledDeltaTime * 1000f;
            int now = (int)clock;
            float shown = Mathf.Clamp01((timer - 7000f) / 2000f);
            void Above(float x, float y, RectInt source) => above.Draw(x * 3f, y * 3f, source, 3f, 1f - shown);
            above.Begin();
            Above(0, 0, new RectInt(0, 0, 427, 240));
            Above(22, 211, new RectInt(264 + now % 500 / 250 * 19, 581, 19, 17));
            Above(332, 215, new RectInt(305 + now % 600 / 200 * 12, 581, 12, 12));
            Above(414, 211, new RectInt(460 + now % 400 / 200 * 13, 581, 13, 17));
            Above(189, 81, new RectInt(426 + now % 800 / 400 * 16, 581, 16, 16));
            above.End();
            Place(office, new Vector2(-pan * unit, 0f));
            behind.Begin();
            behind.Draw(0f, 0f, new RectInt(0, 600, 1200, 180), 4f, shown);
            behind.Draw(1080f, 524f, new RectInt(350 + now % 800 / 400 * 14, 581, 14, 9), 4f, shown);
            behind.Draw(1564f, 520f, new RectInt(383 + now % 400 / 200 * 9, 581, 9, 7), 4f, shown);
            behind.Draw(2632f, 520f, new RectInt(403 + now % 600 / 300 * 8, 582, 8, 8), 4f, shown);
            behind.Draw(2604f, 504f, new RectInt(364 + now % 1100 / 100 * 5, 594, 5, 3), 4f, shown);
            behind.Draw(3116f, 492f, new RectInt(343 + now % 3000 / 1000 * 6, 593, 6, 5), 4f, shown);
            behind.End();
            before.Begin();
            before.Draw(3580f, 540f, new RectInt(895, 735, 29, 36), 4f, shown);
            before.End();
        }

        try
        {
            // The view starts to move, 0.2 px a millisecond, while the second picture comes out of the first.
            await Animate(9f, t => Draw(t * 9000f, Mathf.Max(0f, t * 9000f - 7000f) * 0.2f));
            people.gameObject.SetActive(true);
            await Animate(14f, t => Draw(9000f, 400f + t * 2800f));
            await Animate(IntroOfficeFarmer.Seconds, t =>
            {
                Draw(9000f, 3200f);
                farmerView.Draw(t * IntroOfficeFarmer.Seconds);
            });
            return farmerView;
        }
        catch
        {
            farmerView.Dispose();
            throw;
        }
    }

    /// <summary>Scene 6: the desk, the drawer behind it that opens by itself, and grandpa's letter in it.</summary>
    private async Task PlayDesk(Texture2D atlas, Texture2D letterAtlas, CreatedFarmer farmer)
    {
        const float unit = 0.75f;
        var desk = IntroSheet.Create(frame, atlas, unit);
        float timer = 0f, opened = -1f, clock = 0f;

        void Draw()
        {
            float before = clock;
            clock += Time.unscaledDeltaTime * 1000f;
            timer = clock;
            if (opened >= 0f) opened += Time.unscaledDeltaTime * 1000f;
            // Two pixels a tick: 0.1 a millisecond, rounded up.
            int pan = Mathf.Clamp(Mathf.CeilToInt((timer - 2000f) * 0.12f), 0, 107);
            float drawer = Mathf.Clamp((timer - 5000f) / 8f, 0f, 60f);
            if (before < 3500f && clock >= 3500f) GameAudio.PlayAmbience(null);
            if (before < 5000f && clock >= 5000f) GameAudio.Play("doorCreak");
            desk.Begin();
            desk.Draw((261 - pan) * 4f, 145f * 4f, new RectInt(550, 540, 56 + pan, 35), 4f);
            desk.Draw((261 - pan) * 4f, (4f + drawer) * 4f, new RectInt(264, 434, 56 + pan, 141), 4f);
            if (timer > 3000f)
                desk.Draw((286 - pan) * 4f, (32f + drawer + Mathf.Min(30f, Mathf.Max(0f, opened) / 4f)) * 4f,
                    new RectInt(729 + Mathf.Min(2, (int)Mathf.Max(0f, opened) / 200) * 131, 508, 131, 79), 3f);
            desk.Draw(0f, 0f, new RectInt(pan, 240, 320, 180), 4f);
            desk.Draw((187f - pan * 2.5f) * 4f, 8f * 4f, new RectInt(20, 428, 232, 172), 4f);
            desk.End();
        }

        await Animate(6f, _ => Draw());
        var letterArea = Clickable(Box(frame, new Vector2((286 - 107) * 4f, 218f + 60f) * unit, new Vector2(524f, 344f) * unit, Color.clear));
        PointAt((RectTransform)letterArea.transform);
        await WaitForClick(letterArea, Draw);
        letterArea.interactable = false;
        opened = 0f;
        GameAudio.Play("newRecipe");
        GameAudio.PlayMusic("musicboxsong");

        // LetterViewerMenu, 1280x720.
        GameAudio.Play("shwip");
        var everywhere = Clickable(Box(frame, Vector2.zero, FrameSize, new Color(0, 0, 0, 0.4f)));
        everywhere.transition = Selectable.Transition.None;
        var paper = Picture(Crop(letterAtlas, 0, 0, 320, 180), Vector2.zero, 4f * unit);
        await Animate(1f / 3f, t =>
        {
            Draw();
            paper.rectTransform.localScale = Vector3.one * t;
            Place(paper.rectTransform, FrameSize * (0.5f * (1f - t)));
        });
        var body = Label(paper.rectTransform, new Vector2(44, 40), new Vector2(872, 460), 28, Ink);
        body.text = string.Format(script.letter, farmer.name, farmer.farmName);
        var close = Picture(Crop(StardewUiAtlas.Cursors, 337, 494, 12, 12), new Vector2(1280 - 48, 0) * unit, 4f * unit, paper.rectTransform);
        bool crossed = false;
        var cross = Clickable(close);
        cross.onClick.AddListener(() => crossed = true);
        await WaitForClick(everywhere, Draw, () => crossed);
        GameAudio.Play(crossed ? "bigDeSelect" : "shwip");
        everywhere.gameObject.SetActive(false);
        paper.gameObject.SetActive(false);
    }

    /// <summary>Game1.setMousePositionRaw: onto the middle of <paramref name="target"/>.</summary>
    private void PointAt(RectTransform target)
    {
        var root = canvas.GetComponentInParent<Canvas>();
        Camera camera = root == null || root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
        if (Application.isFocused)
            Mouse.current?.WarpCursorPosition(RectTransformUtility.WorldToScreenPoint(camera, target.TransformPoint(target.rect.center)));
    }

    /// <summary>Minigames/Intro.cs (IntroBusRide).</summary>
    internal async Task PlayBusAsync()
    {
        Texture2D atlas = BeginScene("Intro", Sky);
        try
        {
            var ride = new IntroBusRide(frame, atlas, StardewUiAtlas.Cursors, SeasonalTextures.Find("spring_outdoorsTileSheet"), FrameSize.x / 640f);
            curtain.color = Color.clear;
            GameAudio.PlayMusic("spring_day_ambient");
            GameAudio.PlayAmbience("roadnoise");
            while (!ride.Finished)
            {
                ResizeFrame();
                await Awaitable.NextFrameAsync(token);
                ride.Update(Time.unscaledDeltaTime);
                curtain.color = new Color(0f, 0f, 0f, ride.Darkness);
            }
        }
        finally { EndScene(atlas, Color.black); }
    }

    private Texture2D BeginScene(string name, Color background)
    {
        var atlas = Resources.Load<Texture2D>("Cutscenes/" + name);
        if (atlas == null) throw new InvalidOperationException("Missing intro atlas " + name);
        backdrop = Box(canvas, Vector2.zero, Vector2.zero, Color.black).rectTransform;
        backdrop.anchorMin = Vector2.zero;
        backdrop.anchorMax = Vector2.one;
        backdrop.SetSiblingIndex(curtain.transform.GetSiblingIndex());
        frame = Box(backdrop, Vector2.zero, FrameSize, background).rectTransform;
        frame.name = name;
        frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0.5f, 0.5f);
        ResizeFrame();
        frame.gameObject.AddComponent<RectMask2D>();
        return atlas;
    }

    private void ResizeFrame()
    {
        Vector2 size = canvas.rect.size;
        frame.localScale = Vector3.one * Mathf.Min(size.x / FrameSize.x, size.y / FrameSize.y);
    }

    private void EndScene(Texture2D atlas, Color end)
    {
        if (curtain != null) curtain.color = end;
        GameAudio.PlayMusic(null);
        GameAudio.PlayAmbience(null);
        if (backdrop != null)
        {
            backdrop.gameObject.SetActive(false);
            Object.Destroy(backdrop.gameObject);
        }
        frame = null;
        foreach (Sprite sprite in sprites) Object.Destroy(sprite);
        sprites.Clear();
        Resources.UnloadAsset(atlas);
    }

    private void ClearFrame()
    {
        foreach (Transform child in frame)
        {
            child.gameObject.SetActive(false);
            Object.Destroy(child.gameObject);
        }
    }

    private async Task WaitForClick(Button button, Action update, Func<bool> done = null)
    {
        bool pressed = false;
        button.onClick.AddListener(() => pressed = true);
        while (!pressed)
        {
            await Awaitable.NextFrameAsync(token);
            ResizeFrame();
            update();
            if (done?.Invoke() == true) break;
            if (Keyboard.current?.enterKey.wasPressedThisFrame == true) break;
        }
        await Awaitable.NextFrameAsync(token);
    }

    private Task Fade(float start, float end, Action update = null, Action<float> progress = null,
        float? duration = null, Color? tint = null) => Animate(duration ?? script.fade, t =>
    {
        Color shade = tint ?? Color.black;
        shade.a = Mathf.Lerp(start, end, t);
        curtain.color = shade;
        progress?.Invoke(t);
        update?.Invoke();
    });

    private async Task Animate(float seconds, Action<float> update = null)
    {
        float elapsed = 0;
        while (elapsed < seconds)
        {
            if (frame != null) ResizeFrame();
            update?.Invoke(Mathf.Clamp01(elapsed / seconds));
            await Awaitable.NextFrameAsync(token);
            elapsed += Time.unscaledDeltaTime;
        }
        update?.Invoke(1);
    }

    private Sprite Crop(Texture2D texture, int x, int y, int w, int h)
    {
        var sprite = Sprite.Create(texture, new Rect(x, texture.height - y - h, w, h),
            new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
        sprites.Add(sprite);
        return sprite;
    }

    private Image Picture(Sprite sprite, Vector2 position, float scale, RectTransform parent = null)
    {
        var image = Box(parent ?? frame, position, sprite.rect.size * scale, Color.white);
        image.sprite = sprite;
        return image;
    }

    private static RectTransform Node(RectTransform parent, Vector2 position, Vector2 size, string name)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.sizeDelta = size;
        Place(rect, position);
        return rect;
    }

    private static void Place(RectTransform rect, Vector2 position) =>
        rect.anchoredPosition = new Vector2(position.x, -position.y);

    private static Image Box(RectTransform parent, Vector2 position, Vector2 size, Color color)
    {
        var image = Node(parent, position, size, "Intro Image").gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static Button Clickable(Image image)
    {
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        return button;
    }

    private static Text Label(RectTransform parent, Vector2 position, Vector2 size, int fontSize, Color color)
    {
        var label = Node(parent, position, size, "Intro Text").gameObject.AddComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = fontSize;
        label.color = color;
        label.raycastTarget = false;
        return label;
    }
}
