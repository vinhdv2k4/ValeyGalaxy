using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Object.draw, Object.getScale and WoodChipper.draw for placed machines: the swelling while they work, the
/// sprites of a working and a finished machine, the furnace's glow, the loom's spinning wool and the bubble
/// over a finished product.
/// </summary>
internal sealed partial class PlacedObjectsView
{
    private const string CraftablePrefix = "big_craftable_";

    // Machines seen at work and since when (Time.time): the swelling's phase, and whose "dwop" is due.
    private readonly Dictionary<string, float> workingSince = new();
    // WoodChipper.shakeTimer and depositedItem: until when it rattles, and the log going down.
    private static readonly Dictionary<string, (float Until, string Item)> Chipping = new();
    private int lastMinute = -1;

    private sealed class ChipperParts
    {
        public SpriteRenderer Hatch, Log, Wheel, Lid;
        public Sprite[] WheelFrames;
    }

    private static int CraftableIndex(string itemId) =>
        itemId != null && itemId.StartsWith(CraftablePrefix, System.StringComparison.Ordinal) &&
        int.TryParse(itemId.Substring(CraftablePrefix.Length), out int index) ? index : -1;

    /// <summary>
    /// The sprite of a craftable today: "Seasonal" plants and decor show the season's of their four, the Tub o' Flowers
    /// (108) is bare in fall and winter, a Strange Capsule (96) always glows and an egg lies in the Slime Incubator.
    /// </summary>
    private static int DrawnIndex(int index, int season) => index switch
    {
        96 => 97,
        108 => season >= 2 ? 109 : 108,
        48 or 184 or 188 or 192 or 196 or 200 or 204 => index + season,
        _ => index
    };

    private static int Season() => ((FarmDayClock.Instance != null ? FarmDayClock.Instance.Day : lastSnapshot?.gameDay ?? 1) - 1) / 28 % 4;

    private void OnDisable()
    {
        // Nobody hears a machine finish while the map is away.
        workingSince.Clear();
        lastMinute = -1;
    }

    private void SetUpMachine(Entry entry, int index, int drawn)
    {
        entry.Machine = index;
        entry.IdleSprite = entry.Body.sprite;
        if (MachineRules.ShowsNextSprite(index, true) || MachineRules.ShowsNextSprite(index, false))
            entry.NextSprite = CoopEquipmentView.CraftableSprite(drawn + 1);
        if (index is 152 or 153)
        {
            // isLamp: the halo at (-32, -32) once it is truly dark.
            entry.Halo = Part(entry, "Halo", StardewUiAtlas.Cursors, 88, 1779, 32, 32, -32f, -32f, 1);
            if (entry.Halo != null) entry.Halo.color = new Color(1f, 1f, 1f, 0.75f);
        }
        if (index == MachineRules.Loom)
        {
            Texture2D objects = Resources.Load<Texture2D>("Maps/springobjects");
            if (objects != null)
            {
                entry.Wool = NewPart(entry, "Wool", 1);
                entry.Wool.sprite = AtlasSprites.Cell(objects, 435);
                entry.Wool.transform.localPosition = new Vector3(0.5f, 1f, 0f);
            }
        }
        if (index == MachineRules.WoodChipper) entry.Chipper = SetUpChipper(entry);
        if (entry.Data.itemId == CookoutFireId) SetUpFire(entry);
    }

    /// <summary>Torch.draw of the Cookout Kit's fire (278): three flames at 3x behind the pot of the next sprite.</summary>
    private static void SetUpFire(Entry entry)
    {
        entry.Flames = new[]
        {
            Part(entry, "Flame", StardewUiAtlas.Cursors, 276, 1985, 12, 11, 12f, 56f, 1),
            Part(entry, "Flame", StardewUiAtlas.Cursors, 276, 1985, 12, 11, 20f, 64f, 2),
            Part(entry, "Flame", StardewUiAtlas.Cursors, 276, 1985, 12, 11, 12f, 76f, 3)
        };
        foreach (SpriteRenderer flame in entry.Flames)
        {
            if (flame == null) continue;
            flame.transform.localScale = new Vector3(0.75f, 0.75f, 1f);
            flame.enabled = true;
        }
        SpriteRenderer pot = Part(entry, "Pot", Resources.Load<NpcCatalog>("NpcCatalog")?.craftablesAtlas,
            279 % 8 * 16, 279 / 8 * 32, 16, 16, 0f, 12f, 4);
        if (pot != null) pot.enabled = true;
    }

