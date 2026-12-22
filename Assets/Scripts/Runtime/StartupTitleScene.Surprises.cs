using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// What TitleMenu.receiveLeftClick hides in the wooden sign: knocking on the E, the leaves, the screw, and the loose
/// corner whose piece fits the hole in the R. Places are pixels of the logo picture, from its top left.
/// </summary>
internal sealed partial class StartupTitleScene
{
    private static readonly Rect LetterE = new(251, 26, 42, 68), Screw = new(350, 80, 5, 5), Corner = new(0, 165, 20, 20),
        HoleInR = new(179, 39, 10, 11), HoleBesideR = new(165, 24, 7, 7);
    private static readonly Rect[] Leaves =
    {
        new(55, 135, 17, 30), new(342, 0, 17, 31), new(330, 109, 25, 17), new(38, 2, 14, 23), new(17, 15, 18, 12)
    };
    private static readonly Color LeafTint = new Color32(180, 180, 240, 255);

    /// <summary>A TemporaryAnimatedSprite of the title, placed on the stage without the slide.</summary>
    private sealed class Effect
    {
        internal Image Image;
        internal Sprite[] Frames;
        internal float Interval = 100f, Delay, Alpha = 1f, AlphaFade, Age, RotationChange, Scale, ScaleChange;
        internal bool PingPong, HoldLast, Centred;
        internal int Loops = 1;
        internal Vector2 Start, Position, Motion, Acceleration, PeriodRange, PeriodLoop;
        internal string Sound;

        internal bool Step(float ms, float height)
        {
            if (Delay > 0f)
            {
                Delay -= ms;
                if (Delay <= 0f && Sound != null) GameAudio.Play(Sound);
                return true;
            }
            Age += ms;
            Alpha -= AlphaFade;
            Scale += ScaleChange;
            Position.x = PeriodRange.x > 0f ? Start.x + PeriodRange.x * Mathf.Sin(2f * Mathf.PI / PeriodLoop.x * Age) : Position.x + Motion.x;
            Position.y = PeriodRange.y > 0f ? Start.y + PeriodRange.y * Mathf.Sin(2f * Mathf.PI / PeriodLoop.y * (Age + PeriodLoop.y / 2f))
                : Position.y + Motion.y;
            Motion += Acceleration;
            if (Alpha <= 0f || Position.x < -2000f || Position.y > height + 500f) return false;
            int steps = PingPong ? 2 * (Frames.Length - 1) : Frames.Length;
            return HoldLast || Age < steps * Interval * Loops;
        }

