using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Festival main events played as scenes, following Event.cs: the Luau's soup tasting
/// (governorTaste / "governorReaction0-6"), the fair's grange judging (initiateGrangeJudging: Lewis's
/// "advancedMove Lewis False 2 0 0 7 8 0 4 3000 3 0 4 3000 3 0 4 3000 3 0 4 3000 -14 0 2 1000"
/// past the booths, then interpretGrangeResults) and the Festival of Ice contest ("iceFishing":
/// 120 s with Willy, Pam and Elliott pulling fish every 29.9 / 45.9 / 59.9 s).
/// </summary>
internal sealed class FestivalSceneRunner : MonoBehaviour
{
    internal static bool IsPlaying { get; private set; }

    internal static void Run(GameLocation map, IEnumerator scene, Action finished)
    {
        var runner = new GameObject("Festival Scene").AddComponent<FestivalSceneRunner>();
        runner.transform.SetParent(map.transform, false);
        runner.StartCoroutine(runner.Play(scene, finished));
    }

    private IEnumerator Play(IEnumerator scene, Action finished)
    {
        IsPlaying = true;
        var farmer = LocationManager.Instance?.LocalFarmer;
        if (farmer != null) { farmer.SetMovement(Vector2.zero); farmer.IsMovementEnabled = false; }
        yield return scene;
        if (farmer != null) farmer.IsMovementEnabled = true;
        IsPlaying = false;
        Destroy(gameObject);
        finished?.Invoke();
    }

    private void OnDestroy()
    {
        IsPlaying = false;
        LocationManager.Instance?.SetCutsceneCameraTarget(null);
        var farmer = LocationManager.Instance?.LocalFarmer;
        if (farmer != null) farmer.IsMovementEnabled = true;
    }

    // ── Shared steps ──────────────────────────────────────────────────────────────

