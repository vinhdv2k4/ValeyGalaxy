using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// The temporary sprites and sounds of machines: Object.performObjectDropInAction (what loading one
/// plays), Object.addWorkingAnimation (one in three every ten minutes while it works) and the Fairy
/// Dust's sprinkles. Positions are pixels from the tile's top-left corner, as the original gives them.
/// </summary>
internal sealed class MachineEffects : MonoBehaviour
{
    private static readonly Color Yellow = new Color32(255, 255, 0, 255), DarkGray = new Color32(169, 169, 169, 255),
        Lime = new Color32(0, 255, 0, 255), Lavender = new Color32(230, 230, 250, 255), LightBlue = new Color32(173, 216, 230, 255);
    // TileSheets/animations (256, 1856, 64, 128): the rising bubbles, six frames of 80 ms.
    private static readonly RectInt BubbleRect = new(256, 1856, 64, 128);

    private static MachineEffects runner;

    /// <summary>DelayedAction: it is dropped when the scene goes.</summary>
    internal static void After(float seconds, Action action)
    {
        if (runner == null) runner = new GameObject("Machine Effects").AddComponent<MachineEffects>();
        runner.StartCoroutine(Wait(seconds, action));
    }

    private static IEnumerator Wait(float seconds, Action action)
    {
        yield return new WaitForSeconds(seconds);
        action();
    }

    private static void PlayAfter(string cue, float seconds) => After(seconds, () => GameAudio.Play(cue));

    /// <summary>An item went into a machine; <paramref name="corner"/> is the top-left corner of its tile.</summary>
    internal static void Loaded(int machine, int item, int category, Vector3 corner)
    {
        switch (machine)
        {
            case MachineRules.Keg:
                GameAudio.Play("Ship");
                GameAudio.Play("bubbles");
                Bubbles(corner, item switch
                {
                    262 or 304 or 340 => Yellow, 433 => DarkGray, 815 => Lime,
                    _ => category == -79 ? Lavender : Color.white
                }, 0.75f);
                break;
            case MachineRules.PreservesJar:
                GameAudio.Play("Ship");
                Bubbles(corner, category == -75 ? Color.white : LightBlue, 0.75f);
                break;
            case MachineRules.CheesePress:
            case MachineRules.MayonnaiseMachine:
            case MachineRules.Loom:
                GameAudio.Play("Ship");
                break;
            case MachineRules.OilMaker:
                GameAudio.Play("bubbles");
                GameAudio.Play("sipTea");
                Bubbles(corner, Yellow, 0.75f);
                break;
            case MachineRules.SeedMaker:
                GameAudio.Play("Ship");
                PlayAfter("dirtyHit", 0.25f);
                break;
            case MachineRules.Crystalarium:
                GameAudio.Play("select");
                break;
            case MachineRules.RecyclingMachine:
                GameAudio.Play("trashcan");
                break;
            case MachineRules.Furnace:
                GameAudio.Play("furnace");
                Flames(corner, 30, 0f, -16f);
                break;
            case MachineRules.Deconstructor:
                GameAudio.Play("furnace");
                break;
            case MachineRules.GeodeCrusher:
                GameAudio.Play("drumkit4");
                GameAudio.Play("stoneCrack");
                PlayAfter("steam", 0.2f);
                Smoke(corner, 4f, -48f, 0.2f);
                Smoke(corner, -16f, -56f, 0.3f);
                Smoke(corner, 16f, -52f, 0.4f);
                Smoke(corner, 32f, -56f, 0.2f);
                Smoke(corner, 40f, -44f, 0.5f);
                break;
            case MachineRules.CharcoalKiln:
                GameAudio.Play("openBox");
                PlayAfter("fireball", 0.05f);
                Flames(corner, 27, -16f, -128f);
                break;
            case MachineRules.SlimeEggPress:
                GameAudio.Play("slimeHit");
                PlayAfter("bubbles", 0.05f);
                Bubbles(corner, Lime, 1f, -160f);
                break;
            case MachineRules.BoneMill:
                GameAudio.Play("skeletonStep");
                PlayAfter("skeletonHit", 0.15f);
                break;
            case MachineRules.SlimeIncubator:
                GameAudio.Play("coin");
                break;
            case MachineRules.WoodChipper:
                GameAudio.Play("woodchipper");
                // TemporaryAnimatedSprite(47, (0, random(-48, 0) - 76), (200, 110, 17)), one every 100 ms.
                for (int i = 0; i < 12; i++)
                    SheetAnimationEffect.Play(At(corner, 32f, UnityEngine.Random.Range(-48, 0) - 76f + 32f),
                        new RectInt(0, 47 * 64, 64, 64), 8, 0.05f, new Color32(200, 110, 17, 255), false, i * 0.1f, corner.y - 1.5f);
                break;
        }
    }