        internal void Render()
        {
            Image.enabled = Delay <= 0f;
            if (!Image.enabled) return;
            int step = (int)(Age / Interval);
            Image.sprite = Frames[PingPong ? StartupTitleScene.PingPong(step, Frames.Length) :
                HoldLast ? Mathf.Min(step, Frames.Length - 1) : step % Frames.Length];
            Vector2 size = Image.sprite.rect.size * Scale;
            Image.rectTransform.sizeDelta = size;
            if (Centred) Put(Image, Position.x + size.x / 2f, Position.y + size.y / 2f);
            else Put(Image, Position.x, Position.y);
            SetAlpha(Image, Mathf.Clamp01(Alpha));
            if (RotationChange != 0f) Image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Rad2Deg * RotationChange * Age * 60f / 1000f);
        }
    }

    private readonly RectTransform behindSign, surprise, onSign;
    // The piece of the corner: carried by the mouse, then in the hole of the R.
    private readonly Image cookie;
    private readonly List<Effect> effects = new();
    private readonly List<(Image Image, Vector2 At, Vector2 Slide)> surprisePictures = new();
    private readonly Dictionary<(int, int, int), Sprite[]> effectFrames = new();
    private int clicksOnE, clicksOnLeaf, clicksOnScrew, cornerClicks;
    private bool holdingCorner, showCornerSurprise;
    private float cornerEndTimer, cornerSoundTimer, cornerParrotTimer;
    private Vector2 mouse;

    /// <summary>The logo's top left on the stage when nothing slides.</summary>
    private Vector2 SignCorner => new(width / 2 - 200 * LogoScale, -300 * LogoScale - (int)(viewportY / 3f) * LogoScale);

    internal void MoveMouse(Vector2 screenPosition) => mouse = ToStage(screenPosition);

    private void ClickSign(Vector2 at)
    {
        int s = LogoScale;
        Vector2 corner = SignCorner, on = (at - corner) / s;
        if (clicksOnLeaf >= 10 && Random.value < 0.001f) GameAudio.Play("junimoMeep1");
        if (LetterE.Contains(on) && clicksOnE < 10)
        {
            GameAudio.Play("woodyStep");
            if (++clicksOnE < 10) return;
            GameAudio.Play("openChest");
            Add(onSign, titleButtons, 0, 491, 42, 68, 9, corner + new Vector2(251f, 26f) * s, s, new Effect { Interval = 200f, HoldLast = true });
            return;
        }
        if (Screw.Contains(on) && clicksOnScrew < 10)
        {
            GameAudio.Play("cowboy_monsterhit");
            if (++clicksOnScrew == 10) ShowButterflies();
        }
        if (holdingCorner && cornerClicks < 999 && (HoleInR.Contains(on) || HoleBesideR.Contains(on)))
        {
            GameAudio.Play("coin");
            cornerEndTimer = 1000f;
            cornerSoundTimer = 400f;
            cornerClicks = 9999;
            showCornerSurprise = true;
            BuildSurprise();
        }
        else if (Corner.Contains(on) && !holdingCorner) KnockOnCorner(corner, s);
        if (!System.Array.Exists(Leaves, leaf => leaf.Contains(on))) return;
        if (++clicksOnLeaf == 10) ShowJunimos(corner, s);
        else
        {
            GameAudio.Play("leafrustle");
            for (int i = 0; i < 2; i++)
                AddLeaf(at + new Vector2(Random.Range(-8, 9), Random.Range(-8, 9)), 1199 + Random.Range(-1, 2) * 16, s, i * 20f, Color.white);
        }
    }

    private void KnockOnCorner(Vector2 corner, int s)
    {
        if (++cornerClicks > 5)
        {
            GameAudio.Play("coin");
            cornerClicks = 0;
            holdingCorner = true;
            return;
        }
        GameAudio.Play("hammer");
        for (int i = 0; i < 3; i++)
            Add(onSign, cursors, 280 + (Random.value < 0.5f ? 8 : 0), 1954, 8, 8, 1, corner + new Vector2(10f, 175f) * s, 3f, new Effect
            {
                Interval = 1000f, Loops = 99, Motion = new Vector2(Random.Range(-4, 5), Random.Range(-10, 1) / 100f - 8f),
                Acceleration = new Vector2(0f, 0.3f), Delay = i * 15f, RotationChange = Random.Range(-10, 11) / 100f
            });
    }

    /// <summary>Ten knocks on the leaves: three Junimos, each out of a puff.</summary>
    private void ShowJunimos(Vector2 corner, int s)
    {
        GameAudio.Play("discoverMineral");
        void Junimo(float x, float y, int sheetX, int frames, float interval, float delay)
        {
            Vector2 at = corner + new Vector2(x, y) * s;
            Add(onSign, titleButtons, sheetX, 464, 16, 16, frames, at + new Vector2(0f, 2f), s,
                new Effect { Interval = interval, Loops = 999999, Delay = delay });
            Add(onSign, titleButtons, 136, 448, 16, 16, 8, at, s, new Effect { Interval = 50f, Delay = delay - 200f });
        }
        Junimo(80f, 10f, 264, 8, 80f, 200f);
        Junimo(178f, 141f, 200, 4, 150f, 400f);
        Junimo(294f, 89f, 136, 4, 150f, 600f);
    }

    /// <summary>Ten knocks on the screw: four butterflies around the sign.</summary>
    private void ShowButterflies()
    {
        GameAudio.Play("yoba");
        int s = LogoScale;
        Texture2D critters = Resources.Load<NpcCatalog>("NpcCatalog")?.crittersAtlas;
        void Butterfly(float x, float y, int sheetX, int sheetY, float interval, float delay, Vector2 range, Vector2 loop)
        {
            Vector2 at = SignCorner + new Vector2(200f + x, y) * s;
            Add(onSign, critters, sheetX, sheetY, 16, 16, 4, at, s, new Effect
            {
                Interval = interval, Loops = 999999, PingPong = true, Delay = delay, PeriodRange = range, PeriodLoop = loop,
                Alpha = 0.001f, AlphaFade = -0.03f
            });
            for (int i = 0; i < 2; i++)
                Add(onSign, SheetAnimation.Sheet, 0, Random.Range(10, 12) * 64, 64, 64, 8,
                    at + new Vector2(Random.Range(0, 80) - 8 * s, Random.Range(0, 64) - 8 * s), s / 4f, new Effect { Delay = 100f * i },
                    new Color(1f, 1f, 1f, 0.75f));
        }
        Butterfly(-240f, 86f, 128, 96, 75f, 0f, new Vector2(21f, 16f), new Vector2(5000f, 3200f));
        Butterfly(220f, 15f, 192, 96, 70f, 10f, new Vector2(16f, 12f), new Vector2(4000f, 2800f));
        Butterfly(-250f, 35f, 256, 96, 65f, 20f, new Vector2(10f, 16f), new Vector2(3000f, 3500f));
        Butterfly(250f, 60f, 256, 112, 85f, 30f, new Vector2(16f, 16f), new Vector2(5000f, 3000f));
    }

    private void AddLeaf(Vector2 at, int row, int s, float delay, Color tint) =>
        Add(onSign, cursors, 355, row, 16, 16, 11, at, s, new Effect
        {
            Interval = 50 + Random.Range(0, 50), Loops = 999, Delay = delay, AlphaFade = 1f / 1000f,
            Motion = new Vector2(Random.Range(-100, 101) / 100f, 1f + Random.Range(-100, 100) / 500f),
            PeriodRange = new Vector2(Random.value < 0.5f ? Random.Range(64, 192) : 0f, 0f), PeriodLoop = new Vector2(Random.Range(6000, 16000), 1f)
        }, tint, Random.value < 0.5f);

    private void StepSurprise(float ms)
    {
        if (titleInPosition)
        {
            if (cornerEndTimer > 0f && (cornerEndTimer -= ms) <= 0f) cornerParrotTimer = 400f;
            if (cornerSoundTimer > 0f && (cornerSoundTimer -= ms) <= 0f) GameAudio.Play("goldenWalnut");
            if (cornerParrotTimer > 0f && (cornerParrotTimer -= ms) <= 0f) ReleaseParrots();
        }
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            if (effects[i].Step(ms, height)) continue;
            Object.Destroy(effects[i].Image.gameObject);
            effects.RemoveAt(i);
        }
    }

    private void ReleaseParrots()
    {
        int s = LogoScale;
        Vector2 corner = SignCorner;
        Texture2D parrots = Resources.Load<Texture2D>("Startup/TitleParrots");
        void Parrot(bool left, int row, float interval, float y, float delay, string sound) =>
            Add(behindSign, parrots, 120, row, 24, 24, 3, corner + new Vector2(left ? 0f : 376f, y) * s, s, new Effect
            {
                Interval = interval, Loops = 999, PingPong = true, Motion = new Vector2(left ? -6f : 6f, -1f),
                Acceleration = new Vector2(left ? 0.02f : -0.02f, 0.02f), Delay = delay, Sound = sound, ScaleChange = 0.01f
            }, null, !left);
        Parrot(true, 0, 100f, 100f, 0f, null);
        Parrot(true, 48, 95f, 120f, 300f, "leafrustle");
        Parrot(true, 24, 100f, 100f, 600f, "parrot_squawk");
        Parrot(true, 72, 95f, 120f, 1300f, "leafrustle");
        Parrot(false, 0, 100f, 100f, 600f, null);
        Parrot(false, 48, 95f, 120f, 900f, "leafrustle");
        Parrot(false, 24, 100f, 100f, 1200f, null);
        Parrot(false, 72, 95f, 120f, 1500f, null);
        for (int i = 0; i < 28; i++)
            AddLeaf(corner + new Vector2(i < 14 ? -20f : 420f, 60f + Random.Range(0, 100)) * s, 1199, s, (i < 14 ? 100f : 900f) + i % 14 * 20f, LeafTint);
    }

    /// <summary>The jungle that grows from behind the sign once its corner fills the hole.</summary>
    private void BuildSurprise()
    {
        Sprite bush = Crop(FarmRanchAssets.Instance != null ? FarmRanchAssets.Instance.cursors2 : null, 224, 148, 32, 21);
        void Picture(Sprite sprite, float x, float y, Vector2 from, float turn = 0f)
        {
            if (sprite == null) return;
            Image image = Add(surprise, sprite, LogoScale);
            image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, turn);
            surprisePictures.Add((image, new Vector2(x, y), from));
        }
        Vector2 down = new(0f, 40f), right = new(40f, 0f), left = new(-40f, 0f);
        Picture(bush, 80f, -10f, down);
        Picture(bush, 120f, -15f, down);
        Picture(Crop(cursors, 646, 895, 55, 48), 160f, -25f, down);
        Picture(bush, 220f, -15f, down);
        Picture(bush, 260f, -5f, down);
        Picture(bush, -10f, 70f, right, 90f);
        Picture(bush, -5f, 100f, right, 90f);
        Picture(bush, -12f, 130f, right, 90f);
        Picture(bush, -10f, 160f, right, 90f);
        Picture(bush, 410f, 40f, left, -90f);
        Picture(bush, 415f, 70f, left, -90f);
        Picture(bush, 405f, 100f, left, -90f);
        Picture(bush, 410f, 130f, left, -90f);
    }

    private void RenderSurprise(float logoX, float logoY, int s)
    {
        behindSign.anchoredPosition = onSign.anchoredPosition = new Vector2(Offset, 0f);
        foreach (Effect effect in effects) effect.Render();
        // Still behind the sign when the corner clicks in, and all the way out 700 ms before the end.
        float hidden = Mathf.Max(0f, cornerEndTimer / 700f);
        foreach (var (image, at, from) in surprisePictures)
            Put(image, logoX + (at.x + from.x * hidden) * s, logoY + (at.y + from.y * hidden) * s);

        cookie.enabled = holdingCorner && cookie.sprite != null && (showCornerSurprise || slide == 0 && Offset <= 0f);
        if (!cookie.enabled) return;
        cookie.rectTransform.sizeDelta = cookie.sprite.rect.size * s;
        if (showCornerSurprise) Put(cookie, logoX + HoleInR.x * s + s, logoY + HoleInR.y * s - 2f);
        else Put(cookie, mouse.x + 36f, mouse.y + 36f);
    }

    private void Add(RectTransform parent, Texture2D sheet, int x, int y, int w, int h, int count, Vector2 at, float scale, Effect effect,
        Color? tint = null, bool flip = false)
    {
        if (sheet == null) return;
        var key = (sheet.GetInstanceID(), x, y);
        if (!effectFrames.TryGetValue(key, out effect.Frames)) effectFrames[key] = effect.Frames = Frames(sheet, x, y, w, h, count);
        effect.Image = Add(parent, effect.Frames[0], scale);
        effect.Image.enabled = false;
        effect.Start = effect.Position = at;
        effect.Scale = scale;
        if (tint is { } color)
        {
            effect.Image.color = color;
            effect.Alpha *= color.a;
        }
        if (flip || effect.RotationChange != 0f)
        {
            // Turned over, or turning, about its own middle.
            RectTransform rect = effect.Image.rectTransform;
            rect.pivot = new Vector2(0.5f, 0.5f);
            effect.Centred = true;
            if (flip) rect.localScale = new Vector3(-1f, 1f, 1f);
        }
        effects.Add(effect);
    }
}
