using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// The Feast of the Winter Star's secret gift exchange (Event.chooseSecretSantaGift then
/// Data/Festivals/winter25 "secretSanta", Event.setUpSecretSantaCommands): once the farmer's gift
/// is taken, the screen fades to black, the farmer stands before their secret gift-giver (Lewis when
/// the giver is not at the festival), the giver says who they are ("dialogue1"), hands over the gift
/// (addSecretSantaItem, given by the server), wishes a happy Winter Star ("dialogue2") and the
/// festival ends.
/// </summary>
internal sealed class WinterStarScene : MonoBehaviour
{
    internal static bool IsPlaying { get; private set; }

    internal static void Begin(GameLocation map, CharacterMotor farmer, string giver, Sprite giftIcon,
        string giftLabel, Action onFinished)
    {
        var scene = new GameObject("Winter Star Exchange").AddComponent<WinterStarScene>();
        scene.transform.SetParent(map.transform, false);
        scene.StartCoroutine(scene.Play(map, farmer, giver, giftIcon, giftLabel, onFinished));
    }

    private IEnumerator Play(GameLocation map, CharacterMotor farmer, string giver, Sprite giftIcon, string giftLabel,
        Action onFinished)
    {
        IsPlaying = true;
        var locations = LocationManager.Instance;
        if (farmer != null) { farmer.SetMovement(Vector2.zero); farmer.IsMovementEnabled = false; }
        yield return Fade(locations, 0f, 1f);

        var cast = map.GetComponent<FestivalCast>();
        Transform actor = cast != null ? cast.Find(giver) : null;
        if (actor == null && cast != null)
        {
            giver = "Lewis";
            actor = cast.Find(giver);
        }
        if (actor != null) FestivalWanderer.Stop(actor);
        // winter25 "secretSanta": the farmer at (30, 69) facing up, Emily and Haley out of the way,
        // the giver sneaking up from (29, 75).
        Warp(map, cast?.Find("Emily"), 37, 59);
        Warp(map, cast?.Find("Haley"), 35, 74);
        Warp(map, actor, 29, 75);
        FestivalSceneRunner.Face(actor, giver, 0);
        FestivalSceneRunner.PlaceFarmer(map, 30, 69, Vector2.up);
        var view = new GameObject("Winter Star View").transform;
        view.SetParent(map.transform, false);
        view.position = map.TileCenter(30, 67);
        locations?.SetCutsceneCameraTarget(view);
        locations?.SnapCutsceneCamera();
        yield return Fade(locations, 1f, 0f);
        yield return Wait(2f);
        yield return FestivalSceneRunner.Walk(actor, giver, new Vector2Int(0, -4), new Vector2Int(1, 0));
        FestivalSceneRunner.Face(actor, giver, 0);
        yield return Wait(0.5f);
        FestivalActorFx.Shake(actor, giver, 0.1f);
        GameAudio.Play("stoneStep");
        GameObject gift = SecretGift(map);
        yield return Wait(0.1f);
        farmer?.FaceTowards(Vector2.down);
        yield return Wait(0.2f);
        if (farmer != null) FestivalActorFx.Jump(farmer.transform, "");
        yield return Wait(0.7f);
        if (farmer != null) NpcEmote.Play(farmer.transform, 16);
        yield return Wait(0.1f);
        yield return FestivalSceneRunner.Walk(actor, giver, new Vector2Int(-1, 0), new Vector2Int(0, -2));
        FestivalSceneRunner.Face(actor, giver, 0);
        yield return Wait(0.7f);
        farmer?.FaceTowards(Vector2.left);
        yield return Wait(0.3f);
        farmer?.FaceTowards(Vector2.up);
        yield return Wait(0.5f);
        FestivalSceneRunner.Face(actor, giver, 1);
        yield return Wait(0.5f);
        var (greeting, wish) = Lines(giver);
        yield return Say(giver, greeting);
        yield return Wait(0.3f);
        farmer?.FaceTowards(Vector2.down);
        yield return Wait(0.8f);
        // "showFrame 4": the farmer kneels by the box; "secretGiftOpen" unwraps it (six frames, 100 ms).
        HorseRider rider = null;
        if (farmer != null && !farmer.TryGetComponent(out rider)) rider = farmer.gameObject.AddComponent<HorseRider>();
        rider?.HoldFrame(4);
        yield return Wait(0.3f);
        GameAudio.Play("cut");
        if (gift != null) gift.GetComponent<SecretGiftBox>().Open();
        yield return Wait(0.4f);
        rider?.StopFrames();
        farmer?.FaceTowards(Vector2.down);
        yield return Wait(1f);
        if (giftIcon != null && farmer != null && farmer.TryGetComponent(out NetworkPlayerController player))
        {
            player.PresentReward(giftIcon, "Bạn nhận được " + giftLabel + "!");
            float giveUp = Time.realtimeSinceStartup + 2f;
            while (!NpcConversation.IsOpen && Time.realtimeSinceStartup < giveUp) yield return null;
            while (NpcConversation.IsOpen) yield return null;
            yield return null;
        }
        else
            yield return Say("", "Bạn nhận được " + giftLabel + "!");
        yield return Wait(3f);
        farmer?.FaceTowards(Vector2.left);
        yield return Say(giver, wish);
        yield return Wait(0.6f);
        if (farmer != null) NpcEmote.Play(farmer.transform, 32);
        yield return Wait(1f);
        yield return Fade(locations, 0f, 1f);
        if (gift != null) Destroy(gift);
        locations?.SetCutsceneCameraTarget(null);
        Destroy(view.gameObject);
        Warp(map, cast?.Find("Emily"), 29, 72);
        Warp(map, cast?.Find("Haley"), 30, 72);
        farmer?.FaceTowards(Vector2.down);
        GameAudio.PlayMusic("christmasTheme");
        locations?.SnapCutsceneCamera();
        yield return Fade(locations, 1f, 0f);

        if (farmer != null) farmer.IsMovementEnabled = true;
        IsPlaying = false;
        Destroy(gameObject);
        onFinished?.Invoke();
    }

