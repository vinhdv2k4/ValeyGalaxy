using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What BeachNightMarket draws over its map (LooseSprites/temporary_sprites_1): the "closed" signs
/// before 17:00, tonight's painting on Lupini's easel until it is sold, the boat's opening animation
/// at 17:00, the chimney smoke every 1250 ms and Emily's parrot (EmilysParrot at 2968, 2056),
/// plus the coffee pour when the gift giver hands out a cup (getFreeGiftPartOne).
/// Positions are the original's screen pixels at zoom 4: 64 per tile.
/// </summary>
internal sealed class NightMarketView : MonoBehaviour
{
    private GameLocation map;
    private Texture2D sheet;
    private readonly List<GameObject> signs = new();
    private GameObject painting, parrot;
    private float nextSmoke;
    private int lastTime = -1;
    private Func<int> marketNight;
    private Func<bool> paintingSold;

    // EmilysParrot state.
    private int parrotPhase, parrotFrame;
    private float parrotPhaseTimer, parrotFrameTimer;
    private SpriteRenderer parrotRenderer;
    private Vector3 parrotHome;

    internal static NightMarketView Attach(GameLocation map, Func<int> night, Func<bool> sold)
    {
        if (map == null) return null;
        var view = map.GetComponent<NightMarketView>();
        if (view == null) view = map.gameObject.AddComponent<NightMarketView>();
        view.map = map;
        view.marketNight = night;
        view.paintingSold = sold;
        view.sheet = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.SceneSheet("temporary_sprites_1");
        return view;
    }

    /// <summary>World position of the original's pixel (x, y) on this map (top-left of a sprite).</summary>
    private Vector3 Pixel(float x, float y) => map.transform.TransformPoint(new Vector3(x / 64f, 1f - y / 64f, 0f));

    private GameObject Place(string name, Texture2D texture, RectInt source, float px, float py, int order)
    {
        if (texture == null) return null;
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.position = Pixel(px, py);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = AtlasSprites.FromTop(texture, source, new Vector2(0f, 1f));
        renderer.sortingOrder = order;
        return go;
    }

    private int OrderAt(float py) => WorldSortOrder.GetOrder(1f - py / 64f, 0f, 1);

    private void Update()
    {
        if (map == null || sheet == null) return;
        int time = FarmDayClock.Instance != null ? FarmDayClock.Instance.TimeOfDay : 600;
        if (time != lastTime) Refresh(time);
        if (Time.time >= nextSmoke)
        {
            nextSmoke = Time.time + 1.25f;
            StartCoroutine(Smoke());
        }
        UpdateParrot();
    }

    private void Refresh(int time)
    {
        bool wasClosed = lastTime >= 0 && lastTime < 1700;
        lastTime = time;
        foreach (var sign in signs) if (sign != null) Destroy(sign);
        signs.Clear();
        if (time < 1700)
        {
            // BeachNightMarket.draw before 17:00.
            signs.Add(Place("Closed sign", sheet, new RectInt(72, 167, 16, 17), 39 * 64 - 4, 29 * 64 - 12, OrderAt(29 * 64 + 64)));
            signs.Add(Place("Closed sign", sheet, new RectInt(45, 170, 26, 14), 47 * 64 + 28, 34 * 64 - 12, OrderAt(34 * 64 + 64)));
            signs.Add(Place("Closed boat", sheet, new RectInt(89, 164, 18, 23), 19 * 64 + 24, 31 * 64 + 40, OrderAt(31 * 64 + 64)));
        }
        else if (wasClosed)
            StartCoroutine(OpenBoat()); // performTenMinuteUpdate at 1700
        bool sold = paintingSold?.Invoke() == true;
        if (sold && painting != null) { Destroy(painting); painting = null; }
        if (!sold && painting == null && marketNight != null)
        {
            int night = Mathf.Clamp(marketNight(), 1, 3);
            int year = Mathf.Max(1, FarmDayClock.Instance != null ? FarmDayClock.Instance.Date.Year : 1);
            painting = Place("Lupini painting", sheet, new RectInt(144 + (night - 1 + (year - 1) % 3 * 3) * 28, 201, 28, 13),
                41 * 64 + 8, 33 * 64 + 8, OrderAt(34 * 64 + 64));
        }
        if (parrot == null) CreateParrot();
    }

    private IEnumerator OpenBoat()
    {
        var boat = Place("Opening boat", sheet, new RectInt(89, 164, 18, 23), 19 * 64 + 24, 31 * 64 + 40, OrderAt(31 * 64 + 64));
        if (boat == null) yield break;
        var renderer = boat.GetComponent<SpriteRenderer>();
        for (int frame = 0; frame < 3; frame++)
        {
            renderer.sprite = AtlasSprites.FromTop(sheet, new RectInt(89 + frame * 18, 164, 18, 23), new Vector2(0f, 1f));
            yield return new WaitForSeconds(0.1f);
        }
        Destroy(boat);
    }

