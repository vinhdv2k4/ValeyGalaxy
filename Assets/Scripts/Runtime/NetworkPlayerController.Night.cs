using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Ending the day: the sleep prompt, passing out, the overnight results and mine knockouts.</summary>
public sealed partial class NetworkPlayerController
{
    private void OpenSleepPrompt()
    {
        motor.SetMovement(Vector2.zero);
        inputSourceBehaviour.SuppressUseUntilReleased();
        sleepPrompt = true;
    }

    internal void TakeMineContactDamage(int amount, bool fromSlime = false, Vector2? from = null,
        MineMonsterInstance attacker = null)
    {
        // The weapon in hand adds its defense (MeleeWeapon.addedDefense).
        int weaponDefense = inventory?.SelectedItem?.itemData is MeleeWeaponData weapon ? weapon.addedDefense : 0;
        if (endingDay || characterStats == null) return;
        // Farmer.Update: from 26:00 the farmer passes out of tiredness instead of being killed.
        if (FarmDayClock.Instance?.TimeOfDay >= 2600) return;
        // Farmer.takeDamage during a sword's block: the blow is parried (Monster.handleParried: half of
        // it back if the monster was moving, its velocity turned round, 450 ms invincible, so it is not
        // parried again at once). A monster still touching the farmer meanwhile is blocked.
        if (attacker != null && IsParrying)
        {
            if (parriedThisBlock.Add(attacker))
            {
                GameAudio.Play("parry");
                attacker.Parried(amount, motor, characterStats);
            }
            return;
        }
        // Farmer.checkDamage: a monster's touch varies by a quarter either way (not while blocking).
        if (attacker != null)
            amount = Mathf.Max(1, amount + Random.Range(-amount / 4, amount / 4));
        int lost = characterStats.TryTakeMineHit(amount, fromSlime, weaponDefense, attacker);
        // GreenSlime.onDealContactDamage comes before Yoba's roll: a blessed hit can still slime.
        if (lost == NetworkCharacterStats.BlessedHit && fromSlime) TrySlime();
        if (lost < 0) return;
        GameAudio.Play("ow");
        if (fromSlime) TrySlime();
        // Farmer.takeDamage: the hit throws the farmer back from the monster, pops the number and
        // leaves them flickering while they cannot be hurt again.
        Vector2 feet = motor.StandingPosition;
        Vector2 away = from.HasValue ? feet - from.Value : -motor.Facing;
        if (away.sqrMagnitude < 0.0001f) away = -motor.Facing;
        motor.Nudge(away.normalized * KnockbackPixelsPerTick);
        DamageNumber.Show((Vector3)feet + Vector3.up * 2f, lost, new Color(1f, 0.25f, 0.2f));
        if (hitFlicker != null) StopCoroutine(hitFlicker);
        hitFlicker = StartCoroutine(HitFlicker());
        if (characterStats.Health != 0) return;
        StartCoroutine(MineKnockout());
    }

    /// <summary>GreenSlime.onDealContactDamage: a 30% chance to be Slimed (-4 speed), unless immunity blocks it.</summary>
    private void TrySlime()
    {
        // The sound only when it is new, not when it starts over (BuffsDisplay.addOtherBuff).
        bool slimed = characterStats.HasBuff(13);
        if (Random.value < 0.3f && characterStats.TryApplyDebuff(13) && !slimed) GameAudio.Play("slime");
    }

    private const float KnockbackPixelsPerTick = 7f;
    private Coroutine hitFlicker;
    private static readonly string[] FlickerParts = { "Body", "Arms", "Pants", "Shirt", "Hair" };

    /// <summary>The farmer blinks while invincible after a hit (Farmer.draw skips alternate frames).</summary>
    private IEnumerator HitFlicker()
    {
        var parts = new List<SpriteRenderer>();
        foreach (string part in FlickerParts)
            if (transform.Find(part)?.GetComponent<SpriteRenderer>() is SpriteRenderer renderer) parts.Add(renderer);
        float until = Time.time + characterStats.LastHitInvincibleSeconds;
        bool visible = true;
        while (Time.time < until && !endingDay)
        {
            visible = !visible;
            foreach (var renderer in parts) if (renderer != null) renderer.enabled = visible;
            yield return new WaitForSeconds(0.08f);
        }
        foreach (var renderer in parts) if (renderer != null) renderer.enabled = true;
        hitFlicker = null;
    }

