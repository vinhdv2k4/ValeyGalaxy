using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The places of the valley's old stories, laid over their maps as the server's flags have them (ValleyStory.cs decides):
/// Krobus and the magical seal of the Sewer, the chest of the bug lair, the statue before the witch's cave, the Henchman in
/// her swamp, the Bouncer before the club, and what the Trash Bear cleans up. The lines are in Strings/Characters and
/// Strings/Locations, which are not in this repository: ours stand in.
/// </summary>
internal sealed class ValleyPlaces : MonoBehaviour
{
    private const string KrobusUnseal = "krobusUnseal", HasDarkTalisman = "hasDarkTalisman", StatueGone = "witchStatueGone",
        HenchmanMet = "Henchman1", HenchmanGone = "henchmanGone", BouncerGone = "bouncerGone", ClubCard = "hasClubCard";
    private const int VoidMayonnaise = 308, BugMeat = 684, TrashBearDone = 4;
    private static readonly Vector2Int Seal = new(3, 19), Chest = new(31, 5), Statue = new(54, 35), Goblin = new(20, 29), Guard = new(17, 3),
        // Data/NPCDispositions is not in the project: "Club 8 4" is from memory.
        Host = new(8, 4);
    private static readonly RectInt TownTrash = new(57, 68, 17, 5), DogHouse = new(51, 65, 5, 6), SewerTrash = new(83, 97, 24, 12);

    private static readonly List<ValleyPlaces> places = new();
    // While the bear works his magic the maps are still as they were.
    private static bool held;
    private static bool busy;

    private GameLocation location;
    private MapOverride map;
    private readonly List<GameObject> placed = new();
    private GameObject figure;
    private string shown;
    private float nextCheck, pushing;
    private bool onSeal, leaving;

    internal static void Attach(GameLocation map)
    {
        if (map == null || map.GetComponent<ValleyPlaces>() != null) return;
        string name = map.ContentMapName ?? map.LocationName;
        if (name is not ("Sewer" or "BugLand" or "Railroad" or "WitchSwamp" or "SandyHouse" or "Club" or "Forest") &&
            !name.StartsWith("Town", StringComparison.Ordinal) && !name.StartsWith("Forest-FlowerFestival", StringComparison.Ordinal)) return;
        var place = map.gameObject.AddComponent<ValleyPlaces>();
        place.location = map;
        place.map = new MapOverride(map);
    }

    private static OnlineGameState Online => LocationManager.LocalFarmerComponent<OnlineGameState>();

    private void OnEnable()
    {
        places.Add(this);
        nextCheck = 0f;
        busy = false;
    }

    private void OnDisable()
    {
        places.Remove(this);
        // The Henchman on his way is gone when the farmer comes back.
        leaving = false;
        shown = null;
    }

    private void Update()
    {
        if (Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + 0.5f;
            Refresh();
        }
        CharacterMotor motor = LocationManager.Instance != null ? LocationManager.Instance.LocalFarmer : null;
        if (motor == null || LocationManager.Instance.CurrentLocation != location) return;
        switch (location.LocationName)
        {
            case "Sewer": TouchSeal(motor); break;
            case "SandyHouse": PushGuard(motor); break;
        }
    }

