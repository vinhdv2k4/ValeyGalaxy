using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// The Wizard's magic on the client:
/// <list type="bullet">
/// <item>the WizardHouse book (GameLocation.performAction "WizardBook": the magical CarpenterMenu once the
/// farmer has the Magic Ink) and the Magic Ink in the Witch's Hut ("MagicInk", WitchHut tile 4, 11);</item>
/// <item>Building.performActionOnConstruction for a magical building (wand, flash, sparkles, the building
/// rising out of the ground over 2 s with pink sparkles along its top);</item>
/// <item>the obelisks (Building.doAction / obeliskWarpForReal) and the Gold Clock's hands (Building.draw);</item>
/// <item>the totems (Object.performUseAction, totemWarp / totemWarpForReal, rainTotem).</item>
/// </list>
/// The server takes the totem and decides tomorrow's weather; warping is the farmer's own.
/// </summary>
internal sealed class WizardMagic : MonoBehaviour
{
    internal const string MagicInkFlag = "hasPickedUpMagicInk";
    internal const string JunimoHutKind = "JunimoHut", EarthObeliskKind = "EarthObelisk", WaterObeliskKind = "WaterObelisk",
        DesertObeliskKind = "DesertObelisk", GoldClockKind = "GoldClock";
    /// <summary>CarpenterMenu(magicalConstruction: true), in its order.</summary>
    internal static readonly string[] BuildingKinds =
        { JunimoHutKind, EarthObeliskKind, WaterObeliskKind, DesertObeliskKind, GoldClockKind };

    private static readonly Vector2Int BookTile = new(2, 13), InkTile = new(4, 11);
    private const int InkTakenTile = 113;
    private const string RainTotemId = "object_681";

    private static WizardMagic host;
    /// <summary>True while a totem or an obelisk is working: the farmer cannot act.</summary>
    internal static bool Busy { get; private set; }
    // A totem request or warp cut off by a scene change would leave the farmer frozen for good.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetBusyOnSceneLoad() =>
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => Busy = false;