    private void OnDestroy()
    {
        IsPlaying = false;
        LocationManager.Instance?.SetCutsceneCameraTarget(null);
    }

    private static IEnumerator Wait(float seconds)
    {
        yield return new WaitForSecondsRealtime(seconds);
    }

    private static void Warp(GameLocation map, Transform actor, int x, int y)
    {
        if (actor == null) return;
        FestivalWanderer.Stop(actor);
        actor.position = map.TileCenter(x, y) + NpcSprites.FeetOffset;
        if (actor.TryGetComponent(out SpriteRenderer renderer))
            renderer.sortingOrder = WorldSortOrder.GetOrder(map.TileCenter(x, y).y);
    }

    /// <summary>specificTemporarySprite "secretGift": Cursors (288, 1231) at (30, 70), 21 px up.</summary>
    private static GameObject SecretGift(GameLocation map)
    {
        var go = new GameObject("Secret Gift");
        go.transform.SetParent(map.transform, false);
        go.transform.position = map.TileCenter(30, 70) + Vector3.up * (21f / 64f);
        var box = go.AddComponent<SecretGiftBox>();
        box.Renderer = go.AddComponent<SpriteRenderer>();
        box.Renderer.sortingOrder = WorldSortOrder.GetOrder(map.TileCenter(30, 70).y);
        box.Show(0);
        return go;
    }

    private sealed class SecretGiftBox : MonoBehaviour
    {
        public SpriteRenderer Renderer;
        private float openedAt = -1f;

        public void Show(int frame) =>
            Renderer.sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors, 288 + 16 * frame, 1231, 16, 16, new Vector2(0.5f, 0.5f));

        /// <summary>"secretGiftOpen": six frames of 100 ms, holding the last.</summary>
        public void Open() => openedAt = Time.time;

        private void Update()
        {
            if (openedAt >= 0f) Show(Mathf.Min(5, Mathf.FloorToInt((Time.time - openedAt) / 0.1f)));
        }
    }

    private static IEnumerator Fade(LocationManager locations, float from, float to)
    {
        if (locations == null) yield break;
        for (float t = 0f; t < 0.6f; t += Time.unscaledDeltaTime)
        {
            locations.SetCutsceneFade(Mathf.Lerp(from, to, t / 0.6f));
            yield return null;
        }
        locations.SetCutsceneFade(to);
    }

    private static IEnumerator Say(string speaker, string text)
    {
        var farmerInfo = StartupSession.Farmer;
        var pages = NpcDialogue.Parse(text, farmerInfo?.name ?? "farmer", farmerInfo == null || farmerInfo.gender != 1);
        if (pages.Count == 0) yield break;
        NpcConversation.ShowPages(speaker, pages);
        while (NpcConversation.IsOpen) yield return null;
    }

    /// <summary>
    /// "dialogue1" / "dialogue2" by the giver's age and manners (Event.setUpSecretSantaCommands,
    /// Event.cs.1497-1504): children are shy (1497/1498), rude adults curt (1501/1504), everyone
    /// else warm (1499/1500).
    /// </summary>
    private static (string, string) Lines(string giver) => giver switch
    {
        "Jas" or "Vincent" => ("Ừm, xin lỗi ạ.#$b#Cháu có quà cho anh chị nè. Cháu tìm được nó hồi mùa hè lúc chơi ở bãi biển. Mong là anh chị thích ạ.$h",
            "Cháu vui vì anh chị đã chuyển đến đây, bác nông dân @!$h"),
        "George" => ("Chào. Vậy là năm nay tôi là người tặng quà bí mật cho cậu.#$b#Sao? Mở ra đi chứ!",
            "Không có gì sang trọng đâu, nhưng đó là thứ tốt nhất tôi mua nổi."),
        _ => ("Chào @. Năm nay mình là người tặng quà bí mật của bạn đó.#$b#Đây, mở ra đi.$h",
            "Không có gì nhiều, nhưng mong là bạn thích.$h")
    };
}