    internal static IEnumerator Fade(float from, float to, float seconds = 0.6f)
    {
        var locations = LocationManager.Instance;
        if (locations == null) yield break;
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            locations.SetCutsceneFade(Mathf.Lerp(from, to, t / seconds));
            yield return null;
        }
        locations.SetCutsceneFade(to);
    }

    internal static IEnumerator Say(string speaker, string text)
    {
        var farmerInfo = StartupSession.Farmer;
        var pages = NpcDialogue.Parse(text, farmerInfo?.name ?? "farmer", farmerInfo == null || farmerInfo.gender != 1);
        if (pages.Count == 0) yield break;
        NpcConversation.ShowPages(speaker, pages);
        while (NpcConversation.IsOpen) yield return null;
    }

    internal static IEnumerator Wait(float seconds)
    {
        yield return new WaitForSecondsRealtime(seconds);
    }

    internal static void PlaceFarmer(GameLocation map, int x, int y, Vector2 facing)
    {
        var farmer = LocationManager.Instance?.LocalFarmer;
        if (map == null || farmer == null) return;
        Vector3 standing = map.TileCenter(x, y);
        Vector3 pivot = standing - (farmer.StandingPosition - farmer.transform.position);
        farmer.transform.position = pivot;
        if (farmer.body != null) { farmer.body.position = pivot; farmer.body.linearVelocity = Vector2.zero; }
        Physics2D.SyncTransforms();
        farmer.FaceTowards(facing);
        LocationManager.Instance.SnapCutsceneCamera();
    }

    internal static Sprite[] Frames(string name)
    {
        var definition = Resources.Load<NpcCatalog>("NpcCatalog")?.characters.Find(npc => npc.name == name);
        if (definition != null) return NpcSprites.CharacterFrames(definition.animationFrames);
        Texture2D sheet = Resources.Load<MapDoorCatalog>("MapDoorCatalog")?.SceneSheet(name);
        if (sheet == null) return Array.Empty<Sprite>();
        var whole = AtlasSprites.Get(sheet, new Rect(0, 0, sheet.width, sheet.height), Vector2.zero);
        return NpcSprites.CharacterFrames(new[] { whole });
    }

    /// <summary>"addTemporaryActor": a character standing on a tile, facing 0 up, 1 right, 2 down, 3 left.</summary>
    internal static Transform Spawn(GameLocation map, string name, int x, int y, int facing)
    {
        Sprite[] frames = Frames(name);
        if (frames.Length < 16) return null;
        var actor = new GameObject(name);
        actor.transform.SetParent(map.transform);
        Vector3 at = map.TileCenter(x, y);
        actor.transform.position = at + NpcSprites.FeetOffset;
        var renderer = actor.AddComponent<SpriteRenderer>();
        renderer.sprite = frames[FacingFrame(facing)];
        renderer.sortingOrder = WorldSortOrder.GetOrder(at.y);
        return actor.transform;
    }

    internal static int FacingFrame(int facing) => facing switch { 0 => 8, 1 => 4, 3 => 12, _ => 0 };

    internal static void Face(Transform actor, string name, int facing)
    {
        Sprite[] frames = Frames(name);
        if (actor != null && frames.Length >= 16 && actor.TryGetComponent(out SpriteRenderer renderer))
            renderer.sprite = frames[FacingFrame(facing)];
    }

    /// <summary>NPCController "advancedMove": waits until the actor has walked the whole path.</summary>
    internal static IEnumerator Walk(Transform actor, string name, params Vector2Int[] path)
    {
        if (actor == null) yield break;
        bool done = false;
        Sprite[] frames = Frames(name);
        if (frames.Length < 16) yield break;
        FestivalWanderer.Follow(actor, frames, path, () => done = true);
        float giveUp = Time.realtimeSinceStartup + 60f;
        while (!done && Time.realtimeSinceStartup < giveUp) yield return null;
    }

    internal static Transform CastMember(GameLocation map, string name) =>
        map != null && map.TryGetComponent(out FestivalCast cast) ? cast.Find(name) : null;

    // ── Luau ──────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The Luau's main event (Data/Festivals/summer11 "mainEvent", then "governorReaction" + the
    /// score of Event.governorTaste: 0 awful .. 4 superb, 5 nothing in the pot, 6 the Mayor's shorts).
    /// The Governor stands at (35, 10) facing down, the farmer at (33, 19) facing up; Lewis looks
    /// around and speaks, the Governor steps to the pot and drinks (frames 8 8 9 10 11 11, sipTea,
    /// gulp, 11 10 9 8), then reacts, and Lewis walks over to taste it too (19 19 22 23 ...).
    /// </summary>
    internal static IEnumerator Luau(GameLocation map, int score)
    {
        GameAudio.PlayMusic("ocean");
        yield return Fade(0f, 1f);
        FestivalCast.MoveToLayer(map, "MainEvent");
        PlaceFarmer(map, 33, 19, Vector2.up);
        Transform governor = Spawn(map, "Governor", 35, 10, 2);
        Transform lewis = CastMember(map, "Lewis");
        yield return Fade(1f, 0f);
        yield return Wait(2f);
        foreach (int facing in new[] { 3, 2, 1, 2 })
        {
            Face(lewis, "Lewis", facing);
            yield return Wait(0.1f);
        }
        yield return Say("Lewis", "Nào bà con, lại đến lúc làm lễ nấu súp chung rồi.#$b#Tôi tin là năm nay ai cũng đã bỏ nguyên liệu thật ngon vào nồi. Đừng để ngài Thống đốc phải hối hận vì đã ghé thăm thung lũng nhé!");
        yield return Wait(1f);
        Face(lewis, "Lewis", 3);
        yield return Wait(0.5f);
        yield return Say("Lewis", "Thưa ngài Thống đốc... ngài có thể vinh dự nếm thử món súp chứ ạ?");
        yield return Wait(0.5f);
        yield return Say("Governor", "Tất nhiên rồi! Ta đã mong chờ khoảnh khắc này cả năm trời.");
        GameAudio.PlayMusic("none");
        yield return Wait(0.5f);
        yield return Walk(governor, "Governor", new Vector2Int(0, 1));
        Face(governor, "Governor", 2);
        yield return Wait(1f);
        GameAudio.Play("dwop");
        FestivalActorFx.ShowFrame(governor, "Governor", 8, true);
        yield return Wait(1f);
        FestivalActorFx.Animate(governor, "Governor", 200, false, false, 8, 8, 9, 10, 11, 11);
        yield return Wait(1.1f);
        GameAudio.Play("sipTea");
        yield return Wait(1f);
        GameAudio.Play("gulp");
        yield return Wait(0.5f);
        FestivalActorFx.ShowFrame(governor, "Governor", 8, true);
        FestivalActorFx.Animate(governor, "Governor", 200, false, false, 11, 10, 9, 8);
        yield return Wait(0.9f);
        yield return Say("Governor", "...$h");
        yield return Wait(0.3f);
        yield return LuauReaction(map, governor, lewis, score);
        yield return Fade(0f, 1f);
        if (governor != null) UnityEngine.Object.Destroy(governor.gameObject);
        yield return Fade(1f, 0f, 0.2f);
    }

    /// <summary>"governorReaction0" .. "governorReaction6".</summary>
    private static IEnumerator LuauReaction(GameLocation map, Transform governor, Transform lewis, int score)
    {
        Transform marnie = CastMember(map, "Marnie");
        Transform emily = CastMember(map, "Emily");
        switch (score)
        {
            case 6:
                yield return Wait(1f);
                GameAudio.PlayMusic("ocean");
                yield return Say("Governor", "Hừm... Hơi chua một chút... nhưng thật ra hương vị khá ngon đấy!");
                yield return Wait(0.6f);
                NpcEmote.Play(governor, 8);
                yield return Say("Governor", "Khoan đã... có thứ gì đó trong bát của ta... cái gì thế này?$2");
                yield return Wait(0.5f);
                FestivalActorFx.ShowFrame(governor, "Governor", 14);
                GameAudio.Play("slimeHit");
                FestivalActorFx.Jump(governor, "Governor");
                yield return Wait(0.5f);
                FestivalActorFx.ShowFrame(lewis, "Lewis", 24);
                FestivalActorFx.Jump(lewis, "Lewis");
                FestivalActorFx.TextAboveHead(lewis, "Lewis", "Cái gìiii?!");
                FestivalActorFx.ShowFrame(emily, "Emily", 26);
                yield return Wait(1f);
                FestivalActorFx.ShowFrame(marnie, "Marnie", 16);
                FestivalActorFx.Jump(marnie, "Marnie");
                FestivalActorFx.TextAboveHead(marnie, "Marnie", "*hốt hoảng*");
                yield return Wait(1f);
                FestivalActorFx.Shake(governor, "Governor", 2f);
                NpcEmote.Play(governor, NpcEmote.Angry);
                yield return Wait(0.5f);
                FestivalActorFx.ShowFrame(emily, "Emily", 4);
                FestivalActorFx.ShowFrame(marnie, "Marnie", 8);
                yield return Say("Governor", "Thật... Thật là quá quắt!$1#$b#Cả đời ta chưa bao giờ bị sỉ nhục như thế này!$1");
                yield return Wait(0.6f);
                FestivalActorFx.ShowFrame(governor, "Governor", 13);
                GameAudio.Play("throw");
                ThrowShorts(governor);
                yield return Wait(0.5f);
                FestivalActorFx.Jump(lewis, "Lewis");
                yield return Wait(1f);
                yield return Say("Governor", "Ọe... lưỡi ta sưng lên rồi... Ta nghĩ ta sắp nôn mất.$u");
                yield return Wait(0.4f);
                yield return Fade(0f, 1f);
                yield return Wait(1f);
                if (governor != null) governor.gameObject.SetActive(false);
                GameAudio.Play("slimedead");
                Face(lewis, "Lewis", 2);
                yield return Fade(1f, 0f);
                yield return Wait(1f);
                yield return Say("Lewis", "Kẻ nào làm trò này thật đáng khinh. Dám dùng món đồ hết sức riêng tư của tôi vào cái việc bệnh hoạn này!$4#$b#Lại còn phá hỏng cả một nồi súp ngon... không thể tha thứ! Tôi chưa bao giờ thấy xấu hổ về cộng đồng này như vậy... Thật kinh tởm.$4");
                yield return Wait(0.5f);
                Face(lewis, "Lewis", 0);
                NpcEmote.Play(lewis, NpcEmote.Angry);
                yield return Say("Lewis", "Về nhà hết đi, lễ hội kết thúc rồi.$s");
                yield return Wait(0.5f);
                yield return Say("", "Có vẻ 'trò đùa nho nhỏ' này không được hưởng ứng lắm...");
                yield return Say("", "Đến lúc về nhà rồi.");
                yield break;
            case 0:
                yield return Wait(0.5f);
                FestivalActorFx.ShowFrame(governor, "Governor", 13);
                yield return Wait(0.5f);
                FestivalActorFx.Shake(governor, "Governor", 2f);
                NpcEmote.Play(governor, NpcEmote.Angry);
                yield return Wait(0.5f);
                yield return Say("Governor", "Ọe! Thứ này kinh tởm quá! Ta nghĩ ta sắp nôn rồi... $u");
                FestivalActorFx.ShowFrame(governor, "Governor", 13);
                FestivalActorFx.Jump(lewis, "Lewis");
                yield return Wait(0.8f);
                yield return Say("Governor", "Ta cần nằm nghỉ một chút...$u");
                yield return Fade(0f, 1f);
                yield return Wait(1f);
                if (governor != null) governor.gameObject.SetActive(false);
                GameAudio.Play("slimedead");
                Face(lewis, "Lewis", 2);
                yield return Fade(1f, 0f);
                yield return Wait(1f);
                yield return Say("Lewis", "Hay lắm, bà con... Kẻ nào bỏ thứ nguyên liệu kinh khủng đó vào súp đã làm ngài Thống đốc ngất xỉu rồi! Tôi thật xấu hổ.$4");
                yield return Wait(0.5f);
                Face(lewis, "Lewis", 0);
                NpcEmote.Play(lewis, NpcEmote.Angry);
                yield return Say("Lewis", "Về nhà hết đi, lễ hội kết thúc rồi.$s");
                yield return Wait(0.5f);
                yield return Say("", "Đúng là một thảm họa...");
                yield return Say("", "Đến lúc về nhà rồi.");
                yield break;
        }

        // 1-5: the Governor's verdict, then Lewis walks to the pot and tastes it.
        string governorLine, lewisLine, lewisAfter, ending;
        string music = "ocean";
        switch (score)
        {
            case 5:
                NpcEmote.Play(governor, 40);
                yield return Wait(0.4f);
                governorLine = "Hừmm... Cũng không tệ, nhưng thiếu thiếu cái gì đó...$s#$b#Có phải ai trong thị trấn cũng góp một nguyên liệu vào nồi súp không? Ta thấy như thiếu mất 'tiếng nói' riêng của một người.";
                lewisLine = "Ngài nói đúng... Hơi nhạt thật.$s";
                lewisAfter = "Vâng, cảm ơn ngài đã đến với chúng tôi năm nay. Tiếc là súp không có gì đặc biệt.";
                ending = "Súp hơi nhạt, nhưng Luau vẫn rất vui!";
                break;
            case 4:
                NpcEmote.Play(governor, 16);
                yield return Wait(0.6f);
                FestivalActorFx.Shake(governor, "Governor", 1f);
                FestivalActorFx.Jump(governor, "Governor");
                yield return Wait(0.8f);
                music = "SettlingIn";
                governorLine = "Ôi trời... đây là món súp ngon nhất ta từng được nếm!$h";
                lewisLine = "Ngài nói đúng... Ngon tuyệt!$h";
                lewisAfter = null;
                ending = "Ngài Thống đốc không nói đùa... món súp ngon tuyệt cú mèo!";
                break;
            case 3:
                NpcEmote.Play(governor, 32);
                yield return Wait(0.4f);
                music = "jaunty";
                governorLine = "À... một món súp thật dễ chịu. Nông sản của thung lũng này chưa bao giờ làm ta thất vọng!";
                lewisLine = "Mmm... ngon thật. Hôm nay mọi người làm tốt lắm.";
                lewisAfter = null;
                ending = "Luau thành công rồi! May mà mình mang theo thứ gì đó ngon cho nồi súp.";
                break;
            case 2:
                yield return Wait(0.4f);
                governorLine = "Hừm... Ta cũng chẳng có gì nhiều để nói. Một món súp bình thường.";
                lewisLine = "Ngài ấy nói đúng... Chẳng có gì đặc biệt. Nhưng cũng không tệ.";
                lewisAfter = null;
                ending = "Súp chỉ ở mức bình thường, nhưng ngoài ra Luau vẫn thành công!";
                break;
            default: // 1
                NpcEmote.Play(governor, 28);
                yield return Wait(0.4f);
                governorLine = "Ừm... Thật ra nó hơi kinh. Năm nay ta xin phép không ăn súp vậy.$s";
                lewisLine = "Eo ôi. Chắc ai đó đã làm hỏng nó bằng một nguyên liệu kém chất lượng.$s";
                lewisAfter = null;
                ending = "Súp không ngon lắm, nhưng ngoài ra Luau vẫn thành công!";
                break;
        }
        GameAudio.PlayMusic(music);
        yield return Say("Governor", governorLine);
        if (score == 4) FestivalActorFx.Animate(governor, "Governor", 100, true, false, 9, 10, 11, 11, 10);
        else FestivalActorFx.ShowFrame(governor, "Governor", 0);
        if (score is 4) FestivalActorFx.Shake(governor, "Governor", 5f);
        yield return Wait(score == 4 ? 0.8f : 0.4f);
        if (score is 5 or 2 or 1)
        {
            FestivalActorFx.ShowFrame(lewis, "Lewis", 18);
            NpcEmote.Play(lewis, 28);
            yield return Wait(0.6f);
            FestivalActorFx.ShowFrame(lewis, "Lewis", 0);
            yield return Wait(0.4f);
        }
        FestivalActorFx.Stop(lewis);
        yield return Walk(lewis, "Lewis", new Vector2Int(2, 0), new Vector2Int(0, 2));
        Face(lewis, "Lewis", 3);
        yield return Wait(0.5f);
        FestivalActorFx.Animate(lewis, "Lewis", 200, false, false, 19, 19, 22, 23, 23, 22, 23, 23, 22, 19, 19);
        yield return Wait(0.8f);
        GameAudio.Play("gulp");
        yield return Wait(0.6f);
        GameAudio.Play("gulp");
        yield return Wait(1f);
        yield return Say("Lewis", lewisLine);
        yield return Wait(0.5f);
        if (lewisAfter != null)
        {
            yield return Say("Lewis", lewisAfter);
            yield return Wait(0.5f);
        }
        FestivalActorFx.Stop(lewis);
        Face(lewis, "Lewis", 2);
        yield return Say("Lewis", score switch
        {
            4 => "Mọi người làm tuyệt lắm! Giờ thì... còn ai muốn nếm thử nữa nào?$h",
            1 => "Thôi thì... có ai muốn ăn không?",
            2 => "Thôi thì... còn ai muốn ăn súp nữa không?",
            _ => "Giờ thì... còn ai muốn ăn súp nữa không?"
        });
        Face(marnie, "Marnie", 0);
        yield return Wait(1f);
        yield return Say("", ending);
        yield return Say("", "Đến lúc về nhà rồi.");
    }

    /// <summary>specificTemporarySprite "luauShorts": the Mayor's shorts fly out of the bowl and away.</summary>
    private static void ThrowShorts(Transform governor)
    {
        if (governor == null) return;
        Sprite shorts = ItemData.CreateAtlasSprite(Resources.Load<Texture2D>("Maps/springobjects"), 789);
        if (shorts == null) return;
        var go = new GameObject("Luau Shorts");
        go.transform.position = governor.position + Vector3.up * 1.2f;
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = shorts;
        renderer.sortingOrder = WorldSortOrder.LayerFront + 20;
        go.AddComponent<LuauShortsFlight>();
    }

    private sealed class LuauShortsFlight : MonoBehaviour
    {
        private Vector3 start;
        private float age;

        private void Start() => start = transform.position;

        private void Update()
        {
            age += Time.deltaTime;
            if (age >= 1.5f) { Destroy(gameObject); return; }
            transform.position = start + new Vector3(age * 4f, age * 6f - age * age * 2f, 0f);
            transform.Rotate(0f, 0f, 540f * Time.deltaTime);
        }
    }

    // ── Egg Festival ──────────────────────────────────────────────────────────────

    /// <summary>
    /// spring13 "mainEvent" up to the whistle: Lewis announces the hunt, Jas and Vincent jump and
    /// look at each other, Lewis looks around, asks if everyone is ready, jumps and starts it.
    /// </summary>
    internal static IEnumerator EggHuntIntro(GameLocation map)
    {
        GameAudio.PlayMusic("none");
        yield return Fade(0f, 1f);
        FestivalCast.MoveToLayer(map, "MainEvent");
        PlaceFarmer(map, 27, 69, Vector2.up);
        yield return Wait(1f);
        yield return Fade(1f, 0f);
        yield return Wait(2f);
        Transform lewis = CastMember(map, "Lewis"), jas = CastMember(map, "Jas"), vincent = CastMember(map, "Vincent");
        yield return Say("Lewis", "Đã đến lúc cho phần hấp dẫn nhất của ngày hôm nay... Cuộc săn trứng mùa xuân thường niên!$h");
        yield return Wait(0.1f);
        FestivalActorFx.Jump(jas, "Jas");
        FestivalActorFx.Jump(vincent, "Vincent");
        yield return Wait(1f);
        yield return Say("Lewis", "Bình tĩnh nào các nhóc. Các cháu sẽ cần hết sức lực nếu muốn tìm được nhiều trứng nhất và mang về giải thưởng độc quyền.");
        yield return Wait(0.1f);
        Face(vincent, "Vincent", 3);
        Face(jas, "Jas", 1);
        yield return Wait(1f);
        Face(vincent, "Vincent", 0);
        Face(jas, "Jas", 0);
        yield return Wait(0.8f);
        foreach (int facing in new[] { 3, 2, 1, 2 }) Face(lewis, "Lewis", facing);
        yield return Wait(0.8f);
        yield return Say("Lewis", "Nào... Mọi người sẵn sàng chưa?");
        yield return Wait(1f);
        FestivalActorFx.Jump(lewis, "Lewis");
        yield return Wait(1f);
        yield return Say("Lewis", "Cuộc săn trứng bắt đầu!$h");
    }

    /// <summary>
    /// spring13 "afterEggHunt": everyone back in place, Lewis marvels at the eggs, a three-second
    /// silence, the winner (Event.eggHuntWinner, decided by the server), Lewis steps down with the
    /// prize when the farmer won, and thanks everyone.
    /// </summary>
    internal static IEnumerator EggHuntAward(GameLocation map, int eggs, bool won, Action awarded)
    {
        yield return Wait(1f);
        yield return Fade(0f, 1f);
        GameAudio.PlayMusic("event1");
        FestivalCast.MoveToLayer(map, "MainEvent");
        PlaceFarmer(map, 27, 69, Vector2.up);
        yield return Wait(1f);
        yield return Fade(1f, 0f);
        yield return Wait(2f);
        Transform lewis = CastMember(map, "Lewis");
        yield return Say("Lewis", "Chà, nhìn số trứng này xem!$h#$b#Giá mà mấy đứa nhặt rác cũng nhanh nhẹn thế này thì thị trấn ta sẽ sạch nhất bờ biển Gem này! *cười khúc khích*$h");
        yield return Wait(0.8f);
        GameAudio.PlayMusic("none");
        yield return Say("Lewis", "Và bây giờ, người chiến thắng cuộc săn trứng năm nay là...");
        yield return Wait(3f);
        yield return Say("Lewis", won ? "@!" : "Abigail!");
        GameAudio.PlayMusic("event1");
        yield return Wait(0.5f);
        if (won)
        {
            yield return Walk(lewis, "Lewis", new Vector2Int(0, 1));
            Face(lewis, "Lewis", 2);
            yield return Say("Lewis", "Đây là phần thưởng của cháu! Hãy tận hưởng nhé.");
            awarded?.Invoke();
            yield return Walk(lewis, "Lewis", new Vector2Int(0, -1));
            Face(lewis, "Lewis", 0);
        }
        yield return Say("", $"Bạn đã tìm được {eggs} quả trứng.");
        yield return Say("Lewis", "Vậy là kết thúc Lễ hội Trứng năm nay. Cảm ơn mọi người đã đến!");
        yield return Wait(0.6f);
        yield return Wait(2f);
        yield return Fade(0f, 1f);
        yield return Fade(1f, 0f, 0.2f);
    }

    // ── Festival of Ice ───────────────────────────────────────────────────────────

    // winter8 "mainEvent": the onlookers' loops while the contest runs ("advancedMove name true ...").
    private static readonly (string Name, Vector2Int[] Steps)[] IceOnlookers =
    {
        ("Marnie", new[] { new Vector2Int(4, 6000), new(-2, 0), new(4, 5000), new(2, 0) }),
        ("Maru", new[] { new Vector2Int(3, 4000), new(0, 2), new(3, 7000), new(0, -2) }),
        ("Jas", new[] { new Vector2Int(2, 0), new(0, -9), new(-4, 0), new(2, 20000), new(4, 0), new(0, 9), new(-2, 0), new(3, 15000) }),
        ("Jodi", new[] { new Vector2Int(1, 6000), new(-1, 0), new(0, 2), new(1, 8000), new(0, -1), new(1, 6000), new(0, -1), new(1, 0) })
    };

    /// <summary>
    /// winter8 "mainEvent": Lewis explains the contest, looks around, asks if everyone is ready,
    /// jumps and calls "Begin!"; Pam, Elliott and Willy take their fishing poses, Lewis steps back
    /// four tiles, the onlookers start walking and "fallFest" plays.
    /// </summary>
    internal static IEnumerator IceFishingIntro(GameLocation map)
    {
        GameAudio.PlayMusic("none");
        yield return Fade(0f, 1f);
        FestivalCast.MoveToLayer(map, "Main-Event");
        PlaceFarmer(map, 71, 35, Vector2.up);
        Transform lewis = CastMember(map, "Lewis"), pam = CastMember(map, "Pam"),
            elliott = CastMember(map, "Elliott"), willy = CastMember(map, "Willy");
        Face(pam, "Pam", 1);
        Face(elliott, "Elliott", 0);
        Face(willy, "Willy", 0);
        yield return Fade(1f, 0f);
        yield return Wait(2f);
        yield return Say("Lewis", "Được rồi, mọi người. Hãy bắt đầu cuộc thi câu cá trên băng năm nay nào.");
        yield return Wait(0.2f);
        Face(lewis, "Lewis", 3);
        yield return Wait(0.3f);
        Face(lewis, "Lewis", 2);
        Face(lewis, "Lewis", 1);
        yield return Wait(0.3f);
        Face(lewis, "Lewis", 2);
        yield return Wait(0.4f);
        yield return Say("Lewis", "Các thí sinh, mục tiêu của các bạn là câu được càng nhiều cá càng tốt trong hai phút, bằng cần câu được phát.#$b#Các bạn phải câu ở đây, từ những lỗ trên băng này.");
        yield return Wait(0.6f);
        yield return Say("Lewis", "Nào, mọi người sẵn sàng chưa?");
        yield return Wait(0.5f);
        FestivalActorFx.Jump(lewis, "Lewis");
        Face(pam, "Pam", 2);
        Face(elliott, "Elliott", 1);
        Face(willy, "Willy", 2);
        yield return Say("Lewis", "Bắt đầu!");
        if (lewis != null) FestivalWanderer.Follow(lewis, Frames("Lewis"), new[] { new Vector2Int(0, -4), new Vector2Int(2, 1000) }, null);
        foreach (var (name, steps) in IceOnlookers)
            FestivalWanderer.Patrol(CastMember(map, name), Frames(name), steps);
        FestivalActorFx.Jump(willy, "Willy");
        FestivalActorFx.Shake(pam, "Pam", 0.7f);
        FestivalActorFx.ShowExtendedFrame(pam, "Pam", 16, 0, 32);
        FestivalActorFx.ShowExtendedFrame(elliott, "Elliott", 40, 16, 0);
        FestivalActorFx.Shake(elliott, "Elliott", 0.4f);
        yield return Wait(0.3f);
        FestivalActorFx.ShowExtendedFrame(willy, "Willy", 16, 0, 32);
        GameAudio.PlayMusic("fallFest");
    }

    /// <summary>
    /// winter8 "afterIceFishing": the whistle, everyone back in place, Lewis walks down to the fish,
    /// gags at the smell (frame 18, shaking), steps closer, three seconds of silence, the winner
    /// (Event.iceFishingWinner, decided by the server), the prize, then the fish are let go.
    /// </summary>
    internal static IEnumerator IceFishingAward(GameLocation map, int fish, bool won, bool firstWin)
    {
        yield return Wait(1f); // IceFishingContest blew the whistle.
        yield return Fade(0f, 1f);
        foreach (var (name, _) in IceOnlookers) FestivalWanderer.Stop(CastMember(map, name));
        Transform lewis = CastMember(map, "Lewis"), willy = CastMember(map, "Willy");
        FestivalWanderer.Stop(lewis);
        foreach (string name in new[] { "Pam", "Willy", "Elliott" })
        {
            Transform actor = CastMember(map, name);
            FestivalActorFx.Stop(actor);
            Face(actor, name, 0);
        }
        FestivalCast.MoveToLayer(map, "Main-Event");
        GameAudio.PlayMusic("event1");
        PlaceFarmer(map, 71, 35, Vector2.up);
        yield return Wait(1f);
        yield return Fade(1f, 0f);
        yield return Wait(2f);
        yield return Walk(lewis, "Lewis", new Vector2Int(0, 4));
        Face(lewis, "Lewis", 2);
        yield return Say("Lewis", "Chà, nhiều cá quá!$h");
        yield return Wait(0.3f);
        FestivalActorFx.ShowFrame(lewis, "Lewis", 18);
        FestivalActorFx.Shake(lewis, "Lewis", 1f);
        yield return Say("Lewis", "*nôn khan*... cái mùi này...$s");
        yield return Wait(0.5f);
        FestivalActorFx.Stop(lewis);
        Face(lewis, "Lewis", 2);
        yield return Wait(0.6f);
        yield return Walk(lewis, "Lewis", new Vector2Int(0, 1));
        Face(lewis, "Lewis", 2);
        yield return Say("Lewis", "Và bây giờ, người chiến thắng cuộc thi câu cá trên băng năm nay là...");
        yield return Wait(0.8f);
        GameAudio.PlayMusic("none");
        yield return Wait(3f);
        yield return Say("Lewis", won ? $"@, với {fish} con cá to, trơn nhớt!" : "Willy, với 5 con cá to, tươi rói!");
        GameAudio.PlayMusic("event1");
        yield return Wait(0.5f);
        if (won)
        {
            yield return Walk(lewis, "Lewis", new Vector2Int(0, 1));
            Face(lewis, "Lewis", 2);
            yield return Say("Lewis", "Đây là phần thưởng của cháu! Hãy tận hưởng nhé.");
            GameAudio.Play(firstWin ? "getNewSpecialItem" : "money");
            yield return Say("", firstWin ? "Bạn nhận được Mũ Thủy Thủ, Mồi Xoay, Lưỡi Câu Gai và Nam Châm!" : "Bạn nhận được 2.000g!");
            yield return Walk(lewis, "Lewis", new Vector2Int(0, -1));
            Face(lewis, "Lewis", 0);
        }
        else yield return Say("", $"Bạn câu được {fish} con cá.");
        yield return Say("Lewis", "Vậy là kết thúc Lễ hội Băng năm nay. Cảm ơn mọi người đã đến!#$b#Giờ hãy thả những chú cá tội nghiệp này đi thôi...$s");
        yield return Walk(lewis, "Lewis", new Vector2Int(-3, 0), new Vector2Int(0, -1));
        Face(lewis, "Lewis", 0);
        if (willy != null) FestivalWanderer.Follow(willy, Frames("Willy"), new[] { new Vector2Int(0, 3), new Vector2Int(-2, 0) }, null);
        yield return Wait(0.6f);
        yield return Wait(2f);
        GameAudio.PlayMusic("none");
        yield return Fade(0f, 1f);
        yield return Wait(1f);
        if (won) yield return Say("", "Không thể tin là mình đã thắng! Thôi, đến lúc về nhà rồi.");
        yield return Fade(1f, 0f, 0.2f);
    }

    // ── Dance of the Moonlight Jellies ─────────────────────────────────────────────

    /// <summary>
    /// summer28 "mainEvent": the farmer at (28, 36) facing the sea, the candle boat at (22, 36);
    /// Lewis walks to it and pushes it off (frames 25 16 17 17, "parry"), it drifts out 2 px a tick,
    /// six seconds later the jellies rise, the music starts ten seconds after that, the villagers
    /// react (Jodi, Emily, Abigail, Jas, Caroline ...) while the view drifts left 8 s, then right
    /// 21 s, and the night ends with the narrator's line.
    /// </summary>
    internal static IEnumerator Jellies(GameLocation map)
    {
        yield return Fade(0f, 1f);
        FestivalCast.MoveToLayer(map, "MainEvent");
        PlaceFarmer(map, 28, 36, Vector2.down);
        var farmer = LocationManager.Instance?.LocalFarmer;
        if (farmer != null) farmer.transform.position += Vector3.down * (16f / 64f);
        GameObject boat = CandleBoat(map);
        Transform lewis = CastMember(map, "Lewis"), pam = CastMember(map, "Pam"), haley = CastMember(map, "Haley");
        FestivalActorFx.ShowFrame(pam, "Pam", 24);
        if (pam != null) pam.position += Vector3.down * (12f / 64f);
        FestivalActorFx.ShowFrame(haley, "Haley", 30);
        var view = new GameObject("Jellies View").transform;
        view.SetParent(map.transform, false);
        view.position = map.TileCenter(26, 36);
        LocationManager.Instance?.SetCutsceneCameraTarget(view);
        LocationManager.Instance?.SnapCutsceneCamera();
        yield return Fade(1f, 0f);
        yield return Wait(2f);
        yield return Walk(lewis, "Lewis", new Vector2Int(0, 1));
        Face(lewis, "Lewis", 2);
        yield return Walk(lewis, "Lewis", new Vector2Int(-2, 0));
        Face(lewis, "Lewis", 3);
        yield return Wait(0.4f);
        FestivalActorFx.ShowFrame(lewis, "Lewis", 16, true);
        FestivalActorFx.Animate(lewis, "Lewis", 200, false, false, 25, 16, 17, 17);
        yield return Wait(0.8f);
        GameAudio.Play("parry");
        if (boat != null) boat.GetComponent<CandleBoatDrift>().Push();
        yield return Wait(0.5f);
        FestivalActorFx.ShowFrame(lewis, "Lewis", 0, true);
        FestivalActorFx.Animate(lewis, "Lewis", 200, false, false, 25, 12);
        yield return Wait(0.4f);
        FestivalActorFx.Stop(lewis);
        yield return Walk(lewis, "Lewis", new Vector2Int(1, 0));
        Face(lewis, "Lewis", 2);
        yield return Wait(6f);
        FestivalJellyShow.StartAt(map);
        yield return Wait(10f);
        GameAudio.PlayMusic("moonlightJellies");
        yield return Wait(18f);
        NpcEmote.Play(CastMember(map, "Jodi"), 16);
        yield return Wait(0.8f);
        NpcEmote.Play(CastMember(map, "Emily"), 16);
        yield return Wait(0.7f);
        NpcEmote.Play(CastMember(map, "Abigail"), 56);
        yield return Wait(8.5f);
        Transform jas = CastMember(map, "Jas");
        yield return Walk(jas, "Jas", new Vector2Int(0, 1));
        Face(jas, "Jas", 2);
        yield return Wait(0.3f);
        Face(jas, "Jas", 3);
        yield return Wait(0.3f);
        FestivalActorFx.Jump(jas, "Jas");
        yield return Wait(0.5f);
        NpcEmote.Play(jas, NpcEmote.Heart);
        yield return Wait(0.5f);
        // "viewport move -1 0 8000": a pixel a tick to the left for eight seconds.
        PanView(view, -1f, 8f);
        yield return Wait(4f);
        Transform caroline = CastMember(map, "Caroline");
        if (caroline != null) FestivalWanderer.Follow(caroline, Frames("Caroline"), new[] { new Vector2Int(-2, 0) }, null);
        yield return Wait(4f);
        Face(CastMember(map, "Sebastian"), "Sebastian", 2);
        Transform abigail = CastMember(map, "Abigail");
        yield return Walk(abigail, "Abigail", new Vector2Int(1, 0));
        FestivalActorFx.ShowFrame(abigail, "Abigail", 24);
        yield return Wait(0.5f);
        PanView(view, 1f, 21f);
        yield return Wait(5f);
        FestivalActorFx.Stop(lewis);
        yield return Walk(lewis, "Lewis", new Vector2Int(0, 1));
        FestivalActorFx.ShowFrame(lewis, "Lewis", 18);
        yield return Wait(3f);
        foreach (var (frame, seconds) in new[] { (31, 0.1f), (24, 1f), (31, 0.1f), (30, 1.8f) })
        {
            FestivalActorFx.ShowFrame(haley, "Haley", frame);
            yield return Wait(seconds);
        }
        FestivalActorFx.ShowFrame(CastMember(map, "Jodi"), "Jodi", 25);
        yield return Wait(1f);
        FestivalActorFx.ShowFrame(CastMember(map, "Emily"), "Emily", 27);
        foreach (var (frame, seconds) in new[] { (31, 0.1f), (24, 1f), (31, 0.1f), (30, 1f) })
        {
            FestivalActorFx.ShowFrame(haley, "Haley", frame);
            yield return Wait(seconds);
        }
        Transform clint = CastMember(map, "Clint");
        yield return Walk(clint, "Clint", new Vector2Int(-1, 0));
        Face(clint, "Clint", 2);
        yield return Wait(2f);
        yield return Fade(0f, 1f);
        yield return Wait(3f);
        LocationManager.Instance?.SetCutsceneCameraTarget(null);
        UnityEngine.Object.Destroy(view.gameObject);
        if (boat != null) UnityEngine.Object.Destroy(boat);
        foreach (var show in map.GetComponentsInChildren<FestivalJellyShow>()) UnityEngine.Object.Destroy(show.gameObject);
        yield return Say("", "Ánh sáng mùa hè giờ đã nhạt dần... và những chú sứa ánh trăng tiếp tục hành trình hướng về vùng đất xa xôi chưa biết.");
        GameAudio.PlayMusic("none");
        yield return Wait(2f);
        yield return Fade(1f, 0f, 0.2f);
    }

    /// <summary>"viewport move dx 0 ms": the view slides dx pixels a tick for that long.</summary>
    private static void PanView(Transform view, float pixelsPerTick, float seconds)
    {
        if (view.TryGetComponent(out ViewPan old)) UnityEngine.Object.Destroy(old);
        var pan = view.gameObject.AddComponent<ViewPan>();
        pan.Speed = pixelsPerTick * 60f / 64f;
        pan.Until = Time.time + seconds;
    }

    private sealed class ViewPan : MonoBehaviour
    {
        public float Speed, Until;

        private void Update()
        {
            if (Time.time >= Until) { Destroy(this); return; }
            transform.position += Vector3.right * (Speed * Time.deltaTime);
        }
    }

    /// <summary>specificTemporarySprite "candleBoat": Maps/Festivals (240, 112), 16x32, two frames of 1 s at (22, 36).</summary>
    private static GameObject CandleBoat(GameLocation map)
    {
        Texture2D festivals = Resources.Load<FestivalPortraits>("DailyEvents/FestivalPortraits")?.FestivalTiles;
        if (festivals == null) return null;
        var go = new GameObject("Candle Boat");
        go.transform.SetParent(map.transform, false);
        // The sprite's top-left is the tile's corner: its middle is half a tile right, a tile down.
        go.transform.position = map.TileCenter(22, 36) + Vector3.down * 0.5f;
        var drift = go.AddComponent<CandleBoatDrift>();
        drift.Frames = new[]
        {
            AtlasSprites.FromTop(festivals, 240, 112, 16, 32, new Vector2(0.5f, 0.5f)),
            AtlasSprites.FromTop(festivals, 256, 112, 16, 32, new Vector2(0.5f, 0.5f))
        };
        drift.Renderer = go.AddComponent<SpriteRenderer>();
        return go;
    }

    private sealed class CandleBoatDrift : MonoBehaviour
    {
        public Sprite[] Frames;
        public SpriteRenderer Renderer;
        private bool pushed;

        /// <summary>"candleBoatMove": motion (0, 2), two pixels a tick out to sea.</summary>
        public void Push() => pushed = true;

        private void Update()
        {
            Renderer.sprite = Frames[Mathf.FloorToInt(Time.time) % 2];
            Renderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y);
            if (pushed) transform.position += Vector3.down * (2f * 60f / 64f * Time.deltaTime);
        }
    }

    // ── Grange judging ────────────────────────────────────────────────────────────

    /// <summary>
    /// Event.initiateGrangeJudging: Lewis walks past the four granges, pausing three seconds at each,
    /// and Marnie steps forward; then Event.cs.1584 and the result Lewis gives with the star tokens.
    /// </summary>
    internal static IEnumerator GrangeJudging(GameLocation map, int score)
    {
        Transform lewis = CastMember(map, "Lewis");
        Transform marnie = CastMember(map, "Marnie");
        yield return Say("Lewis", "Được rồi! Giờ tôi sẽ đi chấm điểm các gian hàng. Xin mọi người chờ một chút!");
        if (marnie != null) FestivalWanderer.Follow(marnie, Frames("Marnie"), new[] { new Vector2Int(0, 1), new Vector2Int(4, 1000) }, null);
        yield return Walk(lewis, "Lewis", new Vector2Int(2, 0), new Vector2Int(0, 7), new Vector2Int(8, 0),
            new Vector2Int(4, 3000), new Vector2Int(3, 0), new Vector2Int(4, 3000), new Vector2Int(3, 0),
            new Vector2Int(4, 3000), new Vector2Int(3, 0), new Vector2Int(4, 3000), new Vector2Int(-14, 0),
            new Vector2Int(2, 1000));
        yield return Say("", "Lewis đã chấm xong tất cả các gian hàng.");
        string result;
        if (score == -666)
        {
            GameAudio.Play("secret1");
            result = "...Đây là... chiếc quần đùi tím của tôi?! Tôi... tôi không thể chấm gian hàng này được!^^" +
                     "Cầm lấy 750 Star Token và đừng nói với ai chuyện này nhé.";
        }
        else if (score >= 90)
        {
            GameAudio.Play("reward");
            result = $"Gian hàng của bạn đạt {score} điểm! Hạng nhất! Đây là 1.000 Star Token của bạn.";
        }
        else if (score >= 75)
        {
            GameAudio.Play("reward");
            result = $"Gian hàng của bạn đạt {score} điểm, hạng nhì! Đây là 500 Star Token.";
        }
        else if (score >= 60)
        {
            GameAudio.Play("newArtifact");
            result = $"Gian hàng của bạn đạt {score} điểm, hạng ba. Đây là 250 Star Token.";
        }
        else
        {
            GameAudio.Play("newArtifact");
            result = $"Gian hàng của bạn đạt {score} điểm, hạng tư. Đây là 50 Star Token. Năm sau cố gắng hơn nhé!";
        }
        yield return Say("Lewis", result);
        string pierre = score >= 90 || score == -666
            ? "Hừm... Năm nay mình không thắng. Thôi thì sang năm vậy."
            : "Ha ha! Lại một năm nữa gian hàng của Pierre đứng đầu!";
        yield return Say("Pierre", pierre);
    }
}

