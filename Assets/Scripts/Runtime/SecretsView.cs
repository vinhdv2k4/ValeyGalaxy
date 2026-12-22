using System.Collections;
using UnityEngine;

/// <summary>
/// The valley's little secrets on the client; the server (Secrets.cs) decides every outcome.
/// <list type="bullet">
/// <item>Town trash cans (Town.checkAction "Garbage"): rummaging plays "trashcan"; the find goes in the
/// bag; a villager within 7 tiles comments (Linus kindly, others not) and friendship changes.</item>
/// <item>The Statue of Uncertainty in the Sewer ("DogStatue"): pay 10,000g to forget a skill's
/// professions; they are chosen again on the level-up screen that night.</item>
/// <item>The pillars in the Calico Desert ("legendarySword" TouchAction, 37/11): stepping there with a
/// Prismatic Shard in hand turns it into the Galaxy Sword; without one, a hint of birdsong.</item>
/// <item>Old Master Cannoli in the Secret Woods (Woods.checkAction, tiles 1140/1141 at 8-9/7): a Sweet
/// Gem Berry for a Stardrop.</item>
/// </list>
/// </summary>
internal sealed class SecretsView : MonoBehaviour
{
    private static readonly Vector2Int[] TrashCans =
        { new(13, 86), new(19, 89), new(56, 85), new(108, 91), new(97, 80), new(47, 70), new(52, 63), new(110, 56) };
    private static readonly Vector2Int[] DogStatue = { new(7, 20), new(8, 20) };
    private static readonly Vector2Int[] Cannoli = { new(8, 7), new(9, 7) };
    private static readonly Vector2Int GalaxyPillars = new(37, 11);
    private const string PrismaticShard = "object_74", SweetGemBerry = "object_417", GalaxySword = "weapon_4",
        Stardrop = "object_434";
    private const int RespecPrice = 10_000;

    private static readonly string[] SkillNames = { "Trồng trọt", "Câu cá", "Hái lượm", "Khai khoáng", "Chiến đấu" };
    // The order of the original's respec menu (dogStatue_Yes): farming, mining, foraging, fishing, combat.
    private static readonly int[] RespecOrder = { 0, 3, 2, 1, 4 };

    private static SecretsView host;
    private bool onPillars;

    /// <summary>True while a secret's sequence plays; the farmer stands still.</summary>
    internal static bool Busy { get; private set; }

