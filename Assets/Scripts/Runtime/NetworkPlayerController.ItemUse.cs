using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Using the selected item: tools and charging, seeds, food, harvest and reward poses.</summary>
public sealed partial class NetworkPlayerController
{
    private bool plantPending;

    // Seeds go straight into the tilled tile with a dirtyHit and no farmer animation; walking
    // on or dragging the cursor while the button is held keeps planting each empty tile.
    private bool TryPlantSelectedSeed()
    {
        var item = inventory.SelectedItem;
        var seed = item?.itemData;
        if (plantPending || item == null || item.amount <= 0 || item.kind != PlayerItemKind.Seeds ||
            seed == null || onlineGame == null) return false;
        var plot = farmingInteractor?.PlantTarget(motor.Facing);
        if (plot == null || !plot.IsTilled || plot.IsPlanted) return false;
        // canPlantThisSeedHere: a trellis crop is not sown under the farmer's own feet.
        bool raised = DailyEventAssets.Calendar.FindCrop(seed.itemId)?.raised ?? seed.cropDefinition?.raised ?? false;
        if (raised && farmingInteractor.StandsOn(plot)) return false;
        plantPending = true;
        // HoeDirt.plant: "stoneStep" for a trellis crop, then "dirtyHit".
        if (raised) GameAudio.Play("stoneStep");
        GameAudio.Play("dirtyHit");
        onlineGame.PlantFarmCrop(Mathf.FloorToInt(plot.transform.position.x),
            Mathf.FloorToInt(-plot.transform.position.y), inventory.SelectedIndex, seed.itemId, error =>
            {
                plantPending = false;
                if (!string.IsNullOrEmpty(error)) NpcConversation.ShowNotice(error);
            });
        return true;
    }