/// <summary>
/// The Festival of Ice contest (Event "iceFishing"): 120 seconds on the ice with a loaned rod; every
/// fish landed counts. Willy, Pam and Elliott fish beside the farmer and pull one up every 29.9,
/// 45.9 and 59.9 seconds. The farmer's count goes to the server, which names the winner.
/// </summary>
internal sealed class IceFishingContest : MonoBehaviour
{
    internal const float Seconds = 120f;
    private float endsAt;
    private int caught;
    private Action<int> finished;
    private FishingController fishing;
    private bool reeling;
    private float nextCast;
    private readonly (string Name, float Interval)[] rivals = { ("Willy", 29.9f), ("Pam", 45.9f), ("Elliott", 59.9f) };
    private readonly int[] rivalCatches = new int[3];
    private float startedAt;
    private GameLocation map;

    internal static bool IsRunning { get; private set; }

    internal static void Begin(GameLocation map, FishingController fishing, Action<int> onFinished)
    {
        var contest = new GameObject("Ice Fishing").AddComponent<IceFishingContest>();
        contest.transform.SetParent(map.transform, false);
        contest.map = map;
        contest.fishing = fishing;
        contest.finished = onFinished;
        contest.startedAt = Time.unscaledTime;
        contest.endsAt = Time.unscaledTime + Seconds;
        contest.nextCast = Time.unscaledTime + 1f;
        IsRunning = true;
    }