    /// <summary>UpdateWhenCurrentLocation: a puff at (35, 38) + (9, 6) that rises, grows and fades.</summary>
    private IEnumerator Smoke()
    {
        var puff = Place("Smoke", sheet, new RectInt(0, 180, 9, 11), 35 * 64 + 36, 38 * 64 + 24, WorldSortOrder.LayerFront + 5);
        if (puff == null) yield break;
        var renderer = puff.GetComponent<SpriteRenderer>();
        float drift = (UnityEngine.Random.value - 0.5f) / 100f, speed = 0f, alpha = 0.75f, scale = 1f, age = 0f;
        while (alpha > 0f && puff != null)
        {
            float frames = Time.deltaTime * 60f;
            age += Time.deltaTime;
            int frame = Mathf.Min(2, (int)(age / 0.25f));
            renderer.sprite = AtlasSprites.FromTop(sheet, new RectInt(frame * 9, 180, 9, 11), new Vector2(0f, 1f));
            speed += drift * frames;
            puff.transform.position += new Vector3(speed * frames / 64f, 0.5f * frames / 64f, 0f);
            scale += 0.005f / 4f * frames;
            puff.transform.localScale = Vector3.one * scale;
            alpha -= 0.005f * frames;
            renderer.color = new Color(1f, 1f, 1f, Mathf.Max(0f, alpha));
            yield return null;
        }
        if (puff != null) Destroy(puff);
    }

    private void CreateParrot()
    {
        Texture2D cursors = StardewUiAtlas.Cursors;
        parrot = Place("Emily's parrot", cursors, new RectInt(92, 148, 9, 16), 2968f, 2056f, OrderAt(2056f + 64f));
        if (parrot == null) return;
        parrotRenderer = parrot.GetComponent<SpriteRenderer>();
        parrotHome = parrot.transform.position;
    }

    /// <summary>EmilysParrot.update: hopping, flapping, looking sideways, napping and head bobbing.</summary>
    private void UpdateParrot()
    {
        if (parrotRenderer == null) return;
        float ms = Time.deltaTime * 1000f;
        parrotPhaseTimer -= ms;
        if (parrotPhaseTimer <= 0f)
        {
            parrotPhase = UnityEngine.Random.Range(0, 5);
            parrotPhaseTimer = UnityEngine.Random.Range(4000, 16000);
            if (parrotPhase == 1) parrotPhaseTimer /= 2f;
            else parrot.transform.position = parrotHome;
        }
        parrotFrameTimer -= ms;
        if (parrotFrameTimer <= 0f)
        {
            switch (parrotPhase)
            {
                case 0:
                    if (parrotFrame == 7) { parrotFrame = 0; parrotFrameTimer = 600; }
                    else if (UnityEngine.Random.value < 0.5f) { parrotFrame = 7; parrotFrameTimer = 300; }
                    break;
                case 1: parrotFrameTimer = 0; break;
                case 2: parrotFrame = UnityEngine.Random.Range(3, 5); parrotFrameTimer = 1000; break;
                case 3: parrotFrame = parrotFrame != 5 ? 5 : 6; parrotFrameTimer = 1000; break;
                case 4:
                    parrotFrame = parrotFrame == 1 && UnityEngine.Random.value < 0.1f ? 2 : parrotFrame != 2 ? UnityEngine.Random.Range(0, 2) : 1;
                    parrotFrameTimer = 500;
                    break;
            }
        }
        if (parrotPhase == 1)
        {
            int frame = 6 - (int)parrotPhaseTimer % 1000 / 166;
            parrotFrame = 3 - Mathf.Abs(frame - 3);
            parrot.transform.position = parrotHome + new Vector3(parrotFrame == 0 ? 0f : -8f / 64f, 4f * (3 - parrotFrame) / 64f, 0f);
        }
        RectInt source = parrotPhase == 1 && parrotFrame != 0
            ? new RectInt(38 + parrotFrame * 13, 148, 13, 16) : new RectInt(92 + parrotFrame * 9, 148, 9, 16);
        parrotRenderer.sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors, source, new Vector2(0f, 1f));
    }

    /// <summary>
    /// "GiftGiverQuestion_Yes": the cup appears at (13, 36) after 500 ms, coffee drips into it for two
    /// seconds ("Milking"), then the farmer gets the cup.
    /// </summary>
    internal IEnumerator PourCoffee()
    {
        if (sheet == null) yield break;
        yield return new WaitForSeconds(0.5f);
        var cup = Place("Coffee cup", sheet, new RectInt(354, 168, 32, 32), 13 * 64, 36 * 64, OrderAt(37 * 64));
        yield return new WaitForSeconds(0.25f);
        if (cup != null) cup.GetComponent<SpriteRenderer>().sprite =
            AtlasSprites.FromTop(sheet, new RectInt(386, 168, 32, 32), new Vector2(0f, 1f));
        GameAudio.Play("Milking");
        for (int ms = 0; ms <= 2000; ms += 100)
        {
            StartCoroutine(Drop());
            yield return new WaitForSeconds(0.1f);
        }
        if (cup != null) Destroy(cup);
    }

    private IEnumerator Drop()
    {
        var drop = Place("Coffee drop", sheet, new RectInt(362, 170, 2, 2), 13 * 64 + 32, 36 * 64 + 48, OrderAt(37 * 64) + 1);
        for (float t = 0f; t < 0.1f && drop != null; t += Time.deltaTime)
        {
            drop.transform.position += Vector3.down * (2f * Time.deltaTime * 60f / 64f);
            yield return null;
        }
        if (drop != null) Destroy(drop);
    }
}