    // Picks who carried the farmer out.
    private static readonly (string Name, string Line)[] Rescuers =
    {
        ("Linus", "Cháu tỉnh rồi à? Ta tìm thấy cháu nằm bất tỉnh dưới mỏ nên cõng cháu lên đây. Lần sau nhớ cẩn thận hơn nhé."),
        ("Linus", "Đừng cử động vội... Ta thấy cháu nằm giữa đám quái vật dưới kia. May mà ta tới kịp."),
        ("Linus", "Mỏ sâu nguy hiểm lắm. Hãy mang theo đồ ăn và đừng tham xuống quá sâu."),
        ("Linus", "Cháu ngủ say thật đấy. Ta đã đưa cháu ra cửa mỏ rồi, nghỉ ngơi đi."),
        ("Robin", "Ôi, may quá cháu tỉnh rồi! Cô đang tìm đá thì thấy cháu bất tỉnh dưới đó nên đưa cháu ra ngoài."),
        ("Clint", "Ờ... tôi thấy cậu nằm dưới mỏ nên kéo lên đây. Lần sau nhớ mang theo đồ ăn đấy."),
        ("Maru", "Cậu tỉnh rồi! Mình đang lấy mẫu khoáng thì thấy cậu ngất. Đừng liều lĩnh quá nhé.")
    };


    /// <summary>Farmer.doEmote(24): asleep.</summary>
    private const int SleepEmote = 24;
    private int seenStep;

    /// <summary>
    /// Game1.UpdateOther: at 26:00, or with energy at -15, the farmer passes out once nothing else is going on:
    /// no tool in use, no menu, no warp, no event. A line in the water is dropped at 26:00
    /// (performTenMinuteClockUpdate), but a fish being played or pulled out is finished first.
    /// </summary>
    private bool MustPassOut()
    {
        var clock = FarmDayClock.Instance;
        bool late = clock != null && clock.TimeOfDay >= 2600;
        if (!late && characterStats?.IsSpent != true) return false;
        if (endingDay || IsKnockedOut || StopsTime || isUsingItem || farmActionPending ||
            WorldMultiplayerManager.IsLocalCutscenePlaying) return false;
        if (!isFishing) return true;
        return late && !fishingController.IsShowingCatch && fishingController.State is not
            (FishingController.FishingState.Minigame or FishingController.FishingState.Reeling);
    }

    /// <summary>
    /// !Game1.shouldTimePass() as in a game of one (every farmer here has a clock of their own): menus, questions,
    /// warps, festivals and whatever else keeps the farmer from moving stop the clock; tools and the fishing
    /// minigame do not.
    /// </summary>
    private bool StopsTime => sleepPrompt || endingDay || GameUi.IsMenuOrInventoryOpen || WizardMagic.Busy ||
        onlineGame != null && onlineGame.IsChestInteractionOpen ||
        dailyEvents != null && (dailyEvents.IsBusy || dailyEvents.AtFestival) ||
        LocationManager.Instance?.IsWarping == true ||
        // Farmer.CanMove is false without UsingTool: eating, drinking, holding something up.
        isUsingItem && playerAnimation?.ActiveAction is FarmerAnimationAction.Eat or FarmerAnimationAction.Drink or
            FarmerAnimationAction.ShowHoldingEdible or FarmerAnimationAction.ReceiveReward;

    private static NetworkPlayerController local;

    internal static bool LocalFarmerStopsTime
    {
        get
        {
            var farmer = LocationManager.Instance?.LocalFarmer;
            if (farmer == null) return false;
            if (local == null || local.motor != farmer) local = farmer.GetComponent<NetworkPlayerController>();
            return local != null && local.StopsTime;
        }
    }