    /// <summary>MakeMapModifications and resetLocalState: made anew when what they hang on changes.</summary>
    private void Refresh()
    {
        var snapshot = Online?.Snapshot;
        if (snapshot == null || leaving) return;
        string name = location.ContentMapName ?? location.LocationName;
        bool clean = snapshot.trashBear >= TrashBearDone && !held;
        string state = name switch
        {
            "Sewer" => "",
            "Club" => "host",
            "BugLand" => snapshot.HasFlag(HasDarkTalisman) ? "" : "chest",
            "Railroad" => snapshot.HasFlag(StatueGone) ? "open" : "",
            "WitchSwamp" => snapshot.HasFlag(HenchmanGone) ? "" : "goblin",
            "SandyHouse" => snapshot.HasFlag(BouncerGone) ? "" : "guard",
            "Forest" => (clean ? "clean" : "") + "/" + (BearIsHere(snapshot) ? "bear" : ""),
            _ => (clean ? "clean" : "") + "/" + (clean && DogIsOut(snapshot) ? "dog" : "")
        };
        if (state == shown) return;
        shown = state;
        map.TakeBack();
        foreach (var go in placed) if (go != null) Destroy(go);
        placed.Clear();
        figure = null;
        switch (name)
        {
            case "BugLand" when state.Length > 0:
                // Chest.draw of one in the wild: the box (500) and its lid (501), in Color.Gray.
                Place("Chest", ObjectSheet, ObjectCell(500), Chest.x * 64, Chest.y * 64, Chest.y, Color.gray);
                Place("Lid", ObjectSheet, ObjectCell(501), Chest.x * 64, Chest.y * 64 - 32, Chest.y, Color.gray, 1);
                Block(Chest);
                break;
            case "Railroad" when state.Length > 0:
                map.Remove("Buildings", Statue.x, Statue.y);
                map.Remove("Front", Statue.x, Statue.y - 1);
                break;
            case "WitchSwamp" when state.Length > 0:
                map.Set("Buildings", Goblin.x, Goblin.y, 10);
                figure = Person("Henchman", Goblin);
                break;
            case "SandyHouse" when state.Length > 0:
                figure = Person("Bouncer", Guard);
                break;
            case "Club":
                figure = Person("MrQi", Host);
                break;
            case "Forest":
                if (clean)
                {
                    map.Apply("Forest-SewerClean", null, SewerTrash.position);
                    foreach (var (x, y) in new[] { (43, 106), (17, 106), (13, 105), (4, 85), (2, 85) }) map.Remove("Buildings", x, y);
                }
                if (state.EndsWith("bear", StringComparison.Ordinal))
                    placed.Add(TrashBearActor.Place(location));
                break;
            default:
                if (!clean) break;
                if (name.StartsWith("Forest", StringComparison.Ordinal))
                {
                    // Event.setUpFestivalMainEvent's flower festival: no trash in the river any more.
                    foreach (var (x, y) in new[] { (62, 29), (64, 29), (72, 49) }) map.Remove("Buildings", x, y);
                    break;
                }
                if (name != "Town-Fair") map.Apply("Town-TrashGone", null, TownTrash.position);
                map.Apply("Town-DogHouse", null, DogHouse.position);
                if (state.EndsWith("dog", StringComparison.Ordinal))
                    Place("Dog", StardewUiAtlas.Cursors, new RectInt(348, 1916, 12, 20), 53 * 64 + 12, 67 * 64 + 8, 71, Color.white);
                break;
        }
        map.Refresh();
    }

    /// <summary>He stays for his last meal and his magic.</summary>
    private static bool BearIsHere(OnlineGameSnapshot snapshot) =>
        held || snapshot.trashBear < TrashBearDone && !string.IsNullOrEmpty(snapshot.trashBearWants);

    /// <summary>Town.resetLocalState: on one dry day in five the dog is outside.</summary>
    private static bool DogIsOut(OnlineGameSnapshot snapshot)
    {
        var clock = FarmDayClock.Instance;
        return clock != null && !clock.IsRainingToday && new System.Random(snapshot.gameDay * 977 + 31).NextDouble() < 0.2;
    }

    /// <summary>From the bear's last meal on, until the spell of his scene reaches a map.</summary>
    internal static void HoldCleanUp(bool on)
    {
        held = on;
        foreach (var place in places) place.nextCheck = 0f;
    }

    internal static void HideCleanUp(GameLocation town)
    {
        held = true;
        if (town.TryGetComponent(out ValleyPlaces place)) place.Refresh();
    }

    internal static void ShowCleanUp(string mapName)
    {
        held = false;
        foreach (var place in places)
            if (place.location.LocationName == mapName) place.Refresh();
    }

    // ── What stands there ────────────────────────────────────────────────────────────────────