    private void Update()
    {
        float elapsed = Time.unscaledTime - startedAt;
        for (int i = 0; i < rivals.Length; i++)
        {
            int due = Mathf.FloorToInt(elapsed / rivals[i].Interval);
            if (due <= rivalCatches[i]) continue;
            rivalCatches[i] = due;
            // shake + "dwop" + a fish rising from the hole (Maps/Festivals 112 432).
            GameAudio.Play("dwop");
            ShowFish(FestivalSceneRunner.CastMember(map, rivals[i].Name));
        }
        if (Time.unscaledTime >= endsAt)
        {
            if (reeling) return; // a fish on the line when time runs out still has to be landed or lost
            End();
            return;
        }
        // The farmer keeps casting through the holes until the whistle.
        if (!reeling && Time.unscaledTime >= nextCast && fishing != null && !NpcConversation.IsOpen &&
            fishing.StartFestivalCatch(OnCatch))
            reeling = true;
    }

    private void OnCatch(bool landed)
    {
        reeling = false;
        if (landed && Time.unscaledTime <= endsAt + 0.5f) caught++;
        nextCast = Time.unscaledTime + 1.5f;
    }

    private void ShowFish(Transform actor)
    {
        Texture2D festivals = Resources.Load<NpcCatalog>("NpcCatalog")?.festivalsAtlas;
        Sprite fish = AtlasSprites.FromTop(festivals, 112, 432, 16, 16, new Vector2(0.5f, 0.5f));
        if (actor == null || fish == null) return;
        var go = new GameObject("Caught Fish");
        go.transform.position = actor.position + Vector3.up * 1.6f;
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = fish;
        renderer.sortingOrder = WorldSortOrder.GetOrder(actor.position.y, 0f, 20);
        StartCoroutine(Rise(go));
    }

    private static IEnumerator Rise(GameObject go)
    {
        for (float t = 0f; t < 1f && go != null; t += Time.deltaTime)
        {
            go.transform.position += Vector3.up * Time.deltaTime;
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    private void End()
    {
        IsRunning = false;
        var done = finished;
        finished = null;
        GameAudio.Play("whistle");
        Destroy(gameObject);
        done?.Invoke(caught);
    }

    private void OnDestroy() => IsRunning = false;

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.5f);
        GUI.DrawTexture(new Rect(32f, 32f, 260f, 160f), Texture2D.whiteTexture);
        GUI.color = previous;
        int seconds = Mathf.Max(0, Mathf.CeilToInt(endsAt - Time.unscaledTime));
        GameText.Draw(new Rect(64f, 64f, 400f, 48f), $"Thời gian: {seconds}", GameText.Face.Dialogue, Color.yellow, shadow: true);
        GameText.Draw(new Rect(64f, 128f, 400f, 48f), $"Cá: {caught}", GameText.Face.Dialogue, new Color(0.6f, 0.9f, 1f), shadow: true);
    }
}