    /// <summary>Game1.performTenMinuteClockUpdate: the sleepy farmer at 24:00 and 25:00, and a festival opening.</summary>
    private void WatchLateHours()
    {
        var clock = FarmDayClock.Instance;
        if (clock == null || clock.LastStepTime == seenStep) return;
        seenStep = clock.LastStepTime;
        if (seenStep is 2400 or 2500) NpcEmote.Play(transform, SleepEmote, characterStats != null ? characterStats.EmoteHeight() : 1.75f);
        // Strings/StringsFromCSFiles Game1.cs.2652.
        if (seenStep == 2400) HudToast.Show("Đã khuya rồi... Bạn nên đi ngủ thôi.");
        string opening = DailyEventPlayer.FestivalOpening(clock.Date, seenStep);
        if (opening != null) HudToast.Show(opening);
    }

    /// <summary>The local farmer is in the knockout sequence (played privately, like a cutscene).</summary>
    internal static bool IsKnockedOut { get; private set; }

    /// <summary>
    /// Farmer.Update with health 0 and GameLocation.checkForEvents (killScreen): a red glow and the
    /// collapse, then the farmer wakes at the mine entrance (22, 9) with a rescuer, having lost
    /// gold and items, with 10 health and at most 2 energy.
    /// </summary>
    private IEnumerator MineKnockout()
    {
        int floor = MineManager.CurrentFloor;
        endingDay = true;
        IsKnockedOut = true;
        var manager = LocationManager.Instance;
        try
        {
            inventory.SetOpen(false);
            GameUi.CloseMenus();
            if (isFishing) fishingController.CancelFishing();
            motor.SetMovement(Vector2.zero);
            motor.IsMovementEnabled = false;
            inputSourceBehaviour.SuppressUseUntilReleased();
            var clock = FarmDayClock.Instance;
            if (clock != null) clock.IsCutscenePaused = true;

            // screenGlowOnce(Red, hold) and the music stops; pauseTime 3000.
            GameAudio.PlayMusic("none");
            float collapse = playerAnimation?.Play(FarmerAnimationAction.PassOutTired) ?? 0f;
            for (float t = 0f; t < Mathf.Max(3f, collapse); t += Time.unscaledDeltaTime)
            {
                manager?.SetCutsceneFade(Mathf.Min(0.3f, t * 0.3f), Color.red);
                yield return null;
            }

            long goldLost = 0;
            var itemsLost = new System.Collections.Generic.List<(string ItemId, int Amount)>();
            string error = null;
            if (onlineGame != null && floor > 0)
            {
                bool settled = false;
                onlineGame.MineKnockout(floor, (gold, items, failure) =>
                {
                    goldLost = gold;
                    itemsLost = items;
                    error = failure;
                    settled = true;
                });
                float giveUp = Time.unscaledTime + 20f;
                while (!settled && Time.unscaledTime < giveUp) yield return null;
            }
            if (error != null) Debug.LogWarning("Mine knockout was not saved: " + error);

            // Fade to black, then wake at the mine entrance.
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime)
            {
                manager?.SetCutsceneFade(Mathf.Lerp(0.3f, 1f, t), Color.Lerp(Color.red, Color.black, t));
                yield return null;
            }
            manager?.SetCutsceneFade(1f, Color.black);
            if (manager != null && manager.WarpFarmerFromBlack("Mine", 22, 9, Vector2.down))
            {
                yield return null;
                while (manager.IsWarping) yield return null;
            }
            characterStats.RestoreVitals(Mathf.Min(characterStats.Stamina, 2), 10, characterStats.IsExhausted);
            if (clock != null) clock.IsCutscenePaused = false;
            GameAudio.RefreshLocationMusic();
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime * 2f)
            {
                manager?.SetCutsceneFade(1f - t, Color.black);
                yield return null;
            }
            manager?.SetCutsceneFade(0f);

            var rescuer = Rescuers[Random.Range(0, Rescuers.Length)];
            NpcConversation.ShowPages(rescuer.Name, new System.Collections.Generic.List<NpcDialoguePage>
                { new(rescuer.Line, 0) });
            while (NpcConversation.IsOpen) yield return null;