    internal static Texture2D ObjectSheet => Resources.Load<Texture2D>("Maps/springobjects");
    internal static RectInt ObjectCell(int index) => new(index % 24 * 16, index / 24 * 16, 16, 16);

    private void Place(string name, Texture2D sheet, RectInt source, float px, float py, int row, Color tint, int above = 0)
    {
        if (sheet == null) return;
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.position = WorldSprite.Corner(location) + new Vector3(px, -py, 0f) / 64f;
        var body = go.AddComponent<SpriteRenderer>();
        body.sprite = AtlasSprites.FromTop(sheet, source, new Vector2(0f, 1f));
        body.color = tint;
        body.sortingOrder = WorldSortOrder.GetOrder(location.TileCenter(0, row).y) + above;
        placed.Add(go);
    }

    private GameObject Person(string name, Vector2Int tile)
    {
        Sprite[] frames = NpcSprites.CharacterFrames(Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.SceneSheet(name));
        if (frames.Length == 0) return null;
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.position = location.TileCenter(tile.x, tile.y);
        var visual = new GameObject("Visual");
        visual.transform.SetParent(go.transform, false);
        visual.transform.localPosition = NpcSprites.FeetOffset;
        var body = visual.AddComponent<SpriteRenderer>();
        body.sprite = frames[0];
        body.sortingOrder = WorldSortOrder.GetOrder(go.transform.position.y);
        placed.Add(go);
        Block(tile);
        return go;
    }

    private void Block(Vector2Int tile)
    {
        var go = new GameObject("Bounds");
        go.transform.SetParent(transform, false);
        go.transform.position = location.TileCenter(tile.x, tile.y) + new Vector3(0f, -0.125f, 0f);
        go.AddComponent<BoxCollider2D>().size = new Vector2(0.75f, 0.75f);
        placed.Add(go);
    }

    // ── Action button ────────────────────────────────────────────────────────────────────────

    internal static bool TryInteract(Vector2? pointer, CharacterMotor motor, PlayerInventory inventory)
    {
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        var online = Online;
        var snapshot = online != null ? online.Snapshot : null;
        if (map == null || motor == null || snapshot == null || !map.TryGetComponent(out ValleyPlaces place)) return false;
        bool Hit(Vector2Int tile, bool tall = false) =>
            NpcShop.HitActionTile(pointer, motor.StandingPosition, motor.Facing, tile.x, tile.y) ||
            tall && NpcShop.HitActionTile(pointer, motor.StandingPosition, motor.Facing, tile.x, tile.y - 1);
        switch (map.LocationName)
        {
            case "Sewer" when Hit(ShopPlacesView.KrobusTile, true):
                // Meeting him comes first (NpcGifts.Greet).
                return online.GetNpcFriendship("Krobus") != null && AsksKrobus(snapshot) && place.TellOfTalisman(online);
            case "BugLand" when Hit(Chest) && !snapshot.HasFlag(HasDarkTalisman):
                return place.OpenChest(online, motor);
            case "Railroad" when Hit(Statue) && !snapshot.HasFlag(StatueGone):
                return place.UseTalisman(online, snapshot, motor);
            case "WitchSwamp" when Hit(Goblin, true) && !snapshot.HasFlag(HenchmanGone):
                return place.TalkToGoblin(online, snapshot, inventory);
            case "SandyHouse" when Hit(Guard, true) && !snapshot.HasFlag(BouncerGone):
                return place.TalkToGuard(online, snapshot);
            case "Club" when Hit(Host, true):
                return NpcTalk.TalkToStranger("Mister Qi", online);
            case "Forest" when place.shown != null && TrashBearActor.Touches(pointer, motor):
                return TrashBearActor.Interact(online, motor, inventory);
        }
        return false;
    }

    private static bool AsksKrobus(OnlineGameSnapshot snapshot) =>
        Array.Exists(snapshot.quests?.story ?? Array.Empty<OnlineStoryQuest>(), quest => quest.id == 28 && !quest.completed);