    /// <summary>Object.addWorkingAnimation, for the product the machine is making.</summary>
    internal static void Working(int machine, string output, Vector3 corner)
    {
        switch (machine)
        {
            case MachineRules.Keg:
                // "Wine", "Juice" and the Beer's own name; pale ale, mead, coffee and green tea bubble grey.
                Bubbles(corner, Product(output) switch { 348 => Lavender, 350 => Color.white, 346 => Yellow, _ => DarkGray }, 0.75f);
                GameAudio.Play("bubbles");
                break;
            case MachineRules.PreservesJar:
                Bubbles(corner, Product(output) == 344 ? LightBlue : Color.white, 0.75f);
                break;
            case MachineRules.OilMaker:
                Bubbles(corner, Yellow, 1f);
                break;
            case MachineRules.SlimeEggPress:
                Bubbles(corner, Lime, 1f, -160f);
                break;
            case MachineRules.Furnace:
                if (UnityEngine.Random.value >= 0.5f) return;
                Flames(corner, 30, 0f, -16f);
                GameAudio.Play("fireball");
                break;
        }
    }

    private static int Product(string output) => ItemCatalogInfo.ObjectOf(output).Index;

    /// <summary>Utility.addSprinklesToLocation(x, y, 1, 2, 400, 40, White): ten over the machine's two tiles.</summary>
    internal static void Sprinkles(Vector3 corner)
    {
        for (int i = 0; i < 10; i++)
            SheetAnimationEffect.Play(At(corner, 32f, UnityEngine.Random.Range(-1, 1) * 64f + 32f),
                new RectInt(0, UnityEngine.Random.Range(10, 12) * 64, 64, 64), 8, 0.1f, Color.white, false, i * 0.04f, corner.y - 2f);
    }

    private static Vector3 At(Vector3 corner, float x, float y) => corner + new Vector3(x / 64f, -y / 64f, 0f);

    // Just above the machine (layer (y + 1) * 64 / 10000 + 0.0001).
    private static int OrderAbove(Vector3 corner) => WorldSortOrder.GetOrder(corner.y - 0.95f) + 4;

    internal static void Bubbles(Vector3 corner, Color color, float opacity, float top = -128f)
    {
        color.a = opacity;
        SheetAnimationEffect.PlayFading(At(corner, 32f, top + 64f), BubbleRect, 6, 0.08f, color, 0.005f * opacity,
            OrderAbove(corner), 999999);
    }

    /// <summary>Cask.performObjectDropInAction: yellow bubbles whatever goes in.</summary>
    internal static void CaskFilled(Vector3 corner) => Bubbles(corner, Yellow, 0.75f);

    private static void Flames(Vector3 corner, int row, float x, float y) =>
        SheetAnimationEffect.PlayFading(At(corner, x + 32f, y + 32f), new RectInt(0, row * 64, 64, 64), 4, 0.05f, Color.white,
            0.005f, OrderAbove(corner), 10);

    /// <summary>Object.placementAction case 926: five smoke puffs over the new fire.</summary>
    internal static void CookoutLit(Vector3 corner)
    {
        Smoke(corner, 0f, 0f, 0f);
        Smoke(corner, 16f, 16f, 0f);
        Smoke(corner, 32f, 0f, 0f);
        Smoke(corner, 48f, 16f, 0f);
        Smoke(corner, 32f, 32f, 0f);
    }

    /// <summary>Torch.updateWhenCurrentLocation: the cookout's fire smokes once a second.</summary>
    internal static void CookoutPuff(Vector3 corner) => Smoke(corner, 32f, -32f, 0f);

    /// <summary>Utility.addSmokePuff(position, delay).</summary>
    private static void Smoke(Vector3 corner, float x, float y, float delay) =>
        After(delay, () => new GameObject("Smoke Puff").AddComponent<MachineSmoke>().Begin(At(corner, x, y), WorldSortOrder.LayerFront + 20));
}

/// <summary>
/// Utility.addSmokePuff: Cursors (372, 1956, 10, 10) in grey at twice its size, growing 0.02 a tick, half a pixel up
/// and a little to the right every tick, 0.002 of its 0.75 opacity lost each tick.
/// </summary>
internal sealed class MachineSmoke : MonoBehaviour
{
    private SpriteRenderer body;
    private Vector3 corner;
    private float started, spin;

    internal void Begin(Vector3 topLeft, int order)
    {
        corner = topLeft;
        started = Time.time;
        // It belongs to the map: gone from sight with it.
        Transform map = LocationManager.Instance?.CurrentLocation?.transform;
        if (map != null) transform.SetParent(map, true);
        spin = UnityEngine.Random.Range(-5, 6) * 180f / 256f;
        body = gameObject.AddComponent<SpriteRenderer>();
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors != null) body.sprite = AtlasSprites.FromTop(cursors, 372, 1956, 10, 10, new Vector2(0.5f, 0.5f), 64f);
        body.sortingOrder = order;
        Update();
    }

    private void Update()
    {
        float ticks = (Time.time - started) * 60f, alpha = 0.75f - 0.002f * ticks;
        if (alpha <= 0f) { Destroy(gameObject); return; }
        float scale = 2f + 0.02f * ticks;
        // It grows from its top-left corner.
        transform.position = corner + new Vector3((0.001f * ticks * ticks + 5f * scale) / 64f, (0.5f * ticks - 5f * scale) / 64f, 0f);
        transform.localScale = new Vector3(scale, scale, 1f);
        transform.rotation = Quaternion.Euler(0f, 0f, -spin * ticks);
        body.color = new Color(128f / 255f, 128f / 255f, 128f / 255f, alpha);
    }
}