    /// <summary>Four frames of 100 ms, each flame out of step by its tile.</summary>
    private static void UpdateFire(Entry entry)
    {
        for (int i = 0; i < entry.Flames.Length; i++)
        {
            if (entry.Flames[i] == null) continue;
            int phase = entry.Data.x * (i == 0 ? 3047 : i == 1 ? 2047 : 2077) + entry.Data.y * (i == 0 ? 88 : 98);
            int frame = (int)((Time.time * 1000f + phase) % 400f / 100f);
            entry.Flames[i].sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors, 276 + frame * 12, 1985, 12, 11, Vector2.up, 16f);
        }
    }

    private static SpriteRenderer NewPart(Entry entry, string label, int above)
    {
        var go = new GameObject(label);
        go.transform.SetParent(entry.Body.transform, false);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sortingOrder = entry.Body.sortingOrder + above;
        renderer.enabled = false;
        return renderer;
    }

    /// <summary>A piece of a sheet drawn at 4x over the machine, at pixels from the sprite's top-left corner.</summary>
    private static SpriteRenderer Part(Entry entry, string label, Texture2D sheet, int x, int y, int width, int height,
        float left, float top, int above)
    {
        if (sheet == null) return null;
        SpriteRenderer renderer = NewPart(entry, label, above);
        renderer.sprite = AtlasSprites.FromTop(sheet, x, y, width, height, Vector2.up, 16f);
        renderer.transform.localPosition = new Vector3(left / 64f, 2f - top / 64f, 0f);
        return renderer;
    }

    private static ChipperParts SetUpChipper(Entry entry)
    {
        Texture2D sheet = Resources.Load<NpcCatalog>("NpcCatalog")?.craftablesAtlas;
        if (sheet == null) return null;
        var parts = new ChipperParts
        {
            Hatch = Part(entry, "Hatch", sheet, 80, 833, 16, 15, 0f, 4f, 3),
            Wheel = Part(entry, "Wheel", sheet, 80, 848, 8, 7, 24f, 68f, 1),
            Lid = Part(entry, "Lid", sheet, 51, 841, 10, 6, 12f, 36f, 1),
            Log = NewPart(entry, "Log", 2),
            WheelFrames = new Sprite[4]
        };
        for (int i = 0; i < 4; i++)
            parts.WheelFrames[i] = AtlasSprites.FromTop(sheet, 80 + i % 2 * 8, 848 + i / 2 * 7, 8, 7, Vector2.up, 16f);
        return parts;
    }

    private static float Jitter() => Random.Range(-1, 2) / 64f;

    private static readonly Dictionary<string, (int Day, float At)> StruckRods = new();

    /// <summary>Lightning took a rod of the Farm: it shakes and works from now; the server fills it at night.</summary>
    internal static void StrikeRod(int x, int y)
    {
        foreach (OnlinePlacedObject placed in lastSnapshot?.placedObjects ?? System.Array.Empty<OnlinePlacedObject>())
            if (placed.location == "Farm" && placed.x == x && placed.y == y && placed.itemId == "big_craftable_9")
                StruckRods[placed.id] = (lastSnapshot.gameDay, Time.time);
    }

    private static bool Struck(OnlinePlacedObject rod, out float at)
    {
        at = -1f;
        if (StruckRods.Count == 0 || !StruckRods.TryGetValue(rod.id, out var strike)) return false;
        if (strike.Day != lastSnapshot.gameDay) { StruckRods.Remove(rod.id); return false; }
        at = strike.At;
        return true;
    }

    /// <param name="tick">Ten more minutes have passed on the clock.</param>
    private void UpdateMachine(Entry entry, long now, bool tick)
    {
        OnlinePlacedObject data = entry.Data;
        bool holds = !string.IsNullOrEmpty(data.output);
        bool egg = (entry.Machine == MachineRules.SlimeIncubator || CoopEquipmentView.IsIncubator(data.itemId)) &&
                   !string.IsNullOrEmpty(data.variant);
        bool ready = holds && now >= data.readyAt, working = holds && !ready || egg && now < data.readyAt;
        float struckAt = -1f;
        if (entry.Machine == MachineRules.LightningRod && Struck(data, out struckAt) && !holds) working = true;

        if (working)
        {
            if (!workingSince.ContainsKey(data.id)) workingSince[data.id] = Time.time;
            else if (tick && Random.value < 0.33f) MachineEffects.Working(entry.Machine, data.output, entry.BasePosition + Vector3.up);
        }
        else if (workingSince.Remove(data.id) && ready && MinuteOfDay() > MachineRules.DayStart) GameAudio.Play("dwop");

        if (entry.NextSprite != null)
            entry.Body.sprite = egg || (ready || working) && MachineRules.ShowsNextSprite(entry.Machine, ready)
                ? entry.NextSprite : entry.IdleSprite;
        if (entry.Machine == MachineRules.Furnace && entry.Light != null)
            if (entry.Light.enabled != working) entry.Light.enabled = working;
        if (entry.Halo != null)
            entry.Halo.enabled = FarmDayClock.Instance != null && FarmDayClock.Instance.TimeOfDay >= TrulyDarkTime(Season());

        if (entry.Wool != null)
        {
            entry.Wool.enabled = working;
            // Loom: scale.X is an angle that grows 0.04 a tick (clockwise).
            if (working) entry.Wool.transform.localRotation = Quaternion.Euler(0f, 0f, -0.04f * 60f * Mathf.Rad2Deg * Time.time % 360f);
        }
        if (entry.Flames != null) UpdateFire(entry);
        if (entry.Chipper != null) UpdateChipper(entry, working);
        else
        {
            // scale.X falls from 5 by 0.1 a tick and starts again at 10: |scale.X - 5| * 4 px wider, half that taller. The
            // Heater (104) has its minutes set all winter.
            bool heater = entry.Machine == 104 && Season() == 3;
            float since = working && workingSince.TryGetValue(data.id, out float start) ? start : 0f;
            float grow = working && MachineRules.Pulses(entry.Machine) || heater
                ? Mathf.Abs(Mathf.Repeat(5f - (Time.time - since) * 6f, 10f) - 5f) * 4f : 0f;
            entry.Body.transform.localScale = new Vector3((64f + grow) / 64f, (128f + grow * 0.5f) / 128f, 1f);
            entry.Body.transform.position = entry.BasePosition - new Vector3(grow * 0.5f / 64f, 0f, 0f);
            // Object.shakeTimer = 1000.
            if (struckAt >= 0f && Time.time < struckAt + 1f) entry.Body.transform.position += new Vector3(Jitter(), Jitter(), 0f);
        }
        UpdateBubble(entry, ready);
    }

    /// <summary>Game1.getTrulyDarkTime: 20:00 in spring and summer, 19:00 in fall, 18:00 in winter.</summary>
    private static int TrulyDarkTime(int season) => season switch { 2 => 1900, 3 => 1800, _ => 2000 };

    private static void UpdateChipper(Entry entry, bool working)
    {
        ChipperParts parts = entry.Chipper;
        Transform body = entry.Body.transform;
        float left = Chipping.TryGetValue(entry.Data.id, out var chipping) ? chipping.Until - Time.time : 0f;
        bool shaking = left > 0f;
        if (!shaking && chipping.Item != null) Chipping.Remove(entry.Data.id);
        // Always 4 px wider and 2 px taller; it rattles a pixel every way while the log goes down.
        body.localScale = new Vector3(68f / 64f, 130f / 128f, 1f);
        body.position = entry.BasePosition + new Vector3(-2f / 64f, 0f, 0f) +
            (shaking ? new Vector3(Jitter(), Jitter(), 0f) : Vector3.zero);
        if (parts.Hatch != null) parts.Hatch.enabled = shaking;
        bool log = shaking && working;
        parts.Log.enabled = log;
        if (log)
        {
            if (parts.Log.sprite == null)
                parts.Log.sprite = AtlasSprites.Cell(Resources.Load<Texture2D>("Maps/springobjects"),
                    Mathf.Max(0, ItemCatalogInfo.ObjectOf(chipping.Item).Index));
            // From 16 px above the middle of the upper tile down to it, shrinking to three quarters.
            float t = Mathf.Clamp01(1f - left);
            parts.Log.transform.localPosition = new Vector3(0.5f + Jitter() * 2f, 1.5f + (1f - t) * 0.25f + Jitter() * 2f, 0f);
            parts.Log.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.75f, t);
        }
        if (parts.Wheel != null)
        {
            parts.Wheel.enabled = working;
            if (working) parts.Wheel.sprite = parts.WheelFrames[(int)(Time.time * 1000f % 200f) / 50 % 4];
        }
        if (parts.Lid != null)
        {
            parts.Lid.enabled = working;
            if (working) parts.Lid.transform.localPosition = new Vector3(12f / 64f + Jitter(), 2f - 36f / 64f + Jitter(), 0f);
        }
    }

    /// <summary>readyForHarvest: the bubble (Cursors 141, 465) and the product, both at 0.75, bobbing 4 px on a slow sine.</summary>
    private void UpdateBubble(Entry entry, bool ready)
    {
        if (ready && entry.Bubble == null) CreateBubble(entry);
        if (entry.Bubble == null) return;
        entry.Bubble.enabled = ready;
        entry.BubbleItem.enabled = ready;
        float bob = 4f * Mathf.Round(Mathf.Sin(Time.time * 4f) * 100f) / 100f;
        entry.Bubble.transform.position = entry.BasePosition + new Vector3(-0.125f, 1.25f - bob / 64f, 0f);
    }
}