    private void Step(OnlineGameState online, string step, int slot, Action success)
    {
        busy = true;
        online.TakeStoryStep(step, slot, error =>
        {
            busy = false;
            if (!string.IsNullOrEmpty(error)) NpcConversation.ShowNotice(error);
            else if (this != null) success();
        });
    }

    // Krobus: "KrobusDarkTalisman", and his spell flies off to the seal.
    private bool TellOfTalisman(OnlineGameState online)
    {
        if (busy) return true;
        Step(online, "krobus", -1, () =>
        {
            NpcConversation.ShowPages("Krobus", new List<NpcDialoguePage>
            {
                new("Bùa hắc ám ư? Ta biết nó. Dân ta giấu nó trong hang bọ, sâu dưới đường cống này.", 0),
                new("Lối vào bị một phong ấn cổ xưa chặn lại... Ta sẽ gỡ nó cho ngươi. Hãy cẩn thận, bạn của ta.", 0)
            });
            Texture2D shots = Resources.Load<NpcCatalog>("NpcCatalog")?.ProjectilesAtlas;
            foreach (float delay in new[] { 200f, 700f })
            {
                var spell = WorldSprite.Add(location, shots, new RectInt(0, 0, 16, 16), new Vector2(31f, 17f) * 64f);
                if (spell == null) return;
                (spell.FrameMs, spell.DelayMs, spell.Motion, spell.RotationChange) = (3000f, delay, new Vector2(-9f, 1f), Mathf.PI / 64f);
                (spell.AlphaFade, spell.LightRadius, spell.LightColor) = (0.003f, 1f, new Color(105f / 255f, 1f, 205f / 255f));
                spell.Started = () => GameAudio.Play("debuffSpell");
            }
        });
        return true;
    }

    /// <summary>GameLocation.performTouchAction "MagicalSeal": the farmer is thrown back off the tile.</summary>
    private void TouchSeal(CharacterMotor motor)
    {
        bool here = NpcPathfinder.WorldToTile(motor.StandingPosition) == Seal;
        bool stepped = here && !onSeal;
        onSeal = here;
        if (!stepped || LocationManager.Instance.IsWarping || Online?.Snapshot?.HasFlag(KrobusUnseal) != false) return;
        motor.SetMovement(Vector2.zero);
        Vector3 back = location.TileCenter(Seal.x, Seal.y + 1) - motor.StandingPosition;
        motor.transform.position += new Vector3(0f, back.y, 0f);
        if (motor.body != null) motor.body.position = motor.transform.position;
        onSeal = false;
        for (int i = 0; i < 40; i++)
        {
            Glimmer(19, -1, i, 0f, new Color32((byte)(100 + i * 4), (byte)(i * 5), (byte)(120 + i * 4), 255));
            Glimmer(17, 1, i, 320f, new Color32((byte)(232 - i * 4), (byte)Mathf.Max(0, 192 - i * 6), (byte)(255 - i * 4), 255));
            Glimmer(19, -1, i, 640f, new Color32((byte)(100 + i * 4), (byte)(i * 5), (byte)(120 + i * 4), 255));
        }
        GameAudio.Play("shadowHit");
        NpcConversation.ShowNotice("Một phong ấn ma thuật chặn lối đi.");

        void Glimmer(int row, int way, int i, float delay, Color32 tint)
        {
            var spark = WorldSprite.Add(location, StardewUiAtlas.Cursors, new RectInt(666, 1851, 8, 8),
                new Vector2(3 * 64 + i % 4 * 16 - 8, row * 64 + way * (i / 4 * 16)));
            if (spark == null) return;
            (spark.FrameMs, spark.Frames, spark.Loops, spark.PingPong) = (25f, 4, 2, true);
            (spark.Tint, spark.DelayMs, spark.AlphaFade) = (tint, delay + i * 10f, 0.01f);
        }
    }

