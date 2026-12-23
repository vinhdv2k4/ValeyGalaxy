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
        var clock = FarmDayClock.Instance;
        if (clock == null || clock.CanSleep)
            NpcConversation.ShowChoices("Bạn muốn ngủ qua ngày hay chỉ nằm nghỉ?", new (string, System.Action)[]
            {
                ("Ngủ qua ngày", () => StartNight(false)),
                ("Nằm nghỉ", StartRest),
                ("Không", () => { })
            });
        else
            NpcConversation.ShowChoices($"Còn {FarmDayClock.Countdown(clock.SecondsToSleep)} nữa mới ngủ qua ngày được.",
                new (string, System.Action)[]
                {
                    ("Nằm nghỉ", StartRest),
                    ("Không", () => { })
                });
    }

    private bool resting, restKeysUp, restBeforeSleep;
    private BedRestHud restHud;

    /// <summary>Lying in bed without ending the day: time runs on and a little energy comes back, up to a daily limit.</summary>
    private void StartRest()
    {
        if (endingDay || resting) return;
        resting = true;
        restKeysUp = false;
        restBeforeSleep = FarmDayClock.Instance?.CanSleep == false;
        motor.SetMovement(Vector2.zero);
        inputSourceBehaviour.SuppressUseUntilReleased();
        if (TryGetComponent(out PlayerAppearance sleeper)) sleeper.Asleep = true;
        NpcEmote.Play(transform, SleepEmote, characterStats != null ? characterStats.EmoteHeight() : 1.75f);
        if (restHud == null) restHud = gameObject.AddComponent<BedRestHud>();
        restHud.Show(characterStats);
    }

    private void StopRest()
    {
        if (!resting) return;
        resting = false;
        if (restHud != null) restHud.Hide();
        if (TryGetComponent(out PlayerAppearance sleeper)) sleeper.Asleep = false;
        inputSourceBehaviour.SuppressUseUntilReleased();
        // The question comes back only after leaving the bed.
        wasOnBed = true;
    }

    /// <summary>One frame in bed; false when the farmer is up. Any key, click or step gets up.</summary>
    private bool TickRest()
    {
        if (!resting) return false;
        var clock = FarmDayClock.Instance;
        var gamepad = Gamepad.current;
        bool moving = inputSourceBehaviour.move.sqrMagnitude > 0.01f;
        // The key that walked into bed or chose the answer has to be let go first.
        if (!moving) restKeysUp = true;
        bool up = restKeysUp && (moving || Keyboard.current?.anyKey.wasPressedThisFrame == true ||
            Mouse.current?.leftButton.wasPressedThisFrame == true || Mouse.current?.rightButton.wasPressedThisFrame == true ||
            gamepad?.buttonSouth.wasPressedThisFrame == true || gamepad?.buttonEast.wasPressedThisFrame == true);
        if (clock == null || up || GameUi.IsMenuOrInventoryOpen || LocationManager.Instance?.IsWarping == true)
        {
            StopRest();
            // This frame's key only got the farmer up.
            return up;
        }
        motor.SetMovement(Vector2.zero);
        characterStats?.RestInBed(clock.Day, clock.RestEnergyPerSecond * Time.unscaledDeltaTime, clock.RestEnergyPerDay);
        if (restBeforeSleep && clock.CanSleep)
        {
            // The wait is over while lying here: ask again.
            StopRest();
            OpenSleepPrompt();
        }
        return true;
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

    /// <summary>Train.Update: takeDamage(20, overrideParry), thrown by the train and "clank" from a tool in use.</summary>
    internal void TakeTrainHit(Vector2 throwPixelsPerTick)
    {
        if (endingDay || IsKnockedOut || characterStats == null) return;
        motor.Nudge(throwPixelsPerTick);
        if (isUsingItem) GameAudio.Play("clank");
        int weaponDefense = inventory?.SelectedItem?.itemData is MeleeWeaponData weapon ? weapon.addedDefense : 0;
        int lost = characterStats.TryTakeMineHit(20, false, weaponDefense, null);
        if (lost < 0) return;
        GameAudio.Play("ow");
        DamageNumber.Show(motor.StandingPosition + Vector3.up * 2f, lost, new Color(1f, 0.25f, 0.2f));
        if (hitFlicker != null) StopCoroutine(hitFlicker);
        hitFlicker = StartCoroutine(HitFlicker());
        if (characterStats.Health == 0) StartCoroutine(MineKnockout());
    }

    private const float KnockbackPixelsPerTick = 7f;
    private Coroutine hitFlicker;

    /// <summary>Farmer.draw: while invincible after a hit the farmer shows for the first half of every 100 ms.</summary>
    private IEnumerator HitFlicker()
    {
        var appearance = GetComponent<PlayerAppearance>();
        float left = characterStats.LastHitInvincibleSeconds, total = left;
        while (left > 0f && !endingDay)
        {
            if (appearance != null) appearance.Hidden = (total - left) % 0.1f >= 0.05f;
            yield return null;
            left -= Time.deltaTime;
        }
        if (appearance != null) appearance.Hidden = false;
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
    private int seenStep, spentToldOnDay;

    /// <summary>
    /// Game1.UpdateOther: at 26:00, or with energy at -15, the farmer passes out once nothing else is going on:
    /// no tool in use, no warp, no event. The clock does not wait for menus, so at 26:00 they are closed; a line in
    /// the water is dropped, but a fish being played or pulled out is finished first. Before the day's ten minutes
    /// are played no energy left does not end it: the farmer can only walk, eat or rest.
    /// </summary>
    private bool MustPassOut()
    {
        var clock = FarmDayClock.Instance;
        bool late = clock != null && clock.TimeOfDay >= 2600;
        if (!late)
        {
            if (characterStats?.IsSpent != true) return false;
            if (clock != null && !clock.CanSleep)
            {
                if (spentToldOnDay != clock.Day)
                    HudToast.Show("Bạn đã kiệt sức. Hãy ăn gì đó hoặc về giường nằm nghỉ.");
                spentToldOnDay = clock.Day;
                return false;
            }
        }
        if (endingDay || IsKnockedOut || isUsingItem || farmActionPending ||
            WorldMultiplayerManager.IsLocalCutscenePlaying) return false;
        if (late)
        {
            if (WizardMagic.Busy || dailyEvents?.IsBusy == true || FairMapGame.IsRunning ||
                LocationManager.Instance?.IsWarping == true) return false;
            if (GameUi.IsMenuOrInventoryOpen)
            {
                inventory.SetOpen(false);
                GameUi.CloseMenus();
                // One that cannot be closed from here ends first.
                if (GameUi.IsMenuOrInventoryOpen) return false;
            }
        }
        else if (StopsTime) return false;
        if (!isFishing) return true;
        return late && !fishingController.IsShowingCatch && fishingController.State is not
            (FishingController.FishingState.Minigame or FishingController.FishingState.Reeling);
    }

    /// <summary>
    /// Menus, questions, warps, festivals and whatever else keeps the farmer from moving. The day's clock runs on
    /// (FarmDayClock.IsClockStopped); monsters and weapon cooldowns wait.
    /// </summary>
    private bool StopsTime => endingDay || GameUi.IsMenuOrInventoryOpen && !EmoteMenu.IsOpen || WizardMagic.Busy ||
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

            // The farmer drops face down (frame 5) and shakes with "death"; screenGlowOnce(Red, hold), and the
            // music stops; pauseTime 3000.
            motor.FaceTowards(Vector2.down);
            playerAnimation?.HoldFrame(FarmerAnimationAction.PassOutTired, new FarmerFrame(5));
            if (playerAnimation != null) playerAnimation.JitterStrength = 1f;
            GameAudio.PlayMusic("none");
            GameAudio.Play("death");
            ScreenEffects.Glow(Color.red, true);
            yield return new WaitForSecondsRealtime(3f);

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
            ScreenEffects.StopGlow();
            if (manager != null) yield return manager.FadeScreen(0f, 1f);
            playerAnimation?.StopAction();
            if (manager != null && (floor > 0
                    ? manager.WarpFarmerFromBlack("Mine", 22, 9, Vector2.down)
                    : manager.WarpFarmerFromBlack("Hospital", 20, 12, Vector2.down)))
            {
                yield return null;
                while (manager.IsWarping) yield return null;
            }
            characterStats.RestoreVitals(Mathf.Min(characterStats.Stamina, 2), 10, characterStats.IsExhausted);
            if (clock != null) clock.IsCutscenePaused = false;
            GameAudio.RefreshLocationMusic();
            if (manager != null) yield return manager.FadeScreen(1f, 0f);

            // Above the ground the farmer wakes at Harvey's.
            if (floor == 0)
            {
                NpcConversation.ShowNotice("Bạn bị ngất. Ai đó đã đưa bạn đến phòng khám của Harvey.");
                yield break;
            }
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
            playerAnimation?.StopAction();
            motor.IsMovementEnabled = true;
            endingDay = false;
            IsKnockedOut = false;
            inputSourceBehaviour.SuppressUseUntilReleased();
        }
    }

    private void StartNight(bool passedOut)
    {
        if (endingDay) return;
        StopRest();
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
            // FarmerSprite 293: swaying for 2.7 s, doSleepEmote as the farmer falls (frame 5), and
            // passOutFromTired two seconds later: the screen goes black.
            playerAnimation?.Play(FarmerAnimationAction.PassOutTired);
            float fall = playerAnimation == null ? 0f : playerAnimation.FrameStart(4);
            yield return new WaitForSeconds(fall);
            NpcEmote.Play(transform, SleepEmote, characterStats != null ? characterStats.EmoteHeight() : 1.75f);
            yield return new WaitForSeconds(playerAnimation == null ? 0f : playerAnimation.FrameStart(5) - fall);
        }
        else
        {
            // Farmer.timeWentToBed: the eyes stay closed until morning.
            if (TryGetComponent(out PlayerAppearance farmer)) farmer.Asleep = true;
            // GameLocation.doSleep: the sleep emote; before 20:00 the light goes out first ("openBox", 600 ms).
            NpcEmote.Play(transform, SleepEmote, characterStats != null ? characterStats.EmoteHeight() : 1.75f);
            if (bedtime < 2000)
            {
                ScreenEffects.LightLevel = 0.6f;
                GameAudio.Play("openBox");
                yield return new WaitForSeconds(0.6f);
            }
        }

        IEnumerator StartMorning()
        {
            ScreenEffects.LightLevel = 0f;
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
        if (TryGetComponent(out PlayerAppearance sleeper)) sleeper.Asleep = false;
        playerAnimation?.StopAction();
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
        // Game1.newDayAfterFade: a failed order's donations wait in the Mayor's Lost and Found (NewLostAndFoundItems).
        if (snapshot.orders?.newReturned == true) HudToast.ShowPlain("Có đồ mới trong hộp thất lạc ở nhà Thị trưởng.");
        var charge = snapshot.rentCharge;
        if (charge == null || charge.day <= 0 || charge.day != snapshot.gameDay) return;
        string message, off = charge.discount > 0 ? $" (đã giảm {charge.discount}% nhờ bảng xếp hạng mùa)" : "";
        if (charge.paid > 0 && charge.stillOwed <= 0)
            message = $"Đã tự động trừ {charge.paid:N0}g tiền thuê trại{off}.";
        else if (charge.paid > 0)
            message = $"Đã tự động trừ {charge.paid:N0}g tiền thuê trại{off}. Còn nợ {charge.stillOwed:N0}g, " +
                      "sẽ trừ tiếp vào sáng mai.";
        else
            message = $"Không đủ vàng để trả {charge.stillOwed:N0}g tiền thuê trại. Số nợ sẽ được trừ " +
                      "tự động vào sáng mai; trong lúc nợ, bạn chưa thể cuốc ô mới hay gieo hạt.";
        GameAudio.Play(charge.paid > 0 ? "purchase" : "cancel");
        NpcConversation.ShowNotice(message);
    }
}