    private void PlantWhileHeld()
    {
        Vector2? pointer = null;
        if (Mouse.current != null && Mouse.current.leftButton.isPressed && Camera.main != null)
            pointer = Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());
        farmingInteractor?.SetPointerTarget(pointer);
        TryPlantSelectedSeed();
        farmingInteractor?.SetPointerTarget(null);
    }

    private void UseSelectedItem(Vector2? pointer, bool secondary, bool interaction)
    {
        if (GameUi.IsModalOpen || WizardMagic.Busy || SecretsView.Busy) return;
        // Riding: the use button works as the action button (talk, doors, else get off); a click
        // on the horse names it, puts a hat on it or mounts it (Horse.checkAction).
        if (HorseRider.TryHandleUse(motor, pointer, secondary, interaction, inventory)) return;
        if (interaction && cutscenes?.TryInteract(pointer, inventory.SelectedItem?.itemData?.itemId) == true) return;
        if (dailyEvents?.TryInteract(pointer, interaction) == true) return;
        // A slingshot in hand: the use button pulls it back (right-click still talks and opens).
        if (!interaction && !secondary && TryStartSlingshot()) return;
        // Event.canPlayerUseTool: at a festival nothing but the rod lent on the ice (or in the tank) is of any use.
        if (dailyEvents?.AtFestival == true)
        {
            if (!interaction && !secondary && inventory.Loan?.kind == PlayerItemKind.FishingRod && fishingController != null)
                fishingController.StartCharging(pointer, motor.Facing);
            return;
        }
        var house = LocationManager.Instance?.CurrentLocation;
        if (house?.LocationName == "FarmHouse")
        {
            var bed = FarmHouseFurnishings.BedSpot(house);
            Vector2 near = house.TileCenter(bed.x, bed.y);
            if (FarmHouseFurnishings.IsBedRow(house, motor.StandingPosition) ||
                (pointer.HasValue && FarmHouseFurnishings.IsBedRow(house, pointer.Value) &&
                    Vector2.Distance(motor.StandingPosition, near) <= 2f))
            {
                OpenSleepPrompt();
                return;
            }
        }
        if (PlacedObjectsView.TryHandle(pointer, interaction, motor.StandingPosition, motor.Facing, inventory))
        {
            farmingInteractor?.SetPointerTarget(null);
            return;
        }
        bool pickaxeSwing = !interaction && inventory.SelectedItem?.kind == PlayerItemKind.Pickaxe;
        if (!pickaxeSwing && MineManager.TryInteract(pointer, motor.StandingPosition, motor.Facing)) return;
        if (FarmShippingBin.TryInteract(pointer, interaction, motor.StandingPosition, motor.Facing,
                onlineGame, inventory)) return;
        if (interaction && SkullCaveDoor.TryInteract(pointer, motor.StandingPosition, motor.Facing)) return;
        if (interaction && DesertBus.TryInteract(pointer, motor.StandingPosition, motor.Facing))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        if ((interaction || PlayerAppearance.IsTool(inventory.SelectedItem) == false) &&
            BeachBridge.TryInteract(pointer, motor.StandingPosition, motor.Facing))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        if (!interaction && toolSwitchCooldownTimer > 0f && PlayerAppearance.IsTool(inventory.SelectedItem))
            return;
        if (interaction && FarmFireplace.TryInteract(pointer, motor.StandingPosition, motor.Facing))
            return;
        if (InteractableTV.TryInteract(pointer, motor.StandingPosition, motor.Facing))
            return;
        // A swung watering can fills at the sink instead of opening the kitchen.
        if (!(inventory.SelectedItem?.kind == PlayerItemKind.WateringCan && !interaction) &&
            FarmhouseKitchen.TryInteract(pointer, motor.StandingPosition, motor.Facing))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        if (NpcConversation.TryGuildBoard(pointer, motor.StandingPosition, motor.Facing))
            return;
        if (AuctionHallView.TryTalk(pointer, motor.StandingPosition, motor.Facing))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        if (ForageView.TryPick(pointer, motor.StandingPosition, motor.Facing) ||
            MineFloorItem.TryPick(pointer, motor.StandingPosition, motor.Facing))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        // Krobus's talisman, the witch's statue and goblin, the club's Bouncer and the Trash Bear (ValleyPlaces.cs).
        if ((interaction || secondary || !pointer.HasValue) && ValleyPlaces.TryInteract(pointer, motor, inventory))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        if (JojaMorrisDesk.TryInteract(pointer, motor.StandingPosition, motor.Facing))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        // The Wizard's book, the Magic Ink and the obelisks (WizardMagic.cs).
        if ((interaction || secondary || !pointer.HasValue) && WizardMagic.TryInteract(pointer, motor, inventory))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        // Trash cans, the Statue of Uncertainty and Old Master Cannoli (SecretsView.cs).
        if ((interaction || secondary || !pointer.HasValue) && SecretsView.TryInteract(pointer, motor, inventory))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        // What the secret notes point to in Town (SecretNotes.cs).
        if ((interaction || secondary || !pointer.HasValue) && SecretNotes.TryInteract(pointer, motor, onlineGame))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        // The special orders' board, drop boxes, the Lost and Found and Mr. Qi's boxes (QuestPlaces.cs).
        if ((interaction || secondary || !pointer.HasValue) && QuestPlaces.TryInteract(pointer, motor, inventory))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        if (CalendarBillboard.TryOpen(pointer, motor.StandingPosition, motor.Facing))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        // Gunther's counter answers before any gift: an artifact in hand is for the museum.
        if (MuseumCounter.TryUse(pointer, motor.StandingPosition, motor.Facing, inventory, onlineGame))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        if (MuseumCounter.TryRearrange(pointer, motor.StandingPosition, motor.Facing, inventory, onlineGame))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        // A piece on a museum table tells what it is, a library shelf opens its book (checkAction,
        // not a tool swing).
        if ((interaction || secondary || !pointer.HasValue) &&
            (MuseumDisplay.TryInspect(pointer, motor.StandingPosition, motor.Facing) ||
             LibraryBooks.TryRead(pointer, motor.StandingPosition, motor.Facing)))
            return;
        // Farmer.checkAction on another farmer with an object in hand: offer it as a gift.
        if (!secondary && WorldPlayerGifts.TryOffer(pointer, motor, inventory))
            return;
        if (!secondary && NpcConversation.TryGiveGift(pointer, motor.StandingPosition,
                motor.Facing, motor, inventory, onlineGame))
            return;
        if ((secondary || !pointer.HasValue) &&
            NpcShop.TryOpen(pointer, motor.StandingPosition, motor.Facing, inventory))
            return;
        if (onlineGame != null && onlineGame.TryOpenChest(pointer, motor.StandingPosition))
            return;
        if ((secondary || !pointer.HasValue) && LocationManager.Instance != null &&
            LocationManager.Instance.TryUseDoor(pointer, motor.StandingPosition, motor.Facing))
            return;
        if ((secondary || !pointer.HasValue || IsAnimalTool(inventory.SelectedItem)) &&
            FarmRanchView.TryInteract(pointer, motor.StandingPosition, motor.Facing, inventory, !interaction))
            return;
        // MilkPail / Shears.beginUsing with no animal in front: still the pose, 4 energy and its sound.
        if (!interaction && IsAnimalTool(inventory.SelectedItem) && !inventory.IsLocked)
        {
            FarmRanchView.SwingAnimalTool(this, inventory);
            return;
        }
        if (NpcConversation.TryOpen(pointer, motor.StandingPosition, motor.Facing, motor))
            return;
        // Grandpa's keepsake in hand: read its memory instead of placing or using it.
        if ((secondary || interaction) && GrandpaStory.TryRead(inventory.SelectedItem, onlineGame))
            return;
        // Object.performUseAction: a secret note in hand is read.
        if ((secondary || interaction) && !inventory.IsLocked && SecretNotes.TryRead(inventory, onlineGame))
            return;
        // A sapling in hand is planted; the action button on a fruit tree shakes it.
        if (FruitTreeView.TryUse(pointer, interaction || secondary, motor.StandingPosition, motor.Facing, inventory))
        {
            motor.SetMovement(Vector2.zero);
            return;
        }
        // The action button on a wild tree shakes it (Tree.performUseAction).
        if ((interaction || secondary) && FarmTree.TryUseAction(pointer, motor.StandingPosition, motor.Facing))
            return;
        farmingInteractor?.SetPointerTarget(pointer);
        if (pointer.HasValue)
            motor.FaceTowards(pointer.Value - (Vector2)motor.StandingPosition);
        ItemData harvestItem = farmingInteractor == null ? null : farmingInteractor.HarvestItemAt(motor.Facing);
        if (harvestItem != null && farmingInteractor.RequestHarvest(motor.Facing, false, success =>
        {
            farmActionPending = false;
            var online = GetComponent<OnlineGameState>();
            if (success) StartCoroutine(ShowHarvest(harvestItem, online != null && online.LastHarvestDoubled));
        }))
        {
            farmActionPending = true;
            farmingInteractor.SetPointerTarget(null);
            return;
        }
        // Right-click places the held object (or chest) once nothing on the tile answered.
        if (interaction && PlacedObjectsView.TryPlaceHeld(pointer, motor.StandingPosition, motor.Facing, inventory))
        {
            farmingInteractor?.SetPointerTarget(null);
            return;
        }
        var item = inventory.SelectedItem;
        if (item != null && item.amount > 0 && item.kind == PlayerItemKind.Seeds)
        {
            TryPlantSelectedSeed();
            farmingInteractor?.SetPointerTarget(null);
            return;
        }
        // Object.performUseAction: a Warp or Rain Totem in hand (WizardMagic.cs).
        if ((secondary || !pointer.HasValue) && !inventory.IsLocked && WizardMagic.TryUseTotem(motor, inventory))
        {
            farmingInteractor?.SetPointerTarget(null);
            return;
        }
        if (item != null && item.amount > 0 && item.itemData != null &&
            (item.itemData.IsEdible || item.itemData.itemId == StardropId) && (secondary || !pointer.HasValue))
        {
            if (!inventory.IsLocked) StartCoroutine(ConsumeFood(item.itemData, inventory.SelectedIndex));
            farmingInteractor?.SetPointerTarget(null);
            return;
        }
        // The action button with a weapon in hand, nothing else to do here: its special move.
        if (interaction && TryWeaponSpecial(item)) return;
        if (item == null || item.amount <= 0 || !item.hasUseAnimation)
        {
            farmingInteractor?.SetPointerTarget(null);
            return;
        }
        // Tool.beginUsing for the can: at water it refills (no charge, no energy); empty elsewhere it
        // does not swing: WateringCan.DoFunction shows the "empty" emote (4) and message, once a press.
        bool refilling = item.kind == PlayerItemKind.WateringCan && farmingInteractor != null &&
            farmingInteractor.IsRefillTarget(motor.Facing);
        if (item.kind == PlayerItemKind.WateringCan && farmingInteractor != null &&
            !farmingInteractor.CanUseWateringCan(motor.Facing))
        {
            NpcEmote.Play(transform, 4, 2.5f + motor.StandingPosition.y - transform.position.y);
            HudToast.Show("Bình tưới đã hết nước.");
            farmingInteractor.SetPointerTarget(null);
            return;
        }
        IItemUseBehavior behavior = ItemUseCatalog.Resolve(item);
        if (behavior != null)
        {
            if (item.kind != PlayerItemKind.Sword) EnergyBarHud.ToolRaised(characterStats);
            Vector2 facingBeforeUse = motor.Facing;
            if (item.kind == PlayerItemKind.FishingRod)
            {
                if (fishingController != null)
                    fishingController.StartCharging(pointer, facingBeforeUse);
            }
            else
            {
                if (item.kind == PlayerItemKind.WateringCan)
                    farmingInteractor?.SyncWateringCan(item.itemData as ToolData);
                if (!refilling && TryStartCharge(behavior, item)) return;
                float cost = refilling ? 0f : item.itemData is ToolData tool
                    ? NetworkCharacterStats.ToolStaminaCost(tool.staminaCost, ToolSkillLevel(item.kind))
                    : item.kind == PlayerItemKind.Sword ? 0f : 2f;
                if (characterStats != null && !characterStats.TrySpendStamina(cost))
                {
                    NpcConversation.ShowNotice("Bạn quá mệt để dùng công cụ này.");
                    farmingInteractor?.SetPointerTarget(null);
                    return;
                }
                StartCoroutine(UseItem(behavior, item));
            }
        }
        else farmingInteractor?.SetPointerTarget(null);
    }

    private int chargePower;
    private float chargeProgress;

    // Only the Hoe and Watering Can charge: one level per 600 ms of holding (scaled by
    // AnimationSpeedModifier), up to the upgrade level.
    private bool TryStartCharge(IItemUseBehavior behavior, InventorySlot item)
    {
        if (item.kind is not (PlayerItemKind.Hoe or PlayerItemKind.WateringCan) ||
            item.itemData is not ToolData tool || tool.upgradeLevel < 1 || farmingInteractor == null ||
            inputSourceBehaviour == null || !inputSourceBehaviour.IsUseHeld) return false;
        StartCoroutine(ChargeAndUse(behavior, item, tool));
        return true;
    }

    private IEnumerator ChargeAndUse(IItemUseBehavior behavior, InventorySlot item, ToolData tool)
    {
        isUsingItem = true;
        inventory.IsLocked = true;
        motor.IsMovementEnabled = false;
        motor.SetMovement(Vector2.zero);
        chargePower = 0;
        chargeProgress = 0f;
        // The farmer holds the swing's first frame until the first level.
        if (playerAnimation != null)
        {
            playerAnimation.ToolPower = 0;
            playerAnimation.HoldUseStart(behavior.UseAnimation);
        }
        float perLevel = ToolArea.HoldPerPowerLevelSeconds * Mathf.Max(0.1f, tool.animationSpeedModifier);
        while (inputSourceBehaviour != null && inputSourceBehaviour.IsUseHeld)
        {
            // Game1.UpdateControlInput: the charge only builds while Stamina >= 1.
            bool canCharge = chargePower < tool.upgradeLevel &&
                (characterStats == null || characterStats.ExactStamina >= 1f);
            if (canCharge)
            {
                chargeProgress += Time.deltaTime / perLevel;
                if (chargeProgress >= 1f)
                {
                    chargeProgress = 0f;
                    chargePower++;
                    playerAnimation?.RaiseToolPower(chargePower, item.kind == PlayerItemKind.WateringCan);
                    ToolPowerIncrease(chargePower, item.kind == PlayerItemKind.WateringCan);
                    ToolTileMarkers.ShowCharge(farmingInteractor.ChargedTiles(motor.Facing, chargePower));
                }
            }
            else chargeProgress = 0f;
            yield return null;
        }
        ToolTileMarkers.ShowCharge(null);
        int power = chargePower;
        motor.IsMovementEnabled = true;
        inventory.IsLocked = false;
        isUsingItem = false;

        // Hoe.DoFunction takes 2 * power with the power Farmer.useTool passes (always 1), before it
        // reads toolPower for the area: a charged hoe costs no more. WateringCan.DoFunction takes
        // 2 * (toolPower + 1).
        int costPower = item.kind == PlayerItemKind.WateringCan ? power : 0;
        if (characterStats != null && !characterStats.TrySpendStamina(
                NetworkCharacterStats.ToolStaminaCost(ToolArea.StaminaCost(costPower), ToolSkillLevel(item.kind))))
        {
            if (playerAnimation != null)
            {
                playerAnimation.ToolPower = 0;
                playerAnimation.StopAction();
            }
            NpcConversation.ShowNotice("Bạn quá mệt để dùng công cụ này.");
            farmingInteractor?.SetPointerTarget(null);
            yield break;
        }
        farmingInteractor.ChargePower = power;
        StartCoroutine(UseItem(behavior, item));
    }

    // Farmer.toolPowerIncrease colours: Orange, LightSteelBlue, Gold, Violet, BlueViolet.
    private static readonly Color[] ChargeFlashColors =
    {
        new Color32(255, 165, 0, 255), new Color32(176, 196, 222, 255), new Color32(255, 215, 0, 255),
        new Color32(238, 130, 238, 255), new Color32(138, 43, 226, 255)
    };

    /// <summary>
    /// Farmer.toolPowerIncrease: a flash of the level's colour over the tool (animations row 21,
    /// 64x128, eight frames at 70 ms), a burst of sparkles beside it ((192,1152), four frames at
    /// 50 ms, mirrored facing right), and "toolCharge" pitched by
    /// Random(dayOfMonth + x * 1000 + y).Next(12, 16) * 100 + power * 100 (position in pixels).
    /// The original draws no charge gauge.
    /// </summary>
    private void ToolPowerIncrease(int power, bool wateringCan)
    {
        int direction = ToolArea.FacingDirection(motor.Facing);
        // Offsets from Farmer.Position (the top-left of the feet tile), in pixels, y down.
        int x = direction == 1 ? 40 : direction == 3 ? -40 : direction == 2 ? 32 : 0;
        int y = 192;
        if (wateringCan)
        {
            x = direction == 3 ? 48 : direction == 1 ? -48 : 0;
            y = 128;
        }
        Vector3 feet = motor.StandingPosition;
        // Farmer.Position is 32 px left of and 32 px above the standing point.
        Vector3 Pixels(float px, float py) => feet + new Vector3((px - 32f) / 64f, -(py - 32f) / 64f, 0f);
        Color color = ChargeFlashColors[Mathf.Clamp(power - 1, 0, ChargeFlashColors.Length - 1)];
        SheetAnimationEffect.Play(Pixels(-x + 32f, -y + 64f), new RectInt(0, 21 * 64, 64, 128), 8, 0.07f, color,
            sortY: feet.y - 0.01f);
        SheetAnimationEffect.Play(Pixels((direction == 1 ? 0f : 64f) + 32f, -128f + 32f), new RectInt(192, 1152, 64, 64), 4,
            0.05f, Color.white, flip: direction == 1, sortY: feet.y - 0.01f);
        int dayOfMonth = (Mathf.Max(1, FarmDayClock.Instance?.Day ?? 1) - 1) % 28 + 1;
        Vector3 position = Pixels(0f, 0f);
        int pixelX = (int)(position.x * 64f), pixelY = (int)(-position.y * 64f);
        int pitch = new System.Random(dayOfMonth + pixelX * 1000 + pixelY).Next(12, 16) * 100 + power * 100;
        GameAudio.PlayPitched("toolCharge", pitch);
    }

    /// <summary>The skill whose level lowers a tool's energy cost (Hoe/WateringCan: Farming, Axe: Foraging, Pickaxe: Mining).</summary>
    private int ToolSkillLevel(PlayerItemKind kind)
    {
        int[] levels = onlineGame != null ? onlineGame.Snapshot?.skillLevels : null;
        int skill = kind switch
        {
            PlayerItemKind.Hoe or PlayerItemKind.WateringCan or PlayerItemKind.Shears or PlayerItemKind.MilkPail => 0,
            PlayerItemKind.Axe => 2,
            PlayerItemKind.Pickaxe => 3,
            _ => -1
        };
        if (skill < 0 || levels == null || skill >= levels.Length) return 0;
        int buff = skill switch
        {
            0 => characterStats?.FarmingBonus ?? 0,
            2 => characterStats?.ForagingBonus ?? 0,
            _ => characterStats?.MiningBonus ?? 0
        };
        return levels[skill] + buff;
    }

    /// <summary>Farmer.holdUpItemThenMessage: held up for 2.5 s, its sound after 0.75, and half a second later the words.</summary>
    internal void PresentReward(Sprite icon, string message, string cue = "getNewSpecialItem", string followUp = null) =>
        StartCoroutine(ShowReward(icon, message, cue, followUp));

    /// <summary>Nothing else holds the farmer: no tool, trip, scene, box or menu.</summary>
    private IEnumerator WaitUntilFree()
    {
        while (isUsingItem || farmActionPending || isFishing || endingDay ||
            LocationManager.Instance?.IsWarping == true || cutscenes?.Service.IsBusy == true ||
            dailyEvents?.IsBusy == true || onlineGame?.IsChestInteractionOpen == true ||
            GameUi.IsMenuOrInventoryOpen || inventory.IsOpen)
            yield return null;
    }

    private IEnumerator ShowReward(Sprite icon, string message, string cue, string followUp)
    {
        yield return WaitUntilFree();
        isUsingItem = true;
        motor.IsMovementEnabled = false;
        GetComponent<PlayerAppearance>()?.ShowRewardPose(icon);
        yield return new WaitForSeconds(0.75f);
        GameAudio.Play(cue);
        yield return new WaitForSeconds(2.25f);
        playerAnimation?.StopAction();
        motor.IsMovementEnabled = true;
        NpcConversation.ShowNotice(message);
        while (NpcConversation.IsOpen) yield return null;

        if (!string.IsNullOrEmpty(followUp))
        {
            NpcConversation.ShowNotice(followUp);
            while (NpcConversation.IsOpen) yield return null;
        }
        isUsingItem = false;
    }

    private static IEnumerator PlayAfter(string cue, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        GameAudio.Play(cue);
    }

    private IEnumerator ShowHarvest(ItemData harvested, bool doubled = false)
    {
        // Crop.harvest: the luck roll that doubles the crop plays "dwoop" alone; otherwise "harvest"
        // and DelayedAction.playSoundAfterDelay("coin", 260).
        if (doubled) GameAudio.Play("dwoop");
        else
        {
            GameAudio.Play("harvest");
            StartCoroutine(PlayAfter("coin", 0.26f));
        }
        yield return TakeUp(harvested);
    }

    /// <summary>
    /// GameLocation.checkAction on something lying there: "pickUpItem", "coin" 300 ms later, and
    /// animateOnce(279 + FacingDirection), the farmer bends and lifts it (Farmer.showItemIntake).
    /// </summary>
    internal void PlayPickUp(ItemData item)
    {
        GameAudio.Play("pickUpItem");
        StartCoroutine(PlayAfter("coin", 0.3f));
        if (!isUsingItem && !motor.Mounted) StartCoroutine(TakeUp(item));
    }

    private IEnumerator TakeUp(ItemData item)
    {
        BeginItemAction();
        playerAnimation?.Play(FarmerAnimationAction.Harvest, broadcast: false);
        playerAnimation?.Broadcast(FarmerAnimationAction.Harvest, item == null ? null : item.itemId);
        FarmerItemIntake.Play(motor, item == null ? null : item.GetIcon(), item != null && inventory.SelectedItem?.itemData?.itemId == item.itemId);
        yield return new WaitForSeconds(FarmerFrames.Seconds(FarmerFrames.Of(FarmerAnimationAction.Harvest, HorseRider.Direction(motor.Facing))));
        EndItemAction();
    }

    // Farmer.eatObject: the Stardrop is eaten like food but raises maximum energy for good.
    private const string StardropId = "object_434";

    /// <summary>InventoryPage: a Stardrop clicked in the bag is eaten at once, without the question.</summary>
    internal void EatFromBag(int slot, ItemData food)
    {
        if (!inventory.IsLocked && !isUsingItem) StartCoroutine(ConsumeFood(food, slot, false));
    }

    private IEnumerator ConsumeFood(ItemData food, int slot, bool ask = true)
    {
        isUsingItem = true;
        inventory.IsLocked = true;
        motor.IsMovementEnabled = false;
        motor.SetMovement(Vector2.zero);

        // Farmer.eatObject asks first ("Eat X?" / "Drink X?"); closing the box counts as no.
        bool? accepted = ask ? null : true;
        string verb = food.IsDrink ? "Uống" : "Ăn";
        // Animation 304: facing down, frame 84, while the question is open.
        if (ask)
        {
            motor.FaceTowards(Vector2.down);
            playerAnimation?.LoopFrames(new FarmerFrame(84));
        }
        if (ask) NpcConversation.ShowChoices(verb + " " + food.displayName + "?", new (string, System.Action)[]
        {
            ("Có", () => accepted = true),
            ("Không", () => accepted = false)
        });
        while (NpcConversation.IsOpen && accepted == null) yield return null;
        playerAnimation?.StopFrames();
        // The click that answered must not also count as using the item again.
        InputController.SuppressWorldUseAfterModal();
        if (accepted != true)
        {
            motor.IsMovementEnabled = true;
            inventory.IsLocked = false;
            isUsingItem = false;
            yield break;
        }

        // Kept before the server's answer: eating the last one empties the slot.
        Sprite icon = food.GetIcon();
        bool consumed = false;
        string error = null;
        if (onlineGame != null)
        {
            bool finished = false;
            onlineGame.ConsumeFood(slot, food.itemId, result =>
            {
                error = result;
                consumed = string.IsNullOrEmpty(result);
                inventory.IsLocked = true;
                finished = true;
            });
            while (!finished) yield return null;
        }
        else error = "Đăng nhập để sử dụng thực phẩm.";

        if (consumed && food.itemId == StardropId) yield return EatStardrop(icon);
        else if (consumed)
        {
            // Sent as one action so other farmers replay the same show-then-eat sequence.
            playerAnimation?.Broadcast(food.IsDrink ? FarmerAnimationAction.Drink : FarmerAnimationAction.Eat, food.itemId);
            yield return FarmerEatingSequence.Play(playerAnimation, GetComponent<PlayerAppearance>(), motor, icon, food.IsDrink, food.itemId);
            characterStats?.ApplyFood(food);
            if (food.Edibility < 0) yield return BeSick();
        }
        else if (!consumed && !string.IsNullOrEmpty(error)) NpcConversation.ShowNotice(error);

        motor.IsMovementEnabled = true;
        inventory.IsLocked = false;
        isUsingItem = false;
    }

    /// <summary>Farmer.performSickAnimation: frames 104 and 105 four times over and the angry emote.</summary>
    private IEnumerator BeSick()
    {
        NpcEmote.Play(transform, 12, characterStats != null ? characterStats.EmoteHeight() : 1.75f);
        yield return new WaitForSeconds(playerAnimation == null ? 0f : playerAnimation.Play(FarmerAnimationAction.Sick));
        playerAnimation?.StopAction();
    }

    /// <summary>A Stardrop given by a chest or a shop is eaten at once (Farmer.showHoldingItem, Object.actionWhenPurchased).</summary>
    internal void PresentStardrop(Sprite icon) => StartCoroutine(TakeStardrop(icon));

    private IEnumerator TakeStardrop(Sprite icon)
    {
        yield return WaitUntilFree();
        BeginItemAction();
        yield return EatStardrop(icon);
        EndItemAction();
    }

    // The server's count has already raised the maximum and refilled the energy bar.
    private IEnumerator EatStardrop(Sprite icon)
    {
        GameAudio.PlayMusic("none");
        playerAnimation?.Broadcast(FarmerAnimationAction.Eat, StardropId);
        yield return FarmerEatingSequence.Play(playerAnimation, GetComponent<PlayerAppearance>(), motor, icon, false, StardropId);
        // Game1.cs.3094 and 3095, 3097 for a favorite thing with "Valley" in it, then 3101.
        string favorite = StartupSession.Farmer?.favoriteThing ?? "";
        string taste = favorite.Contains("Valley") ? "Bạn cảm thấy một sự gắn kết bền chặt với chính thung lũng này."
            : (Random.value < 0.5f ? "Tâm trí bạn tràn ngập những ý nghĩ về " : "Thật lạ, nhưng hương vị này làm bạn nhớ đến ") + favorite + ".";
        yield return FarmerEatingSequence.Stardrop(playerAnimation, GetComponent<PlayerAppearance>(), motor, characterStats,
            () => NpcConversation.ShowNotice("Bạn đã ăn một Stardrop! " + taste + " Năng lượng tối đa của bạn đã tăng thêm " +
                NetworkCharacterStats.EnergyPerStardrop + "."));
    }

    /// <summary>MilkPail and Shears: the pose of 283 or 287 to its end, then the energy and <paramref name="done"/>.</summary>
    internal bool UseAnimalTool(bool pail, System.Action done)
    {
        if (isUsingItem) return false;
        StartCoroutine(AnimalToolPose(pail, done));
        return true;
    }

    private IEnumerator AnimalToolPose(bool pail, System.Action done)
    {
        BeginItemAction();
        float length = playerAnimation == null ? 0f : playerAnimation.Play(pail ? FarmerAnimationAction.Milk : FarmerAnimationAction.Shear);
        float snip = playerAnimation == null ? 0f : playerAnimation.FrameStart(1);
        yield return new WaitForSeconds(snip);
        if (!pail) GameAudio.Play("scissors");
        yield return new WaitForSeconds(length - snip);
        // DoFunction: who.Stamina -= 4 on every use (no skill discount).
        characterStats?.TrySpendStamina(4f);
        if (!pail) GameAudio.Play("scissors");
        EndItemAction();
        done?.Invoke();
    }

    private IEnumerator UseItem(IItemUseBehavior behavior, InventorySlot item)
    {
        BeginItemAction();
        if (item.kind == PlayerItemKind.Sword) yield return SwingWeapon(behavior, item);
        else
        {
            float duration = playerAnimation == null ? 0f : playerAnimation.Play(behavior.UseAnimation);
            // Farmer.useTool: as the third frame of a swing begins, once the can's tilt (its third) is over,
            // and when the pan has been shaken to the end.
            float impact = playerAnimation == null ? 0f : item.kind switch
            {
                PlayerItemKind.Hoe or PlayerItemKind.Axe or PlayerItemKind.Pickaxe => playerAnimation.FrameStart(2),
                PlayerItemKind.WateringCan => playerAnimation.FrameStart(3),
                _ => duration
            };
            yield return new WaitForSeconds(impact);
            // Off the farm the hoe digs up artifact spots and the ground (the farm's tilling is left to the behavior).
            // In the mines it turns up buried items in the Diggable dirt, or hits a barrel.
            if (item.kind == PlayerItemKind.Hoe)
            {
                ArtifactSpotView.TryHoe(farmingInteractor, motor.Facing, farmingInteractor == null ? 0 : farmingInteractor.ChargePower);
                MineManager.TryHoe(transform, motor.StandingPosition, motor.Facing, item, inventory, farmingInteractor);
            }
            behavior.Apply(new ItemUseContext(transform, motor.Facing, item, inventory, farmingInteractor));
            yield return new WaitForSeconds(duration - impact);
        }
        EndItemAction();
    }

    /// <summary>Farmer.UsingTool: the farmer stands still and the bag is locked until the action ends.</summary>
    private void BeginItemAction()
    {
        isUsingItem = true;
        inventory.IsLocked = true;
        motor.IsMovementEnabled = false;
        motor.SetMovement(Vector2.zero);
    }

    private void EndItemAction()
    {
        motor.IsMovementEnabled = true;
        farmingInteractor?.SetPointerTarget(null);
        inventory.IsLocked = false;
        if (playerAnimation != null) playerAnimation.ToolPower = 0;
        isUsingItem = false;
    }

    private IEnumerator PlayDelayedAudio(string cue, float delay)
    {
        yield return new WaitForSeconds(delay);
        GameAudio.Play(cue);
    }

    private static bool IsAnimalTool(InventorySlot slot) =>
        slot?.itemData?.itemId is "tool_MilkPail" or "tool_Shears";
}