    private bool OpenChest(OnlineGameState online, CharacterMotor motor)
    {
        if (busy) return true;
        Step(online, "talisman", -1, () =>
        {
            GameAudio.Play("openChest");
            // SpecialItem(6): held up like any other find.
            motor.GetComponent<NetworkPlayerController>()?.PresentReward(
                AtlasSprites.FromTop(StardewUiAtlas.Cursors, new RectInt(225, 320, 16, 16), new Vector2(0.5f, 0.5f)),
                "Bạn tìm thấy Bùa hắc ám! Nó tỏa ra một luồng khí lạnh lẽo.");
            nextCheck = 0f;
        });
        return true;
    }

    /// <summary>Railroad.checkAction on tile 287: the witch's statue wakes and flies off.</summary>
    private bool UseTalisman(OnlineGameState online, OnlineGameSnapshot snapshot, CharacterMotor motor)
    {
        if (busy) return true;
        if (!snapshot.HasFlag(HasDarkTalisman))
        {
            NpcConversation.ShowNotice("???");
            return true;
        }
        leaving = true;
        Step(online, "statue", -1, () => StartCoroutine(StatueWakes(motor)));
        StartCoroutine(StopWaiting());
        return true;

        // A refusal leaves the statue as it was.
        IEnumerator StopWaiting()
        {
            while (busy) yield return null;
            if (online.Snapshot?.HasFlag(StatueGone) != true) leaving = false;
        }
    }

    private IEnumerator StatueWakes(CharacterMotor motor)
    {
        busy = true;
        motor.SetMovement(Vector2.zero);
        motor.IsMovementEnabled = false;
        try
        {
            GameAudio.Play("fireball");
            var corner = new Vector2(Statue.x, Statue.y - 1) * 64f;
            if (Sign(corner + new Vector2(12f, 40f), 35.715f, 8) is { } glow) glow.DelayMs = 0f;
            yield return new WaitForSecondsRealtime(2f);
            GameAudio.Play("secret1");
            map.Remove("Buildings", Statue.x, Statue.y);
            map.Remove("Front", Statue.x, Statue.y - 1);
            map.Refresh();
            var statue = WorldSprite.Add(location, StardewUiAtlas.Cursors, new RectInt(576, 271, 28, 31), corner + new Vector2(-8f, 4f));
            if (statue != null)
            {
                (statue.FrameMs, statue.Frames, statue.Loops, statue.PingPong) = (60f, 3, 999, true);
                Away(statue);
            }
            if (Sign(corner + new Vector2(28f, 44f), 50f, 999) is { } sign)
            {
                sign.SortingOrder++;
                Away(sign);
            }
            for (int i = 0; i < 22; i++)
            {
                yield return new WaitForSecondsRealtime(i == 0 ? 0.22f : 0.24f);
                GameAudio.Play("batFlap");
                // The farmer is free again after seven seconds.
                if (i == 19) Free();
            }
        }
        finally { Free(); }

        void Free()
        {
            if (!leaving) return;
            leaving = busy = false;
            shown = "open";
            if (motor != null) motor.IsMovementEnabled = true;
        }

        WorldSprite Sign(Vector2 at, float frameMs, int loops)
        {
            var sprite = WorldSprite.Add(location, StardewUiAtlas.Cursors, new RectInt(0, 499, 10, 11), at);
            if (sprite != null) (sprite.FrameMs, sprite.Frames, sprite.Loops) = (frameMs, 7, loops);
            return sprite;
        }

        static void Away(WorldSprite sprite)
        {
            (sprite.PeriodicRange, sprite.PeriodicMs) = (new Vector2(384f, 0f), new Vector2(8000f, 0f));
            (sprite.Motion, sprite.Acceleration) = (new Vector2(-2f, 0f), new Vector2(0f, -0.015f));
        }
    }

    // ── The Henchman ─────────────────────────────────────────────────────────────────────────