    private static SecretsView Host
    {
        get
        {
            if (host != null) return host;
            var go = new GameObject("Secrets");
            DontDestroyOnLoad(go);
            return host = go.AddComponent<SecretsView>();
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        Busy = false;
        _ = Host;
    }

    // ── Action button ────────────────────────────────────────────────────────────────────────

    internal static bool TryInteract(Vector2? pointer, CharacterMotor motor, PlayerInventory inventory)
    {
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        var online = inventory != null ? inventory.GetComponent<OnlineGameState>() : null;
        if (map == null || motor == null || online == null) return false;
        if (Busy) return true;
        Vector3 standing = motor.StandingPosition;
        bool Hit(Vector2Int tile) => NpcShop.HitActionTile(pointer, standing, motor.Facing, tile.x, tile.y);
        switch (map.LocationName)
        {
            case "Town":
                for (int can = 0; can < TrashCans.Length; can++)
                    if (Hit(TrashCans[can]))
                        return CheckTrashCan(can, map, motor, online);
                return false;
            case "Sewer":
                if (Hit(DogStatue[0]) || Hit(DogStatue[1])) return AskDogStatue(online);
                return false;
            case "Woods":
                if (Hit(Cannoli[0]) || Hit(Cannoli[1])) return VisitCannoli(map, motor, inventory, online);
                return false;
        }
        return false;
    }

    // ── Trash cans ───────────────────────────────────────────────────────────────────────────

    private static bool CheckTrashCan(int can, GameLocation map, CharacterMotor motor, OnlineGameState online)
    {
        // Town.garbageChecked: a can already looked into today does nothing.
        if ((online.Snapshot.trashChecked & (1 << can)) != 0) return false;
        // Utility.isThereAFarmerOrCharacterWithinDistance(tile, 7): the closest villager who sees it.
        NpcActor witness = null;
        float best = float.MaxValue;
        foreach (NpcActor actor in FindObjectsByType<NpcActor>(FindObjectsSortMode.None))
        {
            if (!actor.IsVisible) continue;
            Vector2Int at = NpcPathfinder.WorldToTile(actor.transform.position);
            float distance = Vector2Int.Distance(at, TrashCans[can]);
            if (distance <= 7f && distance < best)
            {
                best = distance;
                witness = actor;
            }
        }
        Busy = true;
        online.CheckTrashCan(can, witness != null ? witness.DisplayName : null, error =>
        {
            Busy = false;
            if (error != null)
            {
                NpcConversation.ShowNotice(error);
                return;
            }
            Host.StartCoroutine(Host.ShowTrashFind(map, TrashCans[can], witness, motor, online));
        });
        return true;
    }

    private IEnumerator ShowTrashFind(GameLocation map, Vector2Int can, NpcActor witness, CharacterMotor motor,
        OnlineGameState online)
    {
        var find = online.Snapshot?.trashFind;
        if (find?.kind == "hat") GameAudio.Play("explosion");
        else if (find?.kind == "crit") GameAudio.Play("crit");
        GameAudio.Play("trashcan");
        // The lid pops off and a few colourful scraps fly out (rainbow bits, Cursors2 row 32).
        Vector3 top = map.TileCenter(can.x, can.y) + Vector3.up * 0.4f;
        for (int i = 0; i < 5; i++)
            SheetAnimationEffect.Play(top + new Vector3(Random.Range(-0.3f, 0.3f), Random.Range(0f, 0.3f), 0f), 10, 8,
                0.06f, Color.HSVToRGB(Random.value, 0.6f, 1f), delaySeconds: Random.Range(0f, 0.1f), scale: 0.4f);
        yield return new WaitForSeconds(0.35f);
        GameAudio.Play("thudStep");

        if (witness != null && find?.witness == witness.DisplayName)
        {
            switch (find.witnessAge)
            {
                case "linus":
                    NpcEmote.Play(witness.transform, 32);
                    NpcConversation.ShowServiceNotice(witness,
                        "Ồ, cháu cũng lục thùng rác à? Đừng ngại... Người ta vứt đi khối thứ còn dùng được đấy.");
                    break;
                case "child":
                    NpcEmote.Play(witness.transform, 28);
                    NpcConversation.ShowServiceNotice(witness, "Eo ơi... Anh chị đang làm gì thế?");
                    break;
                case "teen":
                    NpcEmote.Play(witness.transform, 8);
                    NpcConversation.ShowServiceNotice(witness, "Ờm... Sao cậu lại bới thùng rác thế?");
                    break;
                default:
                    NpcEmote.Play(witness.transform, NpcEmote.Angry);
                    NpcConversation.ShowServiceNotice(witness, "Này, thôi ngay! ...Eo!");
                    break;
            }
            while (NpcConversation.IsOpen) yield return null;
        }
        if (string.IsNullOrEmpty(find?.itemId)) yield break;
        ItemData item = online.ResolveItem(find.itemId);
        string name = item != null ? item.displayName : find.itemId;
        if (find.kind == "hat")
            motor.GetComponent<NetworkPlayerController>()?.PresentReward(item?.GetIcon(), $"Bạn tìm thấy {name} trong thùng rác!");
        else
            HudToast.ShowItem(item, 1);
    }

    // ── The Statue of Uncertainty ─────────────────────────────────────────────────────────────

    /// <summary>GameLocation.canRespec: level 5 reached and neither its 5 nor its 10 waits for the night.</summary>
    private static bool CanRespec(OnlineGameState online, int skill)
    {
        var snapshot = online.Snapshot;
        return snapshot.SkillLevel(skill) >= 5 && !snapshot.IsLevelPending(skill, 5) && !snapshot.IsLevelPending(skill, 10);
    }

    private static bool AskDogStatue(OnlineGameState online)
    {
        const string Inscription = "Có một dòng chữ khắc: 'Tượng Bất Định'^'Trả cho ta 10.000g, ta sẽ khiến ngươi quên đi...'";
        bool any = false;
        foreach (int skill in RespecOrder) any |= CanRespec(online, skill);
        if (!any)
        {
            NpcConversation.ShowNotice(Inscription);
            return true;
        }
        NpcConversation.ShowChoices(Inscription + "^Bạn có muốn trả tiền không?", new (string, System.Action)[]
        {
            ("Có", () =>
            {
                if (online.Snapshot.money < RespecPrice)
                {
                    NpcConversation.ShowNotice("Bạn không đủ tiền.");
                    return;
                }
                var options = new System.Collections.Generic.List<(string, System.Action)>();
                foreach (int skill in RespecOrder)
                {
                    if (!CanRespec(online, skill)) continue;
                    int chosen = skill;
                    options.Add((SkillNames[skill], () => ForgetSkill(online, chosen)));
                }
                options.Add(("Thôi, không cần", () => { }));
                NpcConversation.ShowChoices("Bạn muốn quên nghề của kỹ năng nào?", options);
            }),
            ("Không", () => { })
        });
        return true;
    }

    private static void ForgetSkill(OnlineGameState online, int skill)
    {
        Busy = true;
        online.ForgetProfessions(skill, error =>
        {
            Busy = false;
            if (error != null)
            {
                NpcConversation.ShowNotice(error);
                return;
            }
            Host.StartCoroutine(Barks());
            NpcConversation.ShowNotice("Bạn cảm thấy có gì đó đổi khác... Tối nay khi đi ngủ, hãy chọn lại nghề cho kỹ năng " +
                SkillNames[skill] + ".");
        });
    }

    private static IEnumerator Barks()
    {
        yield return new WaitForSeconds(0.3f);
        GameAudio.Play("dog_bark");
        yield return new WaitForSeconds(0.6f);
        GameAudio.Play("dog_bark");
    }

    // ── Old Master Cannoli ───────────────────────────────────────────────────────────────────

    private static bool VisitCannoli(GameLocation map, CharacterMotor motor, PlayerInventory inventory, OnlineGameState online)
    {
        if (online.HasFoundSecret("CF_Statue"))
        {
            NpcConversation.ShowNotice("Đôi mắt của bức tượng lấp lánh như đang mỉm cười.");
            return true;
        }
        if (inventory.SelectedItem?.itemData?.itemId?.Split('@')[0] != SweetGemBerry)
        {
            NpcConversation.ShowNotice("Có một tấm biển phủ rêu: 'Lão Sư Phụ Cannoli'.^Bức tượng trông như đang chờ đợi một thứ gì đó thật ngọt ngào...");
            return true;
        }
        Busy = true;
        int slot = inventory.SelectedIndex;
        online.FeedCannoli(slot, error =>
        {
            if (error != null)
            {
                Busy = false;
                NpcConversation.ShowNotice(error);
                return;
            }
            Host.StartCoroutine(Host.CannoliAwakens(map, motor, online));
        });
        return true;
    }

    /// <summary>Woods.doStatueAnimation: fire and smoke around the statue, "secret1", then the Stardrop.</summary>
    private IEnumerator CannoliAwakens(GameLocation map, CharacterMotor motor, OnlineGameState online)
    {
        motor.IsMovementEnabled = false;
        GameAudio.PlayMusic("none");
        GameAudio.Play("newArtifact");
        yield return new WaitForSeconds(1f);
        (int x, int y, Color color, float interval, int row)[] flames =
        {
            (8, 7, Color.white, 0.05f, 10), (9, 7, new Color(1f, 0.65f, 0f), 0.07f, 10), (8, 6, Color.white, 0.06f, 10),
            (9, 6, new Color(1f, 0.27f, 0f), 0.12f, 10), (8, 5, Color.red, 0.1f, 10), (9, 5, Color.white, 0.17f, 10),
            (8, 7, new Color(1f, 0.65f, 0f), 0.04f, 11), (9, 7, Color.white, 0.09f, 11), (8, 6, new Color(1f, 0.27f, 0f), 0.19f, 11),
            (9, 6, Color.white, 0.08f, 11), (8, 5, Color.red, 0.069f, 11), (9, 5, new Color(1f, 0.27f, 0f), 0.13f, 11)
        };
        foreach (var flame in flames)
            SheetAnimationEffect.Play(map.TileCenter(flame.x, flame.y), flame.row, 9, flame.interval, flame.color);
        GameAudio.Play("secret1");
        yield return new WaitForSeconds(1.2f);
        motor.IsMovementEnabled = true;
        Busy = false;
        // Farmer.showHoldingItem: a Stardrop held up is eaten at once (eatHeldObject).
        int slot = System.Array.FindIndex(online.Snapshot?.inventory ?? System.Array.Empty<OnlineStack>(), stack => stack?.itemId == Stardrop);
        if (slot >= 0) motor.GetComponent<NetworkPlayerController>()?.EatFromBag(online.Snapshot.inventory[slot].slot, online.ResolveItem(Stardrop));
    }

    // ── The Galaxy Sword ─────────────────────────────────────────────────────────────────────

    private void Update()
    {
        var locations = LocationManager.Instance;
        GameLocation map = locations != null ? locations.CurrentLocation : null;
        CharacterMotor motor = locations != null ? locations.LocalFarmer : null;
        if (map == null || motor == null || map.LocationName != "Desert" || Busy || locations.IsWarping)
        {
            onPillars = false;
            return;
        }
        // A TouchAction fires once on stepping onto the tile.
        bool here = NpcPathfinder.WorldToTile(motor.StandingPosition) == GalaxyPillars;
        if (here && !onPillars) StepOnPillars(motor);
        onPillars = here;
    }

    private void StepOnPillars(CharacterMotor motor)
    {
        var online = motor.GetComponent<OnlineGameState>();
        var inventory = motor.GetComponent<PlayerInventory>();
        if (online?.Snapshot == null || inventory == null || online.HasFoundSecret("galaxySword")) return;
        if (inventory.SelectedItem?.itemData?.itemId != PrismaticShard)
        {
            GameAudio.Play("SpringBirds");
            return;
        }
        StartCoroutine(GalaxySequence(motor, inventory, online));
    }

    /// <summary>
    /// GameLocation "legendarySword": the farmer holds the shard up, the screen glows deep blue with
    /// sparkles ("crit", then "stardrop"), and after seven seconds a flash: the Galaxy Sword.
    /// </summary>
    private IEnumerator GalaxySequence(CharacterMotor motor, PlayerInventory inventory, OnlineGameState online)
    {
        Busy = true;
        motor.IsMovementEnabled = false;
        motor.SetMovement(Vector2.zero);
        inventory.IsLocked = true;
        var locations = LocationManager.Instance;
        var animation = motor.GetComponent<PlayerAnimationController>();
        string error = null;
        bool answered = false;
        try
        {
            // The shard stays in the farmer's hands (Farmer.showCarrying), shaking, until the sword comes.
            motor.FaceTowards(Vector2.down);
            if (animation != null) animation.JitterStrength = 1f;
            GameAudio.PlayMusic("none");
            GameAudio.Play("crit");
            Color glow = new Color32(30, 0, 150, 255);
            float nextSparkle = 0f;
            bool chimed = false;
            for (float t = 0f; t < 7f; t += Time.deltaTime)
            {
                locations?.SetCutsceneFade(Mathf.Clamp01(t / 2f) * 0.55f, glow);
                if (!chimed && t >= 1.5f)
                {
                    chimed = true;
                    GameAudio.Play("stardrop");
                }
                if (t >= nextSparkle)
                {
                    nextSparkle = t + 0.06f;
                    Vector3 around = motor.StandingPosition + new Vector3(Random.Range(-6f, 6f), Random.Range(-4f, 4f), 0f);
                    SheetAnimationEffect.Play(around, 10, 8, 0.1f, Color.white, scale: 0.5f);
                }
                yield return null;
            }
            online.TakeGalaxySword(inventory.SelectedIndex, result => { error = result; answered = true; });
            while (!answered) yield return null;
            // Game1.flashAlpha = 1: a white flash.
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                locations?.SetCutsceneFade(1f - t / 0.6f, Color.white);
                yield return null;
            }
        }
        finally
        {
            locations?.SetCutsceneFade(0f, Color.black);
            if (animation != null) animation.JitterStrength = 0f;
            inventory.IsLocked = false;
            motor.IsMovementEnabled = true;
            Busy = false;
        }
        if (error != null)
        {
            NpcConversation.ShowNotice(error);
            yield break;
        }
        var sword = online.ResolveItem(GalaxySword);
        motor.GetComponent<NetworkPlayerController>()?.PresentReward(sword?.GetIcon(),
            "Bạn đã nhận được Thanh kiếm Ngân Hà (Galaxy Sword)!");
    }
}