            // ItemsLost list.
            string message = "Bạn đã bị đánh bất tỉnh trong mỏ.";
            if (goldLost > 0 && itemsLost.Count > 0)
                message += $" Bạn bị mất {goldLost:N0}g và {itemsLost.Count} món đồ.";
            else if (goldLost > 0) message += $" Bạn bị mất {goldLost:N0}g.";
            else if (itemsLost.Count > 0) message += $" Bạn bị mất {itemsLost.Count} món đồ.";
            if (itemsLost.Count > 0)
            {
                var names = new System.Collections.Generic.List<string>();
                foreach (var (itemId, amount) in itemsLost)
                {
                    string name = onlineGame?.ResolveItem(itemId)?.displayName ?? itemId;
                    names.Add(amount > 1 ? $"{name} ×{amount}" : name);
                }
                message += "^^Đồ bị mất: " + string.Join(", ", names) + ".";
            }
            NpcConversation.ShowNotice(message);
            while (NpcConversation.IsOpen) yield return null;
        }
        finally
        {
            manager?.SetCutsceneFade(0f);
            if (FarmDayClock.Instance != null) FarmDayClock.Instance.IsCutscenePaused = false;
            motor.IsMovementEnabled = true;
            endingDay = false;
            IsKnockedOut = false;
            inputSourceBehaviour.SuppressUseUntilReleased();
        }
    }

    private void StartNight(bool passedOut)
    {
        if (endingDay) return;
        sleepPrompt = false;
        endingDay = true;
        // Farmer.passOutFromTired: off the horse first; it waits there.
        if (passedOut && TryGetComponent<HorseRider>(out var rider) && rider.Mounted)
            rider.DismountNow(LocationManager.Instance?.CurrentLocation);
        // Farmer.performPassoutWarp charges for passing out anywhere but home; the server decides.
        // Always set it for this night: a value left from an earlier pass-out whose settlement
        // failed would otherwise charge a farmer who went to bed properly.
        if (onlineGame != null)
            onlineGame.PassedOutAt = passedOut ? LocationManager.Instance?.CurrentLocation?.LocationName : null;
        StartCoroutine(FinishNight(passedOut));
    }

    private const float CollapseSeconds = 4.7f;

    private IEnumerator FinishNight(bool passedOut)
    {
        var clock = FarmDayClock.Instance;
        int closingDay = clock?.Day ?? 1;
        // Farmer.timeWentToBed, or the time of passing out (2600 at 2 AM, earlier when exhausted).
        int bedtime = clock?.TimeOfDay ?? 2200;
        if (clock != null) clock.IsChangingDay = true;
        inventory.SetOpen(false);
        GameUi.CloseMenus();
        if (isFishing) fishingController.CancelFishing();
        motor.SetMovement(Vector2.zero);
        motor.IsMovementEnabled = false;
        inputSourceBehaviour.SuppressUseUntilReleased();
        if (passedOut)
        {
            // FarmerSprite 293: swaying for 2.7 s, down for 2 s, doSleepEmote, and 2 s later the screen goes black.
            float duration = playerAnimation?.Play(FarmerAnimationAction.PassOutTired) ?? 0f;
            yield return new WaitForSeconds(Mathf.Clamp(duration, 0.5f, CollapseSeconds));
            NpcEmote.Play(transform, SleepEmote, characterStats != null ? characterStats.EmoteHeight() : 1.75f);
            yield return new WaitForSeconds(Mathf.Clamp(duration - CollapseSeconds, 0f, 2f));
        }
        else
        {
            // GameLocation.doSleep: the sleep emote; before 20:00 the light goes out first ("openBox", 600 ms).
            NpcEmote.Play(transform, SleepEmote, characterStats != null ? characterStats.EmoteHeight() : 1.75f);
            if (bedtime < 2000)
            {
                GameAudio.Play("openBox");
                yield return new WaitForSeconds(0.6f);
            }
        }

        IEnumerator StartMorning()
        {
            int day = clock?.Day ?? 1;
            OnlineGameSnapshot before = onlineGame != null ? onlineGame.Snapshot : null;
            var shipments = before?.gameDay == day ? before.shipping : null;
            // Farmer.dayupdate sets the morning energy first; each level-up then refills it
            // (LevelUpMenu.okButtonClicked), so the order matters.
            characterStats?.WakeUp(bedtime);
            if (nightResults == null) nightResults = gameObject.AddComponent<NightResultsMenu>();
            yield return nightResults.Show(day, shipments, onlineGame);
        }

        var manager = LocationManager.Instance;
        if (manager != null) yield return manager.WakeAtFarmHouse(StartMorning, ShowMorningCutscene);
        else yield return StartMorning();
        if (clock != null) clock.IsChangingDay = false;
        wasOnBed = true;
        motor.IsMovementEnabled = true;
        endingDay = false;
        inputSourceBehaviour.SuppressUseUntilReleased();
        ShowOvernightCharges();

        IEnumerator ShowMorningCutscene()
        {
            if (cutscenes != null) yield return cutscenes.PlayMineOpeningAtDawn(closingDay);
            // The night's event (a Community Center repair or the crop fairy), before waking.
            yield return CommunityRewardScenes.PlayTonight();
        }
    }

    /// <summary>
    /// The farm rent is taken overnight automatically, so the farmer is told about it on waking.
    /// (What passing out cost is in a letter: PassOutLetters.)
    /// </summary>
    private void ShowOvernightCharges()
    {
        var snapshot = onlineGame != null ? onlineGame.Snapshot : null;
        if (snapshot == null) return;
        var charge = snapshot.rentCharge;
        if (charge == null || charge.day <= 0 || charge.day != snapshot.gameDay) return;
        string message;
        if (charge.paid > 0 && charge.stillOwed <= 0)
            message = $"Đã tự động trừ {charge.paid:N0}g tiền thuê trại.";
        else if (charge.paid > 0)
            message = $"Đã tự động trừ {charge.paid:N0}g tiền thuê trại. Còn nợ {charge.stillOwed:N0}g, " +
                      "sẽ trừ tiếp vào sáng mai.";
        else
            message = $"Không đủ vàng để trả {charge.stillOwed:N0}g tiền thuê trại. Số nợ sẽ được trừ " +
                      "tự động vào sáng mai; trong lúc nợ, bạn chưa thể cuốc ô mới hay gieo hạt.";
        GameAudio.Play(charge.paid > 0 ? "purchase" : "cancel");
        NpcConversation.ShowNotice(message);
    }

    private void OnGUI()
    {
        if (!sleepPrompt) return;
        GUI.depth = -55;
        float width = Mathf.Min(Screen.width - 80f, 460f);
        Rect box = new((Screen.width - width) / 2f, Screen.height * 0.70f, width, 104f);
        StardewUiAtlas.DrawStardewDialogueBox(box);
        NpcBitmapText.Draw(StardewUiAtlas.FontBold, new Rect(box.x + 16f, box.y + 10f, width - 32f, 44f),
            "Đi ngủ để kết thúc ngày hôm nay?", 2f, true);
        if (SleepChoice(new Rect(box.center.x - 120f, box.y + 54f, 104f, 42f), "Có"))
            StartNight(false);
        if (SleepChoice(new Rect(box.center.x + 16f, box.y + 54f, 104f, 42f), "Không"))
            sleepPrompt = false;
    }

    private static bool SleepChoice(Rect rect, string label)
    {
        StardewUiAtlas.DrawTextureBox(rect, StardewUiAtlas.Cursors, new Rect(432, 439, 9, 9),
            rect.Contains(Event.current.mousePosition) ? Color.yellow : Color.white, 4f, false);
        NpcBitmapText.Draw(StardewUiAtlas.FontBold, new Rect(rect.x, rect.y + 9f, rect.width, rect.height),
            label, 2f, true);
        return GUI.Button(rect, GUIContent.none, GUIStyle.none);
    }
}