    private bool TalkToGoblin(OnlineGameState online, OnlineGameSnapshot snapshot, PlayerInventory inventory)
    {
        if (busy || leaving) return true;
        if (!snapshot.HasFlag(HenchmanMet))
        {
            Step(online, "goblin", -1, () => Say("Đứng lại! Bà chủ đã ra lệnh không cho ai vào túp lều. Ta sẽ không nhúc nhích một bước nào đâu!"));
            return true;
        }
        InventorySlot held = inventory != null ? inventory.SelectedItem : null;
        string item = held is { amount: > 0 } ? held.itemData?.itemId : null;
        if (item == null || !NpcGifts.CanBeGiven(held))
        {
            Say("Đi chỗ khác đi! Ta đang canh gác. ...Ôi, đói bụng quá.");
            return true;
        }
        int index = ItemCatalogInfo.ObjectOf(item).Index;
        if (index != VoidMayonnaise)
        {
            Say(index == BugMeat ? "Thịt bọ à? Ngày nào ta chẳng ăn thứ đó. Ngán đến tận cổ rồi!" : "Cái gì thế? Ta không thèm thứ đó.");
            return true;
        }
        leaving = true;
        Step(online, "goblin_gift", inventory.SelectedIndex, () => StartCoroutine(GoblinLeaves()));
        StartCoroutine(StopWaiting());
        return true;

        IEnumerator StopWaiting()
        {
            while (busy) yield return null;
            if (online.Snapshot?.HasFlag(HenchmanGone) != true) leaving = false;
        }
    }

    private static void Say(string line)
    {
        Texture2D faces = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.henchmanPortrait;
        NpcConversation.ShowCutscenePage("Henchman", line, 0, faces == null ? null :
            AtlasSprites.FromTop(faces, new RectInt(0, 0, faces.width, faces.height), new Vector2(0.5f, 0.5f)));
    }

    /// <summary>NPC.performRemoveHenchman: up the path at 4 pixels a tick, and the door shuts behind him.</summary>
    private IEnumerator GoblinLeaves()
    {
        GameAudio.Play("coin");
        Say("Sốt mayonnaise hư không! Món ta thích nhất trên đời! Được, ngươi qua đi... nhưng đừng mách bà chủ nhé!");
        while (NpcConversation.IsOpen) yield return null;
        GameObject goblin = figure;
        foreach (var go in placed) if (go != null && go != goblin) Destroy(go);
        map.TakeBack();
        map.Remove("Buildings", Goblin.x, Goblin.y);
        map.Refresh();
        if (goblin != null)
        {
            Sprite[] frames = NpcSprites.CharacterFrames(goblin.GetComponentInChildren<SpriteRenderer>().sprite.texture);
            var body = goblin.GetComponentInChildren<SpriteRenderer>();
            FestivalActorFx.TextAboveHead(goblin.transform, null, "Ngon quá, ngon quá!");
            Vector3 door = location.TileCenter(Goblin.x, 21);
            while (goblin != null && goblin.transform.position != door)
            {
                goblin.transform.position = Vector3.MoveTowards(goblin.transform.position, door, 3.75f * Time.deltaTime);
                body.sprite = frames[8 + Mathf.FloorToInt(Time.time * 8f) % 4];
                body.sortingOrder = WorldSortOrder.GetOrder(goblin.transform.position.y);
                yield return null;
            }
            if (goblin != null) Destroy(goblin);
            GameAudio.Play("doorClose");
        }
        placed.Clear();
        shown = "";
        leaving = false;
    }

    // ── The Bouncer ──────────────────────────────────────────────────────────────────────────

    private bool TalkToGuard(OnlineGameState online, OnlineGameSnapshot snapshot)
    {
        if (busy) return true;
        if (!snapshot.HasFlag(ClubCard))
        {
            NpcConversation.ShowPages("Bouncer", new List<NpcDialoguePage> { new("Chỉ thành viên câu lạc bộ mới được vào.", 0) });
            return true;
        }
        // NPC.cs.4021 with 4018 and 4020: both answers show him the card.
        Action show = () => Step(online, "bouncer", -1, () => StartCoroutine(GuardGone()));
        NpcConversation.ShowChoices("Ngươi có thẻ câu lạc bộ à?", new[] { ("Có.", show), ("Đúng vậy, thẻ đây.", show) });
        return true;
    }