    private static WizardMagic Host
    {
        get
        {
            if (host != null) return host;
            var go = new GameObject("Wizard Magic");
            DontDestroyOnLoad(go);
            host = go.AddComponent<WizardMagic>();
            return host;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        LocationManager.ArrivedBehindFade -= OnArrived;
        LocationManager.ArrivedBehindFade += OnArrived;
    }

    private static OnlineGameState LocalOnline =>
        LocationManager.Instance?.LocalFarmer != null ? LocationManager.Instance.LocalFarmer.GetComponent<OnlineGameState>() : null;

    private static bool HasMagicInk(OnlineGameState online) => online?.Snapshot?.milestones?.HasSeen(MagicInkFlag) == true;

    // ── Witch's Hut ──────────────────────────────────────────────────────────────────────────

    /// <summary>GameLocation.MakeMapModifications for the WitchHut: once taken, the ink is gone from the table.</summary>
    private static void OnArrived(GameLocation map)
    {
        if (map != null && map.LocationName == "WitchHut" && HasMagicInk(LocalOnline)) RemoveInkBottle(map);
    }

    private static void RemoveInkBottle(GameLocation map)
    {
        Tilemap buildings = map.transform.Find("Buildings")?.GetComponent<Tilemap>();
        var cell = new Vector3Int(InkTile.x, -InkTile.y, 0);
        TileBase reference = buildings != null ? buildings.GetTile(cell) : null;
        TileBase taken = MapLightingData.TileFromSameSheet(reference, InkTakenTile);
        if (taken != null) buildings.SetTile(cell, taken);
    }

    // ── Action button ────────────────────────────────────────────────────────────────────────

    /// <summary>The Wizard's book, the Magic Ink and the obelisks.</summary>
    internal static bool TryInteract(Vector2? pointer, CharacterMotor motor, PlayerInventory inventory)
    {
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        var online = inventory != null ? inventory.GetComponent<OnlineGameState>() : null;
        if (map == null || motor == null || online == null) return false;
        if (Busy) return true;
        Vector3 standing = motor.StandingPosition;
        switch (map.LocationName)
        {
            case "WizardHouse" when NpcShop.HitActionTile(pointer, standing, motor.Facing, BookTile.x, BookTile.y):
                // Without the Magic Ink the book cannot be read and nothing happens.
                if (HasMagicInk(online)) NpcShop.OpenWizardBook(inventory);
                return true;
            case "WitchHut" when !HasMagicInk(online) && NpcShop.HitActionTile(pointer, standing, motor.Facing, InkTile.x, InkTile.y):
                Busy = true;
                online.PickUpMagicInk(error =>
                {
                    Busy = false;
                    if (error != null) { NpcConversation.ShowNotice(error); return; }
                    RemoveInkBottle(map);
                    // Farmer.addItemByMenuIfNecessaryElseHoldUp(new SpecialItem(7)).
                    Sprite ink = AtlasSprites.FromTop(StardewUiAtlas.Cursors, 241, 320, 16, 16, new Vector2(0.5f, 0.5f));
                    motor.GetComponent<NetworkPlayerController>()?.PresentReward(ink,
                        "Bạn tìm thấy Mực ma thuật! Giờ bạn đã có thể đọc cuốn sách xây dựng của Pháp sư.");
                });
                return true;
            case "Farm":
                return TryObelisk(pointer, motor, map);
        }
        return false;
    }

    /// <summary>Building.doAction: an obelisk answers on any tile it stands on.</summary>
    private static bool TryObelisk(Vector2? pointer, CharacterMotor motor, GameLocation map)
    {
        Vector2 standing = motor.StandingPosition;
        Vector2 target = pointer ?? standing + (motor.Facing.sqrMagnitude > 0.001f ? motor.Facing.normalized : Vector2.down);
        Vector2Int tile = NpcPathfinder.WorldToTile(target);
        foreach (OnlineRanchHome home in FarmRanchView.Homes)
        {
            if (home.level < 1 || WarpOf(home.kind) == null || !home.Contains(tile.x, tile.y)) continue;
            if (((Vector2)map.TileCenter(tile.x, tile.y) - standing).sqrMagnitude > 1.8f * 1.8f) continue;
            var (location, x, y) = WarpOf(home.kind).Value;
            Host.StartCoroutine(Host.WarpAway(motor, location, x, y));
            return true;
        }
        return false;
    }

    /// <summary>obeliskWarpForReal and totemWarpForReal destinations.</summary>
    private static (string Location, int X, int Y)? WarpOf(string kind) => kind switch
    {
        EarthObeliskKind or "object_689" => ("Mountain", 31, 20),
        WaterObeliskKind or "object_690" => ("Beach", 20, 4),
        DesertObeliskKind or "object_261" => ("Desert", 35, 43),
        // Farm.GetMapPropertyPosition("WarpTotemEntry", 48, 7): the standard farm has no such property.
        "object_688" => ("Farm", 48, 7),
        _ => null
    };

    // ── Totems ───────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Object.performUseAction with a totem in hand. Not while an event, a festival or a fade is on
    /// (the original also stops it while swimming, bathing or on a bridge).
    /// </summary>
    internal static bool TryUseTotem(CharacterMotor motor, PlayerInventory inventory)
    {
        InventorySlot held = inventory != null ? inventory.SelectedItem : null;
        string itemId = held?.itemData?.itemId;
        if (motor == null || held == null || held.amount <= 0 || itemId == null) return false;
        bool rain = itemId == RainTotemId;
        if (!rain && WarpOf(itemId) == null) return false;
        if (Busy) return true;
        var manager = LocationManager.Instance;
        if (manager == null || manager.IsWarping || DailyEventPlayer.Active?.AtFestival == true ||
            DailyEventPlayer.Active?.IsBusy == true) return true;
        var online = inventory.GetComponent<OnlineGameState>();
        if (online == null) return true;
        Busy = true;
        online.UseTotem(inventory.SelectedIndex, itemId, error =>
        {
            if (error != null)
            {
                Busy = false;
                NpcConversation.ShowNotice(error);
                return;
            }
            Host.StartCoroutine(rain ? Host.RainTotem(motor) : Host.WarpTotem(motor, itemId));
        });
        return true;
    }

    /// <summary>Object.performUseAction for a Warp Totem: Farm that is not the farmer's own (the Night Market's warper).</summary>
    internal static void WarpHome(CharacterMotor motor)
    {
        if (Busy || motor == null) return;
        Busy = true;
        Host.StartCoroutine(Host.WarpTotem(motor, "object_688"));
    }

    private static Color GlowOf(string itemId) => itemId switch
    {
        "object_688" => new Color(50f / 255f, 205f / 255f, 50f / 255f),   // LimeGreen
        "object_689" => new Color(1f, 69f / 255f, 0f),                    // OrangeRed
        "object_261" => new Color(1f, 200f / 255f, 0f),
        _ => new Color(173f / 255f, 216f / 255f, 230f / 255f)            // LightBlue
    };

    /// <summary>
    /// performUseAction for a Warp Totem: "warrior", the farmer faces down holding it up (frame 57)
    /// for 2 s while the totem rises with two smaller copies, the screen glows the totem's colour
    /// and sprinkles gather; then totemWarp.
    /// </summary>
    private IEnumerator WarpTotem(CharacterMotor motor, string itemId)
    {
        Freeze(motor);
        GameAudio.PlayMusic("none");
        GameAudio.Play("warrior");
        var animation = motor.GetComponent<PlayerAnimationController>();
        animation?.HoldReward();
        if (animation != null) animation.JitterStrength = 1f;
        Vector3 feet = motor.StandingPosition;
        Sprite totem = ObjectSprite(itemId);
        // Position + (0, -96): the sprite's top-left 1.5 tiles above the farmer's tile.
        Vector3 above = feet + new Vector3(0f, 1.5f, 0f);
        MagicSprite.Spawn(totem, above, motion: new Vector2(0f, 1f), scale: 1f, scaleChange: 0.01f, alphaFade: 0.0075f, periodic: true);
        MagicSprite.Spawn(totem, above + Vector3.left, motion: new Vector2(0f, 0.5f), scale: 0.5f, scaleChange: 0.005f,
            alphaFade: 0.0075f, periodic: true, delay: 0.01f);
        MagicSprite.Spawn(totem, above + Vector3.right, motion: new Vector2(0f, 0.5f), scale: 0.5f, scaleChange: 0.005f,
            alphaFade: 0.0075f, periodic: true, delay: 0.02f);
        StartCoroutine(ScreenGlow(GlowOf(itemId)));
        Sprinkles(feet);
        yield return new WaitForSeconds(2f);
        animation?.StopAction();
        if (WarpOf(itemId) is { } warp) yield return WarpAway(motor, warp.Location, warp.X, warp.Y, frozen: true);
        else Release(motor);
    }

    /// <summary>
    /// Object.rainTotem: "thunder", a slate blue glow, the farmer holds the totem up for 2 s while
    /// clouds puff out of it and it shoots into the sky; "rainsound" after 2 s, and the promise of
    /// rain when tomorrow is not a festival day.
    /// </summary>
    private IEnumerator RainTotem(CharacterMotor motor)
    {
        Freeze(motor);
        GameAudio.Play("thunder");
        StartCoroutine(ScreenGlow(new Color(106f / 255f, 90f / 255f, 205f / 255f)));
        var animation = motor.GetComponent<PlayerAnimationController>();
        animation?.HoldReward();
        Vector3 feet = motor.StandingPosition;
        Sprite cloud = AtlasSprites.FromTop(StardewUiAtlas.Cursors, 648, 1045, 52, 33, new Vector2(0f, 1f));
        Vector3 origin = feet + new Vector3(-0.5f, 2f, 0f);
        for (int i = 0; i < 6; i++)
        {
            MagicSprite.Spawn(cloud, origin, motion: new Vector2(UnityEngine.Random.Range(-10, 11) / 10f, 2f), scale: 0.5f,
                scaleChange: 0.01f, alphaFade: 0.01f, alpha: 0.8f, delay: i * 0.2f);
            MagicSprite.Spawn(cloud, origin, motion: new Vector2(UnityEngine.Random.Range(-30, -10) / 10f, 1f), scale: 0.25f,
                scaleChange: 0.01f, alphaFade: 0.01f, alpha: 0.8f, delay: 0.1f + i * 0.2f);
            MagicSprite.Spawn(cloud, origin, motion: new Vector2(UnityEngine.Random.Range(10, 30) / 10f, 1f), scale: 0.25f,
                scaleChange: 0.01f, alphaFade: 0.01f, alpha: 0.8f, delay: 0.2f + i * 0.2f);
        }
        MagicSprite.Spawn(ObjectSprite(RainTotemId), feet + new Vector3(0f, 1.5f, 0f), motion: new Vector2(0f, 7f),
            acceleration: new Vector2(0f, -0.1f), scale: 1f, scaleChange: 0.015f, alphaFade: 0.0075f, periodic: true);
        yield return new WaitForSeconds(2f);
        GameAudio.Play("rainsound");
        animation?.StopAction();
        Release(motor);
        var clock = FarmDayClock.Instance;
        var date = clock != null ? clock.Date : default;
        bool festivalEve = clock != null && date.DayOfSeason < DailyEvents.FarmDate.DaysPerSeason &&
            DailyEventAssets.Calendar != null && DailyEventAssets.Calendar.IsFestivalDay(new DailyEvents.FarmDate(clock.Day + 1));
        if (!festivalEve) NpcConversation.ShowNotice("Mây đen đang kéo đến... Ngày mai trời sẽ mưa.");
    }

    // ── Warping (totemWarp / Building.doAction for obelisks) ─────────────────────────────────

    /// <summary>
    /// totemWarp and the obelisk's doAction: twelve sparkles (objects 354-359) around the farmer,
    /// "wand", the farmer vanishes in a white flash, a line of sparkles (animations row 6) across
    /// the farmer's row from x + 8 to x - 8, and one second later the warp behind a fade.
    /// </summary>
    private IEnumerator WarpAway(CharacterMotor motor, string location, int x, int y, bool frozen = false)
    {
        if (!frozen) { Busy = true; Freeze(motor); }
        var manager = LocationManager.Instance;
        Vector3 feet = motor.StandingPosition;
        Texture2D objects = Resources.Load<Texture2D>("Maps/springobjects");
        var sparkle = new Sprite[6];
        for (int i = 0; i < sparkle.Length; i++) sparkle[i] = AtlasSprites.Cell(objects, 354 + i);
        for (int i = 0; i < 12; i++)
            MagicSprite.Spawn(sparkle, feet + new Vector3(UnityEngine.Random.Range(-4f, 3f), UnityEngine.Random.Range(-3f, 4f), 0f),
                UnityEngine.Random.Range(25, 75) / 1000f, flip: UnityEngine.Random.value < 0.5f);
        GameAudio.Play("wand");
        var hidden = HideFarmer(motor);
        StartCoroutine(Flash());
        Vector2Int tile = NpcPathfinder.WorldToTile(feet);
        GameLocation map = manager != null ? manager.CurrentLocation : null;
        if (map != null)
            for (int i = 0; i <= 16; i++)
                SheetAnimationEffect.Row(map.TileCenter(tile.x + 8 - i, tile.y), 6, i * 0.025f);
        yield return new WaitForSeconds(1f);
        if (manager != null)
        {
            manager.WarpFarmer(location, x, y, Vector2.down);
            yield return null;
            while (manager.IsWarping) yield return null;
        }
        foreach (Renderer renderer in hidden) if (renderer != null) renderer.enabled = true;
        if (motor.TryGetComponent(out PlayerAppearance farmer)) farmer.Away = false;
        Release(motor);
    }

    private static void Freeze(CharacterMotor motor)
    {
        Busy = true;
        motor.SetMovement(Vector2.zero);
        motor.FaceTowards(Vector2.down);
        motor.IsMovementEnabled = false;
    }

    private static void Release(CharacterMotor motor)
    {
        if (motor != null) motor.IsMovementEnabled = true;
        Busy = false;
    }

    /// <summary>Game1.displayFarmer = false.</summary>
    private static List<Renderer> HideFarmer(CharacterMotor motor)
    {
        var hidden = new List<Renderer>();
        if (motor.TryGetComponent(out PlayerAppearance farmer)) farmer.Away = true;
        foreach (Renderer renderer in motor.GetComponentsInChildren<Renderer>())
            if (renderer.enabled) { renderer.enabled = false; hidden.Add(renderer); }
        return hidden;
    }

    /// <summary>
    /// Game1.screenGlowOnce and UpdateOther: up 0.03 a tick to 0.6, or when it is held for
    /// <paramref name="holdSeconds"/> up 0.005 a tick to 0.3; then down 0.01 a tick.
    /// </summary>
    internal static IEnumerator ScreenGlow(Color color, float holdSeconds = 0f)
    {
        var manager = LocationManager.Instance;
        if (manager == null) yield break;
        float alpha = 0f, held = 0f, most = holdSeconds > 0f ? 0.3f : 0.6f;
        while (alpha < most || held < holdSeconds)
        {
            if (manager.IsWarping) yield break;
            manager.SetCutsceneFade(alpha, color);
            yield return null;
            held += Time.deltaTime;
            alpha = Mathf.Min(most, alpha + (holdSeconds > 0f ? 0.3f : 1.8f) * Time.deltaTime);
        }
        for (; alpha > 0f; alpha -= 0.6f * Time.deltaTime)
        {
            if (manager.IsWarping) yield break;
            manager.SetCutsceneFade(alpha, color);
            yield return null;
        }
        manager.SetCutsceneFade(0f);
    }

    /// <summary>Game1.flashAlpha: a white flash fading out.</summary>
    internal static IEnumerator Flash(float from = 1f)
    {
        var manager = LocationManager.Instance;
        if (manager == null) yield break;
        for (float alpha = Mathf.Min(1f, from); alpha > 0f; alpha -= 3f * Time.deltaTime)
        {
            if (manager.IsWarping) yield break;
            manager.SetCutsceneFade(alpha, Color.white);
            yield return null;
        }
        manager.SetCutsceneFade(0f);
    }

    /// <summary>Utility.addSprinklesToLocation(16 x 16 tiles, 1300 ms, one every 20 ms, motion toward the centre).</summary>
    private static void Sprinkles(Vector3 center)
    {
        Sprite[] frames = SheetAnimationEffect.Frames(new RectInt(0, 10 * 64, 64, 64), 8);
        if (frames == null) return;
        for (int i = 0; i < 65; i++)
        {
            var offset = new Vector3(UnityEngine.Random.Range(-8f, 8f), UnityEngine.Random.Range(-8f, 8f), 0f);
            MagicSprite.Spawn(frames, center + offset, 0.1f, delay: i * 0.02f, motionWorld: -offset.normalized * 3f);
        }
    }

    private static Sprite ObjectSprite(string itemId)
    {
        Texture2D objects = Resources.Load<Texture2D>("Maps/springobjects");
        return int.TryParse(itemId.Replace("object_", ""), out int index) ? AtlasSprites.Cell(objects, index) : null;
    }

    // ── Magical construction ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Building.performActionOnConstruction for a magical building: "axchop", "wand", eight
    /// "dirtyHit"s 210 ms apart, a flash, sparkles (Cursors 666,1851) over the whole building, and
    /// Building.drawInConstruction for newConstructionTimer 2000: the building grows up out of the
    /// ground with pink sparkles running along its top edge.
    /// </summary>
    internal static void PlayMagicConstruction(GameLocation map, string kind, int x, int y)
    {
        if (map == null) return;
        Host.StartCoroutine(Host.MagicConstruction(map, kind, x, y));
    }

    private IEnumerator MagicConstruction(GameLocation map, string kind, int x, int y)
    {
        GameAudio.Play("axchop");
        GameAudio.Play("wand");
        StartCoroutine(DirtyHits());
        StartCoroutine(Flash(1f));
        RanchFootprintView footprint = FarmRanchAssets.Footprint(kind);
        Sprite full = FarmRanchView.BuildingSprite(kind, 1);
        if (footprint == null || full == null) yield break;
        Vector3 origin = FarmRanchView.FootprintOrigin(map, x, y, footprint.height);
        float heightTiles = full.rect.height / 16f;
        Texture2D cursors = StardewUiAtlas.Cursors;
        var twinkle = new Sprite[4];
        for (int i = 0; i < twinkle.Length; i++) twinkle[i] = AtlasSprites.FromTop(cursors, 666 + i * 8, 1851, 8, 8, new Vector2(0.5f, 0.5f));
        for (int column = 0; column < full.rect.width / 16f * 2; column++)
        for (int row = Mathf.RoundToInt(heightTiles * 2); row >= 0; row--)
        {
            var at = origin + new Vector3(column * 0.5f + UnityEngine.Random.Range(-0.5f, 0.5f),
                heightTiles - row * 0.5f + UnityEngine.Random.Range(-0.5f, 0.5f), 0f);
            MagicSprite.Spawn(twinkle, at, 0.04f, loops: 2, scale: 0.5f);
        }

        // The finished building is hidden while it rises.
        var rising = new GameObject("Magic Construction").AddComponent<SpriteRenderer>();
        rising.transform.SetParent(map.transform, false);
        rising.transform.position = origin;
        rising.sortingOrder = WorldSortOrder.GetOrder(origin.y);
        var sparks = new List<SpriteRenderer>();
        int count = footprint.width * 4;
        for (int i = 0; i < count; i++)
        {
            var spark = new GameObject("Spark").AddComponent<SpriteRenderer>();
            spark.transform.SetParent(rising.transform, false);
            spark.sortingOrder = rising.sortingOrder + 1;
            sparks.Add(spark);
        }
        SpriteRenderer building = null;
        for (float timer = 2f; timer > 0f && rising != null; timer -= Time.deltaTime)
        {
            if (building == null) building = FindBuilding(map, kind, x, y);
            if (building != null) building.enabled = false;
            float t = 1f - timer / 2f;
            int pixels = Mathf.Clamp(Mathf.RoundToInt(full.rect.height * t), 1, (int)full.rect.height);
            Rect source = full.rect;
            rising.sprite = AtlasSprites.Get(full.texture, new Rect(source.x, source.y, source.width, pixels), Vector2.zero);
            float top = pixels / 16f;
            int frame = Mathf.FloorToInt((2f - timer) * 1000f);
            for (int i = 0; i < sparks.Count; i++)
            {
                int index = (frame + i * 4) % 56 / 8;
                sparks[i].sprite = AtlasSprites.FromTop(cursors, 536 + index * 8, 1945, 8, 8, Vector2.zero);
                sparks[i].color = i % 2 == 1 ? new Color(1f, 192f / 255f, 203f / 255f) : new Color(1f, 182f / 255f, 193f / 255f);
                sparks[i].transform.localScale = Vector3.one * (1f + UnityEngine.Random.Range(0, 100) / 100f) * 0.5f * 4f / 4f;
                sparks[i].transform.localPosition = new Vector3(i * 0.25f + UnityEngine.Random.Range(-1, 2) / 64f,
                    top + (i % 2 == 0 ? 0.5f : 0.125f) + UnityEngine.Random.Range(-1, 2) / 64f, 0f);
            }
            yield return null;
        }
        if (rising != null) Destroy(rising.gameObject);
        building = FindBuilding(map, kind, x, y);
        if (building != null) building.enabled = true;
    }

    private static IEnumerator DirtyHits()
    {
        for (int i = 0; i < 8; i++)
        {
            yield return new WaitForSeconds(i == 0 ? 0.1f : 0.21f);
            GameAudio.Play("dirtyHit");
        }
    }

    private static SpriteRenderer FindBuilding(GameLocation map, string kind, int x, int y)
    {
        foreach (OnlineRanchHome home in FarmRanchView.Homes)
        {
            if (home.kind != kind || home.x != x || home.y != y) continue;
            foreach (SpriteRenderer renderer in map.GetComponentsInChildren<SpriteRenderer>())
                if (renderer.gameObject.name == "RanchBuilding:" + home.id) return renderer;
        }
        return null;
    }

    // ── Drawing ──────────────────────────────────────────────────────────────────────────────

    /// <summary>CarpenterMenu's viewer: the whole sheet of an obelisk or the Gold Clock (no animal-door strip).</summary>
    internal static bool TryDrawInMenu(string kind, Rect box)
    {
        if (kind is not (EarthObeliskKind or WaterObeliskKind or DesertObeliskKind or GoldClockKind)) return false;
        Texture2D art = FarmRanchAssets.Art(FarmRanchAssets.Plan(kind, 1)?.name);
        if (art == null) return false;
        if (Event.current.type != EventType.Repaint) return true;
        float scale = Mathf.Min(4f, box.width / art.width, box.height / art.height);
        var size = new Vector2(art.width, art.height) * scale;
        GUI.DrawTexture(new Rect(box.center - size * 0.5f, size), art);
        return true;
    }

    /// <summary>Building.draw for a magical Gold Clock: its hour and minute hands and the nub.</summary>
    internal static void Decorate(GameLocation map, Transform display, IReadOnlyList<OnlineRanchHome> homes)
    {
        foreach (OnlineRanchHome home in homes)
        {
            if (home.level < 1 || home.kind != GoldClockKind) continue;
            var go = new GameObject("Gold Clock Hands");
            go.transform.SetParent(display, false);
            go.AddComponent<GoldClockHands>().Setup(map, home);
        }
    }

    private sealed class GoldClockHands : MonoBehaviour
    {
        private Transform hour, minute;

        internal void Setup(GameLocation map, OnlineRanchHome home)
        {
            Texture2D cursors = StardewUiAtlas.Cursors;
            if (cursors == null) return;
            // (tileX * 64 + 92, tileY * 64 - 40): above the footprint's top-left corner.
            Vector3 origin = FarmRanchView.FootprintOrigin(map, home.x, home.y, home.height);
            transform.position = origin + new Vector3(92f / 64f, home.height + 40f / 64f, 0f);
            int order = WorldSortOrder.GetOrder(origin.y) + 1;
            // Town.hourHandSource (369,399,5,9) about (2.5, 8) and minuteHandSource (363,395,5,13) about (2.5, 12), at scale 3.
            hour = Piece(AtlasSprites.FromTop(cursors, 369, 399, 5, 9, new Vector2(0.5f, 1f / 9f), 64f / 3f), order);
            minute = Piece(AtlasSprites.FromTop(cursors, 363, 395, 5, 13, new Vector2(0.5f, 1f / 13f), 64f / 3f), order + 1);
            // Town.clockNub (375,404,4,4) about (2, 2), at scale 4.
            Piece(AtlasSprites.FromTop(cursors, 375, 404, 4, 4, new Vector2(0.5f, 0.5f)), order + 2);
            Update();
        }

        private Transform Piece(Sprite sprite, int order)
        {
            var go = new GameObject("Hand");
            go.transform.SetParent(transform, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            return go.transform;
        }

        private void Update()
        {
            var clock = FarmDayClock.Instance;
            if (clock == null || hour == null) return;
            int time = clock.TimeOfDay;
            float interval = clock.DayProgress * 120f % 1f; // gameTimeInterval / 7000
            float hourAngle = 2f * Mathf.PI * (time % 1200 / 1200f) + interval / 23f;
            float minuteAngle = 2f * Mathf.PI * (time % 1000 % 100 % 60 / 60f) + interval * 1.02f;
            hour.localRotation = Quaternion.Euler(0f, 0f, -hourAngle * Mathf.Rad2Deg);
            minute.localRotation = Quaternion.Euler(0f, 0f, -minuteAngle * Mathf.Rad2Deg);
        }
    }

    /// <summary>A TemporaryAnimatedSprite: frames, delay, motion and acceleration (pixels a frame at 60 fps), scale and alpha changes.</summary>
    private sealed class MagicSprite : MonoBehaviour
    {
        private SpriteRenderer body;
        private Sprite[] frames;
        private float interval, delay, started, scale, scaleChange, alpha, alphaFade;
        private int loops;
        private Vector2 motion, acceleration;
        private bool periodic;
        private Vector3 start;

        internal static void Spawn(Sprite sprite, Vector3 at, Vector2 motion = default, Vector2 acceleration = default,
            float scale = 1f, float scaleChange = 0f, float alphaFade = 0f, float alpha = 1f, bool periodic = false, float delay = 0f)
        {
            if (sprite == null) return;
            Create(new[] { sprite }, at, 10f, 1, delay, false, scale, scaleChange, alpha, alphaFade,
                motion * (60f / 16f / 4f), acceleration * (3600f / 16f / 4f), periodic);
        }

        internal static void Spawn(Sprite[] frames, Vector3 at, float interval, int loops = 1, float delay = 0f,
            bool flip = false, float scale = 1f, Vector3 motionWorld = default)
        {
            if (frames == null || frames.Length == 0 || frames[0] == null) return;
            Create(frames, at, interval, loops, delay, flip, scale, 0f, 1f, 0f, motionWorld, default, false);
        }

        private static void Create(Sprite[] frames, Vector3 at, float interval, int loops, float delay, bool flip,
            float scale, float scaleChange, float alpha, float alphaFade, Vector2 motion, Vector2 acceleration, bool periodic)
        {
            var go = new GameObject("Magic Sprite");
            go.transform.position = at;
            var sprite = go.AddComponent<MagicSprite>();
            sprite.body = go.AddComponent<SpriteRenderer>();
            sprite.body.flipX = flip;
            sprite.body.sortingOrder = short.MaxValue - 20;
            sprite.body.enabled = false;
            sprite.frames = frames;
            sprite.interval = Mathf.Max(0.01f, interval);
            sprite.loops = Mathf.Max(1, loops);
            sprite.delay = delay;
            sprite.started = Time.time;
            sprite.scale = scale;
            sprite.scaleChange = scaleChange * 60f;
            sprite.alpha = alpha;
            sprite.alphaFade = alphaFade * 60f;
            sprite.motion = motion;
            sprite.acceleration = acceleration;
            sprite.periodic = periodic;
            sprite.start = at;
            go.transform.localScale = Vector3.one * scale;
        }

        private void Update()
        {
            float t = Time.time - started - delay;
            if (t < 0f) return;
            body.enabled = true;
            bool single = frames.Length == 1;
            int frame = Mathf.FloorToInt(t / interval);
            if (!single && frame >= frames.Length * loops) { Destroy(gameObject); return; }
            body.sprite = frames[single ? 0 : frame % frames.Length];
            alpha -= alphaFade * Time.deltaTime;
            if (single && alpha <= 0f || t > 8f) { Destroy(gameObject); return; }
            body.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
            motion += acceleration * Time.deltaTime;
            start += (Vector3)(motion * Time.deltaTime);
            // xPeriodic: 4 pixels either way once a second.
            float sway = periodic ? Mathf.Sin(t * 2f * Mathf.PI) * 4f / 16f : 0f;
            transform.position = start + new Vector3(sway, 0f, 0f);
            transform.localScale = Vector3.one * Mathf.Max(0.01f, scale + scaleChange / 4f * t);
        }
    }
}