    // Data/ExtraDialogue Sandy_PlayerClubMember and MisterQi_PlayerClubMember.
    private const string SandyOnMember = "What happened? You're a club member?!",
        QiOnMember = "Well, well, well... Look who made it inside my exclusive clubhouse.#$e#You've got the 'spark'... that's why I singled you out.#$e#What spark? Ah... The conduit of mystery, of art...#$b#People like us have a responsibility to keep the world alive, to give folks a taste of the extraordinary.#$e#You see, kid... The world's like a bowl of rice. It's got substance, but it ain't worth nothin' without a good, zesty sauce. That's where we come in.#$b#Didn't you ever wonder who put those treasure chests in the old mineshaft? I like to give people surprises.#$e#You'll understand someday. Just keep doing your best and never give up.";

    /// <summary>GameLocation.answerDialogueAction "ClubCard_Yes.": he is gone in a burst of light.</summary>
    private IEnumerator GuardGone()
    {
        GameAudio.Play("explosion");
        var online = Online;
        nextCheck = 0f;
        foreach (var npc in FindObjectsByType<NpcActor>(FindObjectsSortMode.None))
        {
            if (npc.DisplayName != "Sandy" || !npc.IsVisible) continue;
            npc.FaceTowards(Vector2.right);
            NpcEmote.Play(npc.transform, 16);
            NpcTalk.SetNews("Sandy", SandyOnMember, online);
        }
        NpcTalk.SetNews("Mister Qi", QiOnMember, online);
        yield return WizardMagic.Flash(5f);
        yield return new WaitForSecondsRealtime(0.17f);
        NpcConversation.ShowNotice("Gã bảo vệ biến mất. Giờ bạn đã là thành viên câu lạc bộ!");
    }

    /// <summary>Farmer.update: after pushing against him for a second and a half he has something to say (Farmer.cs.2010).</summary>
    private void PushGuard(CharacterMotor motor)
    {
        bool pushes = figure != null && motor.Movement.y > 0.1f &&
            Mathf.Abs(motor.StandingPosition.x - figure.transform.position.x) < 0.7f &&
            figure.transform.position.y - motor.StandingPosition.y is > 0f and < 1.1f;
        pushing = pushes ? pushing + Time.deltaTime : 0f;
        if (pushing < 1.5f) return;
        pushing = 0f;
        FestivalActorFx.TextAboveHead(figure.transform, null, "Đừng có đẩy ta.");
    }

    /// <summary>Game1.warpFarmer to the Club without its card: back in Sandy's shop with a lit bomb. True when the way is barred.</summary>
    internal static bool BarsClub(string target)
    {
        if (target != "Club" || Online?.Snapshot?.HasFlag(ClubCard) != false) return false;
        var locations = LocationManager.Instance;
        if (locations.CurrentLocation?.LocationName == "SandyHouse" && locations.CurrentLocation.TryGetComponent(out ValleyPlaces place))
            place.StartCoroutine(place.ThrownOut(locations));
        return true;
    }

    private IEnumerator ThrownOut(LocationManager locations)
    {
        CharacterMotor motor = locations.LocalFarmer;
        locations.WarpFarmer("SandyHouse", 17, 4, Vector2.up);
        while (locations.IsWarping) yield return null;
        if (motor == null) yield break;
        if (figure != null)
            FestivalActorFx.TextAboveHead(figure.transform, null, UnityEngine.Random.value < 0.5f ? "Chỉ dành cho thành viên!" : "Cút ra ngoài!");
        // TemporaryAnimatedSprite(288, 100, 24 loops, ..., Game1.player): a lit Mega Bomb at the farmer's feet.
        BombBlast.Spawn(location, location.TileCenter(17, 4), 288, 7, motor.transform);
    }
}
