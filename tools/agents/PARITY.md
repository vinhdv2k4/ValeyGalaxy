# Parity audit against the original (Stardew Valley 1.5)

Started 2026-12-14. One module per round, one agent at a time. This file is the memory of the work:
an interrupted round restarts from the first row that is not DONE.

Original source: `Assets/Scripts/GalaxyPlay/` (decompiled, `#if false`, reference only).
Our code: client `Assets/Scripts/Runtime/`, server `Backend/GameBackend/`, tests `Backend/GameBackend.Tests/`.

## What "parity" means here

The original is a MonoGame program (SpriteBatch, 60 ticks/s, pixel coordinates x4, all logic in one
process). Ours is Unity plus an authoritative server, so the code cannot look the same. What must
match is the BEHAVIOUR:

- formulas and constants (prices, chances, growth days, damage, XP, energy cost, speeds);
- every branch and condition (season, weather, level, profession, location, item, quality);
- order of effects (what happens first, what is consumed, what is refunded);
- data values (Data/*.json against the decompiled data use);
- visuals: sheet rects, frame indices and order, frame ms, flips, offsets, layer order, colours;
- sounds triggered (cue names) and when;
- player-facing text (in Vietnamese, same meaning).

Ticks convert as 1 tick = 1/60 s. Pixel values in the original are at 4x scale (64 px = 1 tile).

## Round procedure (for the agent)

1. Set the module's Status to IN PROGRESS (date). Read the original files listed, method by method.
2. Find our implementation (grep both client and server). Record the files in the row.
3. Build a comparison table in the module section below:
   `original (file:line, value/branch) | ours (file:line, value/branch) | verdict`
   where verdict is MATCH / FIXED / LEFT (reason) / MISSING-DATA / VISUAL-CHECK.
   Cover every public behaviour of the original methods. Don't sample.
4. Fix every mismatch that can be fixed. Keep edits minimal. Add backend tests for logic.
   Keep CRLF (no `sed -i`). Never edit `Assets/Scripts/GalaxyPlay`.
5. Build `bash tools/agents/check_client.sh parity` and run the full
   `bash tools/agents/test_backend.sh parity`. Both must pass.
6. Set Status to DONE (date), with counts: matched / fixed / left / visual checks.
7. Report in Vietnamese to the lead. No commit, no backend restart (the lead does both).

## Modules (priority order)

**Order changed on 2026-12-21 (the user wants the UI done first): after 19 do 24, 25, 26, then 20 to 23 and 27 to 30.**

| # | Module | Original files | Our files (filled by the agent) | Status |
|---|---|---|---|---|
| 1 | Crops: growth, regrowth, seasons, giant crops, harvest quality, fertilizer, watering | Crop.cs, TerrainFeatures/HoeDirt.cs, Objects/Object.cs (seeds, fertilizer) | server: CropRules.cs (new), GameStateEndpoints.Farming.cs, FarmLand.cs, GameStateEndpoints.cs (overnight), SeasonWither.cs, GiantCropsCrows.cs, MillJunimo.cs, Items/ObjectItemIds.cs; data: Assets/Resources/DailyEvents/Calendar.json (crops), DailyEventCalendar.cs; client: DailyEventAssets.cs, CropDefinition.cs, CropPlot.cs, PlayerFarmingInteractor.cs, NetworkPlayerController.ItemUse.cs, PlacedObjectsView.cs, CharacterMotor.cs, OnlineGameSnapshot.cs, OnlineGameState.Farm.cs; admin: AdminFarm.cs (forced night event); tests: CropParityTests.cs, FarmDebrisTests.cs | DONE (2026-12-14): 11 matched / 31 fixed / 9 left / 9 visual |
| 2 | Farming tools: hoe, watering can, axe, pickaxe, scythe, charge levels, energy cost, upgrade areas | Tools/Hoe.cs, WateringCan.cs, Axe.cs, Pickaxe.cs, MeleeWeapon.cs (scythe), Tool.cs, Farmer.cs (stamina) | server: FarmLand.cs (soil, area, buried clay), NaturalResources.cs (hay), ForageEndpoints.cs (artifact spots), GameProgression.cs (DirtHoed), GameStateEndpoints.cs (session energy), GameStateEndpoints.Services.cs (Clint), FarmRanch.cs (silo); client: NetworkPlayerController.ItemUse.cs, NetworkPlayerController.Night.cs (gauge removed), GameAudio.cs (PlayPitched), SheetAnimationEffect.cs, FarmhouseKitchen.cs (sink), PlayerFarmingInteractor.cs, Inventory/ToolArea.cs, NetworkCharacterStats.cs, CharacterMotor.cs, PlayerAnimationController.cs, PlayerAppearance.cs, EnergyBarHud.cs, PlayerSessionKeeper.cs, WorldResources/FarmGrass.cs, FarmTree.cs, FarmResourceClump.cs, FarmRock.cs, MineRock.cs, FarmWeed.cs, ArtifactSpotView.cs, OnlineGameState.cs, OnlineGameState.Farm.cs, StartupApiClient.cs, NPC/NpcShop.Blacksmith.cs; tests: ToolParityTests.cs, ArtifactSpotTests.cs | DONE (2026-12-14): 20 matched / 30 fixed / 11 left / 8 visual |
| 3 | Trees, fruit trees, stumps, rocks, weeds, debris, resource drops | TerrainFeatures/Tree.cs, FruitTree.cs, ResourceClump.cs, Objects/Object.cs (stone/weeds), Debris.cs, Game1.createRadialDebris | server: NaturalResources.cs (ClearingExperience, permanent map stones/twigs/clumps), FarmDebris.cs (tree growth block, seed spreading, ClearFarmDebris stage), FarmDebrisDaily.cs (grass blades), FruitTrees.cs (chips, stage-3 wood, debris blocks growth), GameStateEndpoints.Farming.cs (collect: no XP off the mines, seeds/geodes), CritterShakes.cs (squirrel and farmer shake, /api/game/trees/shake), NaturalResources.cs BreakStoneForCoal, FruitTrees.cs FruitTreeWarning, GameProgression.cs, GameStateEndpoints.cs; client: WorldResources/FarmTree.cs (use action, shake, Leaf physics, fall leaves), FarmRock.cs, FarmTwig.cs, FarmWeed.cs, FarmGrass.cs, FarmResourceClump.cs (break sprites), WorldResource.cs, FarmResourceSpawner.cs/.Vegetation.cs/.Debris.cs, NetworkCharacterStats.cs (Foraging/Mining level), PlacedObjectsView.cs (tapper), NetworkPlayerController.ItemUse.cs, FruitTrees/FruitTreeView.cs + FruitTreeActor.cs, Inventory/UI/HudToast.cs (ShowError), SheetAnimationEffect.cs (PlayFading), Critters/CritterWorld.cs + OnlineGameState/StartupApiClient.Critters.cs, OnlineGameSnapshot.cs; tests: TreeParityTests.cs, FarmDebrisTests.cs, FruitTreeTests.cs | DONE (2026-12-15): 21 matched / 43 fixed / 9 left / 10 visual |
| 4 | Farm animals: buying, mood, happiness, friendship, produce, quality, aging, coop/barn, auto-feed, petting | FarmAnimals/FarmAnimal.cs, Buildings/Coop.cs, Barn.cs, AnimalHouse location | server: FarmAnimals.cs (pet/harvest XP, graze on FarmDebris grass, dig needs produce, truffle as forage, night update: festival, maturity, drain*2, partial lay roll, luck, overwrite, mood, daysOwned, sell/breed/birth/rename/rehome routes, AnimalBirthNight), FarmRanch.cs (RanchAnimal fields, RanchBirth, sellPrice, blue chicken), CoopBarnEquipment.cs (sheep 2 days), Secrets.cs (RandomFarmEvent result), GameStateEndpoints.cs (night hook, PendingBirth), GameProgression.cs; RanchShop.json (sellPrice); client: FarmRanchView.cs (tools incl. swing at nothing, tool vs action button, sleep, emotes, query/sell/breed/rename/move), FarmAnimalActor.cs (sleep, sounds, dig), AnimalDoorView.cs, AnimalBirthPrompt.cs (new), AnimalHomePicker.cs (new), GameUi.cs, NetworkPlayerController.ItemUse.cs, NPC/NpcShop.Carpenter.cs (drawing helpers internal), FarmRanchAssets.cs, OnlineGameState.Ranch.cs, StartupApiClient.cs, OnlineGameSnapshot.cs, NPC/NpcShop.Animals.cs; tests: AnimalParityTests.cs | DONE (2026-12-15): 26 matched / 48 fixed / 6 left / 7 visual (2 missing data) |
| 5 | Pets and horse | Characters/Pet.cs, Cat.cs, Dog.cs, Horse.cs | server: StableHorse.cs (worn hat drops on the ground), MilestoneEndpoints.cs (pet event day-20 fallback, adopt = created kind + PetBreed, petting on Farm/FarmHouse, bowl within reach, MilestoneStatus.PetBreed); data: Assets/Resources/Cutscenes/Milestones.json (pet event or-condition, yes/no question); client: Cutscenes/PetActor.cs (behaviours, sleep, emotes, leap, bed, sounds), Cutscenes/MilestoneWorldView.cs (breed, start tile, bed), Cutscenes/MilestoneSprites.cs + MilestoneSprites.asset (cat/dog breed sheets), Cutscenes/UnityCutsceneStage.cs (pet kind), DailyEvents/EventQaPreview.cs, Locations/GameLocation.cs (BackSurfaceAt, TerrainSoundAt), HorseRider.cs (dismount search, doors, hooves), HorseArt.cs (hoof timing), Inventory/UI/GameMenuPagesUI.cs (pet breed icon, horse, no hearts), OnlineGameSnapshot.cs; tests: PetHorseParityTests.cs, MilestoneTests.cs, StableHorseTests.cs | DONE (2026-12-15): 35 matched / 28 fixed / 7 left / 6 visual (2 missing data) |
| 6 | Fishing: rod, bait, tackle, cast, bite timing, fish choice, treasure, minigame | Tools/FishingRod.cs, Menus/BobberBar.cs, Locations/GameLocation.getFish, Data/Fish use | server: Fishing/GameStateEndpoints.Fishing.cs (cast refused on the winter Railroad, gear used after getFish, size/quality roll, quality on the attempt id, double catch, catch with size/perfect/chest, XP formula, legendary world announcement, FishCatch result, lost book to the library, CaughtDouble chest), Fishing/FishingRodGear.cs (856/877 tackle, junk spares the tackle, RollSizeAndQuality, QualityAfterCatch, CatchExperience), Fishing/FishChooser.cs (Railroad spa painting, LegendaryName), Fishing/FishLocations.cs (sizes), Fishing/FishingTreasureRules.cs (Wild Bait from a double), FishPonds.cs (pond fish pulled at once), GameProgression.cs (RecordFish amount/size, FishSizes), GameStateEndpoints.cs (FishCatch); FishExperience.cs removed; client: Fishing/BobberBarMinigame.cs (60 Hz port), FishingController.cs (cast, recast hold, bite time, bobs, nibble, HIT, reel loops, catch report), FishingHud.cs (bar layout, "!", HIT, sparkle, tutorial), Treasure/FishingTreasureChest.cs + FishingTreasureHud.cs, Gear/FishingRodGear.cs (BiteSeconds, 856/877), StartupApiClient.cs, OnlineGameState.Inventory.cs, OnlineGameSnapshot.cs; tests: FishingParityTests.cs, FishPondTests.cs | DONE (2026-12-15): 35 matched / 51 fixed / 10 left / 11 visual (1 missing data) |
| 7 | Mines: floor generation, stones/ores/gems, ladders, monsters per floor, treasure chests, elevator | Locations/MineShaft.cs | server: MineProgress.cs (/mine/stone Mining XP per stone, MineStoneExperience, knockout keeps tools/slingshots), MineObjects.cs (/mine/barrel, /mine/dig, /mine/forage, /mine/platforms), GameProgression.cs (MinePlatformBarrels), ForageEndpoints.cs (shared forage quality), GameStateEndpoints.Farming.cs (no XP for mine pickups), MineTreasureRewards.json (original chest floors only); client: WorldResources/MineRock.cs (breakStone/checkStoneForItems drops, professions), MineResourceSpawner.cs (patches and their monsters, area weeds, stones left, gem rule, barrels, floor items, mushroom floors, boulders), MineBarrel.cs, MineFloorItem.cs, FarmResourceClump.cs (752-758), FarmWeed.cs (mine weeds/crystals), Locations/MineManager.cs (ladder chance, kill ladders, plaque colour/skull, leave question, hoeing), NetworkPlayerController.ItemUse.cs, MineMonsterSpawner.cs (infested floors, monster choice, fliers/fog), MineMonsterInstance.cs, MineElevatorUI.cs, MineEntranceBlock.cs (miner), WorldLightingController.cs (chooseLevelType), GameAudio.cs (mine songs), StartupApiClient.cs, OnlineGameState.Progress.cs; tests: MineParityTests.cs | DONE (2026-12-15): 28 matched / 45 fixed / 8 left / 13 visual |
| 8 | Monsters: stats, movement, attacks, drops, XP, hit/death | Monsters/*.cs | server: MineProgress.cs (/mine/stone Trampled), MonsterKills.cs (new: /mine/kill validation, Held cake, claims by request, MonsterRules drops/XP/extras/slime colours), Quests/GameStateEndpoints.Quests.cs (MonsterKillRequest), MineObjects.cs (special rings object_), GameProgression.cs (MonstersKilled), GameStateEndpoints.cs (snapshot), GameBackend.csproj + .dockerignore (Monsters.json); client: Locations/MineMonsterInstance.cs (60 Hz movement/AI per kind, knockback, invincibility, sounds, poofs, chunks, kill report), Locations/MineMonsterSpawner.cs (invincibility per weapon), NetworkPlayerController.Weapons.cs (flurry), Combat/MonsterData.cs, Combat/MineMonsterProfile.cs, Combat/MonsterProjectile.cs (SquidFireball), Combat/MonsterRangedAttacks.cs, Combat/MonsterSlayerGoals.cs (new), Combat/SkullCavernMonsters.cs (SerpentFlight, Mummy shake), Locations/DuggyBurrow.cs (hole), WorldResources/MineRock.cs (Trample), WorldLightingController.cs (DarknessColor), OnlineGameState.Progress.cs + StartupApiClient.cs (trampled), SheetAnimationEffect.cs (RadialDebris.SpawnFromSheet), NPC/NpcConversation.cs (Guild board), OnlineGameSnapshot.cs, Quests/OnlineGameState.Quests.cs, Quests/StartupApiClient.Quests.cs, Resources/Monsters/Sheets/Haunted Skull.png; tests: MonsterParityTests.cs | DONE (2026-12-16): 7 matched / 58 fixed / 5 left / 14 visual |
| 9 | Combat: weapons, damage, crit, defense, knockback, rings, slingshot | Tools/MeleeWeapon.cs, Slingshot.cs, Farmer.takeDamage, Objects/Ring.cs | server: MonsterKills.cs (Hot Java Ring drops in /mine/kill RollDrops), Slingshot.cs (1.5 ammo: no Radioactive Ore); client: NetworkPlayerController.Weapons.cs (swing speed with buff speed, flurry invincibility/stun, club smash no invincibility), NetworkPlayerController.Night.cs (contact variance, parry via handleParried, slime before Yoba), NetworkPlayerController.Slingshot.cs (empty message on any release, shot sprite/speed/sound), Locations/MineMonsterSpawner.cs (skip invincible/hidden, isMonsterDamageApplicable walk, stun, crit and Galaxy Sword sparkles), Locations/MineMonsterInstance.cs (IsInvincible, IsGlider, StunMs, Parried, knockback 0 = velocity, thorns number, no contact damage while invincible, Hot Java offline only), Combat/CombatMath.cs (MeleeHit.GalaxySword/Projectile/Parry, Miss LightGray), Combat/SlingshotShot.cs (damageMonster path, grace 100 ms, 29 px box, spin, collision sounds), Combat/SlingshotPouch.cs (collision sound, pebble sprite), Inventory/Items/SlingshotData.cs (no 909), NetworkCharacterStats.cs (BlessedHit, thorns shown amount, Phoenix effect), SheetAnimationEffect.cs (Sparkle), Combat/PhoenixReviveEffect.cs (new); data: Resources/Data/Weapons.json, Content/Data/Weapons.json, Resources/Data/ItemNames.json (row 66 removed); tests: CombatParityTests.cs | DONE (2026-12-16): 22 matched / 24 fixed / 4 left / 8 visual (1 missing data) |
| 10 | Skills, XP, levels, professions | Farmer.cs (gainExperience, professions), Menus/LevelUpMenu.cs | server: GameProgression.cs (PlayerProgress.NewLevels, PendingLevel, AddExperience queue, AddMissedProfessionChoices, RecipeSkillLevel), GameStateEndpoints.cs (GainExperience queue, loader AddMissed, snapshot NewLevels), GameStateEndpoints.Inventory.cs (craft recipe level), Cooking.cs, Quests/GameStateEndpoints.Quests.cs (cooking recipe level), Professions.cs (category prices, /api/game/levelup, ChooseProfession clears pending), Secrets.cs (canRespec, respec re-queues screens), ForageEndpoints.cs and FarmCave.cs (Gatherer XP), AdminEndpoints.cs (Done flag); client: OnlineGameSnapshot.cs (newLevels helpers), StartupApiClient.Skills.cs (new), OnlineGameState.cs, OnlineGameState.Progress.cs, NetworkCharacterStats.cs (ApplySkillProgress, night HP), Inventory/UI/NightResultsMenu.cs (server queue, sounds, delay, recipe names), Inventory/UI/GameMenuPagesUI.cs (skills page, recipe level), Combat/CombatMath.cs (Fighter/Brute double), AdminPanel.cs, SecretsView.cs, WorldResources/WorldResource.cs, FarmTree.cs (effective foraging), ForageView.cs, ArtifactSpotView.cs (ShownTiles), TrackerArrowsHud.cs (new); tests: SkillParityTests.cs | DONE (2026-12-16): 11 matched / 17 fixed / 6 left / 4 visual (1 missing data) |
| 11 | NPC gifts, friendship, birthdays, decay, hearts | NPC.cs (receiveGift, tryToReceiveActiveObject), Farmer.resetFriendshipsForNewDay, Friendship.cs | server: NpcFriendshipRules.cs (new), GameStateEndpoints.Npc.cs (gift, bouquets, pendant, hit, night, AdjustFriendship), NpcGiftTastes.cs, GameProgression.cs (Dating, ProposalsRejected), GameStateEndpoints.cs, MilestoneEndpoints.cs (AdjustFriendship moved), CommunityRewards.cs, DailyEventEndpoints.cs, Quests/GameStateEndpoints.Quests.cs, AdminEndpoints.cs; data: Content/Data/NPCGiftTastes.json; client: NPC/NpcGifts.cs (new), OnlineGameState.Friendship.cs (new), StartupApiClient.Friendship.cs (new), NPC/NpcConversation.cs, NPC/NpcShop.Places.cs, StartupApiClient.cs (one line), OnlineGameSnapshot.cs, OnlineGameState.Progress.cs, Quests/OnlineGameState.Quests.cs, Inventory/UI/GameMenuPagesUI.cs, CalendarBillboard.cs, Combat/SlingshotShot.cs, WorldAnnouncementsView.cs; tests: FriendshipParityTests.cs (new), ReviewFixTests.cs, AdminSkillTests.cs, MilestoneTests.cs, CropParityTests.cs | DONE (2026-12-18): 7 matched / 32 fixed / 5 left / 4 visual (2 missing data) |
| 12 | NPC schedules and pathing | NPC.cs (schedule parsing), PathFindController.cs, SchedulePathDescription.cs | shared: NPC/NpcPathMaps.cs, NPC/NpcScheduleRules.cs, NPC/NpcWalker.cs (new, compiled by both sides); client: NPC/NpcSchedule.cs, NPC/NpcActor.cs (rewritten), NPC/NpcActor.Looks.cs, NPC/NpcWorkSheets.cs (new), NPC/NpcSprites.cs, NPC/NpcGifts.cs, NPC/NpcConversation.cs (one line), NPC/NpcWorldBootstrap.cs, NPC/NpcShop.Carpenter.cs (RobinBusy internal), FarmRanchView.cs; data: Resources/Data/NpcPathMaps.txt, Resources/NpcWorkSheets.asset (new), Resources/NpcCatalog.asset (Wizard entry), tools/make_npc_path_maps.py (new); server: Worlds/NpcWhereabouts.cs (new), Worlds/WorldSessionEndpoints.cs (LocationOf), GameStateEndpoints.Npc.cs, Quests/GameStateEndpoints.Quests.cs, GameBackend.csproj, .dockerignore; tests: ScheduleParityTests.cs (new), GameProgressTests.cs, DockerContextTests.cs | DONE (2026-12-18): 8 matched / 37 fixed / 6 left / 6 visual (3 missing data) |
| 13 | NPC dialogue selection | NPC.cs (dialogue keys), Dialogue.cs | shared: NPC/NpcDialogueRules.cs (new, compiled by both sides); client: NPC/NpcTalk.cs, NPC/NpcDialogueFiles.cs, OnlineGameState.Dialogue.cs, StartupApiClient.Dialogue.cs (new), NPC/NpcDialogue.cs (rewritten), NPC/NpcConversation.cs (small hunks), NPC/NpcActor.cs, NPC/NpcGifts.cs, NPC/NpcShop.Places.cs, Quests/QuestTurnIns.cs, DailyEvents/DailyEventPlayer.cs, Combat/SlingshotShot.cs, OnlineGameSnapshot.cs; data: Resources/NpcDialogueFiles.asset (new); server: GameStateEndpoints.Dialogue.cs (new), GameStateEndpoints.cs, GameProgression.cs, NpcFriendshipRules.cs, JojaRoute.cs, MilestoneEndpoints.cs, DailyEventEndpoints.cs, GameBackend.csproj, .dockerignore; tests: DialogueParityTests.cs (new) | DONE (2026-12-18): 5 matched / 42 fixed / 9 left / 2 visual (3 missing data) |
| 14 | Shops, prices, stock rules | Utility.cs (getShopStock etc.), Menus/ShopMenu.cs, Locations/SeedShop.cs etc. | client: NPC/NpcShop.Counter.cs, NPC/NpcShop.CounterView.cs, NPC/NpcShop.Keepers.cs, NPC/GilCounter.cs, StartupApiClient.Shops.cs, OnlineGameState.Shops.cs (new), NPC/NpcShop.cs, NPC/NpcShop.Blacksmith.cs, NPC/NpcShop.Festival.cs, NPC/NpcShop.Ranch.cs, NPC/NpcShop.Trading.cs, NPC/NpcDialogueFiles.cs, NPC/NpcConversation.cs (one line), Combat/MonsterSlayerGoals.cs, OnlineGameState.Economy.cs; data: Resources/NpcDialogueFiles.asset; server: Shops/ShopCounter.cs (new), Shops/TownShops.cs, Shops/NightMarketShops.cs, RobinStock.cs, MerchantCounters.cs, Professions.cs, GameProgression.cs, GameStateEndpoints.cs, GameStateEndpoints.Trading.cs, Fishing/FishingRodGear.cs, Festivals/StardewValleyFair.cs, GameBackend.csproj, .dockerignore; tests: ShopParityTests.cs (new), TownShopTests.cs | DONE (2026-12-19): 9 matched / 26 fixed / 11 left / 3 visual (1 missing data) |
| 15 | Shipping, sell prices, professions price multipliers | Objects/Object.cs (sellToStorePrice), Farm shipping, Game1 newDay shipping | client: Inventory/UI/NightMoneyDial.cs, Inventory/UI/NightShipments.cs (new), FarmShippingBin.cs (rewritten), Inventory/UI/NightResultsMenu.cs, Inventory/UI/GameMenuPagesUI.cs (ShippedItems), Inventory/OnlineItemCatalog.cs, OnlineGameState.Economy.cs, OnlineGameSnapshot.cs, NetworkPlayerController.ItemUse.cs (one argument); server: ShippingRules.cs (new), GameStateEndpoints.Trading.cs, GameStateEndpoints.cs, GameProgression.cs, Professions.cs, Items/IItemCatalog.cs, Items/JsonItemCatalog.cs, Items/GameObjectData.cs; tests: ShippingParityTests.cs (new), GameProgressionTests.cs, ProfessionTests.cs, SkillParityTests.cs, StardropTests.cs | DONE (2026-12-19): 11 matched / 26 fixed / 7 left / 3 visual (1 missing data) |
| 16 | Machines and artisan goods | Objects/Object.cs (performObjectDropInAction, minutesElapsed, DayUpdate), Cask.cs, WoodChipper.cs | shared: MachineRules.cs (new, compiled by both sides); client: MachineEffects.cs, PlacedObjectsView.MachineDrawing.cs (new), PlacedObjectsView.cs, PlacedObjectsView.MachinesA.cs (rewritten), CaskView.cs, CoopEquipmentView.cs, BombBlast.cs (one word), PlayerFarmingInteractor.cs, SheetAnimationEffect.cs, FruitTrees/FruitTreeView.cs, Inventory/ArtisanData.cs; data: Resources/Data/Artisan.json; server: Machines.cs (new), PlacedObjects.cs, MachinesA.cs, CoopBarnEquipment.cs, HouseCellar.cs, FruitTrees.cs, FarmCave.cs, FarmLand.cs, Secrets.cs, NpcGiftTastes.cs, GameProgression.cs, GameStateEndpoints.cs, GameBackend.csproj, .dockerignore; tests: MachineParityTests.cs (new), CoopBarnEquipmentTests.cs, MachinesATests.cs | DONE (2026-12-20): 2 matched / 33 fixed / 6 left / 3 visual (1 missing data) |
| 17 | Crafting and cooking recipes | CraftingRecipe.cs, Menus/CraftingPage.cs | server: Crafting.cs (new), Cooking.cs, RecipeIngredients.cs, Quests/CookingRecipeBook.cs, Quests/GameStateEndpoints.Quests.cs, GameProgression.cs, GameStateEndpoints.cs, GameStateEndpoints.Inventory.cs, MillJunimo.cs, PlacedObjects.cs, Machines.cs; client: Inventory/UI/CraftingPageView.cs (new), DailyEvents/RecipeLetters.cs (new), FarmhouseKitchen.cs, Inventory/UI/GameMenuPagesUI.cs, FullInventoryMenuUI.cs, MenuTabStripUI.cs, NightResultsMenu.cs, Inventory/RecipeCategories.cs, OnlineItemCatalog.cs, PlacedObjectsView.cs, PlacedObjectsView.MachinesA.cs, PlacedObjectsView.MachineDrawing.cs, MachineEffects.cs, FarmhouseChests.cs, NetworkPlayerController.cs, DailyEvents/DailyEventPlayer.cs, StartupApiClient.Cooking.cs, OnlineGameState.cs, OnlineGameState.Cooking.cs, OnlineGameState.Inventory.cs, OnlineGameSnapshot.cs; data: Resources/Data/Artisan.json; tests: CraftingParityTests.cs (new), CookingTests.cs | DONE (2026-12-20): 9 matched / 36 fixed / 10 left / 4 visual (1 missing data) |
| 18 | Day cycle: time, pass-out, sleep, new day order, weather, luck | Game1.cs (newDayAfterFade, performTenMinuteClockUpdate), Farmer.cs | server: PassOut.cs (new), GameStateEndpoints.cs, GameProgression.cs, FruitTrees.cs; client: FarmDayClock.cs, NetworkPlayerController.cs, NetworkPlayerController.Night.cs, NetworkCharacterStats.cs, PlayerSessionKeeper.cs, OnlineGameSnapshot.cs, OnlineGameState.cs, OnlineGameState.Progress.cs, StartupApiClient.PassOut.cs (new), DailyEvents/PassOutLetters.cs (new), DailyEvents/DailyEventPlayer.cs, Inventory/UI/DayTimeHud.cs, Combat/WeaponCooldowns.cs, Locations/MineMonsterInstance.cs; tests: DayCycleParityTests.cs (new) | DONE (2026-12-20): 23 matched / 21 fixed / 11 left / 1 visual |
| 19 | Buildings: Robin construction, upgrades, house, cellar | BluePrint.cs, Buildings/*.cs, Locations/FarmHouse.cs | server: FarmRanch.cs, HouseCellar.cs, MillJunimo.cs, WizardBuildings.cs; client: NPC/NpcShop.Carpenter.cs, FarmRanchView.cs | DONE (2026-12-22): 18 matched / 33 fixed / 7 left / 1 visual (2 missing data) |
| 20 | Community Center bundles and Joja | Menus/JunimoNoteMenu.cs, Bundle*, Locations/CommunityCenter.cs, JojaMart | server: CommunityBundles.cs, CommunityRewards.cs, JojaRoute.cs, MilestoneEndpoints.cs, Crafting.cs, Secrets.cs (can 7), Shops/TownShops.cs, GameStateEndpoints.cs, GameStateEndpoints.Services.cs, GameStateEndpoints.Dialogue.cs, GameProgression.cs, GameErrors.cs, AdminEndpoints.cs; client: JunimoNoteMenu.cs, JojaMorrisDesk.cs, PlacedChestUI.cs, Locations/CommunityCenterRooms.cs, JunimoHelper.cs, JunimoNoteTile.cs, AbandonedMartRoom.cs, TownCommunityCenterFacade.cs, ValleyShortcuts.cs, MapOverride.cs (new but the first and the facade), LocationManager.cs, GameLocation.cs, MapDoorCatalog.cs, MapLightingData.cs, MountainShortcuts.cs, Cutscenes/CommunityRewardScenes.cs, WorldSprite.cs (new), CutsceneDirector.cs, MilestoneWorldView.cs, NPC/NpcShop.Ranch.cs, NpcShop.Carpenter.cs, NpcActor.cs, NpcScheduleRules.cs, NpcWalker.cs, NpcTalk.cs, RobinConstructionView.cs, Inventory/UI/GameMenuPagesUI.Inventory.cs, GameMenuPagesUI.Map.cs, SpriteText.cs | DONE (2026-12-22): 20 matched / 69 fixed / 7 left / 1 visual (9 missing data) |
| 21 | Museum and collections | Locations/LibraryMuseum.cs, Menus/CollectionsPage.cs | server: ArtifactSpots.cs (new), Museum.cs, MilestoneEndpoints.cs, FarmLand.cs, FarmDebris.cs, ForageEndpoints.cs, FruitTrees.cs, GameProgression.cs, GameStateEndpoints.cs, GameStateEndpoints.Services.cs, MineObjects.cs, ChestActions.cs, PlacedObjects.cs, StableHorse.cs, Quests/QuestJournal.cs; shared: DailyEvents/ForageSpawns.cs, Data/DigTiles.txt (new); client: Locations/MuseumMenu.cs, FirstFinds.cs (new), MuseumCounter.cs, MuseumDisplay.cs, LibraryBooks.cs, MineManager.cs, WorldResources/ArtifactSpotView.cs, MineBarrel.cs, PlacedChestUI.cs, FarmhouseChests.cs, AnimalHomePicker.cs (FarmPan), GameAudio.cs, GameUi.cs, NetworkPlayerController.ItemUse.cs, OnlineGameState*.cs, StartupApiClient.cs, Inventory/UI/HudCanvas.cs, ItemMenuDrawing.cs, Quests/JournalQuests.cs, QuestLogButton.cs, GameMenuPagesUI.Collections.cs, Cutscenes/Milestones.json; .dockerignore; tests: MuseumParityTests.cs (new) | DONE (2026-12-22): 11 matched / 56 fixed / 4 left / 6 visual (9 missing data) |
| 22 | Quests and special orders | Quests/*.cs, SpecialOrder.cs, Menus/QuestLog.cs, SpecialOrdersBoard.cs, SecretLostItemQuest.cs | server: Quests/StoryQuests.cs, SpecialOrders.cs, QuestHooks.cs, GameStateEndpoints.Orders.cs, SecretNotes.cs (new), Quests/DailyQuestGenerator.cs, QuestJournal.cs, GameStateEndpoints.Quests.cs, GameProgression.cs, GameStateEndpoints.cs (+ .Farming, .Npc), MilestoneEndpoints.cs, MonsterKills.cs, MineProgress.cs, PlacedObjects.cs, ArtifactSpots.cs, NaturalResources.cs, GiantCropsCrows.cs, FruitTrees.cs, Crafting.cs, Museum.cs, Professions.cs, Secrets.cs, ShippingRules.cs, CropRules.cs, FarmAnimals.cs, FishPonds.cs, RobinStock.cs, DailyEventEndpoints.cs, Fishing/*; client: Quests/DropBoxMenu.cs, QuestLetters.cs, QuestPlaces.cs, SpecialOrdersBoardMenu.cs, SecretNotes.cs (new), the rest of Quests/*, FarmLetterView.cs, GameMenuPagesUI.Collections.cs, .Skills.cs, Cutscenes/*, WorldSprite.cs, PlacedObjectsView*.cs, Locations/MineManager.cs, SkullCaveDoor.cs, MineMonsterSpawner.cs, MineMonsterInstance.cs, WorldResources/MineResourceSpawner.cs, InteractableTV.cs, CalendarBillboard.cs | DONE (2026-12-23): 6 matched / 62 fixed / 10 left / 9 missing data |
| 23 | Player rendering and animation | FarmerRenderer.cs, FarmerSprite.cs, Farmer.cs, EmoteMenu.cs, EmoteSelector.cs | server: FarmerEmotes.cs (new), Worlds/WorldSessionEndpoints.cs, Items/GameObjectData.cs, GameStateEndpoints.cs, GameProgression.cs; client: FarmerLayers.cs, FarmerFrames.cs, FarmerItemIntake.cs, FarmerEmotes.cs, EmoteMenu.cs, EmoteSelector.cs, RemoteFishingLine.cs, IntroOfficeFarmer.cs (new) and the files named in section 23 | DONE (2026-12-23), VISUAL-CHECK open |
| 24 | HUD: clock, money, energy/health, toolbar, buffs, messages | Menus/DayTimeMoneyBox.cs, Toolbar.cs, BuffsDisplay.cs, HUDMessage.cs, Game1 draw | client: Inventory/UI/HudCanvas.cs, ItemMenuDrawing.cs, MoneyDial.cs (new), HudToast.cs, ToolbarUI.cs, DayTimeHud.cs, GameText.cs, StardewUiAtlas.cs, GameMenuPagesUI.cs, NetworkCharacterStats.Buffs.cs, Inventory/Items/FoodData.cs, PlacedObjectsView.Placement.cs, ToolTileMarkers.cs (new), EnergyBarHud.cs, Quests/QuestLogButton.cs, CameraFollow.cs, StardewCursorManager.cs, TrackerArrowsHud.cs, message and shake callers; Prefabs/UI/DayTimeHud.prefab; data: Resources/Data/Achievements.json; server: GameStateEndpoints.Inventory.cs, Items/JsonItemCatalog.cs; tests: HudParityTests.cs (new) | DONE (2026-12-22): 12 matched / 48 fixed / 10 left / 5 visual (3 missing data) |
| 25 | Menus: inventory, tooltips, social, map, options, collections | Menus/*.cs | server: ChestActions.cs, Crafting.cs, DailyEventEndpoints.cs, Fishing/FishingTreasureService.cs, Fishing/GameStateEndpoints.Fishing.cs, GameProgression.cs, GameStateEndpoints.Inventory.cs, GameStateEndpoints.Npc.cs, GameStateEndpoints.Services.cs, GameStateEndpoints.cs, Museum.cs, NpcGiftTastes.cs, Inventory/HeldItemActions.cs (new); client: AnimalHomePicker.cs, CalendarBillboard.cs, CameraFollow.cs, CharacterMotor.cs, Cutscenes/PetActor.cs, DailyEvents/DailyEventPlayer.cs, DailyEvents/FairGames.cs, DailyEvents/FarmLetterView.cs, FarmAnimalActor.cs, FarmMillJunimoView.cs, FarmRanchView.cs, FarmShippingBin.cs, FarmhouseChests.cs, FarmhouseKitchen.cs, FishPondMenu.cs, Fishing/FishingController.cs, Fishing/Treasure/FishingTreasureReveal.cs, GameAudio.cs, GameUi.cs, InputController.cs, InteractableTV.cs, Inventory/UI/BackpackGridUI.cs, Inventory/UI/CharacterSheetUI.cs, Inventory/UI/CraftingPageView.cs, Inventory/UI/FullInventoryMenuUI.cs, Inventory/UI/GameMenuPagesUI.cs, Inventory/UI/GameText.cs, Inventory/UI/HudCanvas.cs, Inventory/UI/ItemMenuDrawing.cs, Inventory/UI/MenuTabStripUI.cs, Inventory/UI/NightResultsMenu.cs, Inventory/UI/StardewUiAtlas.cs, Inventory/UI/ToolbarUI.cs, JojaMorrisDesk.cs, JunimoNoteMenu.cs, LightningFlashView.cs, Locations/MineElevatorUI.cs, Locations/MuseumDisplay.cs, NPC/NamingWidgets.cs, NPC/NpcConversation.cs, NPC/NpcShop.Animals.cs, NPC/NpcShop.Blacksmith.cs, NPC/NpcShop.Carpenter.cs, NPC/NpcShop.Counter.cs, NPC/NpcShop.CounterView.cs, NPC/NpcShop.cs, NetworkPlayerController.ItemUse.cs, NetworkPlayerController.Slingshot.cs, NetworkPlayerController.cs, OnlineGameSnapshot.cs, OnlineGameState.Cooking.cs, OnlineGameState.Inventory.cs, PlacedChestUI.cs, PlacedPlayerChest.cs, PlayerAppearance.cs, Quests/QuestLogMenu.cs, RemoteFarmerRoster.cs, SheetAnimationEffect.cs, StartupApiClient.Cooking.cs, StartupApiClient.cs, StartupCharacterScreen.cs, StartupMenuFlow.cs, StartupTitleScene.cs, ToolTileMarkers.cs, WorldRainView.cs, Resources/Data/ItemDescriptions.json (new), Resources/Startup/TitleParrots.png (new), AnimalQueryMenu.cs (new), GameKeys.cs (new), GameOptions.cs (new), Inventory/ItemDescriptions.cs (new), Inventory/UI/BagCursor.cs (new), Inventory/UI/FarmerPortrait.cs (new), Inventory/UI/GameMenuPagesUI.Collections.cs (new), Inventory/UI/GameMenuPagesUI.Exit.cs (new), Inventory/UI/GameMenuPagesUI.Inventory.cs (new), Inventory/UI/GameMenuPagesUI.Map.cs (new), Inventory/UI/GameMenuPagesUI.Options.cs (new), Inventory/UI/GameMenuPagesUI.Profile.cs (new), Inventory/UI/GameMenuPagesUI.Skills.cs (new), Inventory/UI/GameMenuPagesUI.Social.cs (new), Inventory/UI/ItemTooltip.cs (new), Inventory/UI/MenuComponent.cs (new), Inventory/UI/SpriteText.cs (new), MenuDialog.cs (new), NPC/GeodeMenu.cs (new), StartupLoadScreen.cs (new), StartupTitleParts.cs (new), StartupTitleScene.Surprises.cs (new) | DONE (2026-12-22): 14 matched / 133 fixed / 29 left / 1 visual (3 missing data) |
| 26 | Dialogue box and portraits | Menus/DialogueBox.cs, BellsAndWhistles/SpriteText.cs, Dialogue.cs, NPC.cs, Character.cs | client: AnimalHomePicker.cs, Resources/NpcWorkSheets.asset, Combat/MonsterSlayerGoals.cs, Cutscenes/CutsceneDirector.cs, Cutscenes/UnityCutsceneDialogue.cs, Cutscenes/UnityCutsceneStage.cs, DailyEvents/DailyEventPlayer.cs, DailyEvents/FestivalActorFx.cs, GameLoadingScreen.cs, GameUi.cs, InteractableTV.cs, Inventory/UI/GameMenuPagesUI.Social.cs, Inventory/UI/HudCanvas.cs, Inventory/UI/MenuComponent.cs, Inventory/UI/NightResultsMenu.cs, Inventory/UI/SpriteText.cs, JunimoNoteMenu.cs, Locations/MineManager.cs, NPC/NamingWidgets.cs, NPC/NpcActor.Looks.cs, NPC/NpcActor.cs, NPC/NpcBitmapText.cs, NPC/NpcConversation.cs, NPC/NpcDialogue.cs, NPC/NpcDialogueRules.cs, NPC/NpcEmote.cs, NPC/NpcShop.Animals.cs, NPC/NpcShop.Carpenter.cs, NPC/NpcShop.cs, NPC/NpcSprites.cs, NPC/NpcTalk.cs, NPC/NpcWorkSheets.cs, NetworkPlayerController.ItemUse.cs, NetworkPlayerController.Night.cs, NetworkPlayerController.cs, StartupIntroPresentation.cs; server: FarmRanch.cs, GameStateEndpoints.Dialogue.cs, GameStateEndpoints.Npc.cs; tests: AnimalParityTests.cs, DialogueParityTests.cs | DONE (2026-12-22): 27 matched / 97 fixed / 7 left / 10 visual (6 missing data) |
| 27 | Festivals and events | Event.cs, Events/*.cs, Utility.cs, 2GameLocation.cs (checkEventPrecondition), BeachNightMarket.cs, MermaidHouse.cs, Submarine.cs, Minigames (FishingGame, TargetGame, StrengthGame, WheelSpinGame, HaleyCowPictures, GrandpaStory, Intro), TrashBear.cs | client: Combat/SlingshotShot.cs, CropPlot.cs, Cutscenes/CommunityRewardScenes.cs, Cutscenes/CutsceneDirector.cs, Cutscenes/FarmNightEvents.cs, Cutscenes/UnityCutsceneStage.cs, Cutscenes/WorldSprite.cs, DailyEvents/DailyEventPlayer.NightMarket.cs, DailyEvents/DailyEventPlayer.cs, DailyEvents/EggFestivalHunt.cs, DailyEvents/FairGames.cs, DailyEvents/FairShootingGallery.cs, DailyEvents/FestivalMainEventScenes.cs, DailyEvents/SubmarineView.cs, Fishing/FishingController.cs, GameAudio.cs, GameUi.cs, IntroOfficeFarmer.cs, Inventory/UI/FarmerPortrait.cs, Inventory/UI/GameMenuPagesUI.Skills.cs, Locations/BeachBridge.cs, Locations/LocationManager.cs, Locations/MapDoorCatalog.cs, Locations/PlayerWarpDetector.cs, NPC/NpcConversation.cs, NPC/NpcDialogueFiles.cs, NPC/NpcGifts.cs, NPC/NpcNames.cs, NPC/NpcTalk.cs, NetworkPlayerController.ItemUse.cs, NetworkPlayerController.Slingshot.cs, NetworkPlayerController.cs, OnlineGameSnapshot.cs, PlayerAppearance.cs, PlayerInventory.cs, Quests/QuestLetters.cs, StartupIntroPresentation.cs, StartupMenuFlow.cs, WizardMagic.cs, WorldLightingController.cs, Cutscenes/CutsceneSkipButton.cs (new), Cutscenes/FarmNightFlyers.cs (new), Cutscenes/HaleyCowPictures.cs (new), Cutscenes/UnityCutsceneStage.Commands.cs (new), DailyEvents/DailyEventPlayer.Fair.cs (new), DailyEvents/DailyEventPlayer.Places.cs (new), DailyEvents/FestivalMenus.cs (new), DailyEvents/MermaidShow.cs (new), DailyEvents/SeaDrifter.cs (new), Fishing/FishingController.Loan.cs (new), IntroBusRide.cs (new), IntroSheet.cs (new), Locations/ValleyPlaces.cs (new), NPC/TrashBearActor.cs (new), OnlineGameState.Valley.cs (new), StartupApiClient.Valley.cs (new), Assets/Editor/MapDoorCatalogBuilder.cs, Assets/Resources/Cutscenes/Milestones.json, Assets/Resources/Cutscenes/StartupIntro.json, Assets/Resources/MapDoorCatalog.asset, Assets/Resources/NpcDialogueFiles.asset, Assets/Resources/Quests/QuestStrings.json; server: AdminFarm.cs, DailyEventEndpoints.cs, Festivals/FestivalMainEvents.cs, Festivals/StardewValleyFair.cs, Fishing/GameStateEndpoints.Fishing.cs, GameProgression.cs, GameStateEndpoints.cs, LeaderRewards.cs, MilestoneEndpoints.cs, Quests/QuestHooks.cs, Quests/StoryQuests.cs, Secrets.cs, Festivals/FairBooths.cs (new), Festivals/GrangeDisplay.cs (new), ValleyStory.cs (new); tests: FairTests.cs, FestivalMainEventTests.cs, FestivalParityTests.cs (new) | DONE (2026-12-23): 62 matched / 80 fixed / 15 left / 12 missing data / 20 visual |
| 28 | Critters, weather visuals, lighting | BellsAndWhistles/*.cs, WeatherDebris.cs, RainDrop.cs, Game1 lighting | client: BombBlast.cs, Critters/Critter.cs, Critters/CritterKinds.cs, Critters/CritterWorld.cs, Cutscenes/CommunityRewardScenes.cs, Cutscenes/FarmCaveView.cs, Cutscenes/FarmNightFlyers.cs, Cutscenes/MilestoneWorldView.cs, Cutscenes/UnityCutsceneStage.Commands.cs, Cutscenes/UnityCutsceneStage.cs, Cutscenes/WorldSprite.cs, DailyEvents/SubmarineView.cs, FarmFireplace.cs, FarmHouseFurnishings.cs, FarmPests/FarmPestView.cs, Fishing/FishingHud.cs, Fishing/Water/FishSplashSpot.cs, FootstepEffects.cs, GameAudio.cs, InteractableTV.cs, Inventory/UI/NightResultsMenu.cs, JunimoHarvesterView.cs, LightningFlashView.cs, Locations/AbandonedMartRoom.cs, Locations/CommunityCenterRooms.cs, Locations/GameLocation.cs, Locations/JunimoNoteTile.cs, Locations/LightMasks.cs, Locations/LocationManager.cs, Locations/MapWaterView.cs, Locations/MineEntranceBlock.cs, Locations/MineMonsterInstance.cs, Locations/MuseumMenu.cs, Locations/TownCommunityCenterFacade.cs, Locations/ValleyPlaces.cs, MachineEffects.cs, NPC/NpcShop.Carpenter.cs, NPC/NpcShop.Places.cs, NetworkPlayerController.Night.cs, OnlineGameSnapshot.cs, PlacedObjectsView.MachineDrawing.cs, PlacedObjectsView.MachinesA.cs, PlacedObjectsView.cs, RemotePlayerPuppet.cs, SecretsView.cs, StartupApiClient.cs, WizardMagic.cs, WorldLightingController.cs, WorldRainView.cs, HazeView.cs (new), Locations/MapFireplaces.cs (new), Locations/PlaceAmbience.cs (new), Locations/RailroadRubble.cs (new), Locations/TrainView.cs (new), Locations/WorldLightSource.cs (new), PlacedObjectsView.Lights.cs (new), ScreenEffects.cs (new), TrashCanLid.cs (new), WeatherDebrisField.cs (new), WindSound.cs (new), WorldLightingController.Farmers.cs (new), WorldRainView.Debris.cs (new); data: Resources/MapDoorCatalog.asset, Resources/MapWaterOverlay.shader, Editor/MapDoorCatalogBuilder.cs; server: FruitTrees.cs, GameProgression.cs, GameStateEndpoints.cs, PlacedObjects.cs, Worlds/WorldSessionEndpoints.cs, LightningReport.cs (new), RailroadTrain.cs (new); tests: AmbienceParityTests.cs (new) | DONE (2026-12-23): 41 matched / 74 fixed / 13 left / 7 visual (4 missing data) |
| 29 | Mail and letters | Game1 mail, Menus/LetterViewerMenu.cs | | TODO |
| 30 | Sounds: which cue plays when | all of the above (cue names) | | TODO |

## Module notes

(Each round appends a section `### <#>. <Module>` with its comparison table and counts.)

### 1. Crops

Round done 2026-12-14. Data/Crops.xnb is not in the repo (Assets/Content/Data/Crops.json is empty), so
crop data rows were rebuilt from the 1.5 Data/Crops values from memory and checked against the crop
sheet visually (row numbers). Crop data now lives in `Assets/Resources/DailyEvents/Calendar.json`
"crops" (shared by client and server).

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| Crop.cs:97 ctor: phases, row, seasons, regrow, method, min/max/perLevel/extra, raised, tint from Data/Crops | Calendar.json crops (38 crops: 472-494, 499, 301, 302, 347, 425, 427, 429, 431, 433, 453, 455, 273, 745, 299, 802) + DailyEventCalendar.cs DailyEventCrop (seasons, method, raised, min/maxHarvest, perLevel, extraChance, tints) | FIXED (values from memory: no Data/Crops in repo) |
| Data/Crops strawberry (745) row 36 | Calendar.json strawberry row was 6 (drew rhubarb) -> 36 | FIXED |
| Data/Crops multi-season crops (corn, wheat, sunflower, coffee, ancient fruit, cactus all) | `seasons` list, `DailyEventCrop.Seasons`; CropRules.cs:37 CropSeasons | FIXED |
| Data/Crops tint colours (tulip, jazz, poppy, spangle, fairy rose) | Calendar.json `tints` | FIXED (colours from memory) -> VISUAL-CHECK below |
| Data/Crops kale method / rice phases+row 42 / cactus row 41 regrow 3 | Calendar.json | MISSING-DATA (from memory, unverified) |
| Data/Crops fiber (885), qi fruit, taro, pineapple, wild seeds 495-498, spring onion/ginger forage | not in Calendar.json | LEFT (no seeds/items in our shops yet) |
| Crop.cs:504 newDay: watered -> dayOfCurrentPhase++, phase advances, skip phases <= 0 | GameStateEndpoints.cs overnight GrowthDays++ vs DaysToGrow; CropMath.EffectiveDays (CropRules.cs:205) = sum max(0,p) | MATCH (now with <=0 phases) |
| Crop.cs:504 newDay regrow: after harvest, dayOfCurrentPhase = regrow days | Farming.cs harvest RegrowDaysLeft / ReadyGameDay | MATCH |
| Crop.cs:504 newDay dead if !seasonsToGrowIn.Contains(season) outdoors | CropRules.cs:49 DiesOutdoors; GameStateEndpoints.cs:428, SeasonWither.cs:19, GiantCropsCrows.cs:178 | MATCH |
| Crop.cs newDay: cactus (90) indoors only, dies outdoors | CropRules.cs:49 DiesOutdoors includes 90 | FIXED |
| Crop.cs:551 giant crop check (cauliflower/melon/pumpkin 3x3 fully grown, 1%) | GiantCropsCrows.cs | MATCH |
| Crop.cs:211 getRandomLowGradeCropForThisSeason (mixed seeds: spring 472-475 w/ 473->472, summer 487/483/482/484, fall 487-490, winter 0.33/0.5 other season) | CropMath.MixedSeedIndex CropRules.cs:165; Farming.cs:144 | FIXED (was not season based) |
| HoeDirt.plant: greenhouse mixed seeds use location season | Farming.cs:144 uses world season in greenhouse | LEFT (greenhouse rolls by world season; original Game1.currentSeason too, island N/A) |
| Crop.cs:239 growCompletely | admin/debug only | LEFT (not a player behaviour) |
| Crop.cs:260 harvest quality (farming level, fertilizer 368/369/919) | CropRules.cs:105 RollCropHarvest -> CropQuality | MATCH |
| Crop.cs:260 harvest count: min/max + perLevel, extra while rnd < min(0.9, chance), luck roll doubles if method != 1 | CropMath.HarvestCount CropRules.cs:243 | FIXED (was always 1) |
| Crop.cs:419 sunflower (421) gives 1-3 sunflower seeds (431) | RollCropHarvest extra 431 Next(1,4) | FIXED |
| Crop.cs:438 wheat gives hay (178) 40% | RollCropHarvest bonus 178 | FIXED |
| Crop.cs harvest fiber/forage branch (885 mixed seeds 10%) | RollCropHarvest (885 branch, no fiber crop yet) | LEFT (no fiber crop data) |
| Crop.cs:307/428 XP = 16*ln(0.018*price+1) rounded | Farming.cs harvest XP from yield.ExperienceItem price | MATCH |
| Crop.cs:260 harvestMethod 1 (scythe): wheat, amaranth; hand harvest refused | Calendar.json method; Farming.cs:227 scythe skips bag check; PlayerFarmingInteractor RequestHarvest "Cây này phải thu hoạch bằng liềm." | FIXED |
| Crop.cs harvest with full bag: hand crop refused, scythe crop drops on ground | Farming.cs GiveOrDrop + scythe skip | MATCH |
| Crop.cs harvest flowers keep tint (ColoredObject) | plain item | LEFT (no ColoredObject in our inventory) |
| Crop.cs:596 isPaddyCrop (rice 271, taro 830) water bonus phase -1 day near water | none | LEFT (server has no water-tile map) |
| Crop.cs:600 isWildSeedCrop / getRandomWildCropForSeason (468) | none | LEFT (no wild seeds) |
| HoeDirt.cs:367 applySpeedIncreases: speed 0.1/0.25/0.33 + 0.1 agriculturist, remove ceil(sum*speed), <=3 passes, phase0 keeps >=1 | CropMath.SpeedUpPhases/RemoveDays CropRules.cs:184-205; FarmLand.cs:37 | FIXED (later phases may go <=0 like original) |
| Object.cs placement: speed-gro/deluxe/hyper on planted crop re-applies speed | FarmLand.cs:121 SpeedUpGrowingCrop, ReadyGameDay recomputed | FIXED |
| Object.cs:5261 quality fertilizer 368/369 refused when crop phase != 0 (HoeDirt.cs.13916) | FarmLand.cs:112 "Phân bón này chỉ bón được khi hạt chưa nảy mầm." | FIXED |
| HoeDirt.cs:492 canPlantThisSeedHere: fertilizer only if tile has none | FarmLand.cs:106 "Ô đất này đã được bón." | MATCH |
| Pierre fertilizers (named ids basic_fertilizer, basic_retaining_soil, speed_gro) usable | FarmLand.cs:97 FertilizerKey; ObjectItemIds.IndexOf; CropPlot.SetFertilizer, PlacedObjectsView | FIXED (shop fertilizer was refused) |
| HoeDirt.cs:319 plant: seed must grow this season outdoors | Farming.cs:151 "Hạt giống này chỉ trồng được vào …"; CropForSeed handles named ids | FIXED (most Pierre/Joja seeds were "chưa gieo được") |
| HoeDirt.cs:319 plant: raised seed (bean, hops, grape) not under the farmer | NetworkPlayerController.ItemUse.cs TryPlantSelectedSeed (client) | FIXED (client only) |
| HoeDirt.cs:275 isPassable false for raised crops | CropPlot.RefreshTrellis BoxCollider2D | FIXED -> VISUAL-CHECK |
| HoeDirt.cs:601 dayUpdate: keep water 370 33%, 371 66%, 920 100% | overnight soil retention | MATCH |
| HoeDirt.cs:609 seasonUpdate: fertilizer cleared outside greenhouse unless living crop in season | CropRules.cs:129 SeasonUpdateFertilizer; GameStateEndpoints.cs:419, SeasonWither.cs:15 | FIXED |
| HoeDirt.cs:609 seasonUpdate winter: crops destroyed (except 771/889 forage) | CropRules.cs:56 DestroyedByWinter + DestroyCrop; GameStateEndpoints.cs:430; GiantCropsCrows.cs:200 | FIXED (was left dead) |
| Farm winter: empty hoe dirt cleared (dirt with no crop) | winter crops not in cropTiles so HandleGrassGrowth clears soil | FIXED |
| HoeDirt.cs:407 destroyCrop keeps the dirt (and water) | CropRules.cs:146 DestroyCrop keepWater; Farming.cs:213 dead crop clear | FIXED (was removing soil) |
| HoeDirt.cs:426 performToolAction: pickaxe/axe destroy crop; hoe no effect on crop | FarmLand.cs:143 clear -> DestroyCrop; PlayerFarmingInteractor.TryHitResource | FIXED |
| HoeDirt.cs:426 scythe on dead crop clears it; sword does not | PlayerFarmingInteractor ClearDeadCropsInArc only IsScythe | FIXED |
| HoeDirt.cs:426 destroy animation row 12 seed / row 50 crop (tint ForestGreen dead) + dirtyHit | CropPlot.PlayDestroy | FIXED -> VISUAL-CHECK |
| Junimo harvest = Crop.harvest (yield, regrow stays watered) | MillJunimo.cs RollCropHarvest, regrow keeps IsWatered, DestroyCrop | FIXED (regrow crop lost water) |
| Crop.cs:483 getSourceRect frames (phase column, regrow col 6/7) | CropDefinition / CropPlot | MATCH |
| Crop.cs dead crop frame (row 50 area, dead tint) | CropPlot dead sprite | MATCH |
| Crop.cs:623 draw: final phase colored overlay (coloredSourceRect, tintColor) | CropPlot overlay renderer, CropDefinition.GetColoredSprite | FIXED -> VISUAL-CHECK |
| Crop.cs:602 updateDrawMath: jitter until fully grown except raised; flip random | CropPlot.RefreshCropDrawing (deterministic per tile) | VISUAL-CHECK (per tile, not per planting) |
| Crop.cs:598 shouldDrawDarkWhenWatered: watered seed drawn dark (not paddy/raised) | CropPlot watered seed tint | VISUAL-CHECK |
| HoeDirt.cs:613 fall soil tint (250,210,240) outdoors | CropPlot soil + water renderers | VISUAL-CHECK |
| HoeDirt.cs:690 fertilizer sprite per type | CropPlot.SetFertilizer | VISUAL-CHECK |
| HoeDirt.cs:653 wet/dry dirt + neighbour tiling | CropPlot / tilemap | VISUAL-CHECK |
| HoeDirt.cs:176/197/525 doCollisionAction + shake + tickUpdate: crop past phase 0 (dead too) shakes when walked into, once the last shake ended; max pi/8 - phase*pi/64 (running, speed 5) x1.5 (x0.6 trellis), rate pi/80 x0.5, decay pi/300 a tick, settle /2 below 0.01; "grassyStep" unless still playing; running farmer -1 speed (not on a horse); any tool on the dirt shakes pi/32 at pi/40 | CropPlot.FixedUpdate/Shake/TickShake (60 ticks/s accumulator, pivot = sprite origin (8,24)), CropPlot.TryWater (watering can), CharacterMotor.TemporarySpeedBuff | FIXED -> VISUAL-CHECK (local farmer only: remote players, NPCs and animals do not shake crops; hoe/pickaxe hits not wired to the shake) |
| Crop.cs:388 luck roll doubles a hand-picked crop: "dwoop" instead of "harvest" + "coin" 260 ms | CropMath.HarvestCount(out doubled) -> GameSnapshot.HarvestDoubled (harvest response only); OnlineGameState.LastHarvestDoubled; NetworkPlayerController.ItemUse ShowHarvest | FIXED |
| Watering on rain day silent | message differs | LEFT (minor) |
| Object ids of seeds ("object_472": Seed Maker output, any unnamed id) are the same crop as the named seed | DailyEventCalendar.FindCrop / FindCropByHarvest (shared client + server, by seedIcon / harvestIcon index); client CreateSeed (icon from seedIcon, Vietnamese seed name), CropForHarvest | FIXED (no Seed Maker machine on the server yet; object_472 and seeds_parsnip do not stack) |
| Speed-Gro crops on client become harvestable | CropPlot.RestoreServerGrowth uses CropDefinition.PhasesFor | FIXED (client never showed them ripe) |
| Coffee seed = harvest (433) | DailyEventAssets.CreateSeed recursion fix | FIXED |

Counts: matched 11, fixed 31, left 9 (8 LEFT + 1 MISSING-DATA), visual checks 9 (5 VISUAL-CHECK + 4 FIXED -> VISUAL-CHECK).
Tests: Backend/GameBackend.Tests/CropParityTests.cs (7 tests), updated ReviewFixTests (Speed-Gro 6 days), SeasonWitherTests (winter takes crops), GameProgressTests (cleared dead crop keeps soil), TvEconomyTests (clearing planted soil no longer refused: a heavy tool destroys the crop).
Checks: check_client Build succeeded; full backend 244/244 passed.
Flaky tests fixed: FarmDebrisTests.NewMonthSpreadsDebris failed when the night's random event (Secrets.RandomFarmEvent, 1%, seeded with the per-process HashCode.Combine) dropped a meteorite on the winter night: the count now leaves meteorites out. SecretsTests night_event meteorite failed about 1 run in 25: the admin event had 50 random tries for a clear 2x2 spot; AdminFarm now retries with seeds 1-200 (the real night roll is unchanged).

### 2. Farming tools

Round done 2026-12-14. Tools/Tool.Source.txt, Hoe.cs, WateringCan.cs, Axe.cs, Pickaxe.cs, MeleeWeapon.cs (scythe),
Farmer.cs (useTool, checkForExhaustion, toolPowerIncrease, setRunning), FarmerSprite.cs, Game1.cs (charge input,
gauge), 2GameLocation.cs (checkForBuriedItem, digUpArtifactSpot), TerrainFeatures Grass/Tree/ResourceClump/HoeDirt
performToolAction, Utility.getBlacksmithUpgradeStock. Stamina stays client-authoritative (the server only bounds the
saved session).

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| Farmer.cs:4664 useTool calls DoFunction(power 1); Hoe.cs:37 stamina 2*1 - Farming*0.1: a charged hoe costs the same as one swing | NetworkPlayerController.ItemUse.cs ChargeAndUse `costPower` 0 for the hoe; ToolArea.StaminaCost | FIXED (charged hoe paid 2*(power+1)) |
| WateringCan.cs:111 2*(toolPower+1) - Farming*0.1, only when the can has water and is not refilling | ItemUse.cs `refilling` -> cost 0, empty can -> no cost, costPower = power for the can | FIXED (refilling cost energy) |
| Axe.cs:52 2 - Foraging*0.1 (no charge) | ToolArea.StaminaCost (axe, Foraging) | MATCH |
| Pickaxe.cs:55 2*(0+1) - Mining*0.1 (no charge) | ToolArea.StaminaCost (pickaxe, Mining) | MATCH |
| MeleeWeapon scythe (47/53): no stamina | ItemUse.cs scythe path spends nothing | MATCH |
| Tool enchantments: Efficient -> 0 energy, Reaching -> one more charge level | none | LEFT (no enchantments / Forge yet) |
| Game1.cs:14081 charging: 600 ms * AnimationSpeedModifier a level, only while Stamina >= 1, up to UpgradeLevel; Axe/Pickaxe and level-0 Hoe/Can never charge | ItemUse.cs TryStartCharge (600 ms, tier cap, axe/pick excluded) now also needs ExactStamina >= 1 | FIXED (charging was allowed at any energy) |
| Tool.Source.txt:831 tilesAffected: power+1 = 1; 2 -> 3 in a line; 3 -> 5; 4 -> 3x3; 5 -> 3x6 (18) | ToolArea.TilesAffected; server FarmLand.cs ValidateArea AreaTileCount {1,3,5,9,18}, AreaForwardReach {0,2,4,2,5} | MATCH |
| Farmer.cs:4750 toolPowerIncrease: flash TemporaryAnimatedSprite(21) 64x128 x8 at 70 ms in Orange/LightSteelBlue/Gold/Violet/BlueViolet at Position - (40/-40/32/0, 192) (can: 48/-48/0, 128), sparkles (192,1152) x4 at 50 ms (mirrored facing right), "toolCharge" Pitch Random(dayOfMonth + x*1000 + y).Next(12,16)*100 + power*100 | NetworkPlayerController.ItemUse.cs ToolPowerIncrease; SheetAnimationEffect.Play(RectInt, sortY); GameAudio.PlayPitched (Pitch 1200 = own pitch, from memory of the XACT curve) | FIXED -> VISUAL-CHECK |
| Farmer.toolPowerIncrease jitterStrength 0.25/0.5/1/2/3 (farmer shakes while charged) | none | LEFT (no jitter on the farmer renderer) |
| Game1.cs:14987-15003 charge gauge drawn only when Game1.toolHold > 400, and Game1.toolHold never grows in 1.5: no gauge in the original | DrawChargeGauge and ToolArea.PowerColors removed | FIXED |
| FarmerSprite.cs swing frames 66 (150 ms), 67 (40, swipe), 68 (40, useTool), 69 (170 + power*30), 70 (75) | PlayerAnimationController clip timings | VISUAL-CHECK |
| FarmerSprite.cs:410 Stamina <= 0 while using a tool: every frame twice as long; swipe effect 40/50 -> 80/100 | PlayerAnimationController.SlowdownFor (animator.speed 1/2, clip, chargePause scaled); PlayerAppearance.ShowToolSwipe keeps clip-time intervals | FIXED -> VISUAL-CHECK |
| Farmer.cs:4703 checkForExhaustion: crossing <= 0 -> message Farmer.cs.1986 (only if not already exhausted), setRunning(false), doEmote(36); exhausted = true | NetworkCharacterStats.TrySpendStamina: toast "Bạn đã kiệt sức! …" once, NpcEmote 36, IsExhausted | FIXED (dialog box instead of HUD message, no emote) |
| Farmer.cs:4713 crossing 15 -> global message Farmer.cs.1987 | toast "Bạn bắt đầu thấy mệt." | FIXED (was a dialog box) |
| Farmer.Stamina clamped to [-16, max]; exhausted at <= 0 | NetworkCharacterStats.RestoreVitals (PassOutStamina - 1); PlayerSessionKeeper saves ExactStamina floored, >= -16; server GameStateEndpoints.cs PlayerSession.Validate Stamina >= -16 | FIXED (energy was clamped to 0 and a negative session rejected) |
| Game1.cs:5449 pass out at Stamina <= -15 | NetworkCharacterStats PassOutStamina | MATCH |
| Farmer.cs:6397/6405 setRunning with Stamina <= 0 -> walk only (speed 2) | NetworkCharacterStats.OnlyWalks; CharacterMotor.FixedUpdate scales to walk speed (not on a horse) | FIXED |
| exhausted cleared only by the morning or Muscle Remedy (351, BuffsDisplay) | NetworkCharacterStats.ApplyFood clears on object_351; RestoreStamina no longer clears it | FIXED (any food cleared it) |
| Game1.cs tired icon (191,406) + hover Game1.cs.3747 "Exhausted" | EnergyBarHud hover "Kiệt sức" | FIXED -> VISUAL-CHECK |
| energy bar getRedToGreenLerpColor | EnergyBarHud | MATCH |
| WateringCan.cs:89-101 capacity 40/55/70/85/100 | ToolData / JsonItemCatalog ToolDetails | MATCH |
| WateringCan.cs:105 refill at Water / WaterSource tiles, farm Well, Fish Pond: "slosh" + "glug" 250 ms | PlayerFarmingInteractor.IsRefillTarget (WaterDetector, well, pond), TryUseWateringCan refills first | MATCH |
| 2GameLocation.cs:1077 CanRefillWateringCanOnTile: indoors a "kitchen" Buildings tile drawn 172/257 (FarmHouse1 (5, 4), FarmHouse2 (23, 23), read from the .tbin) | FarmhouseKitchen.IsSink; PlayerFarmingInteractor.IsRefillTarget; a left-click with the can no longer opens the cooking menu | FIXED |
| WateringCan.DoFunction: water spent power+1 a swing wherever it lands | PlayerFarmingInteractor.TryUseWateringCan spends power+1 up front (no longer per watered crop) | FIXED |
| WateringCan.DoFunction: splash sprite 13 on every affected tile, delay 200 + 10n ms, 70 ms x10 | PlayEffect(..., 0.2 + i*0.01) per tile | FIXED -> VISUAL-CHECK (was one splash) |
| WateringCan.cs:158 empty: doEmote(4) + red message 14335, no energy, no swing | ItemUse.cs NpcEmote 4 + toast "Bình tưới đã hết nước." | FIXED (no emote) |
| WateringCan.endUsing "wateringCan" cue while WaterLeft > 0 | TryUseWateringCan | MATCH |
| Farm.performToolAction: the can fills a pet bowl on any affected tile | TryWaterPetBowl on every tile | FIXED (only the target tile) |
| HoeDirt state = 1 on each tile; rain day | WaterArea / WaterFarmCrop; server water-area | MATCH (rain message LEFT in module 1) |
| Hoe.cs:40 "woodyHit" every swing | PlayerFarmingInteractor.TryHoe | MATCH |
| Hoe.DoFunction: weeds on the tile are cut (heavy hitter) before tilling | PlayerFarmingInteractor.CutWeeds (FarmWeed.Hit) at the start of TryHoe | FIXED (hoe ignored weeds) |
| Hoe.cs:78 artifact spot (590): digUpArtifactSpot + makeHoeDirt + "hoeHit" | ArtifactSpotView (hoeHit, dirtyHit) | MATCH |
| Hoe.cs:89 makeHoeDirt + "hoeHit" + sprite 12 (50 ms), sprite 6 when > 2 tiles | TryHoe, SheetAnimationEffect.DirtKick | VISUAL-CHECK (sprite 6 for big areas not checked) |
| Hoe.cs:96 ++DirtHoed; 2GameLocation.cs:10091 checkForBuriedItem Random(x*2000 + y*77 + id/2 + DaysPlayed + DirtHoed): outdoors 3% Clay (330) | FarmLand.cs DigUpBuriedItem / HoeFindsClay (single and area tilling), clay dropped on the ground (FruitTreeDrops); PlayerProgress.DirtHoed | FIXED |
| checkForBuriedItem: Treasure tile property, winter 8% Winter Root/Snow Yam off the farm | /api/game/ground/hoe | FIXED in module 21 |
| Hoe in the mines and other locations (any diggable tile) | client + server allow Farm/Greenhouse only | LEFT (server only stores farm soil) |
| 2GameLocation.cs:9977 digUpArtifactSpot: Random(x*2000 + y + id/2 + DaysPlayed); 20% lost book (102, 770 after 21) not on the Farm; winter 50% (not Desert) 40% 416 else 412; spring 1/16 (not Desert/Beach) 273 x2-5; else location list, amount 1-3 | ForageEndpoints.cs ArtifactSpotFind | FIXED (lost books on the farm, no winter roots / rice / seeds) |
| ObjectInformation field 6 artifact chances per location; Data/Locations field 8 list (clay, seeds, notes) | ArtifactSpotFind 35% artifact from ForageSpawns.ArtifactsOf, else 55% clay / 45% Mixed Seeds | MISSING-DATA (data not in repo: stand-in chances) |
| digUpArtifactSpot: bones 881 x2-5 at Game1.random 20% only with the "guntherBones" mail or Gunther's special order active | none | LEFT (no special orders: the condition can never hold) |
| digUpArtifactSpot: clay entry -> 11% secret note when HasUnlockedAreaSecretNotes (Magnifying Glass) | none | FIXED in module 22 |
| digUpArtifactSpot: clay entry after day 28 -> 10% one Warp Totem 688-690 as well | ForageEndpoints.cs ArtifactSpotFind Totem, DigArtifactSpot grants it | FIXED |
| digUpArtifactSpot: artifact or book -> gainExperience(5, 25); Farmer.cs:1703 returns at once for luck (5) | nothing given (GameProgression.AddExperience ignores 5 too) | MATCH |
| Pickaxe.cs:96 stone: minutesUntilReady -= max(1, upgrade+1) + additionalPower, "hammer", debris 14 | FarmRock / MineRock Hit | MATCH |
| Pickaxe.cs:127 stone break: sprite 47 (gray) / 46 (white) 80 ms, "stoneCrack" | FarmRock / MineRock break | MATCH |
| Pickaxe.cs:178 Boulder object needs UpgradeLevel >= 2, power builds up, "boulderBreak" | FarmResourceClump / FarmRock | MATCH |
| Pickaxe.cs:205 nothing to hit: empty HoeDirt removed; "woodyHit" + sprite 12 (80 ms, alpha fade) | PlayerFarmingInteractor.ChangeSoil clear: woodyHit + SheetAnimationEffect row 12 | FIXED (played "hammer", no puff) |
| Pickaxe hit on a resource: one cue | TryHitResource extra "woodyHit" removed (PickaxeTool plays the cue) | FIXED (two cues) |
| Tree.cs:463 axe damage 1 / 1.25 / 1.67 / 2.5 / 5, health 10, stump 5; "axchop" / "leafrustle" | FarmTree | MATCH |
| Tree.cs saplings / bushes | FarmTree / FarmBush | LEFT (module 3) |
| ResourceClump.cs:71 600 stump h10 axe >= 1, 602 log h20 axe >= 2, 622 meteorite h20 pick >= 3, 672 boulder h10 pick >= 2; dmg max(1, (lvl+1)*0.75); too weak: cue + message | FarmResourceClump | MATCH |
| Axe.cs TreeStump map property -> dialog Axe.cs.14023 | none | LEFT (no map property) |
| MeleeWeapon.Source.txt:376 getAreaOfEffect per swing frame 0-5 (showSwordSwipe each frame, FarmerSprite.cs:1055), DoDamage tiles = corners, edge midpoints and centre of each rectangle; dagger one rectangle | ToolArea.MeleeSwingTiles; PlayerFarmingInteractor.HitResourcesInArc / ClearDeadCropsInArc / HarvestInSwing (every ripe scythe crop on the tiles, one after another) | FIXED -> VISUAL-CHECK (was a circle; the scythe harvested one crop) |
| Grass.cs:243 "daggerswipe" 50 ms after the hit | FarmGrass.Hit | MATCH |
| Grass.performToolAction: Golden Scythe (53) removes 2 weeds of grass a hit | FarmGrass.cs weapon_53 -> 2 | FIXED |
| Grass.cs:303 hay only for a scythe: 0.5 (0.75 golden), seeded uniqueID + x*1000 + y*11, any location, Farm.tryToAddHay needs silo room | NaturalResources.cs CutGrassForHay / HayChance / HayRoll; tool sent by OnlineGameState.Farm.cs + StartupApiClient.ClearNaturalResource; scythe must be in the bag | FIXED (any tool gave hay, farm only) |
| Grass.cs hay HUDMessage("Hay", 178 icon) + rising 178 sprite | OnlineGameState.cs HudToast.ShowItem(object_178) | FIXED -> VISUAL-CHECK (no rising sprite) |
| Utility.cs:6618 Clint: 2000/5000/10000/25000g + 5 bars 334-337; trash can 1000/2500/5000/12500; 2 days | GameStateEndpoints.Services.cs | MATCH |
| Clint upgrade: "parry" cue | NpcShop.Blacksmith.cs (2 places, was "hammer") | FIXED |
| Missing bars message (Tool.cs.14317 family) | Services.cs "Bạn cần 5 thỏi đồng/sắt/vàng/iridium." | FIXED (generic message) |
| Other farmers' swings while exhausted run slow | remote animation at normal speed | LEFT (stamina not synced) |
| Energy is server-checked in the original's single process | client-authoritative stamina | LEFT (architecture) |

Counts: matched 20, fixed 29 (6 of them also to check visually), left 11 (10 LEFT + 1 MISSING-DATA), visual checks 8 (2 VISUAL-CHECK + 6 FIXED -> VISUAL-CHECK).
Tests: Backend/GameBackend.Tests/ToolParityTests.cs (6 tests: clay 3% and dropped where the roll says, DirtHoed counted;
only a scythe in the bag gives hay, off the farm, with silo room; golden scythe 75%; artifact spot branches and the Warp Totem with clay; session
energy down to -16), ArtifactSpotTests updated (a lost book goes to the library).
Checks: check_client Build succeeded; full backend 250/250 passed (twice).
Data from memory: Hay/clay/artifact seeds follow the decompile; the 35% artifact and 55% clay / 45% Mixed Seeds split
stand in for ObjectInformation / Data/Locations (not in repo).

### 3. Trees, fruit trees, stumps, rocks, weeds, debris and resource drops

Round done 2026-12-15. Read Tree.cs, FruitTree.cs, ResourceClump.cs, Bush.cs, Grass.cs, Object.cs (performToolAction,
cutWeed), Debris.cs, Game1.createRadialDebris/createDebris/createMultipleObjectDebris, 2GameLocation.cs (loadObjects Paths
markers, isTileOccupied, OnStoneDestroyed, breakStone). Drops on our side are client-rolled `WorldItemDrop`s picked up through
`/api/game/resources/collect` (server caps per tile); clearing goes through `/api/game/resources/clear`; fruit trees are
server-side (FruitTrees.cs). Rows already covered by module 2 (tree/clump health and tool levels, stone hits, hay, swipe sounds)
are not repeated. Debris kinds: `Debris(type, n, origin, player)` (4 args) is RESOURCE (n items), `Debris(type, n, origin,
player, groundLevel, color)` (6 args) is CHUNKS (flying chips, gone after 600 ms, nothing to pick up);
`createRadialDebris(..., resource: true)` gives exactly n items in four groups, `resource: false` only chips.

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| Tree.cs:369 dayUpdate: 20% a day to the next stage, not in winter (no fertilizer, not CanPlantTreesHere) | FarmDebris.cs FarmDebrisMorning (wild farm trees) | MATCH |
| Tree.cs:391 stage 4 waits while a grown tree (growthStage >= 5, stumps too) is in the 3x3 around | FarmDebrisMorning + GrownTreeNextTo | FIXED |
| Tree.cs:399 stage 0 waits while an object is on its tile | one FarmDebris per tile | MATCH (by construction) |
| Tree.cs:403/410/622 Tree Fertilizer: 100% growth, also in winter, HotPink sprite, TreeFertilizer1/2 messages | none | LEFT (no Tree Fertilizer item yet) |
| Tree.cs:426 a grown tree or stump on the Farm drops a seed at 15% a night, any season: Tree(type, 0) on an open tile -3..+3 | FarmDebrisMorning (FarmTileFree, Spread tiles) | FIXED (spread ran never; map-marker trees do not spread: they have no growth state) |
| Tree.cs:446 hasSeed 5% a day; Tree.shake drops 308+type (Hazelnut 408 for type 2 from fall 14) | CritterShakes.cs TreeHasSeed (squirrel shake) | MATCH |
| Tree.shake by a squirrel on a wild farm sapling or stump gave a seed | CritterShakes.cs: FarmDebris tree must be grown, not a stump | FIXED |
| Tree.cs:130 performUseAction: an untapped tree rustles (maxShake 0, not a stump, stage >= 3, not winter unless pine/Desert) and shake(): pi/128 (bush pi/64), shakeLeft = farmer right of the centre (coin flip in the column); grown: 66% 1-5 leaves, 1% butterflies spring/summer, hasSeed drops the seed; bush: 66% 1-2 leaves; stump: 100 ms jiggle | FarmTree.TryUseAction/UseAction/ShakeTree (action button, NetworkPlayerController.ItemUse); seed from the new /api/game/trees/shake (CritterShakes.cs ShakeWildTree: farmer within 3 tiles, no seed from a tapped tree, once a day per tree); CritterWorld.ShakeTreeButterfliesAt | FIXED |
| Tree.cs:481 axe hit on a grown tree: Debris(12, 1-2, ..., 0, -1) = CHUNKS, no wood | FarmTree.Hit (leaves, axchop, no drop) | MATCH |
| Tree.cs:491/544 every axe blow on a grown tree or bush runs shake(doEvenIfStillShaking): the same leaves, butterflies and hasSeed seed; no "leafrustle" for a grown tree | FarmTree.Hit -> ShakeTree(standing, true) (was 1-4 leaves always and a leafrustle, never a seed) | FIXED |
| Tree.cs:782 performTreeFall: shakeLeft = farmer standing right of the centre at the fall; while falling 1% a tick "leafrustle" | FarmTree.Hit fallDirection from the standing position (was the swaying shakeLeft), FallAndDrop rustle | FIXED |
| Tree.cs:178/190 sway: pi/600 a tick, maxShake -0.001022654 (stage < 5: pi/200, -0.003067962) from the sprite's bottom middle; Tree.draw stump: x + sin(2 pi / shakeTimer) * 3 px | FarmTree.DoShake (saplings and bushes did not move: no pivot; stump wobble 0.18 s) | FIXED -> VISUAL-CHECK |
| Tree.cs:212 fall: createRadialDebris(12, (Forester 1.25 x)(12 + extraWoodCalculator), resource) at +-4 tiles; extraWood = rolls of DailyLuck, Foraging/12.5 twice, LuckLevel/25 | FarmTree.FinishFall + ExtraWood, ForesterBonus (was always 12) | FIXED |
| Tree.cs:252 fall: 5 sap (92) | FarmTree.FinishFall | MATCH |
| Tree.cs:256 fall: Hardwood while Lumberjack (14) and Random < 0.5 | FarmTree.FinishFall (was none) | FIXED |
| Tree.cs:267 fall: Foraging >= 1 and 75%: 1-2 seeds 308+type | FarmTree.FinishFall SeedId (was 0.5% of a seed item that was always null) | FIXED |
| Tree.cs:778/788 Foraging XP 12 for the fall, 1 for the stump | NaturalResources.cs ClearingExperience on /resources/clear (was 7 Foraging per first pick-up of each item on a tile) | FIXED |
| Tree.cs:822 stump: (Forester 1.25 x)(5 + extraWood) wood, 1 sap, 30-40 chips (single-player branch; the multiplayer branch drops 4/5 without extraWood) | FarmTree.OnBreak (was 5 wood, no sap) | FIXED |
| Tree.cs:533 bush (stage 3-4): health 10, axe 2/2.5/3.34/5/10, axchop + leafrustle + upgrade*2..4 chips; performBushDestroy: createDebris(12, Forester 1.25 x 4) wood + 20-30 chips | FarmTree.SetupSapling(stage), ToolDamage, BreakSapling (was health 2, 1-2 wood) | FIXED |
| Tree.cs:588 sprout (1-2): one blow of axe/pickaxe/hoe/blade, "cut", axe "axchop" + 10-20 chips; performSproutDestroy: axe gives one wood at Foraging/10, sprite 17 | FarmTree.CanHarvest, Hit, BreakSapling | FIXED -> VISUAL-CHECK (the hoe never reaches trees: TryHoe only cuts weeds) |
| Tree.cs:607 seed (0): axe/pickaxe/hoe, woodyHit + axchop, sprite 17, seed back with Foraging >= 1 | FarmTree.BreakSapling | FIXED |
| 2GameLocation.cs:12051 Paths 9 -> type 1, 10 -> 2, 11 -> 3 (winter 4/5 = 1/2) | FarmResourceSpawner.Vegetation.cs RegisterVegetation | MATCH |
| Paths 12 palm (6), 31 palm2 (9), 32 mahogany (8), 23 random type 1-3 at stage 2-3 | pine / oak, grown | LEFT (no palm or mahogany trees; map trees have no growth stage) |
| Tree.UpdateTapperProduct: type 1 Oak Resin 725 (7 days), 2 Maple Syrup 724 (9), 3 Pine Tar 726 (5); heavy tapper half | PlacedObjectsView.PlaceSelected variant; Artisan.json trees (tree1 was sent as "maple") | FIXED |
| Tree.cs:473 a tapped tree ignores the axe silently | FarmTree.Hit notice "Hãy gỡ máy chiết nhựa…" | LEFT (helpful notice kept) |
| Tree type 7 mushroom tree (winter stump, spring regrowth, red mushrooms, purple 422, tapper) | none | LEFT (no mushroom tree in the game) |
| Felled map trees and stumps never come back | NaturalResources.cs regrow 14 days (sapling at 7) | LEFT (design: shared public maps would run out of wood) |
| Secret notes from trees/clumps/stones/weeds, Shaving enchantment, DROP_QI_BEANS, Hat 42/40 | none | LEFT (no enchantments, Qi orders; the notes are FIXED in module 22) |
| Tree.cs:207 / FruitTree.cs:197 the fall ends in Random.Next(90, 120) leaves: x tile..tile+3 then +4 tiles (-5 when shakeLeft), a tile above, yVelocity 1.0-3.9 | FarmTree.FallAndDrop (none), FruitTreeActor (24 leaves) | FIXED -> VISUAL-CHECK |
| Leaf: each tick y += 3 - yVelocity px, yVelocity -0.01 to 0, rotation += rate (-0.1..0.09); gone at the tile's bottom edge; sprite (16 + t%2*8, 112 + t/2*8) of the tree's seasonal sheet (fruit tree ((24+season)*16, type*80)) | FallingTreeLeaf (was a 0.8-1.4 s drift with a random spin) | FIXED -> VISUAL-CHECK |
| FruitTree.cs:317 28 days, stages at 21/14/7/0, capped at 28 | FruitTrees.cs FruitTreeMorning, GrowthStageFor | MATCH |
| FruitTree.cs IsGrowthBlocked / isTileOccupied: objects (weeds, stones, twigs), terrain features (grass, trees), clumps, bushes on the 8 tiles; empty hoe dirt and artifact spots exempt; placement refused the same | FruitTrees.cs FruitTreeTileOccupied now counts FarmDebris (and the meteorite's 2x2) | FIXED (map-marker vegetation and bushes are client-only: not counted) |
| FruitTree.cs:345 dayUpdate: a blocked tree that is not grown broadcasts UI:FruitTree_Warning (fruit name) as a global HUD message, only while no HUD message is up | FruitTrees.cs FruitTreeMorning -> Progress.FruitTreeWarning (first blocked tree, the morning's day) -> snapshot; FruitTreeView.ShowGrowthWarning: HudToast.Show when HudToast.IsEmpty | FIXED (wording ours: the string table is not in the project) |
| Object.cs:5279/5284 placing a sapling: Object.cs.13060 (tree within 2 tiles) and UI:FruitTree_PlacementWarning (sapling name) are Game1.showRedMessage (HUD, red X) | FruitTreeView.TryUse: NpcConversation.ShowNotice (a dialogue box) | FIXED (HudToast.ShowError, whatType 3 icon, 5.25 s; placement wording ours) |
| FruitTree.cs:346 +1 fruit a day up to 3 in season / greenhouse; seasonUpdate drops out-of-season fruit | FruitTreeMorning | MATCH |
| FruitTree.shake quality: <= -112 silver, -224 gold, -336 iridium; struck: coal at quality 0 | FruitQuality, FruitDropId | MATCH |
| FruitTree.cs:381 every chop on a grown tree: Debris(12, upgrade*2..4, ..., 0, -1) = chips | FruitTrees.cs ChopFruitTree gave tier*2..4 wood a chop | FIXED |
| FruitTree fall: (Forester 1.25 x) 12 wood + 10 sap; stump (Forester 1.25 x) 5 wood + 1 sap; no XP | ChopFruitTree | MATCH |
| FruitTree.cs:547 stage 3: damage 2..10, createDebris wood while Random < dmg*0.08 + Foraging/200; felled: createRadialDebris(20-30, resource: false) chips only | ChopFruitTree added 20-30 wood | FIXED |
| FruitTree explosion on stage 3: chips only | ExplodeFruitTrees added 20-30 wood | FIXED |
| FruitTree sprout/seed: one blow, axe wood at Foraging/10; blades do nothing | ChopFruitTree (axe/pickaxe/hoe only) | MATCH |
| FruitTree.shake: fruit falls as Debris for the farmer to pick up | ShakeFruitTree: straight into the bag, the rest on the ground | LEFT (design, as module 2 noted) |
| ResourceClump.cs:205 stump 600: 2 Hardwood, Forester +1 at 50%; log 602: 8, Forester 10 | FarmResourceClump.OnBreak (no Forester) | FIXED |
| ResourceClump.cs:221 10% Mahogany Seed (292) | FarmResourceClump.OnBreak; collect accepts object_292 | FIXED |
| ResourceClump.cs:196 stump/log: Foraging XP 25; boulder none | ClearingExperience ("stump", "log", "boulder") | FIXED |
| ResourceClump.cs:254 boulder 672: 15 Stone items, no XP | FarmResourceClump (15) | MATCH |
| ResourceClump.cs:226 meteorite: 6 iridium ore, 6 stone, 2 geodes | Secrets.cs BreakMeteorite | MATCH |
| ResourceClump.cs:185 every blow: createRadialDebris(12 or 14, 4-8 chips) | FarmResourceClump.Hit | FIXED -> VISUAL-CHECK |
| ResourceClump.cs:212/242/283 break: stump/log TAS 23 (4 frames 128x128, 140 ms) + remains (385,1522,127x79) at +49 px fading 0.016 + 4-8 chips of 34; meteorite five row-5 puffs (100/110/80 flipped/90/70 ms) + 6-11 chips of 32; boulder TAS 48 (5 frames 128x128, 180 ms, fade 0.01) + 6-11 chips of 32 | FarmResourceClump.PlayBreakEffects; SheetAnimationEffect.PlayFading (alphaFade) | FIXED -> VISUAL-CHECK |
| 2GameLocation.cs:12088 Paths 16-21 stones, twigs and clumps are placed once and gone for good when broken | FarmResourceSpawner RegisterVegetation kinds stone/twig/log/boulder/stump, /resources/clear regrowDay = int.MaxValue (were rebuilt on every map load) | FIXED |
| 2GameLocation.cs:10276 OnStoneDestroyed (343/450, after day 1): 3.5% Geode (536 after day 60 at 20%, 537 after 120 at 20%), 3.5% Coal (x2 Prospector), 1% Stone | FarmRock.SpawnDrops (were missing); collect accepts farm geodes | FIXED |
| 2GameLocation.cs:10522 breakStone outdoors: one Stone (createDebris 14) and Mining XP 1 | FarmRock base drop; ClearingExperience("stone") (was 5 Mining per first pick-up) | FIXED |
| breakStone: Prospector 5%(1+b) Coal; 5%(1+b) Coal + Mining XP 5, b = DailyLuck/2 + Mining*0.005 + LuckLevel*0.001 | NaturalResources.cs BreakStoneForCoal/StoneCoalRolls on /resources/clear of a stone (seeded x*1000+y+day+id/2): coal dropped by the stone (FruitTreeDrops), +5 Mining on the second roll; FarmRock no longer rolls it | FIXED (LuckLevel buffs unknown to the server: 0) |
| breakStone: the XP roll's TAS 25 (8 frames 64x128, 80 ms, random flip) | FarmRock.SparkleIfCoal once the server's coal shows by the stone | FIXED -> VISUAL-CHECK (a Prospector-only coal sparkles too) |
| Miner (18) +1 ore, Geologist (19) second gem | mine nodes only (no ore on the farm) | LEFT (module 7) |
| Object.cs:945 cutWeed: 50% Fiber, else 5% Mixed Seeds, 2% jumper frog, "cut" | FarmWeed.OnBreak, CritterWorld.AddJumperFrog | MATCH |
| cutWeed colour: 678 (228,109,159), 679 (253,191,46), else Color.Green; row 50 + three 0.75 copies | FarmWeed weedIndex (was always green) | FIXED -> VISUAL-CHECK |
| loadObjects Paths 13-15: getWeedForSeason (summer/winter 674) | FarmResourceSpawner.SpawnWeed(season) (spring weeds all year) | FIXED |
| Weeds need a heavy hitter (axe, pickaxe, hoe, blade) | only AxeTool/PickaxeTool/MeleeWeapon and TryHoe reach FarmWeed | MATCH |
| Object.cs:745 Twig + axe: one Wood item, "axchop", 4-10 chips, sprite 12 (50 ms, random flip) | FarmTwig.OnBreak (was "stumpCrack", no effects) | FIXED -> VISUAL-CHECK |
| No extra drops for Foraging buffs on twigs/stones | WorldResource.SpawnDrops had a Foraging-buff extra item | FIXED |
| Grass.cs:243 only a MeleeWeapon that is not a club (type 2), or a bomb | FarmGrass.CanHarvest (clubs cut grass) | FIXED |
| Grass numberOfWeeds 1-4, one blade a blow (Golden Scythe 2) | FarmGrass.Setup(blades) from FarmDebris Stage (always 3) | FIXED |
| Grass.cs:233 dayUpdate: +1..3 blades a night up to 4, not in winter | FarmDebrisDaily.cs (only growWeedGrass) | FIXED |
| Grass.cs:262 every blow: sprite 28 in (60,180,58) / (110,190,24) / (219,102,58) / Green, 60-100 ms | FarmGrass.Hit, CutColour (no sprite; "harvest" cue at the end) | FIXED -> VISUAL-CHECK |
| Grass.seasonUpdate winter kill, loadSprite rows 0/20/40/80 | FarmDebris.cs, SpawnGrass | MATCH |
| Bush.cs:158 berries spring 15-18 (296), fall 8-11 (410), 1 + Foraging/4, Botanist iridium | DailyEventEndpoints.cs forage, Calendar.json | MATCH |
| Bush.cs:183/361 bloom 50% on load, 20% a day; picked bushes bloom again at 20% a day | DailyEventPlayer.Bloomed: once bloomed, pickable every day of the season | LEFT (no per-bush bloom state on the server) |
| Bush.shake: pi/128, leafrustle 100 ms | FarmBush.Shake | MATCH |
| Bush.isDestroyable: only on some farm types (not Four Corners) and tea bushes | FarmBush cannot be cut | MATCH |
| Game1.cs:9078 createRadialDebris(resource) gives n items in four groups (n/4, (n+1)/4, ...) | WorldItemDrop per item + RadialDebris chips | MATCH |
| Debris.cs:563 CHUNKS vanish after 600 ms; items fly to the farmer within the magnet radius | RadialDebris, WorldItemDrop | MATCH |
| Picking up a Debris gives no experience | /resources/collect gave 7 Foraging / 5 Mining for each first item of a tile a day | FIXED (mine floors keep +5 Mining: module 7) |

Counts: matched 21, fixed 43 (10 of them also to check visually), left 9, visual checks 10 (all FIXED -> VISUAL-CHECK).
Second pass (same day, lead's request): farmer tree shake, fall leaves, clump break sprites, FruitTree_Warning and
placement red messages, breakStone coal XP on the server moved from LEFT to FIXED; new rows for shake-on-hit, fall
direction, sway, Leaf physics and the coal sparkle.
Tests: Backend/GameBackend.Tests/TreeParityTests.cs (7 tests: clearing experience table; XP from clearing, not from picking
up, tree seeds and farm geodes collectable; map stumps and stones stay cleared with 25/1 XP; fruit tree chops give no chip
wood and a stage-3 tree no 20-30 wood; farm debris blocks fruit tree growth and planting; wild trees spread seeds and a grown
neighbour holds stage 4 back; grass gains blades overnight; second pass: the farmer's shake drops the seed only at the
tree, once, never from a tapped tree; breakStone's coal and 5 XP rolled by the server; a blocked fruit tree names its fruit
in the morning). FarmDebrisTests (winter nights may add tree seeds now),
FruitTreeTests (the farm's own grass is cleared first: it now blocks saplings like in the original; the growth test clears
overnight farm debris before each night, since a weed spawned next to the sapling could block it at random).
Checks: check_client Build succeeded; full backend 257/257 passed (twice); the new tests 5 more times in a row.
Second pass: check_client Build succeeded; full backend 260/260 passed twice after the FruitTreeTests fix.
Data from memory: none (all values from the decompiled sources). The texts of UI:FruitTree_Warning and
UI:FruitTree_PlacementWarning are not in the project: the Vietnamese wording is ours.

### 4. Farm animals

Round done 2026-12-15. Read FarmAnimal.cs (ctor, reloadData, pet, dayUpdate, getSellPrice, getMoodMessage, Eat, warpHome,
updatePerTenMinutes, behaviors, findTruffle, makeSound, updateWhenCurrentLocation), MilkPail.cs, Shears.cs, AnimalQueryMenu.cs,
PurchaseAnimalsMenu.cs, AnimalHouse.cs (incubator, feedAllAnimals, addNewHatchedAnimal), Coop.cs, Barn.cs, Object.cs (Auto-Grabber,
incubator, heater), QuestionEvent.cs / Utility.pickPersonalFarmEvent, GameLocation.checkAction (spawned objects). Our animals
are server records (RanchAnimal, FarmAnimals.cs / FarmRanch.cs / CoopBarnEquipment.cs) without a position: the client
(FarmRanchView, FarmAnimalActor) walks them around and reports grazing and digging. Data/FarmAnimals.json in the decompiled
project is empty (`{}`): every species value in RanchShop.json (daysToLay, ageWhenMature, produce, deluxe, drains, price) was
written from memory and only the values the code itself names can be checked (rows marked MISSING-DATA).

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| FarmAnimal.cs:230 ctor: Chicken white/brown 50%; Blue Chicken 25% once event 3900074 (Shane) is seen | FarmRanch.cs BuyRanchAnimal (variant 0/1; never blue) | FIXED (variant 2 at 25% after 3900074) |
| ctor: Cow white/brown 50% | BuyRanchAnimal variants | MATCH |
| ctor: happiness and fullness 255, friendship 0, Name Dialogue.randomName | RanchAnimal defaults; NpcShop.Animals RandomName | MATCH |
| reloadData [0] daysToLay, [1] ageWhenMature, [2]/[3] produce/deluxe, [20]/[21] drains, [24] price | RanchShop.json animals | MISSING-DATA (Data/FarmAnimals not in the project) |
| reloadData: Chicken 176/174 white, 180/182 brown; Duck 442/444; Rabbit 440/446 (stats switch, AnimalHouse hatch ids) | RanchShop.json produce/altProduce/deluxe | MATCH (the ids the code names) |
| reloadData [14] showDifferentTextureWhenReadyForHarvest: "Sheared"+type without produce; baby "Baby"+type (Duck: Baby White Chicken) | RanchOfferView.ArtFor (sheared, baby) | MATCH |
| reloadData [13] harvestType: 0 lay, 1 tool (pail/shears), 2 dig (pig) | RanchOffer.Harvest floor/pail/shears/dig | MATCH |
| [4] sound "none" -> no sound; cues cluck/Cow/goat/sheep/rabbit/pig/Duck/Ostrich, Dinosaur none | FarmAnimalActor.SoundOf (dinosaur none, ostrich "Ostrich") | FIXED (cue names partly from memory: MISSING-DATA for the data column) |
| FarmAnimal.cs:370 pet: from 19:00 an animal that is not moving says TryingToSleep and the menu does not open | FarmRanchView.UseOnAnimal (pet at any hour) | FIXED (wording ours) |
| pet: not yet petted: +15 friendship (+7 after the Auto-Petter), Shepherd/Coopmaster +15 more, happiness += max(5, 40 - drain) | FarmAnimals.cs PettedByHand | MATCH |
| pet: Auto-Petter +8 friendship at dawn | CoopBarnEquipment AutoPet | MATCH |
| pet: doEmote moodMessage 4 -> 12 (angry), wasAutoPet -> 32, else 20 (heart) | UseOnAnimal (always the heart) | FIXED -> VISUAL-CHECK |
| pet: makeSound + Farming XP 5 | PetAnimal (no XP), actor.PlaySound | FIXED |
| pet: already petted -> AnimalQueryMenu (unless holding the Hay 178) | UseOnAnimal -> notice with a description | FIXED (ShowAnimalQuery choices) |
| FarmAnimal.cs:440 pet: a sheep at 900 friendship gets daysToLay 2 (Shepherd -1 in dayUpdate) | CoopBarnEquipment LayInterval (2 days at 900 whether petted or not) | FIXED (only when petted / auto-petted) |
| FarmAnimal.cs:527 dayUpdate: outside with the door shut -> mood 6, happiness / 2 | none | LEFT (animals have no outdoor position at night: always home at 18:30) |
| dayUpdate: outside with the door open -> warpHome and return early | animals always counted inside | LEFT (same reason) |
| dayUpdate: daysSinceLastLay++ | UpdateRanchAnimals sinceLay | MATCH |
| dayUpdate: not petted: friendship -(10 - f/200), happiness -drain*5 | UpdateRanchAnimals | MATCH |
| FarmAnimal.cs:559 wasPet/wasAutoPet reset, daysOwned++ | Petted/AutoPetted false; DaysOwned (new) | FIXED (daysOwned was not kept) |
| dayUpdate: fullness < 200 eats one hay from the house troughs -> 255 | UpdateRanchAnimals hay.RemoveAt(0) | MATCH |
| FarmAnimal.Eat: grazing sets fullness 255 | Grazed flag | MATCH |
| FarmAnimal.cs:686 festival day: fullness 250 at the end of dayUpdate (counts as fed the next night) | UpdateRanchAnimals (hungry without hay) | FIXED (festival night counts as fed) |
| FarmAnimal.cs:591 fed: age++, at ageWhenMature daysSinceLastLay 99 and the sheep has its wool | UpdateRanchAnimals | FIXED (sinceLay 99 was missing; wool kept its quality) |
| fed: happiness += drain * 2 | UpdateRanchAnimals (grazed gave +40) | FIXED |
| fullness < 200: happiness -100, friendship -20 | UpdateRanchAnimals | MATCH |
| lay gate: sinceLay >= daysToLay (Shepherd sheep -1), rand < fullness/200, rand < happiness/70; baby lays nothing | UpdateRanchAnimals, LayInterval | MATCH |
| FarmAnimal.cs:608 rand < happiness/150 fails: default produce, stale quality, sinceLay not reset | PickProduce (all-or-nothing) | FIXED (PickProduce returns Full) |
| FarmAnimal.cs:608 Duck Feather (f + mood)/4750 + AverageDailyLuck + LuckLevel*0.01 | PickProduce (no luck) | FIXED (DailyLuck of the morning; LuckLevel buffs 0) |
| FarmAnimal.cs:610 Rabbit's Foot (f + mood)/5000 + luck + LuckLevel*0.02 | PickProduce | FIXED (same) |
| FarmAnimal.cs:628 others: (f + mood)/1200 at friendship >= 200, deluxe != -1 | PickProduce | MATCH |
| mood term: happiness > 200 -> h*1.5, <= 100 -> h-100, else 0 | PickProduce | MATCH |
| FarmAnimal.cs:630 quality c = f/1000 - (1 - h/225) (+0.33 Coopmaster/Shepherd): >= 0.95 & r < c/2 iridium, r < c/2 gold, r < c silver | ProduceQuality, RanchQualityBonus | MATCH |
| produceQuality is kept on the animal (stale on a failed roll) | quality rolled fresh each lay | FIXED (ProduceQuality field) |
| harvestType 1: currentProduce = the new roll (an uncollected milk is replaced; a baby's roll is none) | UpdateRanchAnimals kept the old produce | FIXED |
| harvestType 0: Auto-Grabber in the house first, else dropped on the animal's tile when free | AutoGrab, DropInRoom (random free tile of the produce area) | LEFT (animals have no tile indoors either) |
| moodMessage: fullness < 30 -> 4, happiness < 30 -> 3, < 200 -> 2, else 1 | Mood (new) | FIXED |
| fullness -> 0 at the end of the night | Grazed reset | MATCH |
| FarmAnimal.cs:691 getSellPrice = price * (f/1000 + 0.3) | none (animals could not be sold) | FIXED (/api/game/ranch/sell, AnimalSellPrice) |
| AnimalQueryMenu.cs:250 sell: confirm, Money += price, newRecipe + money sounds, animal removed | FarmRanchView ShowAnimalQuery/SellAnimal | FIXED |
| hatch-only animals' price ([24]: Void/Golden Chicken, Dinosaur, Ostrich) | RanchShop.json sellPrice 800/800/1000/1000 | MISSING-DATA (from memory) |
| AnimalQueryMenu.cs:97/322 allowReproduction toggle for grown barn animals that CanHavePregnancy (not the Ostrich) | /api/game/ranch/breed, ToggleReproduction | FIXED |
| AnimalQueryMenu.cs:466 age (daysOwned + 1)/28 + 1 months, AgeBaby | Describe | FIXED (was "n ngày tuổi") |
| AnimalQueryMenu.cs:71 parent name when parentId is set | Describe (Parent field) | FIXED |
| AnimalQueryMenu.cs:478 hearts: full when f > (i+1)*195, half at f/200 when f % 200 >= 100 | Describe "x[,5]/5 tim" | FIXED (was f/200 full hearts) |
| FarmAnimal.cs:701 getMoodMessage: NewHome (baby / adult), Hungry1/2 by (day + id) % 2, DisturbedByDog, LeftOutside, Happy/Fine/Sad by happiness | MoodMessage | FIXED (dog and left-outside lines unused; wording ours) |
| AnimalQueryMenu.cs:140/287 name text box: on closing the typed name is taken when not empty and no other animal has it (areThereAnyOtherAnimalsWithThisName), else the old name stays silently; not drawn for harvestType 2 (the pig) | /api/game/ranch/rename RenameAnimal (purchase rules: 1-18 safe characters, other animals' names ignoring case); FarmRanchView query "Đổi tên" (none for the pig), errors ignored | FIXED (was missing; case-insensitive like our purchase check) |
| AnimalQueryMenu.cs:205/332 move home: smallSelect, the farm without the farmer, ChooseBuilding prompt, OK bottom right; a building whose type contains the animal's (any Coop / any Barn, any level): BuildingFull, AlreadyHome, else CantLiveThere (red messages, that order); success: makeSound, HomeChanged green HUD | /api/game/ranch/rehome MoveAnimalHome (same order, products stay); AnimalHomePicker.cs (ShowCutaway Farm, pan at the screen edge, building tint, OK / Escape) | FIXED -> VISUAL-CHECK (wording ours) |
| Utility.pickPersonalFarmEvent: only when no farm event; 50% QuestionEvent(2) | GameStateEndpoints night hook, AnimalBirthNight; Secrets.RandomFarmEvent returns whether one ran | FIXED (no births before) |
| QuestionEvent(2): Big/Deluxe Barns not full, rand < animals * 0.0055, random animal grown + allowReproduction + CanHavePregnancy | AnimalBirthNight | FIXED |
| AnimalBirth message, NamingMenu, addNewHatchedAnimal (parent's type, parentId) | PendingBirth, /api/game/ranch/birth, AnimalBirthPrompt.cs | FIXED (wording ours) |
| the other 50%: SoundInTheNightEvent(2), wild dogs, needs animals outside at night | none | LEFT (no animals outside at night) |
| FarmAnimal.Eat (outside): grass reduceBy coop 2 / barn 4 blades; happiness 255, friendship +8 unless mood 5/6 or raining | GrazeAnimal wrote NaturalResources only (farm grass is FarmDebris): the tuft never shrank | FIXED |
| behaviors: leaves the house when the door is open, before 16:30, not raining or winter, 0.002 a tick, no farmer inside | FarmRanchView OutsideFrom (8:00) | FIXED (from 6:00; one by one leaving LEFT: no positions) |
| updatePerTenMinutes: back home from 17:00, warpHome at 18:30 | FarmRanchView | MATCH |
| updatePerTenMinutes indoors in winter: heater / drain | CoopBarnEquipment night ticks | MATCH |
| updatePerTenMinutes outdoors (happiness by weather / evening) | none | LEFT (no outdoor ticks at night) |
| updateWhenCurrentLocation: sounds 0.001 a tick for an adult on screen | FarmAnimalActor (fixed interval) | FIXED -> VISUAL-CHECK |
| makeSound: pitch 1200 +- 200 | FarmAnimalActor.PlaySpeciesSound | FIXED |
| from 20:00 asleep: frame coop 16 / barn 12; emote 24 (sleep) at 0.002 a tick | FarmAnimalActor (walked all night) | FIXED -> VISUAL-CHECK |
| walk speed and frames | FarmAnimalActor (UI audit) | MATCH (kept) |
| FarmAnimal.cs:963 pig dig: outside, not raining/winter, currentProduce set, adult, 0.0002 a tick | FarmAnimalActor dig timer; DigTruffle limited by a daily count | FIXED (needs Produce; geometric delay) |
| dig animation: dirtyHit at 450 / 900 / 1350 ms | FarmAnimalActor.DigSounds | FIXED -> VISUAL-CHECK |
| FarmAnimal.cs:1139 findTruffle: truffle in front of the pig; keeps digging while rand <= f/1500, else currentProduce = -1 | DigTruffle (tile ahead from the client) | FIXED |
| the truffle is a spawned object: Botanist iridium, else gold Foraging/30, silver Foraging/15, Foraging XP 7, Gatherer 20% double +7 | CollectRanchProduct (plain truffle, no XP) | FIXED |
| spawned object in an AnimalHouse (eggs, wool on the floor): Farming XP 5, no Gatherer | CollectRanchProduct | FIXED |
| MilkPail/Shears: -4 stamina on every use | none | FIXED |
| MilkPail.cs:99 success: +5 friendship, Farming XP 5, "coin" | HarvestAnimal (+5, no XP), "Milking" after the reply | FIXED |
| MilkPail.beginUsing success: emote 20 and "Milking" at once; Shears.DoFunction "scissors" on every use (success or not), no emote; farmer pose 287+ / 283+ facing | UseAnimalTool + PlayerAnimationController Milk/Shear (the shears had the heart and no snip on a miss) | FIXED -> VISUAL-CHECK |
| MilkPail.cs:71 failure: fishingRodBend at 300 and 1200 ms, line after 1 s (14175 wrong animal, 14176 baby, 14177 nothing); Shears.DoFunction: no rod bend, the line at once (14245 / 14246 / 14247) | UseAnimalTool PailMissed / ShearsDone (wrong animal now answers too) | FIXED (wording ours) |
| MilkPail.cs:56 a grown animal holding produce for another tool: MilkPail.cs.14167 red message when it has a tool (the sheep), nothing otherwise; full bag: Crop.cs.588 red message | UseAnimalTool HudToast.ShowError | FIXED (wording ours) |
| Tool button = Tool.beginUsing on the animal in front, action button = FarmAnimal.pet / the query menu whatever is held | TryInteract(useTool: !interaction): the pail/shears swing on a cow milked, the action button pets (was: the matching tool always harvested, a wrong animal was petted) | FIXED |
| MilkPail/Shears with no animal in front: the pose and 4 energy (DoFunction) all the same; pail fishingRodBend at 300/1200 ms, shears "scissors"; no line; who.CanMove false during the pose | NetworkPlayerController.ItemUse -> FarmRanchView.SwingAnimalTool (did nothing: the tools have no use animation) | FIXED |
| Coop/Barn capacity 4 / 8 / 12 | LevelOn * 4 | MATCH |
| Deluxe Coop/Barn feedAllAnimals after the night | UpdateRanchAnimals level >= 3 | MATCH |
| animal door: coop -2/+2 px a tick to -52, barn -3/+2 to -76 | AnimalDoorView (one speed) | FIXED -> VISUAL-CHECK |
| Object.cs incubator: 174/176 white (still 50% brown), 180/182 brown, 107 dinosaur, 289 ostrich, 305 void, 442 duck, 928 golden; full house message | CoopBarnEquipment hatch | MATCH |
| Object.cs Auto-Grabber 165 collects lay produce and pail/shears produce in the morning | CoopBarnEquipment AutoGrab | MATCH |
| Object.cs Heater: no winter drain | CoopBarnEquipment | MATCH |
| PurchaseAnimalsMenu prices (price*2): chicken 800, cow 1500, goat 4000, duck 1200, sheep 8000, rabbit 8000, pig 16000 and the building required | RanchShop.json price/level | MATCH |
| PurchaseAnimalsMenu: choosing a house plays the animal's sound (pitch 1200 +- 200); duplicate name red message; no purchase jingle | NpcShop.Animals ("smallSelect", "purchase") | FIXED |
| isMale (rabbit/pig by id), swimming ducks, following/pushing the farmer, Game1.stats counters | none | LEFT (cosmetic / no stats screen) |

Counts: matched 26, fixed 48 (7 of them also to check visually), left 6, missing data 2, visual checks 7.
Follow-up (same day, lead's request): rename and move home (server-validated), the pail/shears swung at nothing, and the
pail/shears details found while checking (shears snip and lines, MilkPail.cs.14167, full bag, tool vs action button).
Tests: Backend/GameBackend.Tests/AnimalParityTests.cs (10 tests: petting and milking give 5 Farming each and milking +5
friendship; grazing shrinks the FarmDebris tuft by 2/4 blades and gives happiness 255, +8 friendship; hay adds drain*2, a hungry
night sets mood 4 and daysOwned counts, the Egg Festival night counts as fed; old milk replaced by the night's roll and a calf's
cleared; sheep regrow in 2 days only when petted at 900; pigs dig only with their truffle, it is foraged on pick-up (Botanist,
7 Foraging); a coop floor egg gives 5 Farming; selling pays price*(f/1000+0.3) and only barn animals toggle breeding; a pending
birth is named into the parent's barn; no blue chicken without event 3900074). CoopBarnEquipmentTests and FarmRanchTests unchanged and passing.
Checks: check_client Build succeeded; full backend 270/270 passed twice. Follow-up: AnimalParityTests +2 (rename: taken name,
empty, 19 characters and away refused, own name in another case accepted; move home: CantLiveThere, BuildingFull, AlreadyHome
in that order, a smaller coop of the same type accepted once it has room, the laid wool stays); check_client Build succeeded;
full backend 272/272 passed twice. A first full run failed once in GameProgressTests.CropsOnlyGrowAfterWateredGameDay (an older test): the random night fairy (1% a night) ripened its crops. Fixed at the source: "Game:RandomNightEvents" (GameStateEndpoints night hook; default on, off in the "Testing" environment and set false by DatabaseTestServer) gates RandomFarmEvent and AnimalBirthNight; the admin night_event command and the leaderboard fairy are not gated. The FarmDebrisTests meteorite exclusion is gone; full backend 272/272 passed three times.
To check in Unity: animal door speeds (coop slower than barn opening), sleeping frames and the sleep emote after 20:00, ambient
animal sounds (rare, random pitch), the pig's three dirtyHit sounds and the truffle on the tile ahead, the milking/shearing pose,
the 4 energy and the fishingRodBend fail sounds, the petting emotes (angry after a hungry night, the Auto-Petter's 32), the query
choices box (age, parent, hearts, mood, sell confirm, breeding toggle), the birth notice and naming box the morning after a
birth, no teleport or lost heart after petting (actors are now keyed by sprite, not by produce), animals outside from 6:00.
Follow-up checks: the move-home farm view (prompt, OK button, tint, edge panning, back to the coop afterwards), the rename
text entry, the pail/shears swung at nothing (pose, energy, rod bends / snip) and on the wrong animal (line or red message).
Data from memory: every Data/FarmAnimals value in RanchShop.json (the decompiled data file is empty), the hatch-only sell
prices and the sound cue names. Strings\FarmAnimals, Strings\UI:AnimalQuery_*, Strings\Events:AnimalBirth and the tool
failure strings are not in the project: the Vietnamese wording is ours.

### 5. Pets and horse

Round done 2026-12-15. Read Pet.cs (all), Cat.cs, Dog.cs, Horse.cs, Buildings/Stable.cs, Farmer.cs (setMount, showRiding,
getMovementSpeed, warpFarmer, passOutFromTired, collideWith), Game1.cs (ShouldDismountOnWarp, warpFarmer, 2600/2800, newDay
pet bowl, pressUseToolButton / pressActionButton for a rider), GameLocation.checkAction / checkForEvents / playTerrainSound,
Building.doAction, Farm.cs (petBowlPosition, performToolAction, DayUpdate, GetPetStartLocation), FarmHouse.resetSharedState,
FarmerTeam.OnRequestPetWarpHomeEvent / OnRequestHorseWarp, Event.cs (catQuestion, answerDialogue "pet", namePet),
Utility.recursiveFindOpenTileForCharacter, InventoryPage.draw, AnimatedSprite.animateOnce / FarmerSprite.AnimationFrame.
Our pet is server progress (MilestoneProgress: kind, breed, name, friendship, petted day, bowl day) with a client actor
(PetActor) placed by MilestoneWorldView; the horse is HorseState (StableHorse.cs) with HorseRider / HorseWorld / HorseArt.
Notes: 1.5 has no pet gifts, no pet friendship decay and no pet hearts anywhere (all 1.6); the Horse Flute IS in the 1.5
source (FarmerTeam.OnRequestHorseWarp, Utility.GetHorseWarpRestrictionsForFarmer, object 911), so it was kept. Data/Events/Farm
(the pet event's own preconditions and script) and Strings\Characters / Event.cs.17xx are not in the project.

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| Pet.cs:254 checkAction: once a day per farmer (lastPetDay), +12 once a day (grantedFriendshipForPet), max 1000 | MilestoneEndpoints.cs PetThePet, CutsceneDirector.PetThePet | MATCH |
| Pet.cs:270 doEmote(20) and playContentSound: Cat "cat", Dog "dog_pant" and again after 400 ms | PetActor.Petted | MATCH |
| the pet is an NPC of the Farm or the farmhouse: petted where it is | PetThePet accepted from any map | FIXED (farmer on Farm or FarmHouse) |
| Pet.cs:221 GrantLoveMailIfNecessary: PetLovesYou global message once at 1000 (mail petLoveMessage) | CutsceneDirector.PetThePet notice when crossing 1000 (friendship never falls, so once) | MATCH (wording ours) |
| Pet.cs:194 dayUpdate: on the Farm with petBowlWatered +6 (max 1000) and the bowl emptied; raining: warped indoors first, no bonus | PetMorning (rain yesterday or watered yesterday, not raining today) | MATCH |
| Pet.dayUpdate: no daily friendship loss | none | MATCH (test) |
| gifts left by a pet at 1000 friendship | none | MATCH (1.6 only) |
| Farm.cs:804 performToolAction: a watering can with water on tile 1938 fills the bowl | WaterPetBowl took any request from the Farm | FIXED (within 8 tiles of the bowl; the can's water is not known to the server) |
| Game1.cs:7146 newDay after DayUpdate: rain fills the bowl for the day | MilestoneWorldView.BowlWatered (raining today) and PetMorning (rain yesterday) | MATCH |
| NPC.cs:5166 / Farm.resetLocalState: the spouse fills the bowl | none | LEFT (no marriage system) |
| Farm.cs:109 the bowl is map tile 1938 / 1939 found on the Buildings layer | our Farm.tbin is the 1.6 map (no tile 1938): the 1.6 Pet Bowl building, 2x2 at the default (53, 7) | LEFT (map) |
| Farm.cs:219 GetPetStartLocation (bowl.X - 1, bowl.Y + 1); warpCharacter puts Position on the tile, so the 96 px box centres on its right edge | PetActor at TileCenter(52, 8) | FIXED -> VISUAL-CHECK (PetActor.StandingOnTile, also indoor spots) |
| Pet.dayUpdate rain / FarmHouse.resetSharedState and Farm entry from 20:00: indoors; nothing for snow or winter | MilestoneWorldView (raining or >= 2000) | MATCH |
| Pet.cs:140 warpToFarmHouse from 20:00 (not a new-day warp): a cat 75% (any pet 5%) asleep on the farmer's bed at bed spot + (-1, 0), drawn 112 px lower, farmer passes through, off the bed once awake | always a floor spot | FIXED -> VISUAL-CHECK (PlacePetIndoors onBed, PetActor collider off, sort offset) |
| Pet.cs:161 otherwise 30% two below the bed, 50% beside a random rug (furniture type 12), else random, 50 tries, then the Farm | TryFindHouseSpot (no rug choice); when 50 tries fail the pet is shown on the Farm at its start tile (52, 8) facing down for that day/night (MilestoneWorldView.petOutsideKey) | LEFT (rug choice: furniture types are not known to the client; the Farm fallback is FIXED, but the farm only learns of it once the farmhouse has been entered) |
| Pet.cs:81 behaviorOnFarmerLocationEntry: before 20:00, 50% asleep when the farmer arrives | outdoors always walking | FIXED |
| Pet.cs:390 behavior 1: frames 28 / 29, 1000 ms, flipped half the time | no flip | FIXED |
| Cat.cs:135 / Dog.cs:149 behavior 1: wakes 0.1% a tick before 20:00, indoors and out | outdoors woke at once | FIXED |
| Cat.cs:137 / Dog.cs:151 asleep: doEmote(24) 0.2% a tick | none | FIXED -> VISUAL-CHECK |
| Pet.cs:344 RunState: from 20:00 asleep once no animation plays | slept at once, even mid-animation | FIXED |
| walk: speed 2, 175 ms frames, random facing for a new walk | PetActor.Walk | MATCH |
| Pet.cs:410 GetBoundingBox 96 x 32 | collider 1.2 x 0.45 tiles | LEFT (kept smaller so the pet does not stick in the yard) |
| Cat.cs:171 walking, 1%: Next(4) == 3: facing up/down sit, sideways flop 85% else leap | PickRestingBehavior | MATCH |
| Cat.cs:86 sit 16-19 (hold), frame 18; 1%: 2/6 stand up (17, 16, 0 at 200 ms), 2/6 lick, 2/6 blink | WhileSitting, SetBehavior | MATCH |
| Cat.cs:44 lick: 19-23 then 1-5 more licks (21, 22, 23 at 150 ms), Cowboy_Footstep on each 22 | one lick | FIXED |
| Cat.cs:26 blink: 45% 200 ms else 1-9 s; a quick blink meows ("cat") with a 200 ms shake 20% of the time | 50%, no meow, no shake | FIXED (shake: +-1 screen px) |
| Cat.cs:103 flop 24-26 then 27 for 8-30 s, thudStep | SetBehavior Flop | MATCH |
| Cat.cs:113/208 leap: 24 for 800 ms starts Character.jump ("dwop", 8 px a tick, gravity 0.5), 4 px a tick sideways while in the air | frames only | FIXED -> VISUAL-CHECK |
| Cat: meows only from a blink or when petted | 10% "cat" on every new walk | FIXED (removed) |
| Dog.cs:220 walking, 1%: Next(7 + 1 on the Farm): 4/5 sit (facing down) or lie sideways, 6/7 sprint | Range(0, 8) indoors too | FIXED |
| Dog.cs:276/129 sprint: left or right, 1-3.5 s, speed 6, dog_bark, 32-34 loop, hitGround = playTerrainSound | thudStep for every surface | FIXED (GameLocation.TerrainSoundAt, Back Type, no memory) |
| Dog.cs:192 sit, 1%: 2/4 stand up, pant 18/19 with 7-19 more pants, close eyes 27 (30% 500 ms, else 2-15 s) | two pants | FIXED |
| Dog.cs:157 lying sideways (50): the farmer within 2 tiles makes it wag (120 ms frames) | none | FIXED |
| Dog.cs:171 lying, 1%: Next(7): get up (23-20), bark (26 for 500 ms, dog_bark, 500 ms shake), wag (31/23 + 2-5 more, 200 ms, thump), 3-4 sit on (23 for 2-6 s), else pant 24/25 + 5-14 more | bark only a sound, 3-4 showed the bark frame, short wag and pant | FIXED -> VISUAL-CHECK |
| Dog.cs:344 pantSound only within 5 tiles; AnimatedSprite: setCurrentAnimation runs no first-frame action, a run ending without Pet.hold goes back to the old frame | first frame's sound played, last frame kept | FIXED |
| Pet.cs:423 emote 96 px (dog 112) above Position | PetActor emote offset | MATCH |
| Pet.cs:331 flip facing left on frames >= 16, or the animation frame's flip | PetActor.Draw | MATCH |
| Pet.getPetTextureName: Animals\cat / dog + whichBreed (Farmer.whichPetBreed from CharacterCustomization) | breed ignored (always cat / dog) | FIXED (MilestoneProgress.PetBreed, MilestoneSprites.PetSheet, catBreeds / dogBreeds) |
| GameLocation.cs:10984 Farm events on arrival; the pet event's own preconditions are in Data/Events/Farm | Milestones.json: Farm, 6:00-11:00, clear, 1000g earned | MISSING-DATA (kept) |
| GameLocation.cs:10984 fallback: DaysPlayed >= 20, no pet, not rejectedPet: the pet event plays on any arrival, any hour or weather | none | FIXED (or-condition in Milestones.json, server GameDay >= 20) |
| Event.cs:1587 catQuestion: a yes / no for the farmer's own kind (catPerson); Event.cs:9470 Cat / Dog with whichPetBreed | a free dog / cat / decline choice; the cutscene drew a cat for a dog farmer | FIXED (choice "adopt" resolved by the server from Farmers.Pet / PetBreed; UnityCutsceneStage kind) |
| Event.cs:9349 declining adds rejectedPet: never asked again | Seen "pet_adoption" on decline | MATCH |
| Event.cs:9346 NamingMenu default Event.cs.1794-1797 (by gender and kind) | "Milo" | LEFT (strings not in the project) |
| Marnie's friendship from the event script | +50 | MISSING-DATA |
| NetString FilterDirtyWords on the pet's name | FarmerNames.IsSafeText, 1-20 characters | MATCH |
| InventoryPage.cs:693 the pet's Cursors icon (by breed) and name, then the horse icon (193, 192) and horseName; no hearts | breed 0 icon, five pet hearts, no horse | FIXED -> VISUAL-CHECK |
| Pet.behaviorOnFarmerPushing: pushed aside after 100 ticks of pushing | solid body | LEFT (cosmetic) |
| Farmer.cs:5607 riding speed 2 + 4.6 whatever walking / running / exhaustion / crop slowdown | HorseRider RidingSpeedFactor, CharacterMotor (OnlyWalks and TemporarySpeedBuff skipped when Mounted) | MATCH |
| Horse.cs:405 checkAction needs canMove; owner of an unnamed horse names it first (no mount that press) | HorseWorld.TryInteract, AskName | MATCH |
| Horse.cs:384 nameHorse: villager name + " ", HorseNamed chat line, newArtifact | NameHorse, WorldAnnouncements | MATCH |
| Horse.cs:438 a held hat goes on ("dirtyHit"); a worn hat comes off as item debris | HatHorse drops the old hat on the ground at the horse tile (FruitTreeDrops, the server-checked ground-item path: shown by FruitTreeView, picked up within reach through /api/game/fruit-trees/pickup, cleared at dawn like other drops) | FIXED |
| Horse.cs:506 hat offsets by hat and frame, head over a rider facing down | HorseArt.HatPlacement / Head | MATCH |
| Horse.cs:456 mount: synchronizedJump 6, "dwop", 4 px a tick toward the horse, on as the jump lands | HorseRider.MountRoutine | MATCH |
| Farmer.showRiding 113 / 106 / 107, xOffset, bounce by the horse's frame | HorseRider.PoseFarmer | MATCH |
| Utility.cs:8584 recursiveFindOpenTileForCharacter(rider, l, tile, 8): 8 tiles dequeued, neighbours up, right, down, left | breadth-first to depth 8, down, right, up, left | FIXED |
| Horse.cs:482 hop onto a tile closer than 2, else get off in place; the horse follows only when it fits | HorseRider.Dismount | MATCH |
| GameLocation.cs:4830 a rider's action: villagers answer; doors and other map Action tiles come after mount.checkAction (dismount); Building.doAction false for a rider | a rider could open doors | FIXED (the press gets the farmer off) |
| outdoor shop counters handled by location overrides before the dismount (cart, night market) | NpcShop.TryOpen for any counter | LEFT (counters indoors cannot be reached on a horse; overrides differ per location) |
| Game1.cs:8166 ShouldDismountOnWarp outdoors -> indoors (houses, mines): the horse waits at the door; outdoors -> outdoors it comes along with the warp offset | HorseRider.BeforeWarp / NoteWarp | MATCH |
| Game1.cs:5022 dismount at 2:00 and when passing out; events dismount | HorseRider.Update | MATCH |
| Stable.cs:40 grabHorse each morning at (tileX + 1, tileY + 1); Horse.dayUpdate faces left | HorseMorning | MATCH |
| Stable.cs:83 intersects: only the bottom row's middle two tiles are open | HorseWorld.DecorateStables | MATCH |
| Horse.cs:260 OnMountFootstep is the start action of the 2nd-4th walking frames | hoof when leaving those frames (70 ms late) | FIXED |
| Horse.cs:319 PerformDefaultHorseFootstep by the Back Type under the rider: Stone stoneStep, Wood woodyStep, else thudStep | the farmer's footstep cue (kept the last surface on untyped tiles) | FIXED (GameLocation.BackSurfaceAt) |
| Horse.cs:199 unridden, not facing down: fidget 0.2% a tick (25 / 21-24 frames) | HorseAnimator.MaybeFidget | MATCH |
| Horse Flute (911): FarmerTeam.OnRequestHorseWarp, warp restrictions | FluteHorse, HorseWorld.TryFlute (no Qi room: admin gives it) | MATCH |
| Farmer.collideWith: squeezeForGate on fences | HorseRider.FixedUpdate | MATCH |
| Stable.performActionOnDemolition / demolishStableEvent: the rider gets off, a new stable brings a new horse with the old name | EnsureHorse, HorseWorld.Adopt | MATCH |
| NPC.cs:1613 no gifts from a rider | RidingAction never gives | MATCH |

Counts: matched 35, fixed 28 (6 of them also to check visually), left 7, missing data 2, visual checks 6.
Tests: Backend/GameBackend.Tests/PetHorseParityTests.cs (3 tests: Marnie offers the created kind and breed and from day 20
comes at any hour without the 1000g; petting refused from town and accepted in the farmhouse, the bowl refused from far away;
no overnight friendship loss and a filled bowl adds 6 up to 1000). MilestoneTests now waters the bowl from in front of it. StableHorseTests: a hat swapped in drops the old hat
on the horse tile (not in the bag); picking it up is refused from far away and works within reach.
Checks: check_client Build succeeded; full backend 275/275 passed twice (follow-up: one unrelated random failure in
TreeParityTests.WildTreesSpreadSeedsAndAGrownNeighbourHoldsBackStageFour on one run, since made deterministic: the farm is reset to just the two trees every night, up to 120 nights; 30/30 alone, full 275/275 twice).
To check in Unity: the pet half a tile right of before (start tile and indoor spots); a cat on the bed after 20:00 (drawn over
the bed, the farmer walks through, off the bed when it wakes); Zzz emote while asleep; sleeping frames flipped at random;
the pet asleep on arrival half the time and waking slowly; the cat leap (jump with dwop, two tiles sideways), licks, blink
meow with shake; the dog lying sideways (wag when close, bark frame 26 with shake, long pants), sprint thumps per surface;
the breed sheet (cat1/cat2, dog1/dog2) and the breed icon on the inventory page, the horse icon and name there, no hearts;
the pet event: yes / no for the created kind, the right sprite in the cutscene, and from day 20 at any hour; on a horse a
door press gets the farmer off, hooves on the 2nd-4th frames, stone/wood/thud per tile; dismount hop spot near walls; a swapped horse hat lying on the ground and picked up; the pet on the farm at its
usual spot on a day its indoor spot search failed.

### 6. Fishing

Round done 2026-12-15. Read FishingRod.cs (all), BobberBar.cs (all), GameLocation.getFish, the getFish overrides of Town,
Forest, Mountain, Beach, BeachNightMarket, Sewer, Desert, Woods, Railroad, Farm, Submarine and MineShaft (+ getMineArea),
Farmer.caughtFish / PlayFishBiteChime / foundArtifact, Utility.getFishShopStock, TemporaryAnimatedSprite.update.
Ours: server Fishing/GameStateEndpoints.Fishing.cs (start/catch/treasure/attach), FishingRodGear.cs (gear, size/quality,
XP), FishChooser.cs + FishLocations.cs (getFish), FishingTreasureRules.cs / Service, FishPonds.cs (pond catch), GameProgression
(RecordFish); client Fishing/FishingController.cs, BobberBarMinigame.cs, FishingHud.cs, Treasure/*, Gear/FishingRodGear.cs.
Data: Fish.json in the repo is the 1.6 file (14 fields; numbers may differ from 1.5); Data/Locations is stripped ("{}"), so
the per-map fish lists in FishLocations.cs stay MISSING-DATA (reconstructed earlier).

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| FishingRod.beginUsing:1175 no cast at stamina <= 1 (emote 36) | FishingController.StartCharging notice | MATCH |
| tickUpdate:1491 cast power +0.001/ms, bounces 0..1, SinWave pitch 2400 x power, release starts the cast | UpdateCharging PingPong, chargeTone | MATCH |
| doStartCasting:1878 "button1", 350 ms castingChosenCountdown, power > 0.99: "MAX" sprite + "crit" after 200 ms | 220 ms wait, no button1 | FIXED (button1, 350 ms, then "cast") |
| tickUpdate:1431 sideways distance max(128, power x (added + 4) x 64) - 8 px; up/down max(128, power x (added + 3) x 64); added 0/1/2/3/4 at level 0/1/4/8/15 | Lerp(2, 3.5 + added, power) both ways | FIXED |
| tickUpdate:1433/1455 cast flight: gravity 0.005 px/ms^2, launch speed and flight time by formula (x1.05, up x1.05 again) | fixed 0.55 s sine arc | FIXED -> VISUAL-CHECK (CastFlight) |
| DoFunction:327 stamina 8 - 0.1 x level per cast, not in events | TrySpendStamina(ToolStaminaCost(8, level)) at the throw | MATCH |
| distanceToLand:516 clearWaterDistance (rings to 11 wide, else 6) - 1 | LocationWaterMap.ClearWaterDistance (module of the water map) | MATCH |
| DoFunction:341 splash spot: bite time / 4, cyan animation 10; getFish depth +1 and potency +0.4 (bobber - 80 rect) | FishSplashSpot.Covers, /4, cyan, WaterDepth + 1 | MATCH (potency unused by getFish) |
| DoFunction:336 landing "dropItemInWater" + TAS 28 | cast landing | FIXED (was played on every bob) |
| calculateTimeUntilFishingBite:487 Random(600, 30000 - 250 x level - 5000 Spinner / 10000 Dressed Spinner); first cast x0.75; bait x0.5, Wild Bait x0.75 more; min 500 ms | 0.5-12 s scaled window, no level, no first-cast, no Wild Bait | FIXED (FishingRodGear.BiteSeconds) |
| calculateTimeUntilFishingBite:481 a Fish Pond with fish bites after FISHING_MILLISECONDS | FishPondView.BiteWait | MATCH |
| tickUpdate:1613 nibble window maxTimeToNibble 800 ms; missed: new wait without the first-cast factor | 1.0 s window | FIXED |
| tickUpdate:1611 PlayFishBiteChime "fishBite" (bite chime option 0) | GameAudio "fishBite" | MATCH |
| tickUpdate:1615 "!" Cursors (395,497,3,8) at standing - 136 px, scale 5 -0.01/tick, rise 0.5 px/tick, alpha -0.02/tick, shake 1 fading | pulsing "!" at +1.55 tiles, only while biting | FIXED -> VISUAL-CHECK |
| draw:909 bob every 1500-3500 ms (first 2000): "waterSlosh" + ripple, "bob" 10% | every 2.5-4.5 s, "dropItemInWater" | FIXED |
| draw:918 nibbling: jumps every 25-75 ms by +-5 px and scale +-0.2, splash 5% | 0.65 s splashes, small jerk | FIXED -> VISUAL-CHECK |
| tickUpdate:1563 bobber.Y += 0.1 sin(ms/250) a tick (about +-1.5 px) | 0.06-tile sine | FIXED |
| DoFunction:439 clicking with no nibble: "pullItemFromWater", bobber flies back | ReelIn without sound | FIXED |
| DoFunction:385 getFish(nibble ms, bait, clearWater + splash, potency, bobberTile) on the click | server FishChooser on hook | MATCH |
| DoFunction:404 junk (category -20, 152/153/157/797/79/73/842/820-828/890, furniture, not Data/Fish) pulled at once, XP 3 (furniture 0) | Pulled, +3 XP except furniture | MATCH |
| DoFunction:416 a fish: "HIT" (612,1913,74,30) 1500 ms, scale 4 +0.075 -0.005/tick, "FishHit"; the bar opens when it ends | bar at once, FishHit before the server answered | FIXED -> VISUAL-CHECK (HitSeconds 1.5, DrawHit; FishHit only for a fish) |
| DoFunction:362 fromFishPond: always pulled at once, no minigame, no XP, no chest, no bait/tackle used | pond fish went through the bar, gave XP and chests | FIXED (FishPonds: pulled = true) |
| startMinigameEndFunction:553 fish size fraction = clearWater/5 x Next(1 + level/2, max(6, that))/5 (x1.2 favBait, never set in 1.5) x (1 +- 10%), clamped | server random 5-50 inches | FIXED (RollSizeAndQuality) |
| BobberBar ctor:120 size = (int)(min + (max - min) x f) + 1; quality 0/1/2 at f < 0.33/0.66 | none (always normal) | FIXED (quality on the attempt, "fish_N@q") |
| BobberBar:125 Quality Bobber (877) +1 quality, gold -> iridium | 877 not attachable | FIXED |
| BobberBar:131 Training Rod: quality 0; its size line sets the parameter, so the size is NOT reduced | server size 5 for the Training Rod | FIXED |
| startMinigameEndFunction:559 treasure: not at festivals, fishCaught > 1, 0.15 + LuckLevel x 0.005 + Magnet 0.15 + Treasure Hunter 0.05 + DailyLuck/2 + Pirate 0.15 | FishingTreasureRules.TreasureChance | MATCH (LuckLevel: no luck buffs on the server) |
| BobberBar:85 bar 96 + 8 x level; Training Rod below level 5 +40 - 8 x level; Cork Bobber +24 | BobberBarMinigame ctor (clamped 70-220) | FIXED (clamp removed) |
| BobberBar:89 first fish ever: progress starts at 0.1 and never drops | 0.3, could escape | FIXED |
| BobberBar:141 bobber starts at 508, target (100 - difficulty)/100 x 548, bar at the bottom | 480 / 400 | FIXED |
| BobberBar:218 fade in +0.05/tick before play, fade out after the 500 ms shake and the 1.5 s "Perfect!" | instant | FIXED -> VISUAL-CHECK |
| BobberBar:254 retarget chance difficulty x (smooth 20) / 4000 a tick, spread min(99, diff + 10..44)/100 | timer-based Lerp AI | FIXED (exact 60 Hz port) |
| BobberBar:261 floater -0.01/tick to -1.5, sinker +0.01 to +1.5 | per-second guesses | FIXED |
| BobberBar:265 acceleration (target - pos)/(10..29 + 100 - diff), speed += (acc - speed)/5; at rest: smooth stops, else diff/2000 for a +-50..100 hop | MoveTowards | FIXED |
| BobberBar:272 dart: diff/1000 a tick for a +-(50..100 + 2 x diff) leap | 100-300 leaps on a timer | FIXED |
| BobberBar:275 fish clamped 0..532 | 0..532 | MATCH |
| BobberBar:280 in bar: pos + 12 <= barPos - 32 + h and pos - 16 >= barPos - 32; or fish at the bottom with the bar there | fish centre inside the bar | FIXED |
| BobberBar:287 bar gravity +-0.25/tick, x0.6 in bar (Barbed Hook x0.3 and pulled 0.2/tick to the fish) | +-800/700 per s, clamp 550 | FIXED |
| BobberBar:288 pressing at an edge zeroes the speed; bounce -2/3 (Lead Bobber bottom x0.1), "shiny4" on hitting an edge | -0.5 / -0.4 bounces, no sound | FIXED |
| BobberBar:285 "fishingRodBend" on press | none | FIXED |
| BobberBar:362 progress +1/500 a tick in the bar, -3/1000 out (Trap Bobber / Training Rod -1/500) | 0.17/s and 0.13/s | FIXED |
| BobberBar:375 Treasure Hunter: chest under the bar and not caught: no loss, no perfect loss | MATCH (kept) | MATCH |
| BobberBar:377 leaving the bar: "tinyWhip", perfect lost; size -1 every 800 ms out of the bar (min minSize) | perfect lost; size never changed | FIXED |
| BobberBar:363 reel rotation +pi/8 a tick in, -pi/max(10, 200 - distance) out; fish shake / bar shake +-1 px | rotation 12 rad/s | FIXED -> VISUAL-CHECK |
| BobberBar:370 "fastReel" loop in the bar, "slowReel" pitch 600 out of it | none | FIXED (reel loop AudioSource) |
| BobberBar:322 chest appears after 1000-3000 ms away from the bar (bar > 274: 8..bar-20, else bar+h..500), "dwop"; +0.0135 a tick, -0.01 away, "newArtifact", shrinks once caught | per-second version, other bounds | FIXED (60 Hz Tick, exact bounds and in-bar rule) |
| BobberBar:411 escape "fishEscape" + 500 ms shake; catch "jingle1", perfect sparkle, else size == max -> -1 | escape notice text, "shiny4" for perfect | FIXED (no notice; jingle1) |
| BobberBar:465 the menu key gives up ("fishEscape") | none | FIXED (Escape -> GiveUp) |
| BobberBar:237 Wild Bait double: not a legendary, 25% + DailyLuck/2, chest or not | server: never with a chest, legendaries allowed | FIXED |
| doPullFishFromWater:758 perfect: silver -> gold, gold -> iridium | none | FIXED (QualityAfterCatch) |
| doPullFishFromWater:767 XP max(1, (q + 1) x 3 + diff/3), +(int)(x1.2) chest, +(int)(x1.4) perfect, x5 legendary; q before the perfect lift; none from ponds | 3 + diff/3 only, x5 | FIXED (CatchExperience; chest checked on the server) |
| doPullFishFromWater:877 "pullItemFromWater" + "dwop", fish flies to the farmer, "tinyWhip" on landing | pullItemFromWater, tinyWhip | FIXED (dwop added) |
| playerCaughtFishEndFunction:676 caughtFish: count + numberCaught (2 for a double), longest size kept, record only when beating an earlier catch | +1 per catch; record in PlayerPrefs on the client | FIXED (RecordFish(amount, size), Progress.FishSizes, FishCatch.NewRecord) |
| playerCaughtFishEndFunction:685 legendary: global message 14068 + chat; record: sparkle + "newRecord"; else "fishSlap" | banner text + fishSlap/newRecord; server WorldAnnouncements "{farmer} vừa câu được một con {fish}!" | FIXED (toast for legendary; Chat_CaughtLegendaryFish posted by the server on the accepted catch) |
| Farmer.caughtFish:1670 every pulled object except trash 167-172 (algae, wood, furniture index...) also goes in fishCaught | only bobber-bar fish recorded | LEFT (achievements and collections count every key; module 10/21) |
| doDoneFishing:1259 bait -1 per hooked catch (fish, escape, junk); tackle +1 use only if not junk, breaks at 20; messages 14085 / 14086 | tackle worn by junk too; only a "tackle broke" toast | FIXED (UseForOneFish(junk), both messages) |
| attach:585 bait on Fiberglass+, tackle on Iridium; Curiosity Lure / Quality Bobber are tackle (-22) | 856 / 877 refused | FIXED |
| doDoneFishing:1257 Preserving enchantment 50% | none | LEFT (no enchantments) |
| tickUpdate:1603 Auto-Hook enchantment | none | LEFT (no enchantments) |
| tickUpdate:1776 the catch banner (31,1870,73,49), name, "Length", size (cm outside English), record size blue, boss name purple | FishingHud.DrawCelebrationBanner | VISUAL-CHECK |
| tickUpdate:1362/1781 recast: taking the item with the use button (no chest) arms 200 ms; held to zero with no menu -> cast again; released -> cancelled | FishingController.UpdateRecast | FIXED -> VISUAL-CHECK |
| tickUpdate:1810 full bag: ItemGrabMenu with the fish | WorldItemDrop near the farmer, catch saved on pick-up | LEFT (no grab menu; the drop retries with the same outcome) |
| openChestEndFunction:1908 chest sprite (64,1920) rises 500 ms, opens 4 x 200 ms, "openChest", then ItemGrabMenu (fish inside if the bag was full) | openChest + toasts, leftovers named | LEFT (no grab menu) |
| openTreasureMenuEndFunction:1923 gainExperience(5, ...) is Luck XP, ignored | none | MATCH |
| openTreasureMenuEndFunction:1934 passes with chance x0.4; spring off the Beach 10% Rice Shoots 2-5 (+5) | RollLoot | MATCH |
| openTreasureMenuEndFunction:1939 double catch: 50% Wild Bait 2 (+2) each pass | none | FIXED (CaughtDouble) |
| openTreasureMenuEndFunction:1941 Qi beans (DROP_QI_BEANS) | none | LEFT (no special orders) |
| openTreasureMenuEndFunction:1943 case 0 ores/coal/wood/stone by distance, x2 luck rolls; case 1 Dressed Spinner / Wild Bait (recipe) / Bait 1 or 10 | AddResources / AddTackleAndBait | MATCH |
| openTreasureMenuEndFunction:1989 lost book 10% when < 21 found and mail "lostBookFound" (sent with the first lost book) | needed an artifact found | FIXED (LostBooksFound >= 1) |
| Farmer.foundArtifact(102): a lost book goes to the library, not the bag | chest put object_102 in the bag | FIXED |
| openTreasureMenuEndFunction:1994 artifacts / skeleton / geode; case 3 geodes, gems (+diamond 2.8% x d/5), rare finds (weapons once, rings with luck/11, 166, 74, dolls, 527, boots, 72 when alone) | AddBooksAndArtifacts / AddValuables / AddRareFinds | MATCH (luck buffs absent; Farm_Eternal 928 LEFT: no perfection) |
| openTreasureMenuEndFunction:2110 empty chest: Bait 5/10/15 | MATCH | MATCH |
| GameLocation.getFish:9841 WitchSwamp Void Mayonnaise 25% unless held, henchman gone | FishChooser | MATCH |
| getFish:9843 season list (Magic Bait: all seasons with > 1 field), shuffle, zone (-1 or getFishingLocation of the farmer's tile), time windows, rainy/sunny by IsRainingHere, Magic Bait skips time/weather/zone | BaseFish | MATCH |
| getFish:9880 Training Rod skips difficulty >= 50 and x1.1; level below field 12 skips | BaseFish | MATCH |
| getFish:9886 chance spawn - max(0, maxDepth - depth) x depthMult x spawn + level/50, cap 0.9; Curiosity Lure lifts < 0.25 to (0.17/0.25) x c + 0.085 | BaseFish | MATCH |
| getFish:9909 nothing: trash 167-172; first fish ever and index >= 152: Sunfish 145 | BaseFish | MATCH |
| getFish:9921 Qi beans 15% (special order) | none | LEFT (no special orders) |
| getFish:9925 trash + Magnifying Glass: 8% secret note | none | FIXED in module 22 |
| Data/Locations fish fields per map and season | FishLocations.cs (reconstructed) | MISSING-DATA |
| Town.getFish: bobber x < 30, y < 30: 10% Decorative Trash Can else wood/stone; farmer y < 15, level 3, 20% (+5% lure): Angler in fall or with Magic Bait, once | FishChooser "Town" | MATCH |
| Forest.getFish: farmer at (58, 87), level 6, depth 3, 50%: Glacierfish in winter / Magic Bait, once; bobber y > 108: Iridium Krobus once | FishChooser "Forest" | MATCH |
| Forest.getFishingLocation: x < 53 and y < 43 -> 1 else 0 | FishingZone | MATCH |
| Mountain.getFish: Game1.isRaining or Magic Bait, level 10, depth 4, 10% (+10% lure): Legend in spring / Magic Bait, once | FishChooser "Mountain" | MATCH |
| Beach.getFish: farmer x >= 82, level 5, depth 3, 18% (+7%): Crimsonfish in summer / Magic Bait; Magic Bait + bobber x < 12, y > 31, depth 3, 10% + 7% x 1.5: 798-800 | FishChooser "Beach" | MATCH |
| BeachNightMarket.getFish = Beach.getFish | "BeachNightMarket" case | MATCH |
| Sewer.getFish: 10% (+10% lure, +8% away from x <= 14 / y <= 42): Mutant Carp once | FishChooser "Sewer" | MATCH |
| Desert.getFish: bobber y > 55, 10%: furniture 2334; Woods 8% 2425 | FishChooser | MATCH |
| Railroad.getFish: first catch there always the spa painting 2423 ("gotSpaFishing"), then 8% | 8% only | FIXED |
| Railroad.getFish: Caroline's necklace after secret note | none | FIXED in module 22 |
| Railroad.isTileFishable: not in winter | anywhere | FIXED (server refuses winter fishing there) |
| Farm.getFish: ponds (CatchFish); Standard farm has no fish list: trash; other farm types / FarmFishLocationOverride | trash on the farm | MATCH (only the Standard farm exists) |
| Submarine.getFish: 800 10%(+10), 799 18%(+5), 798 28%, 154 10%, 155 8%(+10), 149 5%, pearl 1%(+2) else seaweed | NightMarketShops.SubmarineCatch | MATCH |
| MineShaft.getFish: base 1 + 0.4 x level + depth x 0.1 (+5 lure); area 0/10 Stonefish 0.02 + 0.01 x (c + 3 with bait 689); 40 Ice Pip 0.015 + 0.009 x (+682); 80 Lava Eel 0.01 + 0.008 x (+684); area 80 else trash; else "UndergroundMine" | MineFish | MATCH (the quality roll on a mine fish is unused by the rod) |
| FishingRod.isFishBossFish 159/160/163/682/775 | FishChooser.IsLegendary, FishData.isBossFish | MATCH |
| BobberBar.draw: bubble (652,1685) 0.6 alpha, frame (644,1999), bar (682,2078/2081/2085), flashing out of the bar, progress at x+124 red->green, reel (257,1990) origin (2,10), fish (614/634,1840), chest, "Perfect!", first-catch picture (644,1330) | approximate layout (progress 4 px off, reel pivot wrong, no tutorial, no sparkle) | FIXED -> VISUAL-CHECK (drawn in BobberBar's own pixels from Reposition) |
| draw:930 bobber Cursors (179,1903,9,9) x4; line: bezier while fishing, straight while reeling | FishingBobber prefab, FishingLineView | VISUAL-CHECK |
| draw:936 cast power bar (193,1868,47,12), fill 164 x 25, red->green, bounce and fade over the countdown | FishingHud.DrawCastingPowerBar | MATCH |
| tickUpdate:1764 caught pose (frame 84), light-blue drops 2.5%/tick | appearance.ShowCatchPose | VISUAL-CHECK |
| Utility.getFishShopStock (Willy) | FishingGear.ShopStock | LEFT (shops are module 14; crab pot 710 skipped by the user) |

Counts: matched 35, fixed 51 (8 of them also to check visually), left 10, missing data 1, visual checks 11 (8 fixed + 3).
Tests: Backend/GameBackend.Tests/FishingParityTests.cs (7: legendary catch posts the world announcement; size/quality by distance, level, Quality Bobber, Training Rod;
perfect lift and XP formula incl. chest/perfect/legendary; junk uses bait not tackle, 856/877 attachable; double catch adds
Wild Bait to the chest; first Railroad catch is the spa painting; end-to-end catch with quality "fish_143@2", size clamp,
record, chest check, XP 163 / 28, count). FishPondTests: a pond fish now comes up at once with no XP.
Checks: check_client Build succeeded; full backend 282/282 passed twice (after the legendary message and recast).
To check in Unity: the cast (350 ms pause after release, distance by power and level, flight arc and time); bob timing with
waterSlosh/bob sounds; the nibble "!" (rises, shrinks, fades, shakes) and the jittery bobber; 800 ms to strike; "HIT" popping
over the bobber for 1.5 s before the bar; the bobber bar layout (bubble, frame, green bar flashing out of the bar, progress
column, reel handle turning on its pivot, fish/legendary icon, chest and its orange bar), fade in/out, shakes, "Hoàn hảo!"
text, the first-catch picture beside the bar; the new fish motions (dart leaps, smooth glides, floaters/sinkers); reel loops
(fastReel / slowReel) and fishingRodBend / shiny4 / tinyWhip / jingle1; the caught fish's star (quality) in the bag and the
"Kỷ lục mới!" banner from the server record; pond fishing now gives the fish at once; holding the use button 200 ms
after taking the fish casts again (letting go cancels); a legendary catch shows the world message to other farmers.

### 7. Mines

Round done 2026-12-15. Read MineShaft.cs (all: loadLevel, chooseLevelType, findLadder, performTenMinuteUpdate,
spawnFlyingMonsterOffScreen, adjustLevelChances, populateLevel, getAppropriateOre, tryToAddOreClumps,
tryToAddOldMinerPath, tryToAddAreaUniques, createLadderAt/Down, monsterDrop, addLevelChests, getTreasureRoomItem,
getSpecialItemForThisMineLevel, checkAction, checkForBuriedItem, drawAboveAlwaysFrontLayer, checkForMusic,
playMineSong, resetLocalState, checkStoneForItems, getOreIndexForLevel, getMineArea, getRandomItemForThisLevel,
getRandomGemRichStoneForThisLevel, getMonsterForThisLevel, chooseStoneType, updateEvenIfFarmerIsntHere),
GameLocation.OnStoneDestroyed / breakStone, Pickaxe.DoFunction (stones), Object.cutWeed, Utility.recursiveObjectPlacement,
Event.command_minedeath, MineElevatorMenu, Mountain (landslide), GameLocation "MineElevator" action.
Ours: client Locations/MineManager.cs, MineMonsterSpawner.cs, MineMonsterInstance.cs, MineTreasure.cs, MineElevatorUI.cs,
MineEntranceBlock.cs, Minecarts.cs, LocationManager.cs (warps, arrival), WorldResources/MineResourceSpawner.cs, MineRock.cs,
FarmWeed.cs, WorldLightingController.cs, GameAudio.cs, NetworkPlayerController.Night.cs (knockout);
server MineProgress.cs (arrive, knockout, new /api/game/mine/stone), GameStateEndpoints.cs (mine/treasure),
GameStateEndpoints.Farming.cs (resources/collect), Assets/Content/Data/MineTreasureRewards.json.
Out of scope (per the brief): dino floors, Skull Cavern shafts/treasure rooms, dangerous (Shrine of Challenge) variants,
monster stats/AI (module 8). Floors are generated on the client (the server only validates claims), so random
streams differ from the original; distributions and branches are what is compared.

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| MineShaft.loadLevel:1903 map = level%40 (20 on 20/60/100, 10 on every tenth, 120 on 120), quarry 77377 | MineManager.RoomTemplate | MATCH |
| loadLevel:1971 tilesheet mine_frost (_dark from 70), mine_lava (_dark 110-119), mine_desert(_dark) | MineResourceSpawner.ApplyFloorTerrain | MATCH |
| loadLevel:1937 infested 4.4% when map%5 != 0, 6..29, not 19; half monster area, half slime area (mine_slime) | 2.2% on any floor not %10, one kind | FIXED (MineMonsterSpawner.PrepareFloor: map rule, 4.4%, slimeArea) |
| loadLevel:1969 slime area tilesheet mine_slime | not swapped | LEFT (no mine_slime sheet wired in MapDoorCatalog) -> VISUAL-CHECK |
| loadLevel:1950 quarry floors inside the mines (4.4% after ccCraftsRoom + VisitedQuarryMine, 25% monster area) | none | LEFT (no VisitedQuarryMine mail / quarry tilesheet swap) |
| loadLevel:2047 + resetLocalState:2432 lowestLevelReached / deepestMineLevel, not for the quarry side branch | server /mine/arrive (sequential, max), skull floors max | MATCH |
| prepareElevator:2098 first arrival on a fifth floor: ding after 1500 ms ("crystal") and lit tile 48 | OnlineGameState.SaveMineArrival plays "crystal" on the new record | MATCH (tile 48 swap VISUAL-CHECK) |
| chooseLevelType:347 lighting (80,80,40), lava (100,100,50); 30% (>2) (120,120,40) then 30% (150,150,60); 15% (>5, !120) area 0/10 (110,110,70), 40 Black, 80 (90,130,70); dark floors (70,100,100)/(150,150,120); 100 (140,140,80); quarry (80,80,30) | two states: 0.54 intensity on %40>30 or 15% | FIXED (WorldLightingController.MineLighting + MineAmbientFor, scaled from the calibrated (80,80,40) colour) -> VISUAL-CHECK |
| chooseLevelType:405 ambient black fog on floors 31-39, quarry white fog | none | LEFT (no fog overlay drawn) |
| chooseLevelType:394 mushroom floor 3.5% (80-119, not %5, once a day): rainbow glows, 55% of stones replaced (25% 420/422, 422 one in five) | none | FIXED (WorldLightingController.MineRainbowLights after the lighting rolls; MineResourceSpawner places the mushrooms, once a day per floor; the glows red / yellow / cyan / lime by (x + y) / 64) -> VISUAL-CHECK |
| findLadder:494 lights on 115 (4 at 0.25-1.0), lamps 48/65/66/81/82/97/113 radius 2.5, lava water 10% | SetupMineLighting AddMapLight | MATCH |
| drawLightGlows:686 lightGlows on lamps 66 (corner) / 97 / 113 (centre): Cursors (88, 1779, 30x30) over everything, scale (8 + 96 sin(((ms + x 777 + y 9746) % 3140) / 1000)) / 50; PaleGoldenrod x 0.33 (dark area 0 x 0.5), White x 0.65 frost, Red x 0.33 / Pink x 0.4 dark lava, White x 0.8 cavern; rainbow floors by (x + y) / 64 % 4 | none | FIXED (WorldLightingController.MineGlowColor, MineLightGlow) -> VISUAL-CHECK |
| performTenMinuteUpdate:540 every 10 game min (7 s): not %5 floors, 10%: fog 11% (>10, not infested/quarry) else one flier | every 120 s, %5 floors too, always a Fly | FIXED (eventCheckSeconds 7, %5 skip, quarry) |
| updateEvenIfFarmerIsntHere:3442 fog 30-40 s (35 +- 5), a flier every 4 s until the last 5 s | 35 s, every 4 s to the end | FIXED |
| spawnFlyingMonsterOffScreen:585 area 0 only dark floors >10: Bat; 10: Fly; 40/80: Bat ("batScreech"); 121: Serpent (<171 or 50%) else Bat; quarry Bat ("rockGolemHit") | always Fly | FIXED |
| fog draw (Cursors 640,0 64x64 tiled, colour by area), "bugLevelLoop", music "none" | FogStateChanged has no listener | LEFT (fog overlay/sound not drawn) -> VISUAL-CHECK |
| adjustLevelChances:824 floor 1 no monsters/items/gems; %5 no items/gems; %10 no monsters; infested monster 0.025, no stones; gem /2 | MineResourceSpawner / PopulateFloor | MATCH |
| populateLevel:896 stone chance Next(10,30)/100 (x2 quarry), per clear Stone tile | SpawnFloor | MATCH |
| populateLevel:897 monster chance 0.002 + Next(200)/10000 on the tiles the stone roll missed, > 5 tiles from start | PopulateFloor (every eligible cell) | MATCH (tile order differs) |
| populateLevel:1015 hasSpecialItem 0.175% (first pass), 1% (second pass, non-stone tiles, no Grub/Dust Spirit kin) | 0.175% everywhere | FIXED (MineMonsterSpawner.PopulateFloor by MineResourceSpawner.IsStoneSurface) |
| populateLevel:1030 Grub neighbours 40%, Dust Spirit 60% | TrySpawnCluster | MATCH |
| populateLevel:903 barrels (BreakableContainer 118, frost 120, dark 122, desert 124, +1 sprite 50%) 50% of floors >1 not %5: Next(5) + luck*20 walked in from the map edges, none on infested floors; Back tile 257 platforms 40% | none | FIXED (MineResourceSpawner.AddEdgeBarrels / PlaceBarrel, WorldResources/MineBarrel.cs) |
| BreakableContainer.performToolAction: heavy hitters (weapons, hoe, axe, pickaxe) -1 of 3 health, clubs -2; "woodWhack", 300 ms shake, 4-6 chips of debris 12; broken: "barrelBreak", 4-11 staves (Cursors 598/611, 1275) tinted by type; bombs break them | none | FIXED (MineBarrel.Hit / Explode) -> VISUAL-CHECK |
| BreakableContainer.releaseContents: Random(x + y * 10000 + daysPlayed), 20% empty, per type the 0.65 / 0.8 lists, 40% of the rest gems / hardwood / geode / getSpecialItemForThisMineLevel (122/124 also 749, 688); 80 / 84 / 82 once the bottom was reached | none | FIXED (server /api/game/mine/barrel: BarrelContents, SpecialMineItem; one break per tile and visit, 40 a visit; items into the bag, shown as granted drops) |
| permanentMineChanges (saved with the game): a floor's first visit counts its platform barrels (updateMineLevelData(0)); later visits lay at most platformContainersLeft (canAdd(0, n)); a broken platform barrel lowers it (releaseContents) | none | FIXED (Progress.MinePlatformBarrels, /api/game/mine/platforms once per floor, /mine/barrel with Platform lowers it; MineResourceSpawner caps the platforms) |
| populateLevel:1082 itemChance 1/400 (infested 1/1000, quarry 1/10000, none on 1 and %5): getRandomItemForThisLevel (Quartz 80; 5% 422 past 80; 10% 420 past 20 off frost; 25% 86 / 84 / 82, cavern any) | none | FIXED (MineResourceSpawner.RandomItemForLevel / PlaceFloorItem, WorldResources/MineFloorItem.cs) |
| GameLocation.checkAction on a spawned object: "pickUpItem" + "coin" 300 ms later; forage (the mushrooms): Botanist iridium, gold Foraging/30, silver /15, Gatherer 20% a second, 7 Foraging XP each | none | FIXED (server /api/game/mine/forage: only the floor's items, one per tile and visit, ForageQualityAndAmount shared with forage/pick) |
| populateLevel:1084 boulders 0.5% (752/754, frost 756/758, 2x2 ResourceClump) on clear 2x2 stone, not dark or infested floors | none | FIXED (MineResourceSpawner.PlaceBoulder) |
| ResourceClump 752-758: health 8, any pickaxe, damage max(1, (upgrade + 1) x 0.75), "hammer" + 500 ms shake; broken: 10 Stone, "boulderBreak", row 48 tinted (188,119,98) / (168,120,95) / (67,189,238), 6-11 chips; no XP | none | FIXED (FarmResourceClump 752-758; the Stone goes through resources/collect) -> VISUAL-CHECK |
| populateLevel:1131 > 35 stones: one patch per 35 cleared (square 3-7 around a picked object), 10% of patches with monsters at 12% (> 5 tiles from the start) | none | FIXED (MineResourceSpawner.ClearStonePatches -> ClearingMonsterCells, MineMonsterSpawner puts the floor's monster there) |
| populateLevel:1159 ladder 95% at a random clear tile (not %5, >1, not 120/quarry, not infested) | SpawnFloor | MATCH |
| populateLevel:1165 infested floor with <= 1 monster gets a Bat | none | FIXED (PopulateFloor SpawnAt Bat) |
| populateLevel:1168 ore clumps not on %5, <= 2, infested: 55% + luck, 1 + 25%+luck more; getAppropriateOre per area, 670 -> 668; recursive 0.95/-0.3, 10% fail | SpawnFloor clusters | MATCH |
| tryToAddOldMinerPath:1263 dark-lit floors: path from the ladder cleared, torches / ores beside it | none | LEFT (no path finder on the generator) |
| tryToAddAreaUniques:1292 floors 11-29 (313), 80-120 (316), 10% of 40-79 (319), not dark/infested: 7-23 patches, decay 0.10-0.39, kept 42%, index +0-2 | none | FIXED (TryAddAreaUniques / SpreadWeeds) |
| populateLevel:964 frozen floors: 15% of stone rolls are crystals 319-321 | MATCH (kept) | MATCH |
| Object.cutWeed:958 313-315 olive (84,101,27), 316-318 purple (109,49,196), "cut", row 50, 50% fiber / 5% mixed seeds | green colour for every weed | FIXED (FarmWeed.OnBreak) -> VISUAL-CHECK |
| Object.cutWeed:970 crystals 319-321: own colours, "drumkit2" + "breakingGlass", row 47, no fiber/seeds, 1/400 Refined Quartz | dropped fiber and seeds, "cut" | FIXED |
| chooseStoneType:3098 area 0/10: 31-41, 33-37 -> 32/38 below %40 30, 34/36 from 30; copper 2.9% (not 1, not %5), 3 hits | ChooseStone | MATCH |
| chooseStoneType:3136 frost 47-53 (3 hits), iron 2.9%; lava 30% 32/38 (not dark) else 30% 55-57 else 760/762 (4 hits), gold 2.9% | ChooseStone | MATCH |
| chooseStoneType:3309 diamond node 2 (10 hits) > 50; gem node chance gem + gem x (luck + mining x 0.005) + level/24000 | ChooseStone | MATCH (own mining level, not the team average) |
| getRandomGemRichStoneForThisLevel:2824 cheap gems only while timesReachedMineBottom == 0 | always | FIXED (deepestMineFloor < 120) |
| chooseStoneType:3319 purple 44: 0.001 x (0.5 + mining x 0.008 + luck/2); mystic 46 past 100: 5e-5 x (1 + ...); index + index%2; 10% 668/670 (not frost) | ChooseStone | MATCH |
| chooseStoneType:3219 quarry stones (adjacent rule 45%, brown spots 4/6, 1% copper/iron) | ChooseStone | MATCH |
| checkStoneForItems:2608 ladder 0.02 + 1/max(1, stonesLeft) + luck/100 + daily/5, +0.04 with no monster, always for the last stone; stonesLeft = chooseStoneType stones (after the clearing), not ore clumps | 0.06 fixed, counted every unbroken rock | FIXED (MineManager.StonesLeft, monster count) |
| checkStoneForItems:2611 no ladder from stones on infested floors, 120, quarry; one ladder (ladderHasSpawned) | OnRockBroken | FIXED (infested check added) |
| monsterDrop:1443 15% a slain monster leaves a ladder on its stone tile ("hoeHit"); infested: the last one always, else under the way up ("newArtifact" + message) | none (infested floors had no way down) | FIXED (MineManager.OnMonsterKilled) |
| monsterDrop:1437 special item (getSpecialItemForThisMineLevel by floor band) | MineMonsterInstance.CreateSpecialFloorReward | MATCH (server refuses weapons/boots/rings: see STATUS) |
| breakStone:10301 Miner (18) +1 ore/stone/coal; ore counts Next(1,4) (+luck, +mining/100), stone Next(1,3); 95/843/844 use mining/200 | no Miner, /100 everywhere | FIXED (MineRock.RollDrops) |
| breakStone:10304 668 is a stone (390 + 8% coal), not copper | 668 gave copper ore | FIXED |
| breakStone:10302 44 -> Next(1,8)x2 gem node; gem nodes 2-14 one gem; Geologist (19) 50% a second gem | no Geologist | FIXED |
| breakStone:10521 mystic 46: 1-3 iridium, 1-4 gold, 25% prismatic | MineRock | MATCH |
| checkStoneForItems:2631 geode 2.2% x (1 + luck) x Excavator(22) 2; area geode (cavern 749); 19: 50% a second | no Excavator, no second, cavern 535 | FIXED |
| checkStoneForItems:2641 omni geode below 20: 0.5% (same multipliers) | MineRock | FIXED (multipliers) |
| checkStoneForItems:2648 ore roll 5% x (1 + luck) x 1.2 (40/42) / 0.8: coal 25% (Prospector 21: 50%), ore by getOreIndexForLevel (cavern 386 roll); else 50% Stone | no Prospector, no 386 | FIXED |
| breakStone howMuch + checkStoneForItems gainExperience(3, 5): Mining XP by stone (copper 5, iron 12, gold 18, iridium 50, gems 16-150, 668/670 3-4, mystic 50, ordinary 0 or 5 with ore) | server +5 XP for every first pickup in a mine (stone, coal, geode, monster loot) | FIXED (server /api/game/mine/stone, MineStoneExperience; pickup XP removed) |
| getMonsterForThisLevel:2886 floors 1-14: 25% Bug, Duggy on dirt, 15% Rock Crab, Green Slime | ChooseMonster | MATCH |
| getMonsterForThisLevel:2896 15-30: Duggy, 15% crab, 5% Fly (> 10 tiles), 45% slime, else Grub | no Fly | FIXED |
| getMonsterForThisLevel:2912 31-39: 10% Bat (> 10) else Stone Golem | ChooseMonster | MATCH |
| getMonsterForThisLevel:2919 40-79: >= 70 75% Skeleton; 30% Dust Spirit; 30% Frost Bat; one Ghost past 50 (30%); else Frost Jelly | fall-through Skeleton at 70+ | FIXED |
| getMonsterForThisLevel:2945 80-119: dark floors 25% Lava Bat; 15% Sludge, 15% Metal Head, 25% Brute, 25% Shaman, 25% Lava Crab, 20% Squid Kid (>= 90, > 8 tiles), else Sludge | no dark-floor bats | FIXED |
| getMonsterForThisLevel:2862 slime area: 20% Big Slime else the floor's slime | n/a | FIXED (slimeArea) |
| addLevelChests:1532 chests only on 10 (Leather Boots), 20 (Steel Smallsword), 40 (Slingshot), 50 (Tundra Boots), 60 (Crystal Dagger), 70 (Master Slingshot), 80 (Firewalker), 90 (Obsidian Edge), 100 (Stardrop), 110 (Space Boots), 120 (Skull Key, pink) at (9,9), +4 y on 20/60/100 | MineTreasureRewards.json also had invented chests on 5, 15, 25, 30, 35, 45, 55, 65, 75, 85, 95, 105, 115 | FIXED (json trimmed to the original floors) |
| addLevelChests:1550 floor 5 completes quest 14 + mail "guildQuest"; 40 quest 17; 120 quest 18, achievement | none | LEFT (quests are module 22) |
| GetReplacementChestItem (remixed chests option) | none | LEFT (no remix option) |
| checkAction:2148 112 elevator menu (<= 120), 115 leave question ("ExitMine": Mines_LeaveMine / Mines_DoNothing), 173 ladder "stairsdown", 174 shaft | MineManager.TryInteract (115 left at once) | FIXED (MineManager.AskToLeave: "Rời khỏi mỏ" / "Không làm gì"; the Skull Cavern back to its door) |
| GameLocation "MineElevator":5477 "not working" below 5 | MineManager.TryInteract notice | MATCH |
| MineElevatorMenu: stops 0..min(lowest,120)/5 x5, "crystal" on open, "smallSelect", 0 only from a MineShaft, current floor gray, gold numbers, rect 256/267,256 | MineElevatorUI | MATCH |
| MineElevatorMenu ctor: width min(220, n x 44) so a row holds n buttons (n = stops - 1), 5 at most | min(5, stops) columns | FIXED -> VISUAL-CHECK (box size/offsets approximate) |
| drawAboveAlwaysFrontLayer:2359 floor number colour: white 0-10 and dark floors, lime 11-29, cyan 40-79, red 80-120, purple cavern; skull icon (192,324) on infested floors | always red, no skull | FIXED -> VISUAL-CHECK |
| resetLocalState:2514 infested message (Mines_Infested / Mines_Overrun by DaysPlayed) | none | FIXED (HudToast) |
| checkForMusic:2369 Upper/Frost/Lava _Ambient; none on 120 | GameAudio.RefreshLocationMusic | MATCH |
| resetLocalState:2558 + playMineSong: floor 2 always, else not %5, 150 s since the last song, 50%; not dark floors or quarry; only over silence/ambient; a song from another area stops | 50% on > 2, no cooldown, dark floors too | FIXED |
| Hoe.DoFunction + checkForBuriedItem:2202 hoeing untilled Diggable mine dirt (not the quarry): "hoeHit", row 12; 15%: 7% rare (96, lost book / Mixed Seeds, 110, 112, 585; area artifact 121/97, 122/336, 99; 126/127), 19% Stone or ore, else 8% nothing, 45% Clay, 12% geode (a quarter Omni), Cave Carrot | none | FIXED (MineManager.TryHoe, server /api/game/mine/dig: BuriedMineItem; a lost book to the library; the hoed tiles drawn from hoeDirtDark, the plain sheet in the Skull Cavern, joined by HoeDirt's draw guide) -> VISUAL-CHECK |
| getFish:773 mine fish | module 6 | MATCH |
| Event.command_minedeath:251 gold min(Next(m/20, m/4), 5000) - luck, rounded to 100; items 0.25 - luck x 0.05 - daily, from the last slot; tools kept except melee weapons (not Scythe/Galaxy), rings kept; stamina <= 2 | MineProgress knockout | MATCH (re-verified) |
| command_minedeath: Milk Pail, Shears, Pan, rods, slingshots, scepter/trash can are Tools (kept) | lost like items | FIXED (CanLoseInMine) |
| Mountain:28 landslide until DaysPlayed 5, rect (50,4) 3x5 | MineEntranceBlock, calendar "mine_open" day 5 | MATCH |
| Mountain.draw:336 the miner (288,1349 19x28, frames every other 1.6 s), stone pile (335,1410), "hammer" every 400 ms on screen | rubble only | FIXED -> VISUAL-CHECK (shadow left out) |
| Minecarts (MineCartMenu, Boiler Room) | Minecarts.cs | MATCH (module checked earlier, not re-measured) |
| enterMineShaft / Skull Cavern shafts | SkullCavernShaft | LEFT (out of scope) |

Counts: matched 28, fixed 45 (10 of them also to check visually), left 8, visual checks 13 (10 fixed + 1 matched + 2 left).
Second pass (same day, after review): barrels, floor items, mushroom floors, mine boulders, the 1% special item, the clearings' monsters,
the leave question and hoeing for buried items were built (they were LEFT in the first pass). Third pass: platform barrels stay
broken (permanentMineChanges on the server), hoed mine tiles drawn, the light glows (and the mushroom floors' rainbow glows) drawn.
Tests: Backend/GameBackend.Tests/MineParityTests.cs (4: MineStoneExperience follows breakStone per stone index and bonus;
/mine/stone gives iron 12 XP once per tile and visit, refuses duplicates and far tiles, ordinary stone 0, a mine pickup no
longer gives XP; treasure chests only on the original floors (5/15 refused, 10 Leather Boots); knockout keeps tools,
slingshots and the Scythe, loses items/melee weapons); 4 more: BarrelsFollowReleaseContents (items per barrel type, special item,
seeded by tile and day, share of empty barrels), BuriedMineItemsFollowCheckForBuriedItem (15% less dirt-only, frozen-floor
artifacts/geodes, nothing in the quarry, no lost book before the first), MineFloorItemsByArea, and
MineBarrelsDigsAndFloorItemsAreClaimedOncePerTileAndVisit (barrel finds in the bag, duplicate / far / tenth-floor refused; dig once
per tile, quarry refused; floor items only of the floor, once; a mushroom gives 7 Foraging XP each); PlatformBarrelsStayBrokenAcrossVisits
(first count kept, a platform barrel lowers it, an edge barrel does not, other floor / huge count refused).
Checks: check_client Build succeeded; full backend 290/290 passed twice (second pass), 291/291 after the third pass.
To check in Unity: mine lighting per floor (bright/dim/dark rolls, frost/lava/dark floors, floor 100 and quarry colours);
floor plaque number colour by area and the skull on infested floors; infested floors (4.4%, toast, ladder after the last
kill, 15% ladders from kills elsewhere); flying monsters every ~7 s window (Fly 11-29, Bats 40+ and dark floors, Serpent in
the cavern) and fog 30-40 s; olive/purple weed patches on 11-29 and 80+, crystal patches on frost floors (glass sound, no
fiber); cleared patches on stony floors; ore/gem drops with Miner/Geologist/Excavator/Prospector; Mining XP per stone in the
skill bar; the elevator grid (columns = stops - 1, up to 5); mine music (floor 2 song, 150 s gap, none on dark floors);
the landslide miner hammering beside the rocks before day 5; barrels by the walls and on the 257 platforms (sprite on its tile,
hit shake/chips, staves and the items flying to the farmer), quartz/minerals and mushrooms on the floor (picked with "pickUpItem"
then "coin"), mushroom floors on 80-119, the 2x2 mine boulders and their tinted break, monsters in the cleared patches, the
"Rời khỏi mỏ / Không làm gì" question at the way up, hoeing the dark dirt (dirt kick, finds popping out, the dark tilled tiles joining);
platform barrels broken stay gone on the next visit; the pulsing lamp glows on every floor and the rainbow ones on mushroom floors.

### 8. Monsters

Round started 2026-12-15.

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| Monster.parseMonsterInfo: Data/Monsters fields health/damage/glider/drops/resilience/jitteriness/threshold/speed/miss/mineMonster/experience | MonsterData.cs (client), MonsterRules.Load (server) | MATCH (server now loads Assets/Resources/Data/Monsters.json too) |
| GameLocation.damageMonster:2575 who.gainExperience(4, ExperienceGained) off the farm | no Combat experience at all for kills | FIXED (server /api/game/mine/kill: GainExperience(Combat, data experience)) |
| BigSlime ctor: experience x2 (area 40), x3 (80, 121) | client profile only | FIXED (MonsterRules.Resolve) |
| damageMonster:2570 Stats.monsterKilled(name) (specificMonstersKilled), not for second-generation slimes | not counted; the Guild board showed 0/1000 | FIXED (Progress.MonstersKilled, snapshot monstersKilled; mine slimes are all first generation) |
| checkForQuestComplete(.., name, 4) slay quests | /mine/kill QuestJournal.OnMonsterKilled | MATCH |
| GameLocation.monsterDrop: objectsToDrop rolled from Data/Monsters | client rolled and dropped them; picked up via /resources/collect (4 per tile) | FIXED (server rolls them in /mine/kill, items into the bag, shown flying to the farmer as granted drops) |
| monsterDrop:2352 a negative index is Debris(type, Next(1,4)): -4 Coal (382), -6 Gold Ore (384) | -4 Wood, -6 Fiber, client side | FIXED (MonsterRules.DebrisResource) |
| monsterDrop:2336 Burglar's Ring: Data/Monsters drops rolled again, getExtraDropItems again | client: data drops again only, not the extras | FIXED (server, from the equipped rings) |
| MineShaft.monsterDrop:1437 hasSpecialItem: getSpecialItemForThisMineLevel instead of every other drop | client dropped both; its weapon/boot/ring could not be picked up (collect refused them) | FIXED (server: one special a floor visit; the item really reaches the bag) |
| getSpecialItemForThisMineLevel rings (516, 517, 518, 519, 859, 887) | server returned "ring_516", not a catalog id: barrels' rings were silently lost | FIXED (object_516...) |
| Monster.InitializeForLocation: after the mine bottom, a mine monster gets 72 or 74 at 0.1% (+ difficulty) | none | FIXED (server, DeepestMineFloor >= 120) |
| GreenSlime ctor (>120): Iridium Ore while 8%, Iridium Bar 0.9% | none | FIXED (server) |
| GreenSlime.getExtraDropItems by colour: dark (<80) Coal + 5% 553 / 5% 539; gold-ish 2 Gold Ore; copper 2 Copper Ore; white 338 / 380 / Diamond; grey 2 Stone; purple 2 Iridium Ore (specialNumber %4) + 0.5% 485 | none | FIXED (client sends the slime's colour; the server checks it is one the floor's band can give, then applies the rules) |
| Bug.getExtraDropItems: Armored Bug 10% Bug Steak (874) | none | FIXED (server) |
| Skeleton.getExtraDropItems: 4% Bone Sword (MeleeWeapon 5) | none | FIXED (server, weapon_5) |
| Serpent / Mummy.getExtraDropItems: 0.2% 485 | none | FIXED (server) |
| BigSlime heldObject: Pink Cake (221) 1% from area 40, drawn bobbing inside it (heldObjectBobTimer), getExtraDropItems returns it | none | FIXED (client rolls it at spawn and draws it; /mine/kill Held: only a BigSlime from area 40, one a visit; the server no longer rolls its own) -> VISUAL-CHECK |
| DinoMonster.getExtraDropItems: 10% 107 else one of 580/583/584 | none | FIXED (server) |
| Bat 77377 = Haunted Skull (Lava Bat stats, objectsToDrop cleared) | a Frost Bat with drops | FIXED (server name/drops; client profile, sheet) |
| GreenSlime ctor: slime hutch eggs (680/413/437/439, specialNumber 1) | none | LEFT (no Slime Hutch in this game) |
| MineShaft.monsterDrop: Void Ghost Pendant (808) 0.1% in the cavern at 10 Krobus hearts | none | LEFT (Krobus friendship not modelled) |
| monsterDrop: secret notes 3.3% with the magnifying glass, Woods 292, hard-mode 896/858, Qi beans special order, Haunted Skull cursed-doll clothes | none | LEFT (no Qi orders / dangerous mines / clothing items; the notes are FIXED in module 22) |
| server authority | client amounts never trusted: kind must live on the floor (MonsterRules.LivesOn), farmer at the floor and within 10 tiles, a floor visit number, 150 kills a visit, 600 a day, one special a visit | FIXED |
| Monster.parseMonsterInfo after the mine bottom (maxTimesReachedMineBottom >= 1, mineMonster): resilience +1/2, miss x2, health + Next(0, hp), damage + Next(0, dmg/2) | not applied | FIXED (MineMonsterInstance.ApplyProfile, snapshot deepestMineFloor >= 120) |
| RockGolem ctor: > 80 damage x2 / health x2.5, > 40 x1.5 / x1.75 | not applied | FIXED (MineMonsterProfile HealthScale/DamageScale) |
| MetalHead ctor: area 40 Turquoise, health x2; area 80 health x3 | tint random-shifted | FIXED (TintFixed) -> VISUAL-CHECK |
| GreenSlime ctor: cute 49% (health + 1/4, damage + 1); takeDamage 2.5% angry (damage x1.5, focused) | none | FIXED |
| Monster.updateMovement: walks toward the farmer one axis at a time (16 px slack) only inside moveTowardPlayerThreshold, else defaultMovementBehavior (jitteriness x 1.8 a tick: up/right/down/left/halt) at Data speed + addedSpeed | MoveTowards the farmer from anywhere at the prefab speed | FIXED (60 Hz tick port, Data/Monsters speed, threshold, jitteriness) |
| damageMonster knockback: getAwayFromPlayerTrajectory (50 +- 20 a axis) x weapon knockBackModifier; takeDamage setTrajectory /3 (full: slimes, Grub, crabs, RockGolem, Ghost, SquidKid; none: Duggy, Armored Bug); MovePosition slides it, velocity - velocity / slipperiness a tick | instant 0.12-tile step | FIXED (velocity + per-kind slipperiness) |
| damageMonster: setInvincibleCountdown(450 / 2), dagger 450 / 3, none for the dagger flurry; bombs/slingshot/thorns set none but an invincible monster takes nothing | every hit landed; flash always 225 ms | FIXED (TakeDamage invincibleMs, DamageMonstersInSwingArea special) |
| Character glow: red, rate 0.25 while invincible | red tint flash | MATCH |
| Bat: asleep (frame 4) until within 6 tiles / hit / focused; rotation steering pi/64 a tick, push clamp(5 - d/128, 1, 5) + extraVelocity, cap maxSpeed, x1.05 boost under 64 px; slipperiness 20 +- 5; Iridium Bat +1, Haunted Skull +3 / max 8; "batFlap" every 3rd frame | chased in a straight line, always awake | FIXED (BatTick/Steer) -> VISUAL-CHECK |
| Haunted Skull sheet (16x16, two frames a facing, blink after seen) | Lava Bat frames | FIXED (Haunted Skull.png in Resources/Monsters/Sheets) -> VISUAL-CHECK |
| Fly: grows in over 1 s, steering when in reach or on screen (push clamp(7 - d/128, 2, 7), cap 7, x1.1 boost), slipperiness 24 +- 10 | straight chase | FIXED (FlyTick) |
| Off-screen fliers (spawnFlyingMonsterOffScreen) focusedOnFarmers | n/a | FIXED (focused when spawned by the flying event) |
| Ghost: always steering with num3 400 (push 1.875, cap 5), slipperiness 8, addedSpeed -1 after a hit, no hit sound, death "ghost" | straight chase, "hitEnemy" | FIXED |
| Bug: crawls straight in its facing, turns around at walls, passes through the farmer; Armored Bug slipperiness -1, weapons "crafting" | chased | FIXED (BugTick, no solid body) |
| Grub: below half health crawls aside 2 s, curls up (16-19 at 125 ms), cocoon immune ("slimeHit" + "crafting", half knockback) 4.5 s, then a Fly | none | FIXED (GrubTick, SpawnAt Fly) -> VISUAL-CHECK |
| DustSpirit: hops 5-7 px a tick, sideways Next(-20, 21) / 5 each landing, 10% "dustMeep" at its voice pitch; seen within 8 tiles it charges (cap 5, slipperiness 10) | straight chase | FIXED (DustSpiritTick; line of sight and stomp below) |
| GreenSlime: 10% a tick drift sideways (leftDrift, 8% swap), in reach after 4 s (1 s focused) 1% a tick readyToJump 800 ms (frames 16-19) then the jump (trajectory / 2, slipperiness 10, "slime"); Frost Jelly 25% addedSpeed 2 | walked at the farmer | FIXED (SlimeTick) -> VISUAL-CHECK |
| GreenSlime.draw face: x 32 (+16 ready/focused), y 120 (+24 focused or hurt while not jumping), half alpha facing up | face fixed at (48, 120) | FIXED -> VISUAL-CHECK |
| SquidKid: in reach, no fireball pending, 1% a tick BasicProjectile(15, tile 10, 8 px a tick, "fireball"), next in 1.2-3.5 s; meanwhile 2% a tick dart at the farmer (velocity 8, slipperiness 8) | chased | FIXED (SquidKidTick, MonsterProjectiles.SquidFireball) |
| Skeleton: spots the farmer within 8 tiles ("skeletonStep", then walks toward them); bone throw 0.2% a tick, frames 20-24 at 150 ms, no wind-up sound | always chased; "shadowpeep" on wind-up | FIXED (MonsterRangedAttacks: shadowpeep removed) |
| LavaCrab halts out of reach; RockCrab bare runs away (sideways when > 3 tiles above/below) | crabs walked at the farmer | FIXED (WalkerTick) |
| RockCrab shell / pickaxe ("hammer", 5 shell points, "stoneCrack"), bomb blows it off, shell hit "crafting" | as original; pickaxe push now a trajectory | MATCH |
| RockGolem asleep (frame 16) until 3 tiles, "rockGolemSpawn", wake 16-23 at 75 ms, then threshold 16 / jitteriness 0.01 | woke but kept the old chase | FIXED (threshold/jitteriness after waking) |
| ShadowShaman: flees under 30 health; spell (2% a tick, 500 ms, 60% jinx else heal 60) | spell matched, no flee | FIXED (flee) |
| Hit sounds: slimes/Grub "slimeHit", MetalHead "clank", RockGolem "rockGolemHit"+"hitEnemy", Shadow "shadowHit"+"hitEnemy", Skeleton "skeletonHit"+"hitEnemy", Serpent "serpentHit", Ghost none, others "hitEnemy" | always "hitEnemy" | FIXED |
| Death sounds and poofs: slimes "slimedead" + 3 splats (TAS 44, colour x 0.66); Bat "batScreech" DarkMagenta (Haunted Skull "rockGolemHit"); Fly HotPink; Bug Violet "slimedead"; Grub Orange; DustSpirit "dustMeep" 4 puffs (50,50,80); RockGolem "rockGolemDie" TAS 46; MetalHead TAS 46 x3 + MediumPurple; Shadow TAS 45 + grey cross "shadowDie"; Skeleton TAS 46 x3 "skeletonDie"; LavaCrab Purple; Duggy DarkRed; Ghost "ghost"; Serpent "serpentDie"; Pepper Rex "skeletonDie"+"grunt" | always "monsterdead", no poof | FIXED (DeathAnimation) -> VISUAL-CHECK |
| Monster.shedChunks: 1-2 chunks on a landed hit, 4-8 (x0.75) on death, 8 px squares of the monster's own sheet at (0, spriteHeight x 4 + 16) (slime (0,120) tinted, Skeleton (0,128), crabs (0,120), DustSpirit (0,16)) | none | FIXED (RadialDebris.SpawnFromSheet) -> VISUAL-CHECK |
| Monster.resetAnimationSpeed: interval 175 - (speed + addedSpeed - 2) x 20 (Bug 40) | 175 ms for all; DustSpirit 45, Bug 175 | FIXED |
| Contact damage (Farmer.takeDamage with the monster's damage, i-frames, slime ooze) | TakeMineContactDamage (module 7) | MATCH |
| Mummy crumble / revive / bomb, BigSlime split, Duggy burrow, Shadow Shaman spell | SkullCavernMonsters.cs, DuggyBurrow.cs, MonsterRangedAttacks.cs | MATCH |
| Drops in the client: shown flying to the farmer from the server's grants (MineFinds.Show); offline fallback rolls Data/Monsters with Coal/Gold Ore for -4/-6 and only the special item when the monster carries one | client rolled everything, Wood/Fiber | FIXED |
| Adventure Guild board: Gil's slayer goals with the kill counts; Stats.cs.5129 toast when a goal is reached | "not recorded" page | FIXED (MonsterSlayerGoals.cs, NpcConversation.TryGuildBoard) |
| NPC.shake / shakeTimer: drawn Next(-1, 2) px off each way (RockCrab pickaxe 500, Skeleton throw 750, angry GreenSlime 1000, Mummy the last 2 s of its revive) | none | FIXED (sprite on a child "Sprite"; MineMonsterInstance.Shake) -> VISUAL-CHECK |
| GreenSlime.takeDamage: one 2.5% roll makes a cute slime angry (damage x1.5 once, focused) | two separate rolls | FIXED |
| Serpent.updateAnimation: turning flight (pi/64 every 4-6 ticks, push clamp(7 - d/128, 2, 7), cap 7, x1.1 under 64 px, 500 ms after a hit), drawn along its rotation | straight flight, head turned toward its movement | FIXED (SerpentTick, SerpentFlight uses FlightRotation) |
| Serpent.localDeathAnimation: death frames (0, 64) spinning away from the killer, 5 LightGreen puffs (row 5) with "cowboy_monsterhit" | "serpentDie" only | FIXED (SerpentRemains) -> VISUAL-CHECK |
| Royal Serpent segments / tail | none | LEFT (spawned only when GetAdditionalDifficulty() > 0: dangerous mines, not in this game) |
| DustSpirit hop: Character.update yJumpOffset / yJumpVelocity (-0.5 a tick), drawn at 2 x yJumpOffset and squashed, shadow at yJumpOffset scaled 4 + yJumpOffset / 64 | simulated, not drawn | FIXED (UpdateDrawing) -> VISUAL-CHECK |
| DustSpirit.behaviorAtGameTick:138 stomp 1% on landing: animations (0,128) 4 frames, destroyObject(adjacent Stone/Twig, null farmer) | none | FIXED (MineRock.Trample; /mine/stone Trampled: tile claimed for the visit, no XP, no drops; as in the original no stonesLeft / ladder roll since checkStoneForItems is not called; 24-tile reach, 60 a visit) |
| Utility.doesPointHaveLineOfSightInMine (Bresenham over Buildings): Skeleton spotting and throw, ShadowShaman spotting (with couldSeePlayerInPeripheralVision, 30% "shadowpeep", loses the farmer beyond 8 tiles, casts only spotted and not fleeing), DustSpirit seenFarmer | range only | FIXED (MineMonsterInstance.LineOfSight, RangedMonsterAttack.CanStart) |
| SquidKid / Bat / Fly / Ghost / slimes / crabs / golem / Bug / MetalHead / Brute: no line-of-sight check, they move straight toward the farmer with collision (updateMovement) | same | MATCH |
| PathFindController: Skeleton walking round walls, ShadowShaman / Brute re-pathing, DustSpirit running to an off-screen tile | straight walking; the Dust Spirit runs straight away until off screen (or stuck 2 s) then charges | LEFT (no path finder for monsters) |
| Ghost: LightSource 5 (greenLight, White x 0.7), Carbon Ghost 4 (sconce, (80,30,0)) following it; bob yOffset = sin(ms) x 20, shadow 3 + yOffset / 20 | none | FIXED (Light2D with the light mask, colour min(darkness, light); bob and shadow) -> VISUAL-CHECK |
| Fly: one "flybuzzing" loop for all flies, volume max(100 - d/16 tiles x 100) falling 1 a tick, stopped when a fly dies or is removed | none | FIXED (UpdateFlyBuzz) |
| Duggy going under: Back tile index 0 (hole), TileIndex 0 counts for the next pop-up | none | FIXED (DuggyBurrow.LeaveHole, "_mine_0" diggable) -> VISUAL-CHECK |
| Kill claims keyed by tile (ResourceClaims key includes TileX/TileY) | two monsters dying on one tile in a visit: the second kill refused ("already_processed") | FIXED (claims keyed by the request) |
| NpcConversation.cs changed: Gil's Adventure Guild board (TryGuildBoard) | showed a page "not recorded in this version" | FIXED (it is where the original shows the slayer goals and counts, so the new MonstersKilled counts are shown there: two pages of MonsterSlayerGoals.BoardText) |

Counts: matched 7, fixed 58 (14 of them also to check visually), left 5, visual checks 14 (14 fixed).
Tests: MonsterParityTests.cs (5): ExperienceAndNamesFollowTheConstructors (XP per kind, BigSlime x2/x3, Haunted Skull = Lava Bat),
KindsLiveOnTheirFloors, DropsFollowMonsterDrop (Sludge coal, one special, no ring_ ids, Burglar's Ring doubles, Bone Sword 4%, Armored Bug 874),
SlimeColoursGiveTheirExtraDrops, KillsAreCheckedAndGiveCombatExperienceDropsAndCounts (route: +Combat XP, MonstersKilled,
Mummy on floor 12 / far away / visit 0 refused, special once a visit), TrampledStonesGiveNothingButAreStillChecked (no XP, tile
claimed, visit/floor/reach still checked), HeldPinkCakeIsCheckedAndGivenOnceAVisit (BigSlime only, area 40+, one a visit, two kills on one tile). Monsters.json added to .dockerignore for the Docker context.
Checks (round 2, 2026-12-16): check_client Build succeeded; full backend 298/298 passed twice.
To check in Unity: bats asleep then swooping in turning arcs (Iridium Bats faster, the Haunted Skull on 77377 with its own sheet
and blink); flies growing in and buzzing round; ghosts drifting; bugs crawling straight and turning at walls; slimes drifting,
crouching (frames 16-19, faces 32/48 x 120/144) and leaping; grubs curling into a cocoon and a fly bursting out; dust sprites
hopping then charging; squid kids' fireballs and darts; the knockback slide after a hit and the red glow, a second swing
blocked during it; per-kind hit/death sounds, the coloured poofs and the chunks cut from each monster's sheet; the drops
flying to the farmer after a kill; Gil's slayer goal pages and the toast when one completes; MetalHead turquoise on 40-79;
round 2: the hit shake (crab pickaxe, skeleton throw, angry slime, reviving mummy), dust sprites hopping high with their shadow
and stomping stones next to them away, serpents weaving and their death spin with green puffs, ghosts bobbing with their light
(and the carbon ghost's orange one) on dark floors, the fly buzz getting louder near flies, the dark hole a Duggy leaves, the
Pink Cake bobbing inside a big slime.

### 9. Combat

Round started 2026-12-16.

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| MeleeWeapon(int): Data/weapons fields min/max/knockback/speed/precision/defense/type (0 -> 3)/area/critChance/critMult | WeaponStats.ApplyTo (Resources/Data/Weapons.json) | MATCH |
| Data/weapons values (1.5 text) | Weapons.json exported from the game's content (slingshot speed 308, Galaxy/Infinity/Dragontooth/Dwarf rows present) | MISSING-DATA (no 1.5 Data/weapons text in the repo to diff every row; the export looks like the real file) |
| Data/weapons has rows 0-65 in 1.5 | row 66 Iridium Scythe (1.6) in Resources/Data/Weapons.json, Content/Data/Weapons.json (server catalog) and ItemNames.json; no shop, drop, reward or code used weapon_66 | FIXED (round 2: removed from the three files) |
| setFarmerAnimating: swipeSpeed = 400 - 40 x speed - 40 x Farmer.addedSpeed, x (1 - weaponSpeedModifier) | 400 - 40 x speed, clamped to 40 ms, Emerald Ring only | FIXED (buff speed: coffee, Savage Ring, slime/frozen debuffs now change the swing; no 40 ms clamp) |
| doSwipe: sword interval swipeSpeed / 8 x 1.3, club / 5 x 1.3; FarmerSprite 232/240/248/256 frames 55, 45, 25, 25, 25 ms then 2 x interval; showSwordSwipe -> DoDamage at each frame start | SwingWeapon SwipeFrameStarts + hold, DamageMonstersInSwingArea per frame | MATCH |
| "swordswipe" / "clubswipe" on the swing; "clubhit" when damageMonster returns true for a club | same | MATCH |
| getAreaOfEffect sword/club per facing and frame; dagger 74 x 48 (+42) box per facing; Inflate(addedAreaOfEffect) | SwipeAreas / StabAreas (checked against bbox 48 x 32 and GetToolLocation +48) | MATCH |
| Dagger swing: animations 272-278, two frames of swipeSpeed / 4, "daggerswipe", one DoDamage | Stab() | MATCH |
| leftClick: a click past frame 3 queues another swing (anotherClick); a dagger click past frame 0 restarts at once | the press waits in the input buffer until the swing ends | LEFT (a dagger's click-to-cancel needs the shared input routing in NetworkPlayerController.ItemUse.cs, another session's file) |
| animateSpecialMove: scythes have none; cooldown > 0 refuses | TryWeaponSpecial | MATCH |
| Sword block: animation 234/243/252/259 held 500 ms, "batFlap", defenseCooldown 1500 (Acrobat / 2) | SwordBlock, WeaponCooldowns | MATCH |
| Club special: "clubswipe", animation 160-184 (150 + 40 + 40 + 170 + 75 ms), then triggerClubFunction: "clubSmash", 384 x 384 around the farmer, raw min..max (no ring attack), knockback 1.5, precision 100, no crit, triggerMonsterInvincibleTimer false; viewport Y -21, X +-32; dust TAS animations (0,128) 4 x 40 ms; clubCooldown 6000 | ClubSmash | FIXED (the smash set 225 ms invincibility; now none) |
| Dagger special: daggerHitsLeft 4, quickStab 272-278 at 15 ms, DoDamage at getUniformPositionAwayFromBox(48) after each, daggerCooldown 3000 | DaggerFlurry | MATCH |
| damageMonster with a dagger: daggerHitsLeft > 1 -> no invincibility and stunTime 50; else setInvincibleCountdown(450 / 3) | the flurry set no invincibility on any stab, no stun | FIXED (stabs 1-3 stun 50 ms, the 4th sets 150 ms; MineMonsterInstance.StunMs skips behaviour and movement) |
| weaponsTypeUpdate: "objectiveComplete" and addedScale 0.5 (-0.01 a tick) when a cooldown ends; drawInMenu red block cooldown / full time (dagger icon at (38,25)) | WeaponCooldowns, InventorySlotUI | MATCH -> VISUAL-CHECK (red block, icon swell) |
| DoDamage: min/max x (1 + attackIncreaseModifier), knockback x (1 + knockbackModifier), precision x (1 + weaponPrecisionModifier), dagger crit (c + 0.005) x 1.12, crit x (1 + critChanceModifier), multiplier x (1 + critPowerModifier) | MeleeHit.Swing | MATCH |
| damageMonster: skip hidden and invincible monsters (they do not count for "clubhit") | invincible monsters were struck (no damage) and counted | FIXED |
| isMonsterDamageApplicable: non-glider more than 1 tile away needs a clear tile walk (horizontal-first or vertical-first) without Buildings tiles or solid objects; slingshot exempt | none: swings reached through walls and stones | FIXED (MineMonsterSpawner.DamageApplicable) |
| damageMonster: Scout crit +50%, roll Next(min, max+1), crit if NextDouble < c + LuckLevel x c / 40 ("crit"), Max(1, roll(x mult) + attack x 3), Fighter x1.1 ceil, Brute x1.15 ceil, Desperado crit x2 | CombatMath.WeaponHit | MATCH |
| Monster.takeDamage: Max(1, dmg - resilience); miss if NextDouble < miss - miss x precision/10 -> Debris "Miss" LightGray | MonsterTakes; "Miss" was grey | FIXED (LightGray) |
| Damage Debris: orange (255,130,0), crit Yellow at 1 + amount / 300 | DamageNumbers.Show | MATCH |
| getAwayFromPlayerTrajectory x knockBackModifier; knockback <= 0 -> the monster's own velocity; Slipperiness -1 -> none | knockback 0 gave no push | FIXED |
| damageMonster: Galaxy Sword -> TAS 362 sparkle (50-120 ms) on every monster reached | none | FIXED (SheetAnimationEffect.Sparkle) -> VISUAL-CHECK |
| damageMonster: a crit that lands and does not kill -> five TAS 362 (one at 0.75, four at 0.5 staggered 50 ms, alpha 0.75) | none | FIXED -> VISUAL-CHECK |
| Farmer.checkDamage: contact damage Max(1, D + Next(-D/4, D/4)), raw D while blocking | raw D | FIXED |
| Farmer.takeDamage: an invincible monster neither hurts nor is parried | an invincible monster still hurt the farmer | FIXED (MineMonsterInstance contact check) |
| Farmer.takeDamage parry -> Monster.handleParried: only a moving monster takes damageMonster(d/2, d/2+1, knockback 0, crit 0); velocity reversed x3.5 (gliders x2); invincible 450 ms; "parry" | always took half the blow (with crit roll) and a double knockback | FIXED (MineMonsterInstance.Parried) |
| takeDamage: damage + Next(min(-1,-d/8), max(1,d/8)); defense = resilience + weapon addedDefense, less 0-20% when >= half the hit; Max(1, d - defense) | CombatMath.RollFarmerHit, TakeMineContactDamage weaponDefense | MATCH |
| Slime Charmer (520): GreenSlime/BigSlime do no damage (parry still happens first) | TryTakeMineHit wearsSlimeCharm after the parry check | MATCH |
| GreenSlime.onDealContactDamage (30%, immunity, Buff 13) runs before Yoba's roll | only on a hit that landed | FIXED (a Yoba-blessed slime hit can still slime) |
| Thorns Ring (839): reflected = d, or ceil((d + taken) / 2) when taken < 10; takeDamage(precision 1.0, trajectory / 2); Debris shows the reflected amount | reflected right; the number shown was after resilience | FIXED |
| Ring of Yoba (524): (0.9 - health/100) / (3 - LuckLevel/10) + 0.2 at <= 15 health, "yoba", Buff 21 5 s (CanBeDamaged false) | TryTakeMineHit, IsBlessed | MATCH |
| Phoenix Ring (863): at 0 health once a day: health min(max, max/2 + rings), "yoba", yellow glow, 13 rising sparks and a halo (Cursors2) | revives, "yoba", plus a notice "Nhẫn Phượng Hoàng đã hồi sinh bạn!" | FIXED (round 2: Combat/PhoenixReviveEffect.cs ports the glow, the 13 sparks and the halo; the notice removed, the original shows none) -> VISUAL-CHECK |
| Invincibility 1200 + 400 x Protection Ring (861); Debris red damage; "ow"; hitShakeTimer 100 x damage | LastHitInvincibleSeconds, HitFlicker, EnergyBarHud | MATCH |
| Ring.onEquip: 518/519 magnet 64/128, 527 light + magnet 128 + attack 10%, 529 knockback, 530 precision, 531 crit chance, 532 crit power, 533 weapon speed, 534 attack (+10% each), 810 defense +5, 859 luck +1, 887 immunity +4, 888 light + magnet | EquipmentEffects | MATCH |
| Glow rings 516 (radius 5, (0,50,170)), 517/527/888 (radius 10) | WorldLightingController.Farmers.cs | FIXED (module 28) |
| onMonsterSlay: Warrior (521) 10% + LuckLevel/100, Buff 20 +10 attack 5 s "warrior"; Vampire (522) +2 health; Savage (523) Buff 22 +2 speed 3 s; Napalm (811) explode(tile, 2, damageFarmers false); Soul Sapper (862) +4 energy | NetworkCharacterStats.OnMonsterSlain | MATCH |
| Hot Java (860): objectsToDrop + Coffee 25% else Triple Shot Espresso 10%, before monsterDrop (none with the special item) | rolled on the client and dropped as a local item the server never granted | FIXED (server /mine/kill RollDrops hotJavaRings; client drops it only offline) |
| Burglar's Ring (526) | server (module 8) | MATCH |
| Sturdy Ring (525) halves debuffs | TryApplyDebuff | MATCH |
| CombinedRing (880): effects of both rings | none | LEFT (no forge in this game, so no combined rings) |
| Forge (GetMaxForges 3, enchantments, Galaxy Soul -> Infinity weapons, Artful halves cooldowns) | none | LEFT (no Volcano forge in this game) |
| Slingshot ammo (canThisBeAttached): 378-390, 441, eggs (-5), fruit (-79), vegetables (-75) | server list also took Radioactive Ore (909, 80 damage) | FIXED (909 removed server and client) |
| PerformFire damage: mult (1/2/4) x (n + Next(-(n/2), n+2)) x (1 + attackIncreaseModifier); n: 378 10, 380 20, 382 15, 384 30, 386 50, 388 2, 390 5, 441 20, others 1 | SlingshotPouch.ShotDamage | MATCH |
| Shot hits a monster: damageMonster(box, dmg, dmg+1, false, who): attack x 3, Fighter/Brute, knockback away from the farmer, no invincibility | monster.TakeDamage(dmg) raw, pushed along the shot | FIXED (DamageMonstersInArea with MeleeHit.Projectile) |
| Shot speed (15 + Next(4,6)) px a tick x (1 + weaponSpeedModifier); spin PI / (64 + Next(-63,64)) a tick | 18 tiles/s, 720 deg/s | FIXED (Emerald Ring speeds shots) -> VISUAL-CHECK (spin) |
| Projectile: no collision for the first 100 ms; box 21 + 8 px; flies until it collides or leaves the map | hit at once, 0.35-tile circle, gone after 0.9 s | FIXED (grace, 29 px box, 3 s) |
| explosionAnimation: collision sound on anything hit ("hammer", "slimedead" for eggs, "explosion" for 441); explode radius 2 hurting farmers | "hammer" only on walls | FIXED |
| Shot sprite: ores/coal/wood/stone fly as ParentSheetIndex + 1 (the pebble), at 4x | the item icon at 0.6 | FIXED -> VISUAL-CHECK |
| beginUsing/tickUpdate: frames 42-44, face the aim, "slingshot" at full charge (0.3 s); canPlaySound makes only a full draw shoot | AimSlingshot | MATCH |
| PerformFire with nothing attached: red message (Slingshot.cs.14254) on any release | notice with the long description, only after a full draw | FIXED (HudToast.ShowError "Chạc ná chưa nạp đạn." on any release) |
| Slingshot.draw: aim cursor (mouseCursors 43) 181 px from the origin toward the mouse | SlingshotPullView.ShowReticle | VISUAL-CHECK |
| Weapon resale / sale price getItemLevel x 100 | GuildResalePrice (module 14/15) | LEFT (shops/shipping modules) |

Counts: matched 22, fixed 24 (5 of them also to check visually), left 4, missing data 1, visual checks 8.
Tests: CombatParityTests.cs (2): HotJavaRingAddsCoffeeToTheDrops (25% Coffee / 7.5% Triple Shot, two rings roll twice, special item only),
SlingshotTakesOnlyTheOriginalsAmmoAndHotJavaDropsAfterAKill (Radioactive Ore refused, explosive ammo and eggs load; Hot Java equipped:
coffee among /mine/kill finds).
Checks: check_client Build succeeded; full backend 300/300 passed twice (2026-12-16).
To check in Unity: the Galaxy Sword's sparkle on every hit and the five sparkles of a crit; the sword cooldown's red block and icon swell
(dagger icon offset); the slingshot shot flying as the small pebble, spinning at its own random rate, its aim cursor; glow rings' light;
monsters behind a wall or stone no longer hit by a swing; a parried bat thrown back; flurry stabs freezing a monster for a moment.
Round 2 (2026-12-16): Phoenix Ring revive visuals ported (yellow glow 500 ms, 13 Cursors2 sparks rising, halo fading in and out,
"yoba", no message); Iridium Scythe (weapon_66, 1.6) removed from the weapon data and names. The dagger click-cancel stays LEFT (lead).
Checks round 2: check_client Build succeeded; full backend 300/300 passed.

### 10. Skills

Round started 2026-12-16.

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| Farmer.gainExperience: skill 5 (luck) and howMuch <= 0 ignored; XP never capped | GameProgression.AddExperience (skill 0-4 only, int overflow clamp); every award goes through GameStateEndpoints.GainExperience on the server | MATCH |
| Farmer.checkForLevelGain thresholds 100/380/770/1300/2150/3300/4800/6900/10000/15000; level = highest crossed | GameProgression.LevelThresholds / LevelFromExperience | MATCH |
| Skill indices 0 farming, 1 fishing, 2 foraging, 3 mining, 4 combat | SkillExperience[0..4] and every GainExperience call (FishingSkill 1, CombatSkill 4) | MATCH |
| XP amounts come from the server: crops 16 ln(0.018 price + 1), forage 7, animals 5, fish formula, tree 12 / stump 1, clump 25, farm stone 1 (+5 coal roll), monsters ExperienceGained, fish ponds | GainExperience callers (Farming.cs, ForageEndpoints, FarmAnimals, Fishing, NaturalResources, MonsterKills, FishPonds); no endpoint takes an XP amount from the client | MATCH (mine stone XP keyed on the client's stone index, as decided in module 7) |
| GameLocation.checkAction forage: Gatherer's second item also gives gainExperience(2, 7) | ForageEndpoints.PickForage and FarmCave gave 7 once | FIXED |
| Farmer.newLevels: level counts at once (farmingLevel set in gainExperience); each crossed level queued (skill, level) | Client kept a PlayerPrefs "shown level" per device; server had no queue | FIXED (PlayerProgress.NewLevels on the server, AddExperience queues every crossed level, snapshot newLevels; screens follow the save across devices) |
| LevelUpMenu: the level's recipes are added only when its screen closes (getEffectiveSkillLevel / AddMissedLevelRecipes) | Craft/cooking checks used the raw level, so recipes unlocked mid-day | FIXED (RecipeSkillLevel = lowest pending non-5/10 level - 1; Craft, Cooking, quest recipe checks and the crafting page use it) |
| LevelUpMenu.getLevelPerk: combat +5 max HP per level except 5 and 10, given at night | NetworkCharacterStats counted every combat level immediately | FIXED (pending levels excluded until the screen closes) |
| getImmediateProfessionPerk: Fighter +15 HP, Defender +25 HP | NetworkCharacterStats max HP | MATCH |
| LevelUpMenu closes: health and stamina fully restored; stamina never raised by levels | NightResultsMenu.FinishLevel restores both; max stamina untouched | MATCH |
| Profession screens at 5 and 10 must be chosen; the screen cannot be skipped | /api/game/levelup refuses levels 5/10 ("Hãy chọn một nghề để tiếp tục."); ChooseProfession removes the pending pair | FIXED (server side) |
| Level 10 options follow the level 5 choice (getProfessionForSkill pairs) | Professions.cs options table | MATCH |
| Farmer.AddMissedProfessionChoices on load | Missing | FIXED (GameProgression.AddMissedProfessionChoices in the loader) |
| Screens in the order gained, before the ShippingMenu; 250 ms timerBeforeStart | NightResultsMenu order; no delay | FIXED (LevelStartDelay .25 s) |
| Sounds: "newRecord" once when the level-up menus open, "bigDeSelect" as each closes; no per-recipe sound | "newRecipe" per level, no close sound | FIXED |
| Recipe names on the level screen = the recipe's display name | Raw recipe key | FIXED (FarmhouseKitchen.RecipeDisplayName / ItemNames) |
| Farming level notes: watering can first, then hoe | Hoe first | FIXED |
| getEffectiveSkillLevel used only for tree seed drops (Forester/foraging >= 1) | FarmTree used the raw level | FIXED (WorldResource.HitterEffectiveForaging) |
| Statue of Uncertainty: canRespec = level >= 5 and no pending (s,5)/(s,10); respec re-queues (s,5) and (s,10) at level 10; 10000g | Secrets.CanRespec used only the level; ForgetProfessions did not queue screens | FIXED (both on the server; SecretsView mirrors) |
| Object.getPriceAfterMultipliers by category: Rancher x1.2 (-5/-6/-18 + mayonnaise/cheese/cloth/wool names), Tiller x1.1 (-75/-80, -79 not spawned), Artisan x1.4 (-26), Fisher x1.25 / Angler x1.5 (-4), Tapper x1.25 (-27), Blacksmith x1.5 (334-337, 910), Gemologist x1.3 (-2, -12) | Hand-made index lists (missed Cheese Cauli., some minerals, coffee counted as artisan) | FIXED (ObjectCategoryOf via GameObjectData; tests on 15 items) |
| Fighter/Brute: Ceiling(amount x 1.10000002384186) / x 1.14999997615814 in double; crit math in double | Float math (10 damage gave 11) | FIXED (CombatMath) |
| Coopmaster/Shepherd (friendship, faster growth, incubation) | module 4 code | MATCH |
| Agriculturist +10% growth | module 1 code | MATCH |
| Botanist iridium forage, Gatherer 20% double (forage, berries, truffles, farm cave) | ForageEndpoints, FarmCave, FarmAnimals truffles | MATCH |
| Tracker: arrows at screen edges to forage and artifact spots outdoors | Missing | FIXED (TrackerArrowsHud, Cursors 412,495,5,4) |
| Pirate double treasure chance; Scout/Desperado crit; Acrobat cooldown /2 | FishingTreasureRules, CombatMath, WeaponCooldowns | MATCH |
| SkillsPage: farmer title by total level, level number sprite (green when buffed), skill-area and profession hovers | Plain number, no hovers or title | FIXED (GameMenuPagesUI.DrawSkills) |
| Admin set-level: original has none | Admin can set levels applied now or left pending for the night | FIXED (Done flag) |
| Level effects include food buffs (fishing/mining/foraging buff levels) on server checks | Food buffs exist only on the client; server checks use the base level | LEFT (buffs not server-side, architecture) |
| Forester/Lumberjack/Miner/Geologist/Prospector/Excavator drop rolls | Rolled on the client, capped per tile by the server (modules 3/7 architecture) | LEFT (architecture) |
| Trapper/Mariner/Luremaster (crab pots), Coopmaster slime incubator | No crab pots or slime incubator in the game | LEFT (feature missing) |
| Level mails (fishing2, fishing6, marnieAutoGrabber, robinKitchenLetter) | Mail system | LEFT (module 29) |
| Tiller "not spawned" flag on -79 fruit | Approximated by item id (Cactus Fruit, Coconut... treated as spawned) | LEFT (no spawned flag on items) |
| Old PlayerPrefs pending screens | Lost on migration; professions return via AddMissedProfessionChoices | LEFT (one-off migration) |
| Recipe-per-level data | 1.6 recipe data | MISSING-DATA (module 17) |
| LevelUpMenu panel, stars, profession cards | NightResultsMenu | VISUAL-CHECK |
| SkillsPage numbers, hover box, title | GameMenuPagesUI.DrawSkills | VISUAL-CHECK |
| Tracker arrows sprite/position/rotation | TrackerArrowsHud | VISUAL-CHECK |
| Respec night screens after the statue | NightResultsMenu | VISUAL-CHECK |

Counts: matched 11, fixed 17 (4 of them also to check visually), left 6, missing data 1, visual checks 4.
Tests: SkillParityTests.cs (4): ExperienceAddsEveryCrossedLevelToNewLevels, MissedProfessionsComeBackAndRecipesWaitForTheirNight,
TheNightsScreensCloseOnTheServerAndProfessionsPriceLikeTheOriginal (levelup/profession flow; 15 shipping prices),
TheGatherersSecondForageGivesItsOwnExperience.
Checks: check_client Build succeeded; full backend 304/304 passed twice (2026-12-16).
To check in Unity: level-up panel, stars and profession cards with the 250 ms delay and sounds; skills page level numbers (green when buffed),
hover boxes, farmer title; Tracker arrows at screen edges (rotation at corners); respec at the statue gives the profession screens that night.

### 11. NPC gifts and friendship

Round started 2026-12-16.

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| NPC.getGiftTasteForThisItem 919-1039: universal category, tags, item id, Arch (Penny/Dwarf like), inedible hate, under 20g dislike, then personal id, tags, category in the order love/hate/like/dislike/neutral | NpcGiftTastes.TasteFor | MATCH |
| receiveGift 3708-3827: 80 / 45 / 20 / -20 / -40, quality 1.1 / 1.25 / 1.5 only on love and like, double arithmetic | NpcGiftTastes.React (float arithmetic before) | MATCH (now in double) |
| receiveGift 3720: birthday x8; birthdays by Data/NPCDispositions | NpcGiftTastes.IsBirthday (Leo's summer 26 added) | MATCH |
| receiveGift line: "$h" after love and like, "$s" after dislike and hate, none for the Dwarf | Only lines that had it in the data | FIXED (React) |
| receiveGift 3765: Krobus answers "..." on Fridays except to a neutral gift | Missing | FIXED |
| receiveGift: the Dwarf answers in Dwarvish before the translation guide (Dialogue.convertToDwarvish) | Missing | FIXED (NpcFriendshipRules.ToDwarvish, marks dropped first) |
| receiveGift emotes: 20 for love, 12 for hate, none otherwise; "give_gift" | Client chose them from the taste | MATCH (the emote now comes from the server) |
| tryToReceiveActiveObject 1522-1548: 2 a week unless birthday, then 1 a day; "already gave ... today" / "... 2 gifts this week" | One message for both | FIXED (two messages, weekly limit first) |
| updateFriendshipGifts: new week by TotalSundayWeeks, +10 after two gifts | WeeklyGiftReset | MATCH |
| Object.canBeGivenAsGift: every object but 911, no big craftables, furniture; rings, weapons, boots, hats, clothes are not objects | Seeds refused; rings, weapons, boots, hats, clothes accepted | FIXED (NpcGiftTastes.CanBeGiven, NpcGifts.CanBeGiven; such items now talk instead) |
| Quest items are refused (NPC.cs.3954) | Accepted as gifts | FIXED (Data type "Quest"; there is no questItem flag per stack) |
| Missing Stocklist 897: Pierre only, others "not interested" and not taken | Pierre MATCH; others took it as a gift | FIXED |
| Movie ticket 809: refused without the theatre | Accepted as a gift | FIXED (no cinema in the game: always refused) |
| Bouquet 458 (1386-1432): not datable, already dating, under 1000, under 2000, else Dating, +25, taken, emote 20, "Dating" message to everyone; no gift counted, no "give_gift" | Treated as a gift | FIXED (PlayerProgress.Dating, GiveBouquet) |
| Wilted bouquet 277 (1433-1461): only while dating; Friendly, at most 1250, emote 12 / none / 28, breakUp line, message to everyone | Treated as a gift | FIXED (GiveWiltedBouquet) |
| Mermaid's Pendant 460: refused under 1500; under 2500 -20 then -50 (ProposalRejected); house level 1 | Treated as a gift | FIXED (Propose, refusals only) |
| Pendant or Void Ghost Pendant accepted: engagement, wedding, roommate, divorce, spouse rules (14 hearts, -20 a day, half points, kiss +10, no weekly limit, jealousy -30) | No marriage in the game | LEFT (a whole feature; the item is kept and the villager says so) |
| NPC.checkAction 1629: first action adds friendshipData at 0; Krobus only introduces himself (NPC.cs.3990) | Points and gift at once | FIXED (Meet, HasMet, talk and gift routes) |
| Event.command_speak 216: whoever talks in a scene is met | Marnie, Demetrius, Clint, Willy stayed unknown after their scenes | FIXED (Meet in the milestone and story routes) |
| grantConversationFriendship +20 once a day; not for a gift | /api/game/npc/talk, TalkedOn | MATCH |
| Krobus in the Sewer and the Dwarf in the Mine can be talked to and given gifts | Only their shops opened | FIXED (NpcGifts.Greet, ShopPlacesView.ResidentAt) |
| The object in hand is a gift with either button, also without a pointer; never from the horse | Left click only; right click talked | FIXED (NpcConversation.TryOpen asks NpcGifts first) |
| resetFriendshipsForNewDay: dating -8 under 2500; -2 under 2500 (2000 if datable and not dated) when not talked to | No decay at all | FIXED (FriendshipMorning, AfterSilentDay) |
| changeFriendship: 0 to (max hearts + 1) x 250 - 1: 2249 datable, 2749 others or dating | Clamped to 2500 everywhere | FIXED (NpcFriendshipRules.Change in gift, talk, quests, events, admin) |
| changeFriendship: nothing for someone not met; no gain with the Dwarf before his language | Rows were created for anyone, even unknown names from /secrets/trash | FIXED (AdjustFriendship) |
| Event.chooseSecretSantaGift: multiplier 5 inside the rounding, limits untouched | (int) points x 5 (49 x 5 instead of 247) | FIXED |
| LetterViewerMenu ccBulletinThankYou: +500 for villagers met who are not datable | +500 for everyone, met or not | FIXED (CommunityRewards) |
| NPC.getHitByPlayer: slingshot hit -30, emote 12, "hitEnemy" | Shots passed as if at a wall | FIXED (/api/game/npc/hit, SlingshotShot) |
| checkForFriendshipAchievements: 1250 and 2500 points, counts 1/4/10/20 and 1/8 | GameProgression.Evaluate | MATCH |
| Amounts: the server computes every change; the client sends only the villager, the slot or the choice | Gift row was read before the transaction, so a talk at the same moment could be lost | FIXED (read inside Change) |
| SocialPage order: most points first | Alphabetical | FIXED |
| SocialPage: "???" for villagers not met; Sandy after the bus; Krobus and Dwarf once met | All names, Sandy always, no Krobus or Dwarf | FIXED |
| SocialPage: "(single)", "(boyfriend)", "(girlfriend)", the bouquet icon, full 10 hearts while dating | Missing | FIXED |
| SocialPage: talked-today icon and box (Cursors2 180,175,13,11) | Missing | FIXED (friendships route returns talkedToday) |
| SocialPage: two gift boxes; hover texts: none in 1.5 | Boxes MATCH, 4-8 px low | FIXED (positions) |
| SocialPage numbers are live | Reloaded only after a gift | FIXED (after a talk, a night, and on opening the page) |
| SocialPage: clicking a villager opens ProfileMenu (gift log, giftedItems), other farmers' rows | Missing | LEFT (module 25) |
| Billboard: Dwarf, Sandy and Krobus birthdays once met; the picture stays on a festival day | Never shown; hidden on festival days | FIXED (CalendarBillboard) |
| Gift lines of the Dwarf, the Wizard, Krobus and Leo | English | FIXED (Vietnamese in NPCGiftTastes.json) |
| Quest 25 (How To Win Friends), special orders onGiftGiven, "dumped" and accept_ dialogue events, quest of the day before the gift | The turn-in runs first; the rest is missing | LEFT (modules 13 and 22) |
| Server checks that the villager is near | The server has no villager positions | FIXED (module 12: NpcWhereabouts checks the map) |
| The Wizard in person | No Wizard figure in the game | FIXED (module 12) |
| Message to everyone "Slingshot_Hit", the hit villager's next line, the sprite debris | Missing | LEFT (a free message anyone could repeat; the line belongs to module 13) |
| Stardrop as a gift | Refused by design (one of a kind here) | LEFT (project decision) |
| Birthday, bouquet, pendant, limit and Krobus texts (Strings/StringsFromCSFiles, Characters) | Not in the project: written in Vietnamese from their meaning | MISSING-DATA |
| NPCGiftTastes.json is the 1.6 table (books, trinkets) | | MISSING-DATA |
| Farmer hand-over: grab frames played backwards (animateBackwardsOnce, 50 ms) | Grab clip played forwards | VISUAL-CHECK |
| SocialPage layout: partitions, status text, talk box, bouquet icon, Krobus and Dwarf pictures | GameMenuPagesUI.DrawSocial | VISUAL-CHECK |
| Emotes over Krobus and the Dwarf, emote 28 on a break-up | NpcGifts.ShowReaction | VISUAL-CHECK |
| Calendar pictures of the Dwarf and Krobus | CalendarBillboard | VISUAL-CHECK |

Counts: matched 7, fixed 32 (2 of them in module 12), left 5, missing data 2, visual checks 4.
Tests: FriendshipParityTests.cs (5). ReviewFixTests (gift week) and AdminSkillTests (bulletin board) follow the new rules; MilestoneTests checks who is met in a scene.
Checks: client check succeeded; CropParityTests: the harvest test gets a 36-slot bag (it failed about 1 run in 20, when a silver berry left no slot for the others); full backend suite after the last change: 309/309 twice in a row.

### 12. NPC schedules and pathing

Round started 2026-12-18.

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| NPC.getSchedule 4342-4423: season_day, day_hearts, day, Pam's "bus", rain2 / rain, season_weekday_hearts, season_weekday, weekday, season, spring_weekday, season_spring_hearts, spring | Rain and the bus came before the dates; no hearts anywhere (NpcSchedule.Load) | FIXED (NpcScheduleRules.Choose) |
| getSchedule 4365: rain2 on half of the rainy days, by Game1.random | Every even day | FIXED (a roll from the day and the name, so a resumed save and the server agree) |
| getSchedule: a bare weekday asks for no hearts ("Wed_6" of the data is never used) | Same | MATCH |
| parseMasterSchedule 4071: GOTO, GOTO season, NO_SCHEDULE, a missing target falls back on spring | Missing target and NO_SCHEDULE fell through to the next key | FIXED (Parse) |
| parseMasterSchedule: "NOT friendship X n" against the real friendship, spring when one is reached | Header skipped, always read as a new save | FIXED |
| parseMasterSchedule: "MAIL x" (bus, beach bridge) picks the second or the first entry | Header skipped | FIXED (ccVault, beachBridgeFixed from the save) |
| parseMasterSchedule: time 0 sets the starting place; entries without a map stay on the last one; facing optional, 2 | Time 0 was a walk; entries without a map or a facing were dropped | FIXED (ParseWalks) |
| parseMasterSchedule: "a1200" leaves early by the walked distance (2 px a tick, steps of 420 ticks), never before 6:10; plain times are departures | Every walk left early, by an estimate | FIXED (TravelMinutes) |
| parseMasterSchedule: "bed" is the end of default, else of spring, with the "x_sleep" animation | Place only, no animation | FIXED (TryFindBed) |
| changeScheduleForLocationAccessibility 4046: JojaMart_Replacement, CommunityCenter, Railroad before summer 4 | Missing | FIXED (IsAccessible) |
| dayUpdate: the day starts at the default position and facing (Game1.cs 2690) | At the end of the last walk, asleep | FIXED (NpcHome) |
| getSchedule: Willy away on day 1; Kent from year 2 | Both always there | FIXED (NpcHome.IsInTown) |
| Schedules follow the morning's friendship, once the save is loaded | Not used | FIXED (NpcActor.LoadDay waits for the snapshot, at most 5 s) |
| Utility.GetAllPlayerFriendshipLevel: the highest of all farmers | The farmer's own points: every farmer has a valley of their own here | LEFT (project decision: villagers are simulated per farmer) |
| Marriage schedules, marriageJob, spouse in the farmhouse | No marriage in the game | LEFT (module 11) |
| Leo, islandScheduleName, island visits | No Ginger Island in the game | LEFT |
| checkSchedule 3120 every ten minutes; walks that fall due on the way are queued | Skipped to the last walk due | FIXED (NpcWalker.CheckSchedule) |
| populateRoutes 5872, getLocationRoute 4026: first route of a depth-first walk; no Farm, Backwoods, Woods, Tunnel; locker rooms by gender | Shortest route over the loaded warps; a villager without one was put at the goal | FIXED (NpcPathWorld.Route) |
| PathFindController.findPathForNPCSchedules 523: Buildings and NoPath tiles, terrain preferences, 30000 steps | A path of our own over the colliders of the farmer's map, straight line when none | FIXED (NpcPathWorld.Path, map data by tools/make_npc_path_maps.py) |
| The maps of the farmer's absence: villagers walk there too, tile by tile | Straight line off screen | FIXED (same walker on every map) |
| moveCharacter: 2 px a tick, box inside the tile with 2 px left, then the next tile | 1.875 tiles a second, along points | FIXED (NpcWalker.FollowRoute, same speed) |
| moveCharacter: of two villagers who meet the first by name goes on | Walked through each other | FIXED (MustWait) |
| Character.MovePosition 435-565: stands still in front of the farmer, emote 8 or 40 after 3 s, runs through at speed 4 after 5 s | Walked through the farmer | FIXED (Move, FarmerInTheWay) |
| Farmer.Update 5346: a villager pushed for 0.4 s trembles, after 1.5 s lets the farmer by | Missing | FIXED (NpcActor.UpdatePushing) |
| MovePosition: other farmers also stand in the way | Only the local farmer | LEFT (villagers are simulated per client) |
| characterDestroyObjectWithinRectangle 7596: villagers break placed objects, emote 12 | Objects can only be placed on the farm, where no villager walks | MATCH (nothing to break) |
| checkDestroyItem also tramples forage on the way | The forage stays | LEFT (the server owns the forage; a client report of it would be a free delete) |
| handleWarps 378: warp or door tile under the next step; "doorClose" on the map left and on the map entered | Warp at the tile's middle, no sound | FIXED (HandleWarps) |
| Interior doors open for villagers | InteriorRoomDoors | MATCH |
| Game1.warpCharacter 8050: Beach is the Night Market on winter 15-17 | Same | MATCH (ShownMap) |
| warpCharacter: Maru's hospital and Shane's JojaMart clothes | Usual clothes | FIXED (NpcWorkSheets.asset, NpcActor.Looks.cs) |
| startRouteBehavior 3404, reallyDoAnimationAtEndOfScheduleRoute 3338: opening, loop and closing frames of 100 ms, the closing ones before the next walk | Same frames | MATCH |
| "offset x y", sleeping (0, -4) / Sebastian (0, 12) and penny_dishes (0, 16) offsets | Missing | FIXED (NpcSchedule.AnimationOf) |
| Clint's hammer: 32 px wide frames, "hammer" at each blow | Frames of 16 px, silent | FIXED (SpecialFrame) |
| Willy fishing (dick_fish): 16x64 frames, "slosh" | Frames of 16x32, silent | FIXED (SpecialFrame) |
| abigail_videogames: the picture on the screen, emote 52 | Missing | FIXED (ShowGameScreen) |
| randomSquareMovement 5783: straight steps, a new tile 12 to 18 s after the last | 6 to 12 s, by a path | FIXED (StrollInSquare) |
| returnToEndPoint 5819: back to the middle, off at the next step of the clock | Left from where he stood | FIXED (ReturnToSquareMiddle) |
| AnimatedSprite.AnimateUp: 175 ms a frame, 125 when charging; "Cowboy_Footstep" when no music plays | Frames only | FIXED |
| Dialogue.exitCurrentDialogue, faceTowardFarmerForPeriod 991: the villager stays and looks at the farmer 4 s, 2 s if walking, within 3 tiles; a busy one keeps at it | Walked on at once, facing lost | FIXED (SetTalking, UpdateManners) |
| checkAction 1592: a sleeper only mumbles (emote 24, shake), for a present too | Talked and took gifts asleep | FIXED (MumblesAsleep) |
| isOnSilentTemporaryMessage 3288: no talk with the flute or the cards | Talked | FIXED (IgnoresFarmer) |
| setTemporaryMessages, endOfRouteMessage: the line of the walk ("Strings/schedules", "Strings/animationDescriptions") | Parsed and kept (NpcWalk.Message), not said: the string files are not in the project | MISSING-DATA |
| arriveAt 2581 "X_Entry" (1 in 2), performTenMinuteUpdate 2513 "X_Ambient" (1 in 10) above the head | Missing | FIXED (SayEntryLine, SayAmbientLine) |
| getHi 2547, sayHiTo: villagers greet each other | Missing (no NPCDispositions: manners, anxiety, age) | MISSING-DATA |
| Sebastian's "sebastian_keyboard_up" | Not in animationDescriptions either | MISSING-DATA |
| saloonSportsRoom, Trailer_Big (pamHouseUpgrade) | Trailer_Big: module 20; no sports room | FIXED in module 20 (Pam and Penny) / LEFT (sports room) |
| Pam at the bus: "bus" 8:30 at (21, 10); the trip needs her there | NpcScheduleRules, DesertBus.DriverPresent | MATCH |
| Shopkeepers serve only at their counter | NpcShop asks for the visible villager near the counter | MATCH (the villagers now keep the original's hours) |
| updateConstructionAnimation 805: Robin works on the site, also by the farmhouse during an upgrade, not on festival days | Two Robins during a building; none at a house upgrade | FIXED (NpcActor.IsBuilding, FarmRanchView) |
| Wizard at WizardHouse (3, 17), no schedule | Not in the game | FIXED (NpcCatalog entry, NpcWorldBootstrap, AcceptsGifts) |
| Sandy at SandyHouse (2, 5); Gunther (3, 8); Marlon (5, 11); Gil, Krobus (31, 17) and the Dwarf (43, 6) at their places | Same | MATCH |
| A day joined in the afternoon, a clock set by the admin | Villagers started at the next walk | FIXED (NpcWalker.RunAhead) |
| Server: the villager is near when given a present, talked to or hit (tryToReceiveActiveObject runs on his map) | No check | FIXED (NpcWhereabouts: his day must pass through the farmer's map. The minute is not checked, the clock runs on the client; silent without a fresh presence, in scenes and on festival days) |
| Walks, counters, doors on the 1.6 maps; farmer pushing and being run through | NpcActor | VISUAL-CHECK |
| Clint hammering, Willy fishing, sleepers in bed, Penny's dishes | NpcActor.Looks.cs | VISUAL-CHECK |
| Abigail's game picture (156, 240) px on the 1.6 shop map | ShowGameScreen | VISUAL-CHECK |
| Maru's and Shane's work clothes | NpcWorkSheets.asset | VISUAL-CHECK |
| Wizard in his tower, at festivals and in the social menu | NpcCatalog.asset | VISUAL-CHECK |
| Robin hammering by the farmhouse | FarmRanchView | VISUAL-CHECK |

Counts: matched 8, fixed 37, left 6, missing data 3, visual checks 6.
Tests: ScheduleParityTests.cs (10): every walk of every day has a way and ends at its place, the choice of the entry, GOTO / NOT / MAIL, times, bed, closed places, blocking and charging, doors, squares, a resumed day, the server's presence rule. GameProgressTests hands Robin her gift in her shop (she never comes to the farm); DockerContextTests expands `*` in the linked files.
Checks: client check succeeded; full backend suite 319/319 twice in a row. No Unity Editor was connected: nothing was seen on screen.
Note: tools/make_npc_path_maps.py is ignored by .gitignore (/tools/**/*.py): add it with `git add -f`. LocationManager.FindNpcWarpRoute has no callers left outside itself.

### 13. NPC dialogue

Round started 2026-12-18.

| original (file:line, value/branch) | ours (file:line, value/branch) | verdict |
|---|---|---|
| NPC.CurrentDialogue 382, resetCurrentDialogue: a stack per villager, filled the first time it is asked for, new every day | One line per weekday key, read again at every talk | FIXED (NpcTalk.StackOf, DialogueStack) |
| loadCurrentDialogue 2671: seed DaysPlayed * 77 + id / 2 + 2 + home x * 77 + home y * 777 | No seed | FIXED (DialogueKeys.ForDay; the farmer's name stands in for uniqueIDForThisGame) |
| loadCurrentDialogue: 2.5% at 1+ hearts "I heard that ... likes ..." from Data/NPCDispositions | Missing; our Characters.json has only empty entries | MISSING-DATA (the roll is still made, so the rain roll after it is right) |
| loadCurrentDialogue: in the rain 50% a line of Characters/Dialogue/rainy; not Krobus on a Friday, nor Penny in her new house | rainy.json never read | FIXED (NpcDialogueFiles.asset) |
| tryToRetrieveDialogue 3043: season first, then no season; date (year 1), date_year, weekday with 10/8/6/4/2 hearts and its _year, weekday, weekday_year | Weekday, weekday + "2", "Introduction" | FIXED (DialogueKeys.Retrieve) |
| Keys "4_*" of Krobus (1.6's data: the 4th of any year) | Not found | FIXED (after date_year) |
| Pierre Wed reads Sat once the center is open; Caroline summer_Mon reads summer_Wed; Penny fall_Mon4 with pamHouseUpgrade | Missing | FIXED (pamHouseUpgrade is built since module 20) |
| _inlaw_, _roommate_, MarriageDialogue, divorced, engagement | No marriage in the game | LEFT (module 11) |
| "Introduction": an activeDialogueEvents topic of days 1-6, once per villager, also without a line for the day | Day 1 only, or whenever a key was missing | FIXED (ActiveTopics, "Name_Introduction" kept by the server) |
| checkForNewCurrentDialogue 2930: a topic with a line clears the stack and is said once | Missing | FIXED (DialogueKeys.ForTopic, NpcTalk.Talk) |
| WorldChangeEvent topics cc_Greenhouse 3, cc_Minecart / cc_Bridge / cc_Bus / cc_Boulder 7 days from the morning after | Missing | FIXED (ActiveTopics, from Milestones.RoomDays) |
| JojaMart.viewJojaNote: joja_Begin, 7 days from the first look at the form | Missing | FIXED (from joining: the form cannot be opened before) |
| Event command addConversationTopic, 4 days: cc_Complete (event 191393), cc_Begin (Lewis's tour) | Missing | FIXED (BeginTopic; the event scripts are not in the project: which scene begins which topic is from the lines themselves) |
| FullCrabPond, 14 days: Willy's line and a Pearl | Own route that gives the Pearl once | MATCH (FishPondView; now it also takes the place of his day's line) |
| dumped_*, secondChance_* (after the group scene), lines and "emote 12 instead of a gift", quest 25 | The group scene (Data/Events) is not in the project, so the topics never begin | LEFT (ForTopic already repeats "dumped" lines if one ever does) |
| movieTheater, pamHouseUpgrade, emilyFiber, lucky_pants_lewis topics | movieTheater since module 20; the others need event 611173, a special order and worn Lucky Shorts | FIXED (movieTheater) / LEFT |
| checkForNewCurrentDialogue: Map_X_Y, Map_weekday, Map10/8/6/4/2, Map; with the season in front, then without | Missing | FIXED (DialogueKeys.ForPlace) |
| The season goes in front without "_" ("summerTown"), so "summer_Town_57_40" of the data is never said | Same | MATCH (kept, with a test) |
| Place lines are removeOnNextMove: gone when the villager walks on (PathFindController 145, NPC 3186) | Missing | FIXED (NpcTalk.Moved) |
| checkAction 1588 order: asleep, first meeting, quest, news, silent, gift, talk | Gift first; silent villagers took gifts | FIXED (NpcGifts.TryGive, NpcConversation.TryOpen) |
| checkAction: a "silent" villager does speak when there is news or a line for the place | Never | FIXED (NpcTalk.IsSilentTo) |
| checkAction: an empty stack says nothing (no box, returns false) | The same line for ever, "..." without one | FIXED (NpcTalk.Talk) |
| grantConversationFriendship: 20 points with the first talk, not when there is nothing to say | With every click | FIXED (server rule unchanged) |
| Krobus and the Dwarf talk first; the shop opens when they have nothing more to say | Shop at once, no line of their own | FIXED (NpcGifts.Greet, NpcShop.Places.cs) |
| convertToDwarvish for the Dwarf's lines until they are understood | An invented notice | FIXED (NpcTalk.Voice; one converter for both sides) |
| checkAction: worn Lucky Purple Shorts (Lewis jumps, Marnie laughs) | The shorts cannot be worn | LEFT |
| setTemporaryMessages, schedule route lines and "Strings/animationDescriptions" messages | Strings/* are not in the project | MISSING-DATA |
| Resort lines and HasLocationOverrideDialogue, Leo's memories | No Ginger Island | LEFT |
| Henchman, Bouncer's club card question, Mister Qi | Not villagers in this game | LEFT |
| getHitByPlayer 1577: the stack is cleared for one of two lines | Nothing said | FIXED (NpcTalk.Hit; the two lines are written anew, NPC.cs.4293/4294 are not in the project) |
| drawDialogue(npc, text) for gift answers and quest thanks: pushed on the stack, "$e" waits for the next talk | All pages at once | FIXED (NpcTalk.Say) |
| addExtraDialogues, extraDialogueMessageToAddThisMorning | Only marriage and the farmhouse use them | LEFT |
| Event.checkAction: festival line once, "$e" step by step, then silence; counts as the day's talk | All pages, every time, no points | FIXED (NpcTalk.TalkAtFestival) |
| Event actors without a festival line say their day's line | An invented greeting | FIXED |
| GetFestivalDataForYear | FestivalDialogue.For | MATCH |
| parseDialogueString: "#" segments, shorter than 2 letters ignored | Regular expressions | FIXED (DialogueText.Parse, a port) |
| "$b" same box, "$e" ends the box and the next talk goes on | Both were pages | FIXED (DialogueText.Next) |
| "$k" beside an emotion drops the rest; alone it is eaten as an emotion | Portrait 0 | FIXED (kept as the original does it) |
| "$1 id": the first line once, then the others | The id was cut, both were said | FIXED (the server keeps the id) |
| "$c p" | Always the first line, no roll | FIXED |
| "$d joja / cc / bus / kent" | Both halves were said | FIXED |
| "$p id": A or B | Both halves were said | FIXED (like the original only the first id is read) |
| "$q ids key": asked until one id is answered, then the other line | Question and answers were cut out | FIXED (DialogueText.IsQuestion, NpcConversation.ShowQuestion) |
| "$r id points key": changeFriendship, addSeenResponse, the answer's line in the same box | Missing | FIXED (/api/game/npc/answer: points from the server's copy of the line) |
| chooseResponse takes the first answer with the same key (Abigail Sun2) | - | FIXED (both sides) |
| Sam Wed: 8820 and 8821 are not among the ids of "$q 19/20", but chooseResponse takes the first answer with the same reply, so 20 is remembered and he never asks again | Same | MATCH |
| A question cannot be left with Escape | - | FIXED (mustAnswer) |
| "$y 'question_answer_reply'": no points, the reply clears the stack, "*" is "$b" | Read out as text | FIXED |
| "[184]": an object for the bag, lost when it is full (Sandy on Saturdays) | Number read out | FIXED (/api/game/npc/line, once a day per line) |
| checkEmotions: $h $s $u $l $a, then $ and 1 or 2 digits; $neutral for every new string | The portrait stayed for the next page | FIXED (DialogueText.CheckAttributes) |
| "%" in front: nobody speaks, no portrait | "%" cut, with portrait | FIXED (NpcDialoguePage.Narration) |
| "^" and "¦": by gender, per segment | "^" only, over the whole text | FIXED |
| @ %adj %noun %place %name %firstnameletter %band %book %farm %favorite %year %kid1 %kid2 %pet %rival %fork %time | Only @; the "%" was cut | FIXED (words in Vietnamese; the two noun draws differ) |
| %spouse | Only in "married" lines, nobody is | LEFT (stays as it is, as in the original for a single farmer) |
| %revealtaste (ParseGiftReveals): the gift log learns the taste | Our gift log is filled by gifts given | FIXED in module 26 (the server learns it when the line is told) |
| 1.6's marks in our data: $query, ${a^b}$, %noturn, %season, "a or b by the week" with two bars | Read out as text | FIXED (DialogueText.Tidy) |
| $t | Not a command of 1.5, nor in our data | MATCH |
| One Dialogue class for villagers, scenes and festivals | NpcDialogue.Parse had its own | FIXED (Parse uses DialogueText) |
| Language of Characters/Dialogue (about 232,000 letters), FestivalDialogue.json | English; the rest of the game is Vietnamese | MISSING-DATA (translation is a data job of its own) |
| The box of a question, the box without a portrait, the Dwarf's and Krobus's talk before the shop | Same box code as before | VISUAL-CHECK (Unity was not connected) |
| Place and news lines while walking round town, festival talk step by step | - | VISUAL-CHECK |

Checks: client build OK; backend suite 329/329 twice (10 new tests in DialogueParityTests.cs). One of them reads every line
of the 33 villagers' files, rainy.json and the festivals, for men and women, before and after every question, and fails on
any command left in the text.

### 14. Shops

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| SeedShop.shopStock: seed lists, x1.5 stocklist, year 2 goods, fertiliser from day 15, saplings, catalogue 1308, bouquet at 8 hearts | Same lists and prices | MATCH |
| Utility.getJojaStock (Utility.cs:1298): x2.5, x2 for members | Same | MATCH |
| Saloon base goods and recipe prices; Cookies after event 19 | Same | MATCH |
| Hospital, ice cream stand (summer, 250g, someone 1-3 tiles behind), Sandy's weekday goods, Krobus's weekday goods, desert weekday trades, Hat Mouse, Marnie's supplies, Dwarf prices | Same | MATCH |
| Clint: ore prices and year 2 prices, upgrade prices and order, two days | Same | MATCH |
| Magic boat by night; cart on Fridays and Sundays until 20:00 | Same | MATCH |
| ShopMenu.setUpStoreForContext: the categories each shop buys | Same | MATCH |
| Door hours, festival days, Pierre's Wednesday, where each keeper must stand, absent notes | Same | MATCH |
| Wallpaper and flooring, Casino, Qi, Volcano and island shops, movie box office, Krobus gone after marriage, Key to the Town | Those features do not exist here | LEFT (not in our game) |
| difficultyModifier | Always 1 | MATCH |
| Daily random stock: uniqueIDForThisGame/2 + DaysPlayed | Was seeded per farm. Now one shared world id, so everyone on the same day sees the same Sandy, Krobus, Robin, cart and dish stock | FIXED |
| Utility.generateLocalTravelingMerchantStock and addToStock's index rule for 347/136/433 and furniture | Same index order and seed | FIXED |
| Night Market traveller sells the Wedding Ring recipe (500g) | Was missing | FIXED |
| Utility.getCarpenterStock: order and furniture sampling, 2076 once the house is upgraded | Rewritten in the original order | FIXED |
| Utility.getAdventureShopStock: Galaxy weapons, Gil's goods, Explosive Ammo recipe at its skill level | Same list, ordered as the original | FIXED |
| AdventureGuild.gil: a reward per finished slayer goal | Server route that checks the kills, the spot by Gil and the bag space, and gives each reward once | FIXED |
| Marlon item recovery: one price for the whole stack, one per visit | Same | FIXED |
| Weapon resale: getItemLevel * 100 / 2; ring resale: half the sale price | Same; slingshots and scythes are worth 0 | FIXED |
| ShopMenu buy-back rows during the same visit | Kept on the server per visit at the price paid | FIXED |
| ShopLocation.sellToStorePrice shelf: 4% per right click, always on left click, 11 slots, nightly 4%/15% sales | Same | FIXED |
| Cranberry Seeds are worth half when sold | Same | FIXED |
| Krobus's and the fair's Stardrop are eaten at once | Same, energy rises at once | FIXED |
| Shared quantities between farmers (SynchronizedShopStock) | Each farmer lives in their own day, so each has their own quantity | LEFT (design of our online world) |
| Keeper standing at the counter | Client check only; the server knows keepers' days, not their minute position | LEFT |
| Tackle price by uses left | Detached tackle does not keep its wear here | LEFT |
| Events 2120303 and 3910979, Willy's 732 and 2312 | Those events and mails are not in our game | LEFT |
| Utility.getFishShopStock: Willy's order | Rods come after the tackle as in the original | FIXED |
| ShopMenu layout: 1080x680, 110 px rows, arrows, scroll bar, 0.5 alpha price, barter icon and count, no empty rows | Redrawn in the original's pixels | FIXED |
| receiveLeftClick: 1, Shift 5, Shift+Ctrl 25, limited by money, stock and stack size | Same; the server checks them again | FIXED |
| Game1.cs:4062: a held right button repeats after 650 ms, every 50 ms | Same; held clicks are joined into one request | FIXED |
| Selling: left click the whole stack, right click one, Shift half; hover shows "name xN" and the stack's price | Was one at a time; now the same | FIXED |
| Sounds: dwop, purchaseClick, purchaseRepeat, newRecipe, shwip, shiny4, cancel, sell + purchase | Same | FIXED |
| Unaffordable: cancel sound and the money box shakes for a second; coins fly on a sale | Same | FIXED |
| Closing: Esc, E, or a click 64 px outside the menu | Same | FIXED |
| setUpShopOwner: portrait and line by shop, day and dice; none for JojaMart, the clinic, ice cream and festival booths | Same rules, Krobus and the Dwarf get their portraits | FIXED |
| Recipe tooltip lists its ingredients | Same | FIXED |
| Star token icon is Cursors (202, 373) | Same | FIXED |
| Desert trader's Hay row reads "x3" | Same | FIXED |
| GameLocation.carpenters: while Robin builds, the counter opens the shop directly | Same | FIXED |
| AdventureGuild.gil: no reward gives a line, the second talk in a visit is snoring | Same | FIXED |
| Bought item is held on the cursor | Goes straight to the bag; a full bag refuses the purchase | LEFT (the server owns the bag) |
| Right-click shelf roll of 4% for each repeat while holding | One roll for each joined request | LEFT (requests are joined) |
| Gil's Telephone for Magma Sprites | No telephone function and no volcano here | LEFT |
| Crab Pot (710) at Willy's | Crab pots are not in the game | LEFT |
| Villagers' "I bought your item" lines (getPurchasedItemDialogueForNPC) | Not shown; the lines exist only in English | LEFT |
| Shelf purchases count as earnings in the original | Buying your own goods back undoes the earnings (leaderboard protection) | LEFT (our rule) |
| ShopMenu owner lines, Gil's snoring | The original string files are not in the project; Vietnamese lines written by hand | MISSING-DATA |
| Shop menu on screen: rows, scroll bar, portrait, owner line, coins, buy-back mark | Built but not seen: Unity was not running | VISUAL-CHECK |
| Hold to buy and sell with a real server delay | Built, not seen in the game yet | VISUAL-CHECK |
| Krobus and Dwarf portraits; Gil's rewards as bottom-left messages | Built, not seen in the game yet | VISUAL-CHECK |

### 15. Shipping

| Original | Ours | Verdict |
|---|---|---|
| sellToStorePrice (Object.cs:5427): base price x quality 1 / 1.25 / 1.5 / 2, cut to a whole number, then the professions, cut again | Same order and rounding (JsonItemCatalog, SalePrice) | MATCH |
| getPriceAfterMultipliers: Rancher, Tiller, Artisan, Fisher / Angler, Tapper, Blacksmith, Gemologist | Same | MATCH |
| Wine x3, Juice x2.25, Jelly and Pickles x2 + 50, Honey x2 + 100, Roe 30 + half the fish; Cranberry Seeds (493) at half | Same | MATCH |
| Aged Roe is twice the roe, whose half fish price is already cut (Rainbow Trout, 65g: 62 -> 124) | Was fish + 60 (125 for odd prices), on the server and in the client's price tag | FIXED (both sides) |
| sellToStorePrice: anything above 0 sells for at least 1g | No lower limit | FIXED |
| canBeShipped (Object.cs:1087): any object that is not a quest item, 460 or 911; rings, boots, hats, weapons and machines are no Objects; price 0 does not matter | Went by a hand-made category list: Hay was refused and 31 rings were accepted | FIXED (ShippingRules.CanShip from the object data) |
| The Stardrop can be shipped (7777g) | Refused on purpose: the Fair sells it for tokens | LEFT (our rule, StardropTests) |
| The bin takes goods from a farmer beside it | The server took them from anywhere | FIXED (presence within 4.5 tiles; the client sends its position first and applies the exact rule) |
| Farm.lastItemShipped: one take-back, then nothing until something else is shipped; cleared overnight | The whole bin could be emptied stack by stack | FIXED (LastShippedTaken, snapshot lastShipped) |
| Take-back with a nearly full bag (addItemToInventoryBool adds what fits) | Refused until the whole stack fits; nothing is lost | LEFT (kept in one transaction) |
| _newDayAfterFade (Game1.cs:6776): the bin is paid before the level-up screens, so a profession chosen that night does not count | The price is fixed when the goods go in, which gives the same total | MATCH (tested) |
| Each stack is paid once | Request ids plus Day == GameDay + 1; repeated, renewed and simultaneous requests tested | MATCH (tested) |
| Farmer.Money adds shipping to totalMoneyEarned; money achievements | Same; our daily leaderboard counts the same gold once | MATCH (tested) |
| Separate wallets: each farmer's own bin | Each account has its own farm, bin and money | MATCH |
| Shared wallet (useSeparateWallets off), the bin of a co-op farm | No shared farms here | LEFT (not in our game) |
| countsForShippedCollection (Object.cs:4096) and shippedBasic: no seeds, artifacts, minerals, crafted goods, dishes...; by the item's own index | Everything was recorded, and a preserve under its own name ("348#object_258") | FIXED |
| The collection's shipping tab: 144 objects (isPotentialBasicShippedCategory) | Listed 105 | FIXED (same list as the server's) |
| ShippingMenu.cs:113: achievement 34, Full Shipment | Missing | FIXED (tested) |
| Achievements 31 and 32 (Stats.cs:541) | Same crops and amounts | MATCH |
| Stats itemsShipped and CropsShipped | Only FarmInfoPage shows them, and nothing opens that page | LEFT (never visible) |
| ShippingBin lid: Cursors (134,226), 13 frames of 20 ms, opens while the farmer touches the 4x3 tiles around it; doorCreak, doorCreakReverse, woodyStep | No lid | FIXED |
| leftClicked: the held stack goes in when the farmer's tile is within 2 of (x + 0.5, y); the click area includes the tile above; it never opens the menu | Any click opened the menu | FIXED (a tool now swings as usual) |
| doAction: the action button on the bin's two tiles opens the menu, from a tile away at most, else the tile ahead | 1.75 tiles, any part of the sprite | FIXED |
| showShipment: the bin's mouth (3 frames, 100 ms, there and back), the item falling, shrinking and fading; backpackIN then Ship 250 ms later, or Ship alone from the menu | Only a sound | FIXED |
| The shipping ItemGrabMenu: at the bottom of the screen, no title; OK, close button and trash can; last item in its own box with four posts, only when there is one; full item tooltips | A centred window with our own captions | FIXED |
| Left click ships the stack, right click one, Shift and right click half rounded up; Esc or the menu key closes | No half stack, Esc only | FIXED |
| The trash can in that menu | Drawn, but it never has anything to take: clicked items ship at once | MATCH |
| showEndOfNightStuff (Game1.cs:7526): the shipping screen only if something was shipped; otherwise only SaveGameMenu | The summary always came up, empty | FIXED |
| parseItems / consolidateStacks: equal stacks join at the last one's place, 999 at most | Joined at the first one's place, without a limit | FIXED |
| getCategoryIndexForObject: seven forage ids, then the object's category | A hand-made list: sap, maple syrup, trash, seaweed and truffles among others stood in the wrong row | FIXED (NightShipments.Category) |
| Intro: rows every 500 ms, sounds, 3x while the mouse is held; row layout; pages of 14 lines with name, unit price, dots and total | Same | MATCH |
| The row sounds "cluck" when its first item is an animal product (-18, -5, -6, Truffle) | From a hand-made list with cheese and cloth in it | FIXED |
| The calendar has already turned when the screen opens (Game1.cs:6683): winter hills, the moon of the 28th and the sleigh of the 25th are the NEW day's, the rain is last night's | All used the day that ended, so the moon rose a night late | FIXED |
| Music: "nightTime" in summer, else none, unless it rained; OK stops it | The day's music went on | FIXED |
| MoneyDial: gold sparkles, the shine over the digits, the wobble from 1,000,000; it stops while a page is open | Digits only | FIXED (NightMoneyDial) |
| The + button lights up under the mouse (source x 402); OK grows; nothing before the intro ends | The + grew and was grey during the intro | FIXED |
| Esc or the menu key is OK on the summary and does nothing on a page; B goes back a page | Enter was OK, Esc closed a page, the arrow keys turned pages | FIXED |
| Outro: 800 ms to black over the rows, yesterday's date slides down 0.35 px/ms, 700 ms, then the new date with newRecipe | The new date slid up from below | FIXED |
| 1500 ms later the rooster, or rainsound; neither in winter | The rooster crowed in winter too | FIXED |
| SaveGameMenu: "Saving..." for at least 500 ms, then "money" and the green line for 1500 ms, then 2000 ms to black | "Saving" only, and straight to the morning | FIXED (our retry button stays for a lost connection) |
| SparklingText: the green line's letters wave and sparkle | Plain green text | FIXED (module 28) |
| Passing out or an answer lost during the night or at the bin | Three tries, then a retry button; after an error at the bin the saved farm is read again | MATCH (nothing lost or paid twice) |
| Mini-Shipping Bin (248), Ginger Island's bin, special orders that watch the bin, Qi's price rules (difficultyModifier) | Not in our game (248 is only a name in ItemNames.json) | LEFT (not in our game) |
| Event bonuses on sale prices (events 2120303 and 3910979: Bear's Knowledge, Spring Onion Mastery) | Those events do not exist here | LEFT (not in our game) |
| Base prices in Data/ObjectInformation 1.5 | object-shipping.json and object-gift-data.json come from 1.6.15 data; they agree with each other | MISSING-DATA |
| Lid, falling item and its layering against the farmer and the bin | Built, not seen in the game yet: Unity was not running | VISUAL-CHECK |
| The menu at the bottom of the screen at different window sizes; tooltips near the edge | Built, not seen in the game yet | VISUAL-CHECK |
| Summary, dial effects, outro and saving line; the short night without shipping | Built, not seen in the game yet | VISUAL-CHECK |

### 16. Machines and artisan goods

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Object.cs:1588-2430: inputs, amounts, outputs, quality, minutes of Keg, Preserves Jar, Cheese Press, Mayonnaise Machine, Loom, Oil Maker, Recycling Machine, Furnace, Charcoal Kiln, Slime Egg-Press | A JSON table (Artisan.json): right minutes for what it listed, but the Furnace lacked two inputs and the random rolls differed | FIXED (MachineRules.cs, compiled by both sides) |
| Bone Mill 1663, Geode Crusher 2333, Deconstructor 1643, Wood Chipper (WoodChipper.cs:59) | Did nothing | FIXED |
| Seed Maker 2150: first seed of Data/Crops, 1-3; 0.5% Ancient Seeds, 2% Mixed Seeds | Other rolls | FIXED (the crop table was read against Calendar.json) |
| Crystalarium 2183, 3796, 4532: gem may be changed while it works, minutes per gem, a copy stays and starts again | Right minutes on a 1440-minute day; refusals as notices | FIXED |
| A machine uses the held stack alone (its own quality); coal is counted over the bag and taken from it | The amount was added up over every stack and quality | FIXED |
| Refusals: red message for coal, 5 ore, 5 beans, 10 wood, 100 slime, 5 bones, "cannot be taken apart"; silence for everything else and for a busy machine | Notices such as "needs suitable material" and "about x hours left" | FIXED (the Vietnamese wording is ours) |
| A click that does nothing goes on (eating the held food beside a busy machine) | The click was swallowed | FIXED |
| Fairy Dust (872) at 1567: finishes a working machine, not incubators; a cask gains one quality (Cask.cs:64) | Not usable | FIXED |
| Utility.cs:3095, Game1.cs:6646: a night is worth 400 minutes, a machine day 1600, however early the farmer sleeps or passes out | 1440-minute day | FIXED (MachineRules.ReadyAt) |
| Clock: minutes come from the world | The client's minute was trusted inside a day | FIXED (MachineClock: 6:00-26:00, never back within a day, in production no faster than real time plus 30 minutes) |
| DayUpdate 1177 before the clock is reset (Game1.cs:7085/7198): daily statues, Soda Machine, Coffee Maker, Mushroom Box, Worm Bin, Solar Panel (2400 less per sunny morning) | Some missing, some by plain days | FIXED |
| Bee House: 4 mornings, only outdoors, empty in winter, first spring batch late by the bedtime; flower within 5 tiles when collected, Wild Honey else | Winter, indoors and first batch wrong; flower already right | FIXED |
| Lightning Rod: strikes by day and overnight; the battery is ready next morning, later when charged overnight | Always at dawn | FIXED |
| Tapper, Heavy Tapper (half the days): resin 7, syrup 9, tar 5 | Tapper right; the Heavy Tapper's halves were not rounded down to whole days | FIXED |
| Tapping mushroom trees and mahogany | Those trees cannot be tapped in our game | LEFT (no such farm trees) |
| Cask.cs: only wine, beer, pale ale, mead and the two cheeses; aging rates, nothing in by day, iridium ready at 6:10 | Iridium at 6:00; aging right | FIXED |
| Cask: red message outside the cellar, silence while it ages | Notices | FIXED |
| Incubator 9000 minutes (Dinosaur Egg 18000), Ostrich Incubator 15000, halved by Coopmaster; silence when busy or refused | 1440-minute days, notices | FIXED |
| Slime Incubator: 4000 minutes, egg kept | Did nothing | FIXED (it takes and shows the egg) |
| A slime hatching from the Slime Incubator | No Slime Hutch and no tame slimes in our game | LEFT |
| Artisan (+40%), Cheese Press, Mayonnaise price rules | As module 15 | MATCH |
| Collecting gives no XP; a full bag leaves the product and says so in red (3754, 3778) | Notice | FIXED |
| performToolAction 670, 900-932: pickaxe, axe and hoe take a machine off while it works; work in progress is lost, a finished product and a Crystalarium gem drop | Refused while working; the hoe did nothing | FIXED (what the bag cannot hold lies on the ground, indoors as well) |
| Cask.performToolAction: "woodWhack", a filled cask gives its wine and stays | Empty casks sounded "hammer" | FIXED |
| GameLocation.explode: objects in the blast are destroyed and leave nothing; floors come up | Bombs spared placed objects | FIXED (they stay in sight until the fuse is burnt) |
| Placing: farm, farmhouse, cellar, coops and barns, Greenhouse, farm cave; not on trees, crops, tilled beds | Greenhouse and cave refused; a Bee House only on the farm | FIXED |
| Sprinklers work in the Greenhouse | Farm only | FIXED |
| makeHoeDirt: no tilling under an object or floor | The server allowed it | FIXED |
| Placing on town, beach, forest and other maps | The server has no tile data for free tiles there and the villagers do not break objects in their way | LEFT |
| A tapper on no grown tree, or no room: nothing happens | Notice, "cancel" | FIXED |
| placementAction sounds (4922-5257, Fence.cs:564) | "woodyStep", "thudStep" for all | FIXED |
| Hopper (275) loads the machine below it (3843) | Only a name here: sold on Ginger Island, which we do not have | LEFT (not in our game) |
| Sprinkler attachments 913 and 915 | Not in our game | LEFT (not in our game) |
| A machine put down that encloses the farmer on four sides | The game destroys it; ours simply stands | LEFT (odd corner case) |
| Load sounds and sprites of every machine; addWorkingAnimation 3938 (one in three every ten minutes, Furnace half of those) | "Ship" or "furnace" only | FIXED (MachineEffects.cs) |
| minutesElapsed 4011: "dwop" when done | Silent | FIXED |
| getScale 4171: swelling while working, also casks, incubators and the winter Heater; Loom's spinning wool 4372 | Only some machines, all in step | FIXED |
| showNextIndex: Furnace, Kiln, Geode Crusher while working; Bee House, Loom, Mushroom Box, Wood Chipper when done | Stayed on after the work; the second group missing | FIXED |
| Ready bubble 0.75 opaque, 4 px bob, product inside | Opaque, other place and speed | FIXED |
| Seasonal plants and decor, Tub o' Flowers bare in fall and winter; furnace glow; lamp-post halo after dark | Missing | FIXED |
| Which craftables have isLamp | Data/BigCraftablesInformation is not in the project (BigCraftables.json holds empty entries): only the two lamp-posts are treated so | MISSING-DATA |
| Coloured roe, wine and jelly in the bubble | The product's own icon | MATCH |
| Bubbles, flames, smoke, sprinkles, Wood Chipper parts and shaking log: places, order and colours | Built, not seen in the game yet: Unity was not running | VISUAL-CHECK |
| Swelling, loom wool, ready bubble, furnace glow and lamp halo | Built, not seen in the game yet | VISUAL-CHECK |
| Bomb fuse with machines in the blast; dropped products indoors | Built, not seen in the game yet | VISUAL-CHECK |

### 17. Crafting and cooking recipes

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| CraftingRecipe.cs constructor: ingredient pairs in order, output and count, big craftable flag (recipe, not name) | Output count and flag right; 1.6 entries naming items in words were read as well | FIXED (CraftingRecipeBook.Read; those entries do not exist in 1.5 and are left out) |
| Constructor: a Trapper (profession 7) makes a Crab Pot from 25 wood and 2 copper bars | Same cost for everyone | FIXED |
| getItemCount: index, Category, or wild seeds 495-498 for -777; any quality; no big craftables, furniture, tools or rings | Hand-made id lists for eggs, milk and fish instead of the item's Category | FIXED (RecipeIngredients.Matches and the same rule on the client) |
| consumeIngredients: last ingredient first, last bag slot first, then each container; containers close the gap (clearNulls) | Lowest quality first, then the first slot | FIXED |
| createItem: number per craft, normal quality | Same | MATCH |
| CraftingPage.clickCraftingRecipe: the result goes on the cursor; stacks only on the same item and quality while held + count - 1 < the maximum | Straight into the bag, so a full bag refused everything | FIXED (PlayerProgress.HeldItem, kept by the server) |
| receiveLeftClick: Shift 5 times, Shift + Ctrl 25 times, stops when ingredients run out; with Shift an unstackable result goes into the bag | One at a time | FIXED |
| receiveRightClick: one; on the bag: take one, with Shift half rounded up | Right click dropped the selection | FIXED |
| InventoryMenu.leftClick: pick up, put down, stack, swap with the held item | Swap of two slots only | FIXED |
| Trash can with a held item, Delete key, refund 15% a level; craftables and furniture give nothing | Discard without the refund rule | FIXED |
| A click outside the menu throws the held item on the ground ("throwDownITem") | None | FIXED |
| readyToClose: no closing and no tab change while an item is held | None | FIXED |
| emergencyShutDown: CollectOrDrop, into the bag or on the ground | None | FIXED (also at night and after the game was closed with an item held) |
| Seasoning: Qi Seasoning (917) is used by each dish, gold quality, "breathin", message for the last one | None | FIXED |
| Kitchen: fridge, then every Mini-Fridge of the farmhouse as containers | Fridge only | FIXED |
| Cooking from anywhere | The server did not ask where the farmer was | FIXED (farmhouse, or beside the Cookout Kit) |
| Object.cs:5160 Mini-Fridge: farmhouse with a kitchen, red messages, "hammer"; 36 slots, "doorCreak"; only an empty one comes off | Placed as a plain object, no use | FIXED |
| Workbench.cs: chests on the eight tiles around it in its order, the fridge among them; "axe" on placing | Placed as a plain object, no use | FIXED |
| Cookout Kit 5035: lights fire 278, five smoke puffs, "fireball"; cooks from the bag alone; gone in the morning; breaks into nothing | Not placeable | FIXED |
| Starting recipes ("default"; Fried Egg) | Same | MATCH |
| Skill recipes learned on the level-up screen | Module 10's RecipeSkillLevel | MATCH |
| The level-up screen lists recipes | Also listed 1.6 recipes | FIXED (NightResultsMenu) |
| Cookout Kit learned at foraging 9 (Game1's save fix AddCampfireKit) | 3, from the 1.6 file | FIXED |
| Tree Fertilizer 7, Seafoam Pudding 9, Thorns Ring 7, Glowstone Ring 4, Squid Ink Ravioli 9 (Game1's save fixes) | Same levels | MATCH |
| Stats.checkForFriendshipAchievements, LetterViewerMenu: friends mail "NameCooking", one letter at a time, reading it teaches the recipe for the fewest hearts | Known at once when the hearts were reached | FIXED (RecipeLetters; old saves keep what their hearts gave) |
| "KrobusCrafting": Dark Sign at 3 hearts | Never learned | FIXED |
| TV.getWeeklyRecipe and getRerunWeek | Same (checked again) | MATCH |
| Recipes sold in shops | Module 14 | MATCH |
| craftingRecipes[name] counts what was made; recipesCooked by dish | Crafting was not counted | FIXED (CraftCounts) |
| Crafting achievements 20, 21, 22 (15, 30, every recipe made) | 22 was never given and the Wedding Ring counted | FIXED |
| Cooking achievements 15, 16, 17 (10, 25, every dish) | Counted dishes whose recipe is not known | FIXED |
| Daily quests may ask for a dish the farmer knows how to cook | Dishes learned on TV, in shops or by letter were left out | FIXED |
| layoutRecipes: 10 a row, 4 rows, big craftables two high, next page when none fits | Same algorithm | MATCH |
| Crafting page: only known recipes; cooking page: all by dish number, unknown ones Black * 0.35 and "???" | Crafting showed the unknown Furnace | FIXED |
| draw: DimGray * 0.4 without ingredients; number made in the corner (NumberSprite, LightGray * 0.75 when short) | No number | FIXED |
| performHoverAction: cells and arrows grow 0.02 a tick up to 0.1; the can's lid turns, "trashcanlid" | None | FIXED |
| Page arrows at (800, 48) and (800, 272) at 0.8, only where a page is left; "coin"; wheel "shwip" | A scroll bar, or other arrows and "smallSelect" | FIXED |
| Sounds: "coin" for the first of a batch, "dwop" and "stoneStep" in the bag, "trashcan" | "coin" only in the kitchen | FIXED |
| drawHoverText + drawRecipeDescription: name, " xN", category, icons with tiny numbers, red when short, rules, description, energy, health and buffs | Plain text lines, English names | FIXED |
| showAdvancedCraftingInformation: counts with the bag icon, times possible in brackets, times made | "have/need" | FIXED |
| One request at a time, the same request id crafts once | Same Change path | MATCH (test added) |
| The menu and the kitchen used two pages of their own | One CraftingPageView for menu, kitchen, Workbench and Cookout Kit | FIXED |
| Recipes from events we do not have: Garden Pot, Mini-Jukebox, Cookies, Fairy Dust, Tea Sapling; Wild Bait comes at Linus' 4 hearts instead | Not learnable, or the stand-in | LEFT (module 27) |
| Recipes from special orders (Geode Crusher, Farm Computer, Mini-Obelisk, Stone Chest, Solar Panel, Bone Mill, Fiber Seeds, Monster Musk, Quality Bobber) | No special orders | LEFT (modules 22 and 29) |
| Ginger Island recipes and Leo's letters; QI_COOKING rule | No island, no Qi orders | LEFT (not in our game) |
| robinKitchenLetter | Other mail | LEFT (module 29) |
| Journal quests 8 and 11 that ask for a crafted item (Data/Quests "Crafting") | Not in our journal | LEFT (module 22) |
| Kitchen and fridge mutexes ("Kitchen_InUse") | One farmhouse for each farmer | LEFT (nobody else can stand at this stove) |
| Rod bait, tackle and slingshot ammo moved on this page's bag | Works on the inventory page only | LEFT (the server's gear requests work on bag slots, not on the held item) |
| Workbench or Cookout Kit in town, on the beach, in the forest | The server has no tile data for free tiles there | LEFT (module 16) |
| Stone Chest (232) as storage | Placed as a plain object | LEFT (chest module) |
| Controller: the result goes straight into the bag, cursor snapping | Mouse page | LEFT (our menus have no controller cursor) |
| Speed-Gro (1 Clam), Deluxe Speed-Gro (1 Coral), Quality Fertilizer (2 Sap, gives 1); Charcoal Kiln foraging 4, Tapper foraging 3, Cookout Kit foraging 9, Survival Burger foraging 2, Worm Bin fishing 8 | 1.6 values in Assets/Content/Data | FIXED (old values from the official 1.6 changelog, "Adjusted crafting recipes"; test added) |
| Mini-Fridge contents only from inside the farmhouse | Its box could be emptied from anywhere | FIXED (ChestReachError) |
| Other ingredients and levels | The changelog names no other change | MATCH |
| Descriptions in the hover box | Data/ObjectInformation and BigCraftablesInformation of 1.5 are not in the project; most of our items have none | MISSING-DATA |
| The page's places and sizes, hover box near the screen edge, number in the corner, turning lid | Built, not seen in the game yet: Unity was not running | VISUAL-CHECK |
| Held item on the cursor: pick up, stack, throw away, tabs that stay locked | Built, not seen in the game yet | VISUAL-CHECK |
| Workbench, Mini-Fridge and Cookout Kit in the world; flames, pot and smoke of the fire | Built, not seen in the game yet | VISUAL-CHECK |
| Recipe letters in the mailbox | Built, not seen in the game yet | VISUAL-CHECK |

Checks (2026-12-20): check_client Build succeeded; full backend 424/424 passed after the review.

### 18. Day cycle: time, pass-out, sleep, new day order, weather, luck

Every farmer here has their own farm, clock and game day (the client runs the clock, the server moves the day per user), so the original's
single-player rules are the ones compared; the multiplayer branches (ready check for sleep, shared pause) have nobody to wait for.

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Game1.cs:5064 UpdateGameClock: 7000 ms per ten minutes, 6:00 to 26:00, stays at 2600 | 840 s per day, stops at 26:00 | MATCH |
| MineShaft.cs:318: +2000 ms per ten minutes in Skull Cavern (single player); none in the mines or the quarry mine | Same speed everywhere | FIXED (FarmDayClock.SkullCavernPace) |
| Game1.cs:7709 shouldTimePass: menus, dialogues and questions, warps and fades, eating and held-up items stop the clock | The clock ran on in all of them | FIXED (FarmDayClock.IsTimeStopped, NetworkPlayerController.StopsTime) |
| shouldTimePass: festivals stop the clock (the Night Market does not) | It ran on | FIXED |
| shouldTimePass: tool use and the fishing minigame let it run | Same | MATCH |
| Game1.cs:5516 buffs, Farmer.cs:5378 weapon cooldowns, 5887 invincibility after a hit, monsters: only while time passes | Buffs and cooldowns used real time; monsters moved during some menus | FIXED (HoldTimers, WeaponCooldowns.Update, MineMonsterInstance) |
| DayTimeMoneyBox.cs:338: the time blinks while the clock stands still, not during a fade | Only in cutscenes | FIXED |
| performTenMinuteClockUpdate 2400: time box shakes 2 s, emote 24, message cs.2652; 2500: shake and emote; 2600: shake | None of it (only the red time) | FIXED |
| 2600: off the horse; a tool in use stops unless a fish is being reeled or pulled out | Dismount right; the fishing minigame was cut off | FIXED (MustPassOut) |
| Festival opening message at its start hour (cs.2640 with the place) | None | FIXED (DailyEventPlayer.FestivalOpening) |
| Time text red from 24:00, hand of the dial, season and weather icons | Same | MATCH |
| Walking speed when tired | The original has no change by the hour, only walking at 0 energy; same here | MATCH |
| UpdateGameClock outdoor light: dark from 18:00 / 20:00 (seasons differ), 0.3 + t * 0.00225, 0.75 + t * 0.000625, cap 0.93 | Same times and factors | MATCH (colours FIXED in module 28) |
| Game1.cs:5449: pass out at 26:00 or at -15 energy, every tick, once no tool, menu, warp or event is in the way | At -15 only at the moment the energy was spent, over open dialogues; a resumed session at -15 never fainted | FIXED (polled) |
| FarmerSprite.cs:1239 (293): 2.7 s swaying, emote 24 at 4.7 s, screen black at 6.7 s; passOutFromTired dismounts | Animation without the emote; stayed on the horse when fainting by energy | FIXED |
| Farmer.cs:5306: health 0 kills only before 26:00 | A hit during the last moment started the mine death | FIXED |
| Farmer.cs:3964 performPassoutWarp: farmhouse and cellar free | Same | MATCH |
| Fee min(1000, money / 10), before the shipping is paid | Same | MATCH |
| Community Center restored and no Joja: 1 in 3 is Marlon (passedOut4), no fee | Always charged | FIXED |
| Otherwise one of Joja (not after the restoration), Linus, Harvey; billed and not billed versions; in the mailbox the same morning | A notice on waking | FIXED (PassOut.cs, PassOutLetters.cs, /api/game/passout-letter) |
| Harvey's letter dropped when married to him | No marriage in our game | LEFT (no spouse to check; add to PassOutNight when marriage exists) |
| Ginger Island: min(2500, money), Leo's letter | No island | LEFT |
| No items are lost when passing out (only on a mine death, module 9) | Same | MATCH |
| Sleep question on the bed, yes and no; not again until the farmer has moved off | Same | MATCH |
| 2GameLocation.cs:7949 doSleep: emote 24; before 20:00 "openBox" and 600 ms | Straight to black | FIXED |
| doSleep: the room goes dark for those 600 ms (lightLevel 0.6) | The warp's fade starts from a clear screen | LEFT (LocationManager.PerformWarpRoutine is another session's file: it would need the fade's starting value as a parameter) |
| Farmer.cs:2214 dayupdate energy: full; half + 1 after exhaustion; after 24:00 less up to half; never below what was left; health full | Same formula | MATCH |
| dayupdate: ClearBuffs before the energy | Buffs lived through the night and raised the maximum | FIXED |
| timeOfDay > 2700: energy halved | Only reachable in multiplayer | MATCH (not reachable) |
| Order: machines and night lightning (old day), letters, farmer, luck, date, shipping paid, season, weather, then every location's dayUpdate with the new weather | Same results: fee before shipping, old day's rain for animals and growth, new day's rain for watering, season before crops | MATCH |
| newSeason: 28 days, four seasons, year + 1 in spring; seasonUpdate before dayUpdate | FarmDate and the day/advance order | MATCH |
| DaysPlayed counts every day from 1 | GameDay | MATCH |
| Weather for tomorrow: 0.183; summer 0.12 + day * 0.003 (0 on day 1); winter 0.63 snow; storm 0.85 in summer, else 0.25 after day 2 and 27 days played; wind 0.2 spring, 0.6 fall after 2 days played | FarmWeather.ForDay, same order and the ended day's season | MATCH |
| Game1.cs:7348: day 1 of a season and days 1, 2 and 4 sunny, day 3 rain, summer 13 and 26 storm, festivals, winter 14 to 16 clear | Same (test FixedWeatherDays) | MATCH |
| Game1.cs:7018: isLightning is cleared only on a day without rain, so rain after a storm is another storm; the forecast says rain | Plain rain | FIXED (WeatherOnDay) |
| The same after a Rain Totem, or rain by totem on a snow day (both flags set) | An override is shown as set (the admin weather tool uses the same list) | LEFT (one rare night; needs a separate list of totem days) |
| Weddings: sunny | No weddings | LEFT |
| Rain Totem: rain tomorrow, then the fixed days win | WizardBuildings.RainTotemWeather | MATCH |
| The TV, the clock's icon and the server use one weather | Snapshot's weather | MATCH |
| Lightning over the day and the night, with the ended day's luck | FruitTrees.StrikeFruitTrees, LightningFlashView (now also on those extra storm days) | MATCH |
| TV forecast: two variants each for sun and snow, leaf and petal wind, festival with name, place and hours | One line each | LEFT (InteractableTV.cs is another session's file: WeatherForTomorrow cases 0, 2, 4 and 5) |
| sharedDailyLuck = min(0.1, Next(-100, 101) / 1000) | DailyLuck.For, the server's | MATCH |
| TV fortune at -0.07, -0.02, 0.02, 0.07 | Same | MATCH |
| TV fortune: second line for a bad day (13193 or 13195), own line at exactly 0 (13201) | One line; none | LEFT (InteractableTV.cs: Channel.Fortune) |
| Uses: crops / 1200, trees, stones, ladders / 5, treasure / 2, mine rooms, fruit trees, animals, garbage cans, knockout | Same sign and factor | MATCH |
| Special Charm + 0.025 | No such item in our game yet | LEFT (comes with its event) |
| "SpiritAltar" sets the luck to 0.12 or -0.12 | No map has the tile | LEFT |
| currentSongIndex: first song on day 1 of a season, next of three each dry day | Right while playing, guessed after logging in | FIXED (SongOnDay) |
| Villagers' gift letters (friendship / 250 * 0.1) and "ccBulletinThankYou" in the night | The friendship gift of the Bulletin Board is given; no letters | LEFT (module 29 does the mailbox) |
| Minutes, seconds and day sent by the client | The bedtime was taken as sent (machines, heater, lightning) | FIXED (NightClock: the same bounds as machines, also never before something already done that day) |
| Server: a day cannot be skipped, repeated or ended too fast | Day + 1 only, 20 s in production, request id once | MATCH (tests added) |
| The fee cannot be avoided | Leaving out the place meant no fee | FIXED (Game:CheckBedLocation, on in production: a farmer seen away from home did not sleep at home; not for admins) |
| Leaving the game at the collapse or in the night's screens | The collapse comes again at login; but leaving during the results gave a full bar next time | FIXED (PlayerSessionKeeper.Morning saves the reduced energy at once) |
| Farmer.exhausted is kept until the morning | Lost when logging in after eating | FIXED (session field "exhausted") |
| Sleep and pass-out messages to the other players ("GoneToBed", "PassedOut") | No shared night: the others are on another day | LEFT (would be noise) |
| 293 and the emotes, the shaking clock, the pause of the clock in menus, the letters in the mailbox | Built, not seen in the game yet: Unity was not running | VISUAL-CHECK |

Checks (2026-12-20): check_client Build succeeded; full backend 434/434 passed.

### 19. Buildings: Robin construction, upgrades, house, cellar

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| BluePrint.cs:109: daysToConstruct is field 19 of Data/Blueprints, default 2; Coop and Barn are forced to 3 (Coop.cs:66, Barn.cs:101) | RanchShop.json "days": Coop/Barn 3, all other Robin buildings 2 (Silo was 3) | FIXED for the Silo; MATCH for Coop/Barn; MISSING-DATA (Data/Blueprints is not here: 2 days for the others is the code default and what published guides say) |
| CarpenterMenu.cs:567: an upgrade always takes daysUntilUpgrade = 2 | Big/Deluxe Coop, Big/Deluxe Barn, Big Shed "days": 2 | MATCH |
| Building.cs:581/599 dayUpdate: daysOfConstructionLeft and daysUntilUpgrade count down only on a morning that is not a festival day | ReadyDay = order day + days, festivals counted | FIXED (BuildingParity.ConstructionReadyDay, used for builds and upgrades; Robin_NewConstruction_Festival says the same) |
| Farmer.dayupdate: daysUntilHouseUpgrade counts down every morning, festivals too | HouseUpgradeDays 3, fixed | MATCH |
| GameLocation.houseUpgradeAccept: 10,000g + 450 wood, 50,000g + 150 hardwood, 100,000g; 3 days; NotEnoughMoney3 / NotEnoughWood1/2 | HouseCellar.HouseUpgradeCosts | MATCH |
| GameLocation.carpenters: the menu (build, move, demolish, paint, upgrade) only while daysUntilHouseUpgrade < 0 and nothing is under construction, else straight to the shop | Build refused while busy; move, demolish, paint allowed at Robin's while she builds | FIXED (CarpenterMenuError: "Robin đang thi công công trình khác." for move/demolish/paint at her counter) |
| Robin's shop doors are locked on a festival day (lockedDoorWarp) | Build, move, demolish, paint and the house upgrade worked on festival days | FIXED (ShopClosedReason("Robin") in all of them) |
| WizardHouse "WizardBook": the magical CarpenterMenu needs the Magic Ink; it has no paint button and no busy check | The book moved and demolished buildings without the ink; paint only at Robin's | FIXED (ink checked; paint stays Robin's only) |
| Robin builds one thing at a time (isThereABuildingUnderConstruction, daysUntilHouseUpgrade) | RobinBusy: any ReadyDay ahead or a house upgrade | MATCH |
| CarpenterMenu upgrade: only the building named in nameOfBuildingToUpgrade (exact level) | LevelOn == plan.Level - 1 | MATCH |
| Money and materials taken once, on success (consumeResources after tryToBuild) | Change() with request id; checks before taking | MATCH |
| CarpenterMenu.cs:612 move: refused only while daysOfConstructionLeft > 0 | Also refused while being upgraded | FIXED (an upgrading building can be moved, from the Wizard's book; Robin's menu is shut then) |
| CarpenterMenu.cs:396: no cancel while a picked-up building is held ("cancel" sound) | The cancel button put the building back | FIXED (client, see below) |
| BuildableGameLocation.cs:509 isBuildable: Back tile, no Passable property, no Buildings tile, no NoFurniture, Buildable T or Diggable and not F | Only the Back tilemap, colliders and three landmarks | FIXED (map set "build" in FarmDebrisTiles.txt, generated from Farm_Fishing.tbin with the same rule; server MapBuildable, client TileBuildable) |
| isTileOccupiedForPlacement: objects (floors pass), fruit trees, crops, bushes, resource clumps, debris, giant crops, chests | Soil, chests, crops, month debris only | FIXED (TileOccupiedForBuilding: placed objects, fruit trees, giant crops 3x3, meteorites 2x2, the map's own trees/weeds/stones/twigs/clumps until cut, bushes) |
| isTilePassable: HoeDirt without a crop, grass, flooring and a tree seed are passable | Empty hoed soil refused the site | FIXED (empty soil, floors, seeds and grass are built over) |
| buildStructure on a new building removes the terrain features under it (soil, floors, grass, seeds) | Only grass removed | FIXED (ClearTerrainUnder; a move removes only grass, as before) |
| buildStructure: the tile below the human door must be buildable or a path (isPath: passable terrain feature, passable object) | The doorstep was always reserved; other buildings could not cover it | FIXED (own door: buildable or path, message "Lối vào cửa công trình bị chắn."; another building may stand on a doorstep, as in the original) |
| isBuildable: the local farmer and every farmer in the location stop it | The farmer is at Robin's counter or the Wizard's book, never on the farm | MATCH (not reachable) |
| Farm.isTileOccupiedForPlacement adds farm animals | Animals outside are walked by the client | LEFT (the server keeps no animal tiles; the client keeps them off the footprint when spawning) |
| Artifact spot (590) is buildable and removed | ArtifactSpots.cs, StableHorse.cs | FIXED in module 21 |
| CarpenterMenu.cs:465 demolish refused during construction or an upgrade, with animals, with a farmer inside | Same; farmer inside not reachable | MATCH |
| Building.BeforeDemolish: everything inside is destroyed except quest items | Mill box and hopper refused; room objects and floor products were destroyed; pond fish destroyed | FIXED (no item may be lost: BuildingContentsError refuses while the room has objects, eggs on the floor, a pond with fish, output or a sign; the Big Coop's own incubator goes with it) |
| Demolishing a silo leaves Farm.piecesOfHay as it is (only tryToAddHay checks the silos) | Hay was cut to the new capacity | FIXED |
| Fish pond data gone with the pond | FishPonds entry stayed | FIXED (ForgetBuilding) |
| Barn.cs:145 upgrade to Big Barn: ++animalDoor.X (the Deluxe Barn keeps it) | Animal door at the Barn's X for all levels | FIXED (server AnimalDoorTileX: door toggle and truffle area; client door strip, sprite and animal exit) |
| Capacity (maxOccupants) 4/8/12 for coops and barns only | Every non-Silo kind got level * 4 | FIXED (Coop and Barn only) |
| Placing objects inside a building: AnimalHouse and Shed interiors | Any non-Silo building name was accepted (Mill_..., Well_...) | FIXED (PlaceableLocation: Coop, Barn, Shed rooms of a finished building) |
| ChestReachError: the Mill's and Junimo Hut's boxes and the Auto-Grabber opened from anywhere | No reach check | FIXED (NearBuilding for Mill/Junimo Hut, NearObject in its room for the Auto-Grabber) |
| Blueprints in CarpenterMenu: Shed (15,000g, 300 wood, 7x3, door 3,2) and Big Shed (20,000g, 550 wood, 300 stone) | Not offered | FIXED (plans and footprint; Shed / Shed2 rooms) |
| Shipping Bin blueprint: 250g, 150 wood, pre-fabricated (Robin_Instant) | Not offered | FIXED (plan "ShippingBin" 2x1, 0 days; the server takes shipments at any finished bin) |
| PaintData "Big Shed": Building -45..-10, Roof -20..5, Trim -25..0 | Not paintable | FIXED (RanchShop.json paint) |
| Shed / Big Shed price, wood, stone and Shipping Bin cost | From memory of 1.5 Data/Blueprints: 15000/300 wood, 20000/550 wood/300 stone, 250/150 wood | MISSING-DATA (Data/Blueprints "Shed", "Big Shed", "Shipping Bin": not in the 1.6 data here) |
| Moving the starter shipping bin and the greenhouse (greenhouseMoved) | Both fixed landmarks | LEFT (the starter bin and greenhouse are map features in our farm; moving them needs a saved position read by FarmShippingBin, FarmGreenhouse, the warps and the shipping rules) |
| Community upgrade (Pam's house, shortcuts: 500,000g + 950 wood / 300,000g, 3 days) | Module 20 | FIXED in module 20 |
| Renovate (HouseRenovation, level >= 2), cabins, Slime Hutch, Island Obelisk | Not built | LEFT (no renovation rooms, no farmhands' cabins, no slimes, no island) |
| Paint the farmhouse (CanPaintHouse: level >= 2, House_PaintMask) | Not built | LEFT (the farmhouse is drawn by FarmHouseExterior from fixed sprites; painting it needs a saved colour and BuildingPainter on houses.png) |
| Robin's opening hours: she must stand within 3 tiles of the counter | The client checks Robin's place; the server checks only the farmer at the counter and festival closure | LEFT (the server has no shop clock, the same for every shop) |
| FarmHouse.moveObjectsForHouseUpgrade: 0->1 shift (6, 0); 1->2 shift (3, 9) | ShiftHouseForUpgrade for our FarmHouse maps | MATCH |
| Cellar.setUpAgingBoards: casks x 6..16 on rows 8, 10, 12 (33) | SetUpAgingBoards | MATCH |
| Wizard buildings: instant (magical), same site rules | BuildMagically: ReadyDay = today, RanchSiteError | MATCH |
| CarpenterMenu.cs:91 blueprint order: Coop, Barn, Well, Silo, Mill, Shed, Fish Pond, Stable, (Slime Hutch), Big Coop, Deluxe Coop, Big Barn, Deluxe Barn, Big Shed, Shipping Bin | Coop, Barn, Silo, Mill, Well, Fish Pond, Stable, upgrades | FIXED (NpcShop.Carpenter.PrepareBlueprints) |
| isBuildingConstructed(name): a finished building of exactly that type (an upgrading Coop counts, a Big Coop does not offer the Big Coop again) | Any building at that level or above | FIXED |
| CarpenterMenu: the Stable while stables < cabins + 1 | No stable yet | MATCH (no cabins) |
| Move and demolish buttons always shown (the farm always has buildings) | Only when the farmer had built something | FIXED |
| Paint button only when a paintable building exists; none in the Wizard's menu | Same | MATCH |
| CarpenterMenu.cs:895 placement tiles Cursors (194 + i * 16, 388): 0 plain, 2 human door, 4 animal door, + 1 when not buildable; footprint only; a moved building's own tiles count as free | Two sprites, plus an extra tile drawn below the door | FIXED (six sprites, door marks, no extra tile; the Big Barn's door one tile right when moved) |
| robinConstructionMessage: Robin_Instant / Robin_NewConstruction / Robin_UpgradeConstruction, "_Festival" when tomorrow is a festival; none for the Wizard | Made-up Vietnamese notices with the day count | FIXED (Robin's English lines from Data/ExtraDialogue in her dialogue box) |
| houseUpgradeAccept: Robin says Robin_HouseUpgrade_Accepted; no sound | Vietnamese notice and "purchase" | FIXED |
| receiveKeyPress (menu button) on the farm returns to the menu; a held building stays where it was | The building stayed hidden | FIXED (EndFarmTask shows it again) |
| Building.getUpgradeSignLocation: shed (x + 5, y + 1) * 64 + (-12, -16); others (x * 64 + 32, y * 64 - 32); Cursors (367, 309, 16, 15) | Every building at (x + 0.5, y - 0.5) | FIXED for the shed; MATCH for the others |
| NPC.updateConstructionAnimation: inside an upgrading building at (1, 5); in a shed at (2, 2) less 28 px; at the farmhouse door + (4, -1); on a site (x + w/2, y + h/2) + (16, -32) px; nowhere on a festival | Same, except the shed | FIXED (shed position); MATCH (others) |
| Robin's hammer: frames 24, 25 (75 ms), 26 (300 ms, sound), 27 (pause) | RobinConstructionView | MATCH |
| Scaffold pieces from Cursors (351..383, 261..325), the finishing boards the last day | DrawScaffold | MATCH |
| Shed interiors "Shed" / "Shed2" (prefabs with the exit warp), door from the blueprint | Rooms only for Coop/Barn; every door at x + 1 | FIXED (FarmRanchAssets: Shed rooms, DoorX from the footprint; assets list) |
| ShippingBin building: lid, shipment animation and menu like the farm's own bin | One fixed bin | FIXED (FarmShippingBin.AttachBuilt; every bin answers) |
| Shed, Big Shed (+ paint mask, painted without an animal-door strip) and Shipping Bin art in the menu and on the farm | Not in FarmRanchAssets | FIXED (asset lists; Big Shed textures readable for painting) |
| The new placement rule, sheds, Big Shed painting, built shipping bins, the Big Barn's moved animal door, Robin's lines | Built and compiled; Unity was not running | VISUAL-CHECK |

Tests: BuildingParityTests.cs (8): festival days in ConstructionReadyDay, a festival shuts Robin's building and the house upgrade, Robin's menu waits while she builds and the Wizard's book (with the ink) moves an upgrading building, the site rules (bush, map tile, object, fruit tree, meteorite, giant crop, crop, another's doorstep, own door path) and what a new building takes away, nothing inside is lost on demolish (shed object, eggs, pond fish, Big Coop incubator, hay kept), the shed and its upgrade carrying the room's objects, a pre-fabricated shipping bin that takes shipments, the Auto-Grabber box only beside it. FarmSiteHelper.cs cuts the map's own debris for tests that build. FarmRanchTests now checks that the map's weeds stop the coop and that hoed soil is built over and removed (it asserted the opposite); MillJunimoTests empties the Mill's box at the Mill (and checks it is refused from Robin's counter); Wizard obelisks moved right of the bushes at (39-40, 21).
Checks: client check succeeded; full backend suite 442/442 (434 before, 8 new in BuildingParityTests). No Unity Editor was connected: nothing was seen on screen.

### 20. Community Center bundles and Joja

Round 2026-12-22. "Before" says what ours did when it was wrong. All progress belongs to one farmer (own save, own center), as the server already had it; two clients of the same farmer are kept apart by the request id and the transaction.

**Bundles: data and rules (server CommunityBundles.cs; original Locations/CommunityCenter.cs, Menus/Bundle.cs, BundleIngredientDescription.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Data/Bundles: name / reward / ingredients (item, count, quality) / colour / number needed, all 30 of rooms 0-5 | LoadBundles reads ContentData/Bundles.json; every ingredient and reward is checked to exist | MATCH |
| Vault 23-26: 2,500 / 5,000 / 10,000 / 25,000 g; ingredient -1 is money | gold | MATCH |
| "Abandoned Joja Mart/36" The Missing: Wine q1, Dinosaur Mayonnaise, Prismatic Shard, 5 Ancient Fruit q2, Void Salmon q2, Caviar; 5 of 6 | Before: not read | FIXED (area 6) |
| River Fish reward: 30 Bait (O 685 30) | 1.6 data gives Deluxe Bait | FIXED (Bait x30); MISSING-DATA (the 1.5 Data/Bundles is not here; Deluxe Bait does not exist in 1.5) |
| Bundle.getColorFromColorIndex: Lime, DeepPink, Orange, Orange, Red, LightBlue, Cyan | BundleColors | MATCH |
| Bundle.IsValidItemForThisIngredientDescription:165 same item, quality at least, not given yet | BundleTakes | MATCH |
| Bundle.tryToDepositThisItem:216 takes exactly the count; bundle complete at the number needed | DonateToBundle | MATCH |
| JunimoNoteMenu.HandlePartialDonation:506, CanBePartiallyOrFullyDonated:485: a stack too small stays in the slot if the bag, the cursor and the slot hold enough together | Before: refused | FIXED (PlayerProgress.BundlePartial, kept by the server) |
| receiveRightClick:835 one back out of the slot; ReturnPartialDonations:450 to the hand or the bag; emergencyShutDown | Before: none | FIXED (take-one, return; the night's clearing of held items returns it; what fits nowhere falls on the ground) |
| shouldNoteAppearInArea:380 Crafts Room at once, Pantry and Fish Tank after 1 bundle, Boiler Room 2, Bulletin 3, Vault 4; never in a finished room | Before: only the client; the server took goods for every room | FIXED (NoteVisible, also on the server) |
| couldThisIngredienteBeUsedInABundle:621: only notes that are out | Before: every room | FIXED (the inventory star, JunimoNoteMenu.Wants) |
| checkBundle at the note's tile | Before: anywhere in the Community Center | FIXED (AtNote: the room's note within 3.5 tiles, the chest of forgotten rewards at (22, 10)) |
| openRewardsMenu:745, rewardGrabbed:754: ItemGrabMenu, one reward at a time | Before: all of every room by one click | FIXED (claim one bundle's reward; with a full bag it stays on the cursor; two requests give one) |
| checkForMissedRewards:495, chest at (22, 10) once the room is restored | Before: none | FIXED |
| "canReadJunimoText" needed to fill a bundle | Before: not asked | FIXED (a save with a bundle already begun keeps reading) |
| setUpMenu:216 the first note ends quest 26 and mails "wizardJunimoNote" for tomorrow | Before: a marker and a meeting of our own started it | FIXED (bundles/read) |
| markAreaAsComplete, areaCompleteReward:645: mail for tomorrow | Milestones.Rooms + RoomDays | MATCH |
| LetterViewerMenu "ccBulletinThankYou": +500 with everyone who is not datable | CommunityRewards.Apply | MATCH |
| JojaMember received: the center takes nothing | BundleAccessError. Before: from the moment of signing | FIXED (from the next morning) |
| Remixed bundles (BundleGenerator.cs, Data/RandomBundles) | - | LEFT (only chosen on the advanced options of a new save, a page this game does not have; the normal bundles are the original's default) |

**The note's menu (JunimoNoteMenu.cs, Menus/JunimoNoteMenu.cs, Bundle.cs)**

| Original | Ours | Verdict |
|---|---|---|
| 1280 x 720 in the middle, fade 0.5, JunimoNote (0,0,320,180) and (320,0,320,180) x4 | Before: a scale of its own | FIXED (HUD pixels) |
| Bundle places getBundleLocationFromNumber:1361 | BundleSpots | MATCH |
| Bundle sprite (colour * 256 % 512, 244 + ..., 16, 16): 1 closed, 0-2 under the mouse at 70 ms, 15 frames of 50 ms when it opens, 15 done | Before: no opening, hovered when done | FIXED |
| Bundle.shake: 3 pi / 128, decay, 0.5% a tick for a done bundle or the season's, leaves to both sides ("leafrustle") | Before: none | FIXED |
| Junimo letters until the text can be read: name and the message, no bundle or arrow | Before: always readable | FIXED (SpriteText.DrawJunimo, rows + 224; handed over by 26). The message keeps English letters: the glyphs have no Vietnamese ones |
| Present (548, 262, 18, 20) four frames of 70 ms at (592, 512), hover "Phần thưởng", not from the game menu | Before: claimed on the click | FIXED (opens the item menu, handed over by 25) |
| Arrows only from the game menu, only to rooms whose note is out (SwapPage:593); triggers on a pad | Before: always, all rooms | FIXED |
| Reward scroll under the page, "???" in the abandoned mart | Before: drawn also over unreadable text | FIXED |
| Bundle page: picture, name plate (517/520/524, 266), back arrow, slots (512, 244), lit slot (530, 262), list with shadows, given ones at 0.25 | Before: no lit slot, own shadows | FIXED |
| Items lifted from the bag and laid in a slot; Shift + click straight in; right click takes one; Trash with Delete; drop outside | Before: one click gave it | FIXED (BagCursor) |
| Only what fits is lit while a slot is filled, else highlightSmallObjects | Before: only what could be given | FIXED |
| ingredientDepositAnimation 6 frames of 50 ms, "newArtifact", "cowboy_monsterhit"; "sell" for a part | Before: only "newArtifact" | FIXED |
| addRectangleRowsToList:1264 | Rows | MATCH |
| Vault: purchase (517, 286, 65, 20) at (800, 504), money box, too poor shakes it, "select" | Before: other place, sound and a message | FIXED (the word on the button is "MUA") |
| ScreenSwipe(0) "Bundle Complete!", 400 ms, page closes, flower opens, 8 sparkles | Before: none | FIXED |
| Sounds "shwip" open, page, back; "bigDeSelect" close | Before: also "dwop" on hover and "cancel" | FIXED |
| Junimo note button in the inventory (GameMenu): shown when readable and not a Joja member or once the abandoned note was seen; stars on wanted items | Before: from the first visit | FIXED (GameMenuPagesUI.Inventory; reads only, first note still to do) |
| Two farmers at one note (bundleMutexes) | No shared center | MATCH (one farmer, transaction; test RequestsSentTwiceOrAtOnceTakeAndGiveOnce) |

**The Community Center (Locations/CommunityCenterRooms.cs, JunimoHelper.cs, JunimoNoteTile.cs; CommunityCenter.cs, Characters/Junimo.cs)**

| Original | Ours | Verdict |
|---|---|---|
| getNotePosition:177: (14,5) (14,23) (40,10) (63,14) (55,6) (46,11), also the board under the bulletin | NoteTiles | MATCH |
| getJunimoNoteTileFrames:1099 frames and times | NoteFrame | MATCH |
| addJunimoNote:198 light, four twinkles, note blocks the way | Before: no light, no twinkles | FIXED |
| setViewportToNextJunimoNoteTarget:905: the view goes to a new note at 5 px a tick, 2 s, fade | Before: the note just appeared | FIXED |
| Junimo beside each note: colours, 64 frames, runs from the farmer within 5 tiles, follows a friend, stays put, fades | Before: none | FIXED (JunimoHelper; walks around walls) |
| bringBundleBackToHut:291: takes the bundle to the hut when the note is closed | Before: only after a room | FIXED |
| restoreAreaCutscene:723/763: Junimos fill the room, white glow, message, rebuilt | Before: close, some values off | FIXED |
| loadArea:677 with 58% twinkles; the star walked to (32, 9) and set on the plaque | Before: no twinkles | FIXED |
| junimoGoodbyeDance:953, startGoodbyeDance, endGoodbyeDance, loadJunimoHut | GoodbyeCutscene | MATCH |
| finalCutscene: the farmer's own pose (frame 94, jitter) | Jump and jitter only | FIXED in module 23 |
| updateMap:435 Joja member: CommunityCenter_Joja; all rooms: Refurbished; else Ruins | Before: Joja map only after the ceremony and nobody could enter | FIXED (LocationManager) |
| Music "communityCenter" only while the center is not finished (resetLocalState:549) | Before: always | FIXED (GameAudio) |
| performAction / missed rewards chest is a Buildings tile that blocks | Before: none | FIXED |
| An icon "Bundles" on the floor at (30, 18) | Our invention | FIXED (removed) |
| JunimoTextAboveHead1/2, JunimoThankYou, area completion lines | Vietnamese lines of ours | MISSING-DATA (Strings/ is not here) |

**Rewards and nights (Cutscenes/CommunityRewardScenes.cs, WorldSprite.cs, server CommunityRewards.cs; Events/WorldChangeEvent.cs, Utility.pickFarmEvent:6147)**

| Original | Ours | Verdict |
|---|---|---|
| One change a night: Pantry, Vault, Boiler Room, Crafts Room, Fish Tank, theater, lightning; the rest are simply there in the morning | Before: all of them, one after another | FIXED (PickNightScene) |
| The earthquake night (summer 3) comes first | Before: not looked at | FIXED |
| WorldChangeEvent.setUp cases 0-9: Joja's builders or the Junimos at the greenhouse, bus, minecart, bridge, boulder; sprites, times, sounds | Before: scenes of our own with a notice | FIXED (each case with its own sprites; 8 s, 11 s for the lightning) |
| Joja's or the Junimos' by who did that room | Before: by membership | FIXED ("joja_" + room) |
| The place is shown before the repair; fade 0.01 a tick, 1.5 s of black | Before: repaired on screen | FIXED |
| Case 10/11 movie theater, case 12 lightning on a rainy night after 191393 | Before: none | FIXED |
| Topics cc_Greenhouse 3, cc_Bus 7, cc_Minecart 7, cc_Bridge 7, cc_Boulder 7 days, begun by the scene; Joja's greenhouse none; movieTheater 3 | Before: also for rooms with no scene that night | FIXED (ActiveTopics; DialogueParity test follows) |
| Bus scene around our Bus Stop | 1.6 map is 10 tiles wider | MISSING-DATA (shifted by 10 tiles; the 1.5 map is not here) |
| Greenhouse, minecarts, bridge and quarry, panning, bus: arrive with the mail in the morning | RewardArrived | MATCH |
| Messages at the boulder and the bridge | Our invention | FIXED (removed) |
| Event 191393 (all rooms, entering the center or town): trophy (BC) 116 by addItemByMenuIfNecessary | Before: no trophy | FIXED (on the ground with a full bag) |
| The opening ceremony's and Morris's last scene's script and text | Our Vietnamese scenes | MISSING-DATA (Data/Events is not here); staging is module 27's |
| Achievement for the center | None in getAchievement calls | MATCH (none) |

**Joja (JojaMorrisDesk.cs, server JojaRoute.cs; JojaMart.cs, JojaCDMenu.cs)**

| Original | Ours | Verdict |
|---|---|---|
| JojaMart.checkAction:65 order: come back later / greeting / no membership yet / center complete / membership / theater / still processing / no more / form (sir or miss) | Before: four lines of ours in Vietnamese | FIXED (Data/ExtraDialogue Morris_*, in English) |
| signUpForJoja:26: 5,000g after "Yes" twice; member from tomorrow | Before: at once, also before the first visit | FIXED |
| "joja_Begin" 7 days from looking at the form (viewJojaNote:174) | Before: from signing | FIXED |
| JojaCDMenu:141 prices 40,000 / 15,000 / 25,000 / 35,000 / 20,000 and their order | JojaProjects | MATCH |
| One order a day: the form closes after 1 s, Morris confirms, no other form until it is done | Before: any number a day | FIXED (server JojaOrderPending) |
| JojaCDForm rects, checks (0,144,16,16), boxes 588 x 120 | Same | MATCH |
| 1280 x 576 in HUD pixels, money box at (W - 316, 4), hover wrapped at 384 px, right click does nothing | Before: own scale, right click closed, prices in the hover | FIXED |
| Too poor: only the money shakes | Before: also "cancel" and a message | FIXED (handed over by 24) |
| buyMovieTheater:154 500,000g after event 502261 | Before: none | FIXED |
| Desk only at Morris's counter while JojaMart is open | Before: also on days it is shut | FIXED (MorrisAway: place, festival days, closed for good after 191393). The hours 9:00-23:00 are kept by the door, as for every shop (the server has no shop clock) |
| Bundles and Joja exclude each other; rooms already restored stay | IsJojaMember, rooms kept | MATCH |
| getJojaStock:1322 prices x2.5, for a member x2 (hasOrWillReceiveMail) | TownShops.cs:227 | MATCH |
| getJojaStock:1301: Auto-Petter (BC 272) 50,000g after event 502261 | Before: asked for a flag that is never set | FIXED (joja_opening) |
| "ColaMachine" (Saloon 37-38, 17): a question, 75g, a Joja Cola by addItemByMenuIfNecessary | Before: none | FIXED (joja/cola at the machine; on the ground with a full bag) |
| JojaMart closes for good after 191393; Pierre opens on Wednesdays then | TownShops, LocationWarp | MATCH |
| Town.cs:314 trash can 7: Joja Cola before 191393, then nothing of its own, 270 / 809 with the theater | Before: Joja Cola for ever | FIXED (Secrets.RollTrashCan) |

**The valley (TownCommunityCenterFacade.cs, ValleyShortcuts.cs, AbandonedMartRoom.cs, MapOverride.cs)**

| Original | Ours | Verdict |
|---|---|---|
| Town.refurbishCommunityCenter + 12, clock hands | Before: hands only jumped every ten minutes | FIXED |
| Joja warehouse front (JojaMember received), snow on it in winter | Before: after the ceremony, no snow | FIXED |
| showDestroyedJoja, crackOpenAbandonedJojaMartDoor | Before: JojaMart stood whole | FIXED |
| Theater in place of JojaMart or of the warehouse (GetTheaterTileOffset -43, -31), 13 lights, doors | Before: none | FIXED (outside only) |
| Movie theater: lobby, films, snacks, inviting | - | LEFT (a system of its own: MovieTheater.cs, films, tastes, tickets; the door says there is no showing) |
| The sign's pages of the closed mart, posters of films | One Vietnamese notice | MISSING-DATA (Town_JojaSign_Destroyed) / LEFT (posters belong to the films) |
| AbandonedJojaMart: note (8, 8), Junimo, light; after the bundle 1 s freeze, theater mailed | Before: no way in | FIXED |
| communityUpgradeOffer/Accept: house level 3, center done or Joja member; 500,000g + 950 wood, then 300,000g; 3 days; Robin busy | Before: none (handed over by 19) | FIXED (robin/upgrade-town, at her counter, not on festival days) |
| Town.DayUpdate:108: pamHouseUpgrade, +1000 with Pam; then the shortcuts | Before: none | FIXED (CommunityUpgradeMorning; no festival rule, as in the original) |
| showImprovedPamHouse, Trailer_Big inside, Pam's and Penny's schedules there | Before: none | FIXED |
| Dialogue keys that ask pamHouseUpgrade (NPC.cs:3093 fall_Mon4, Penny's rows) | Before: the flag was never seen | FIXED (Mail facts on both sides) |
| Shortcuts: Town, Beach, Forest, Mountain, Backwoods, their warps and the bushes in the way | Before: none | FIXED |
| Town front trees at (98-99, 0-1), Trailer_Big and Backwoods art | From the 1.6 maps | MISSING-DATA (the 1.5 Town map is not here) |
| Beach night market bridge over the new way | - | LEFT (night market map: module 27) |
| Robin hammers at Pam's (77, 68), then in the Backwoods (41, 23) | Before: none | FIXED |
| Talking to her there | - | LEFT (no line of hers in the data for it; she cannot be talked to at any building site) |
| MapPage names and pictures: Pam's house, center, JojaMart, theater | Before: always the first ones | FIXED |
| Event 611173 (Pam's new house) and its topic pamHouseUpgrade(Anonymous) | - | MISSING-DATA (Data/Events is not here) |
| Object 55 at Town (57, 16) on spring 2 for a non-member | - | MISSING-DATA (object 55 is not in Objects.json) |
| Seed shop sign (Town.cs:339), whose Wednesday line goes after 191393 | - | MISSING-DATA (Town_SeedShopSign) |
| Farmhands, shared center, JojaMart's "_SecondPlayer" lines | - | LEFT (each farmer has a save of their own) |
| Note menu, the Junimos, room scenes, goodbye, ten night scenes, town fronts, six maps' shortcuts, abandoned mart, Robin at work, map page | Built and compiled; Unity was not running | VISUAL-CHECK |

Tests: CommunityCenterParityTests.cs (9, new), ScheduleParityTests (+1), SecretsTests (+2: the Joja can, the vending machine); JojaRouteTests, MilestoneTests, AdminSkillTests and DialogueParityTests follow the original's rules (their old expectations were ours: membership at once, several scenes a night).
Checks: client check succeeded; full backend suite 471/471 (459 before). No Unity Editor was connected: nothing was seen on screen.
New art was checked on the sheets (JunimoNote, Cursors, townInterior, Town, map.png) by cropping. The destroyed JojaMart and Pam's house were also rendered from the maps with the new tile numbers.

### 21. Museum and collections

Round 2026-12-22: 11 matched / 56 fixed / 4 left / 6 visual (9 missing data). "Before" says what ours did when it was wrong. The museum belongs to one farmer (own save), as the Community Center in section 20: the original's mutex and "NPC_Busy" cannot come up; two clients of the same farmer are kept apart by the request id and the transaction.

**The museum's rules (server Museum.cs; original Locations/LibraryMuseum.cs, Menus/MuseumMenu.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| isItemSuitableForDonation: type Arch or Minerals, not in the museum yet; 42 + 53 = 95 pieces | MuseumKind, MuseumPieces | MATCH |
| MuseumMenu takes one piece of the stack | donate | MATCH |
| isTileSuitableForMuseumPiece: Buildings 1072-1074, 1237, 1238 and nothing on it; 102 tables | Before: the server chose the table | FIXED (donate names a table; a taken or wrong tile leaves the piece in the bag) |
| Rearranging needs a free table | Before: swapped with the piece there | FIXED |
| "Gunther" at (3, 9), "Rearrange" at (2, 9) | Before: from anywhere in the museum | FIXED (server asks for the counter) |
| Opening hours 8-18, closed on festival days (Town's lockedDoorWarp) | the door (MapDoorCatalog, LocationWarp.DayClosedReason); like the original nothing is asked inside | MATCH |
| getRewardsForPlayer: the 30 conditions, items and amounts | MuseumRewardTable; before: by kind | FIXED (the original's order) |
| >= 50 minerals: Crystalarium (BC 21) | Prismatic Shard, an earlier decision of the project (diamonds stay the leaderboard's prize) | LEFT (deliberate) |
| Reward menu: one at a time; full bag leaves it on the cursor | Before: all at once | FIXED (claim by key, twice gives one) |
| collectedReward 326: canUnderstandDwarves; a recipe is learned; 434 is eaten as the menu closes | Before: 434 went into the bag | FIXED |
| 60 pieces: eventsSeen 295672, then Farm event 66 (Gunther, rustyKey) | Before: a "reward" in the menu | FIXED (MilestoneEndpoints "66": the Farm, in the morning) |
| Chat: "donation", 40 "Museum40", 95 "MuseumComplete" | Before: none | FIXED (WorldAnnouncements) |
| 95 pieces: achievement 5; 40: achievement 28 | Before: never given | FIXED (old saves get them on loading) |

**First finds, books, counters (server Museum.cs, GameProgression.cs; original Farmer.cs:1617-1857, Stats.cs:559-637)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| foundArtifact: mail "artifactFound" with the first artifact, mineral or book; quest 23 with the first artifact | Before: none | FIXED (quests 23 and 24, 250g, in the journal) |
| foundArtifact(102): LostBooksFound + 1, "lostBookFound" for tomorrow, chat "LostBook" | Before: no mail flag, no chat | FIXED (FindLostBooks, the one place for every source) |
| GeodeMenu: no artifact before "artifactFound" (5 stone) | Before: only looked at artifacts | FIXED |
| caughtFish leaves out 167-172; fishing achievements count only real fish | Before: any catch | FIXED |
| All fish: achievement 26 and mail CF_Fish | Before: none | FIXED (achievement); its letter goes with module 29 |
| House level 1 and 2: 18, 19 | Before: none | FIXED |
| 10 and 40 quests: 29, 30 | Before: none | FIXED (HelpWantedCompleted counts from now on); the letters quest10 and quest35 go with module 29 (mail) |
| Money 0-4, friends 6-13, cooking 15-17, crafting 20-22, fishing 24, 25, 27, shipping 31, 32, 34 | GameProgression.Evaluate, Cooking.cs | MATCH |

**Artifact spots and hoeing (server ArtifactSpots.cs, FarmLand.cs; original 2GameLocation.cs:9977, 10091, 10593, Tools/Hoe.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| spawnObjects: spots stay until dug, 15% leave a night; new ones with fewer than 1 (Farm), 2 (elsewhere) or 5 (winter); chance 1, x0.75 a try (+0.1 in winter) | Before: 1 or 2 new ones a day on forage tiles, gone the next morning | FIXED (kept by the server) |
| Any free Diggable tile of the whole map (winter: grass too); not behind a bush or under Front | Before: Spawnable tiles | FIXED (DigTiles.txt, tools/make_dig_tiles.py) |
| Farm and Desert as well; the Forest's north-east left out | Before: none on the Farm or in the Desert | FIXED |
| Twice more every seventh day, once more on day 1 and the first three days; newSeason takes those off the grass | none | FIXED |
| digUpArtifactSpot: each artifact's own chance per map, in index order | Before: 35% for a random one of a made-up list | FIXED; MISSING-DATA (Data/ObjectInformation field 6 is not in the 1.6 data; the chances are those of an earlier version) |
| Data/Locations field 8 when nothing else comes up | Before: 55% clay, 45% Mixed Seeds | FIXED; MISSING-DATA (Data/Locations is empty here; the ten lists are written from memory) |
| 20% book (770 after 21), winter roots, Rice Shoots, Warp Totem with clay | ArtifactSpotFind | MATCH |
| gainExperience(5, 25) | Luck gains nothing in 1.5 | MATCH |
| Gunther's bones (881), secret notes | - | FIXED in module 22 |
| Finds fall on the ground (createObjectDebris) | Before: into the bag, and a full bag refused to dig | FIXED |
| The spot's tile is hoed; the Farm's spot with the soil | Before: no | FIXED (/farm/soil and /farm/soil-area dig it, also when no more land may be tilled) |
| checkForBuriedItem off the farm: winter 8% Winter Root or Snow Yam, else 3% clay | Before: no hoeing off the farm (LEFT in section 2) | FIXED (/api/game/ground/hoe, once a tile a day) |
| ++DirtHoed after the roll | Before: before it | FIXED |
| Hoed ground off the farm is gone the next morning (GameLocation.DayUpdate:2934) | GroundHoed | MATCH |
| "Treasure" tiles | none on our maps | MATCH |
| A building may stand on a spot and removes it; nothing else can be placed on one | none | FIXED |

**The menus at the counter (client MuseumCounter.cs, MuseumMenu.cs new, PlacedChestUI.cs; original LibraryMuseum.cs, MuseumMenu.cs, ItemGrabMenu.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| gunther(): a question without words; Donate with a piece to give, Collect with rewards, Leave | Before: counts in the question, and always "Rearrange" | FIXED |
| His lines: achievement 5 / "artifactFound" / nothing found (Data/ExtraDialogue) | Before: our own in Vietnamese | FIXED (English, as all villagers) |
| rearrange(): only with pieces and nothing to donate; yes or no | Before: at once | FIXED |
| MuseumMenu fades: 1500 ms scale, 800 ms out, view to (1152, 128), 800 back; OK "bigDeSelect" 800, menu key 500 without a sound | Before: a list in a window, no exhibition | FIXED |
| The view moves 4 px a tick at 64 px from an edge and by the move keys, kept on the map | FarmPan with the museum's size and pace | FIXED |
| A click on a lit bag item takes one of it without a sound; right click "dwop" (Shift: half); the others are faint | BagCursor, the server's cursor (donate slot -1) | FIXED |
| menuMovingDown: 8 px a tick to a third of the menu; back after a piece is placed or by the menu key ("bigDeSelect", the item returns) | MuseumMenu | FIXED |
| Free tables: Cursors 64 px tile 29 in LightGreen while something is held | (448, 128, 64, 64), crop checked | FIXED |
| Placing: "stoneStep", then "newArtifact", or "reward" with SparklingText "New reward" over the table | MuseumMenu, SparklingText (waves, sparkles, fade) | FIXED |
| With empty hands a piece is picked up (no bag shown) and must be put on a free table before leaving | Before: a mode of its own with our own help box | FIXED (the server keeps the old place until the new one is sent) |
| Game1.displayHUD off while it is open | HudCanvas.IsShown | FIXED |
| The game pad's snapping cursor | mouse and keys only, as every menu here (section 25) | LEFT |
| "Museum_Collect": ItemGrabMenu, left clicks only, each reward in its place; "coin", 326 "fireball" and 499's recipe "newRecipe" with a puff (animations (0, 320), 8 x 50 ms) | Before: everything at once and a list of messages | FIXED (PlacedChestUI.OpenMuseumRewards) |
| A recipe as an item: 75% size, half faint, object 451 over it at 3x | Before: none | FIXED (ItemMenuDrawing.DrawRecipe) |
| exitFunction, cleanupBeforeExit: what is held goes back into the bag | BagCursor.Stow; nights and warps close it (GameUi.CloseMenus) | FIXED |

**The room (client MuseumDisplay.cs, LibraryBooks.cs, GameAudio.cs; original LibraryMuseum.cs, GameLocation.readNote 2GameLocation.cs:7014)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| draw: pieces at 4x on their tile, layer y * 64; shadow at (32, 52), 4x, 2 px behind | Before: 16 px higher, no shadow, over whoever stood in front | FIXED |
| checkAction: the piece on the tile or on the one above: " - name - ", description | Before: by distance | FIXED |
| "libraryTheme" unless it rains | Before: silence | FIXED |
| readNote: note N with N books found, the first from the start; a letter ("shwip") | Before: note N needed N + 1 books; a dialogue box | FIXED |
| Notes:Missing for the others | our own wording | MISSING-DATA (Strings/Notes) |
| The 21 notes' texts | our own books | MISSING-DATA (Strings/Notes) |
| Unread notes: Cursors (144, 447, 15, 15) at 4x, 112 px over the shelf, 16 px up and down in 4 s; "lb_N" | Before: none | FIXED (the server keeps lb_N) |
| Event 0 on entering with something to donate: quest 23 ends, 24 begins | MuseumDisplay.MeetGunther; the journal's entries | FIXED; MISSING-DATA (the scene's words and moves: Data/Events is not here; only the quests change) |
| Farm event 66 | Milestones.json "66" | FIXED; MISSING-DATA (own words and moves) |
| Gunther's words over his head on entering | none | MISSING-DATA (Strings) |

**First finds and the collections page (client FirstFinds.cs new, NetworkPlayerController.ItemUse.cs; original Farmer.cs:1617, 2454, Utility.cs:7698, CollectionsPage.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| holdUpItemThenMessage: sound after 750 ms, held for 2500, words 500 later | HoldUpItem | FIXED |
| The first artifact, the first lost book, the first Geode are held up | Before: none | FIXED; MISSING-DATA (words of Object.cs.12993-12995) |
| Minerals: no pose | none | MATCH |
| Later books: "newRecipe" and a global message | Before: "newArtifact" and the book's title | FIXED |
| getAchievement: "achievement" and its HUD message | OnlineGameState.ApplyResult | MATCH |
| CollectionsPage: what each page lists, what counts as found | GameMenuPagesUI.Collections.cs | MATCH |
| Its achievements: 1.5's end at 34 | Before: those that 1.6 added (35 and up) were listed though they can never be earned | FIXED |
| Data/Achievements: numbers, first conditions, hats | the 1.6 file; 27 asks for a 64 that does not exist, so it is only shown once earned | MISSING-DATA (1.5's file) |
| "hatter" after an achievement | the hat shop opens by the achievements; its letter goes with module 29 | LEFT |

**The ground (client ArtifactSpotView.cs; original Objects/Object.cs draw, HoeDirt.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| 590: Cursors (368 + frame * 16, 32), 4 frames of 100 ms every 1200 ms, a fixed random mirror, no shadow, under who walks over it | Before: the bag icon flipping three times a second | FIXED (crop checked) |
| Shakes 100 ms at 1% a tick | Before: none | FIXED |
| Hoe off the farm: "hoeHit", animations row 12, every tile of a charged swing | Before: only the spot, one tile | FIXED |
| HoeDirt off the farm: hoeDirtDark on the Mountain, hoeDirtSnow in winter but for the Desert, joined to its neighbours | Before: none | FIXED |

Handed over: module 29 has the letters CF_Fish (achievement 26, from Willy, with a Stardrop, object 434), quest10 and quest35 (achievements 29 and 30: money and a recipe as Data/mail says) and "hatter" (after the first achievement, the next morning).

Old rules of ours changed in tests: museum rewards are taken one by one at the counter and there are 30, not 31 (MuseumTests); pieces are not swapped (MuseumTests); artifact spots are kept and their finds fall on the ground (ArtifactSpotTests); clay is rolled before DirtHoed is counted, the share of books and the size of farm finds (ToolParityTests); only real fish count for the fishing achievements (GameProgressionTests). CommunityCenterParityTests' theater test (random, failed once) now dates its six rooms in the past: undated, a storm in the very first night put the greenhouse's scene before the theater's (only in the test; in play a room is dated when it is finished).

New tests: MuseumParityTests.cs (12): tables and a race for one piece, the cursor's piece and the notes, rewards with a full bag, the Rusty Key, quests 23 and 24, an old save, digging off the farm, on the farm, nights, winter roots, achievements.

VISUAL-CHECK in Unity: 1. MuseumMenu: the green tables lie exactly on the tables at every zoom, the bag slides down and up. 2. The pieces' place and shadow on the tables. 3. The open books over the shelves. 4. The first artifact held up. 5. Hoed ground on the Mountain and in the Forest. 6. Gunther's visit to the farm.

tools/make_dig_tiles.py writes Resources/Data/DigTiles.txt from the maps (the folder's .gitignore leaves *.py out).

### 22. Quests and special orders

DONE (2026-12-23).

Round 2026-12-22: 6 matched / 62 fixed / 10 left / 9 missing data / 10 visual checks. "Before" says what ours did when it was wrong. The quests, orders and special-order team state belong to one farmer (own save); FarmerTeam's shared parts reduce to that one farmer, as in sections 20 and 21. Data/SpecialOrders.json is stripped here (`{}`), so every order's terms are MISSING-DATA with secondary sources: thestardewpedia.com/quests, the special-orders.json of github.com/chiefpansancolt/stardew-valley-data and wiki.eso-ui.com. The gift, count, gold and term of each order come from those; the code around them (SpecialOrder.cs and the objectives) is compared line by line.

**Help Wanted (server Quests/DailyQuestGenerator.cs, QuestJournal.cs; original Utility.cs:4077, Quests/*.cs, Billboard.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| getQuestOfTheDay: day 1 none; the rolls 0.08 resource, 0.18 slay (mine reached, more than 5 days), 0.53 nothing, 0.6 fishing, else delivery | DailyQuestGenerator | MATCH |
| The four kinds' targets, items, numbers, prices and texts | DailyQuestGenerator, QuestStrings.json | MATCH |
| SlayMonsterQuest.loadQuestInfo: a Duggy quest first gets Clint's text (13711), then the Wizard's (or Lewis's) is written over it | Before: Clint asked for it | FIXED |
| The board's quest is not kept over the night; two days to do it | QuestBoard, DaysLeft | MATCH |
| QuestLog cancel on the day it was taken: acceptedDailyQuest false, the same quest hangs on the board again with its count | Before: gone | FIXED |
| SlayMonsterQuest compares names: a Frost Jelly or Sludge is no Green Slime | OnMonsterKilled | MATCH |
| ResourceCollectionQuest counts what is in the bag for the first time (checkItemFirstInventoryAdd) | Before: anything that came into the bag, also out of a chest | FIXED (MarkQuests, OwnedItems: what the farmer owned anywhere before does not count) |
| Town.cs:648: "!" over the board while an unread quest hangs there; a speech bubble until the board was opened once (checkedBulletinOnce) | Before: only the "!" | FIXED (HelpWantedBoardMarker; opened once is kept in the save) |

**The story quests of Data/Quests (server StoryQuests.cs, QuestHooks.cs, both new)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| 9 Introductions from the start (Game1.cs:2877): 28 villagers of the Town region, Lewis and Robin known; then +100 friendship with all, quest 25 | Before: not in the journal | FIXED |
| 25 How To Win Friends: any gift, 100g | Before: none | FIXED |
| 6 Getting Started with the seeds in the farmhouse (Chest.cs:430): a parsnip, 100g; then 7 (coop) and 8 (scarecrow), 100g each | Before: none | FIXED |
| 8 and 11: only a scarecrow or furnace made with the quest open counts (handed over) | StoryQuestEntry.CraftedBefore | FIXED |
| 11 with Clint's blueprint (Event.cs:7821), then 12 Smelting: a Copper Bar (334) | Before: none | FIXED |
| 13 To The Beach with Willy's letter, done with his rod | Before: none | FIXED |
| 14, 17, 18 with Marlon's sword and floors 5, 40, 120 (MineShaft.cs:1550, handed over) | Before: none | FIXED |
| 15 with the letter "guildQuest" the day after floor 5: 10 Green Slimes; then 16, done on entering the guild | Before: none | FIXED (/quests/letter, /quests/arrive) |
| 19 with the Skull Key (SpecialItem.cs:167), done at the cavern's door | Before: none | FIXED |
| 20 Qi's Challenge the day after the door (Game1.cs:2085, letter "skullCave"): floor 25 of the cavern, letter with 10,000g the next day | Before: none | FIXED |
| 26 Rat Problem with the Community Center's opening, removed when the note is read or with Joja; 1 with the Wizard's letter, done in his tower | Before: none | FIXED |
| 2 to 5, Mr. Qi's hunt: Tunnel box with a Battery Pack (2GameLocation.cs:6315), Railroad box with a Rainbow Shell (6013), ten Beets in Lewis's fridge (ManorHouse.cs:102), a Solar Essence in the dragon (5404), the lumber pile (6386): Club Card | Before: none | FIXED (QuestPlaces.cs, /quests/qi: place, flag order and item asked for, each once) |
| The lumber pile's tile | none in our farm maps; the farmer's own spot (67, 15) stands in | MISSING-DATA |
| Club: the Bouncer and his door | the Club has no Bouncer here; the card is kept and shown on the skills page | LEFT |
| 23 and 24 (museum) | Museum.cs, now cancellable as in the data | FIXED |
| 100-114, letters of the first year; 115-125 those of the second (11 of them) | Before: the first year only | FIXED (Calendar.json, 60 entries; both kept on a one-time date) |
| Deliveries compare the index: any quality | Before: only the plain one | FIXED (server and client) |
| Letter quests can be cancelled (field 8); the lost item is not found any more | Before: no button | FIXED |
| 10 | nothing in 1.5 gives it | LEFT |
| 21, 22, 27, 28 | their events are not in this game (module 27) | LEFT |
| 126, 127 | need marriage | LEFT |
| 130, 131 | Ginger Island | LEFT |
| 132 and later | 1.6 | LEFT |
| 102 Lewis's shorts | the summer letter; the sewing room's version of them is not here | LEFT |
| Old saves | what lies behind the farmer is done without gold, the rest joins the journal (AdoptStoryQuests) | FIXED |

**Completion and the journal (client QuestLogMenu.cs, QuestLogButton.cs, JournalQuests.cs; original Quest.cs:267, QuestLog.cs, DayTimeMoneyBox.cs:134)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| questComplete: the next quests join, gold waits in the journal, a quest without gold leaves; "questcomplete", hud message, the button's ping | Before: only for daily and letter quests | FIXED (QuestLogButton.AnnounceStory, AnnounceOrders) |
| Stats.QuestsCompleted counts daily quests and special orders, no story quest | HelpWantedCompleted | FIXED (orders count) |
| Stats.cs:626: 10 and 40 quests: achievements 29, 30 and the letters quest10 (500g), quest35 (2500g), handed over by section 21 | Before: no letters | FIXED |
| receiveLeftClick on the reward: once, "coin" or "purchase" | /quests/claim, twice gives one | MATCH |
| Six a page; special orders first, then the newest quest | Before: no orders | FIXED |
| draw 545-625: one line for each objective, finished ones in unselectedOptionColor (100, 100, 100) without the arrow; progress bars of Cursors2 in dark red to red, green when full | Before: one objective, no bars | FIXED |
| Time left with the clock; "Final Day!" | QuestLogMenu | MATCH |
| Cancel button for the quests that allow it, not for orders | JournalQuests.CanCancel | FIXED |

**Special orders (server SpecialOrders.cs, GameStateEndpoints.Orders.cs, new; client SpecialOrdersBoardMenu.cs, DropBoxMenu.cs, QuestPlaces.cs, new; original SpecialOrder.cs, SpecialOrdersBoard.cs, QuestContainerMenu.cs, the *Objective.cs and *Reward.cs)**

The whole system was missing before.

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| IsSpecialOrdersBoardUnlocked (337): DaysPlayed 58; Town.cs:544 puts the board at (61-63, 93) | BoardUnlockDay, QuestPlaces (map tiles) | FIXED |
| UpdateAvailableSpecialOrders (339): on days 1, 8, 15, 22; two orders, never the same, not running, once unless Repeatable, those not done first; no month order from day 16; Random(uniqueID + day * 1.3) | SpecialOrders.Offer | FIXED |
| GetSpecialOrder (423): RandomizedElements and item picks from the order's own seed | SpecialOrders.Write | FIXED |
| SetDuration (118): Week and TwoWeeks to a Monday, Month to the first of the next | DueDay | FIXED |
| SpecialOrdersBoard: one a week, "newArtifact", chat line | AcceptOrder; asks for the place, the day and the week | FIXED |
| CollectObjective: an item's first time in the bag; Fish, Ship (at night), Slay (name contains), Deliver, Donate | OrderGoal, counted once per request from before and after | FIXED |
| DonateObjective: drop box with GetMinimumDropBoxCapacity, items highlighted, taken back while open, confirmed when closed full | /orders/box place, take, confirm | FIXED |
| Drop box arrow over the box (2GameLocation drawAboveAlwaysFrontLayer) | HelpWantedBoardMarker | FIXED |
| CheckCompletion, OnMoneyRewardClaimed: rewards at once, gold from the journal | GiveOrderRewards, once (Rewarded) | FIXED |
| OnFail (151): what was given goes to the Lost and Found; ManorHouse.cs:128 box at (4, 5), the morning's message | Expire, /orders/returned | FIXED |
| HostHandleQuestEnd (742): Ectoplasm or Prismatic Jelly vanish overnight from everywhere with their flags | SpecialOrdersMorning | FIXED |
| Wizard: Ectoplasm from Ghosts 9.5% while he asks and none was found | MonsterKills.cs | FIXED |
| Wizard2: MineShaft.cs:1020, one slime a floor, 0.012 + luck / 10 on the first pass; GreenSlime.cs:218: 1000 health, 35 damage, no special item, GetPrismaticColor(348 + number, 5) | MineMonsterSpawner, MineMonsterInstance.MakePrismatic; the server pays the jelly once a floor and only during the order | FIXED |
| Gunther: Bone Fragments in 20% of the artifact spots during the order and after his letter; Bone Mill recipe | ArtifactSpots.cs, letter guntherBones | FIXED |
| Letters the next morning: recipes (Quality Bobber, Farm Computer, Monster Musk, Mini-Obelisk, Geode Crusher, Fiber Seeds, Stone Chest, Bone Mill), Mini-Shipping Bin, Sewing Machine, Mini-Fridge, Coffee Maker, Clint's bombs | QuestLetters, /quests/letter; a full bag leaves the letter closed | FIXED |
| Robin: her bed (2186) on sale after event 1053978 | on sale the morning after; the scene is not here | MISSING-DATA (Data/Events) |
| Pam: TV channel 736 (TV.cs:50, 88, 290): the season's fish, four a page, an unfilled last page left out; picture Cursors2 (172, 33, 42, 28), crop checked | FishLocations.Show, InteractableTV | FIXED |
| TV_Fishing_Channel_* texts; Data/Locations' fish lists | our words; the lists of section 6 | MISSING-DATA |
| Linus: trash pulled up on the hook counts (Collect) | Before: a pulled catch passed the orders by | FIXED |
| Willy's, Linus's and Evelyn's scenes | scripts are not in the repository | MISSING-DATA |
| Emily's order needs event 992559 (sewing) | stands on having found Cloth | MISSING-DATA |
| Order texts (Strings/SpecialOrderStrings), Lost and Found, drop box and Qi texts, villagers' thanks | our words (English for the villagers' own lines) | MISSING-DATA |
| Order terms where the sources only name a kind: the pick lists of Demetrius and Lewis, 10x and 50x price, box sizes 9 and 24, the river, lake and ocean sets, iridium quality taken for Pierre's gold | as written in SpecialOrders.cs | MISSING-DATA |
| Board drawing: SpecialOrdersBoard.png, faces from emojis.png, the "!" and the two halves | SpecialOrdersBoardMenu | FIXED |
| Qi's board, the walnut room, island orders (island ingredients, Qi beans, Junimo Kart, Danger in the Deep) | no Ginger Island in this game | LEFT |

**Secret notes (server SecretNotes.cs, new; client Quests/SecretNotes.cs, new, and Resources/Data/SecretNotes.json; original 2GameLocation.tryToCreateUnseenSecretNote, Object.performUseAction, SecretLostItemQuest.cs, Town.cs, Bush.cs, Railroad.cs:224, MineShaft.cs:1595)**

None of it was in the game before.

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| tryToCreateUnseenSecretNote: with the Magnifying Glass, 80% while none is read down to 12% for the last; one neither read nor in the bag; note 10 only after Qi's Challenge | NextSecretNote, 25 notes ("object_79#N") | FIXED |
| Sources: monsters 3.3%, artifact spots 11%, trash on the hook 8%, weeds 0.9%, stones 0.75%, clumps 5%, giant crops | the server's own places for each | FIXED |
| Tree: 0.5% for each blow on the trunk | the server knows the fall only: 1 - 0.995^blows by the axe's tier, once | FIXED (folded together) |
| performUseAction: used up, read once, quests 29 (note 23) and 30 (note 10), %revealtaste | /notes/read | FIXED |
| LetterViewerMenu(secretNote): letterBG's second page in (60, 60, 60) for words; pictures 11 and 16-21 at 4x with shadow and tape (193, 65, 14, 21) on the plain page | FarmLetterView, crops of SecretNotesImages checked | FIXED |
| CollectionsPage tab 6, under the letters once a note is read: icon (672, 80), all notes, shadows for the unread; 512 px of text to 15 lines, or the picture in a box of 288 | GameMenuPagesUI.Collections, 25 notes | FIXED |
| checkForBuriedItem 16, 17, 18: 166, 126, 127, once | ArtifactSpots.cs | FIXED |
| 13: bush (20, 8) at 12:00 on the 28th: Junimo Plush (needs no note) | /notes/secret "plush" | FIXED |
| 14: Stone Junimo at (57, 16) on Spring 2, not for Joja | also given to old saves | FIXED |
| 19: tile 599 (57, 81): Solid Gold Lewis; 20: truck (105, 51), Rabbit's Foot for the Special Charm, luck +0.025 | "lewis", "charm"; LuckOf wherever the day's luck is used | FIXED |
| 21: bush (47, 100) at 0:40: Marnie and Lewis (Town.cs:775) with their speeds, frames and sounds | "bush", FleeFromBush | FIXED |
| 25: first catch at the Railroad; quests 128 and 129 hidden, Abigail +100 or Caroline +50, the other one's goes; not sold nor thrown away | NecklaceWaits, /notes/necklace | FIXED |
| 23: event 2120303 in the Secret Woods; berries x3 (Object.sellToStorePrice) | the price is the original's; the scene's words, hours (6:00-19:00) and the syrup taken are ours | MISSING-DATA (Data/Events) |
| 10: SkullCavern_100_event / _honorable (10 crafted staircases or fewer), props of temporary_sprites_1, +25 health for good | scene "qiCave" with the original's own lines, waits and tiles | FIXED |
| Level 220: no monsters, no stones (MineShaft.cs:950) | Before: like any floor | FIXED |
| shouldCreateLadderOnThisLevel: a staircase works in the Skull Cavern | Before: refused below 120 (server and client) | FIXED |
| SkillsPage: Special Charm, Skull Key, the bear's lesson | Before: left out | FIXED |
| Questions and notices of these places (Strings/Locations) | our words | MISSING-DATA |
| The notes' language | in Vietnamese, the items by the names they have in the bag | FIXED (our text) |
| 15: the mermaid's show | the night market's (module 27) | LEFT |
| 26, 27 and the journal scraps 1001-1011 | 1.6 and Ginger Island | LEFT |

**Old rules changed in tests:** DailyEventTests: 49 calendar entries became 60 (the eleven letters of the second year). BuildingParityTests, CraftingParityTests, MachineParityTests and MachinesATests took the farmer's only placed object: they now look on the farm (or by item), since the Stone Junimo stands in Town from day 2. PrivateCutsceneTests stands on Summit, not in Town, where farmers of other tests may still be seen for eight seconds.

**New tests:** QuestParityTests (19 tests: Help Wanted, story quests, orders, secret notes, staircases).

VISUAL-CHECK in Unity (nothing here was seen in the game): 1. the board in Town, its two halves, faces and the hovered button; 2. "!", bubble and drop-box arrows over their tiles; 3. the drop box and Lost and Found menus; 4. bars and lines in the journal; 5. the Qi boxes answer on the right tiles; 6. the prismatic slime's colours; 7. the fishing channel's picture; 8. a secret note in the letter window and in the collections; 9. Marnie and Lewis at the bush; 10. the bear's and Mr. Qi's scenes (props, lamps, drinking, jump, the last line over the black screen).

**Handed over:** module 27 (festivals and events): order scenes, quests 21, 22, 27, 28, the Bouncer, the mermaid's show, the Trash Bear (Town-TrashGone.tbin); module 29 (mail): the mailbox's order of letters.

### 23. Player rendering and animation

Files: client `FarmerLayers.cs`, `FarmerFrames.cs`, `FarmerItemIntake.cs`, `FarmerEmotes.cs`, `EmoteMenu.cs`, `EmoteSelector.cs`,
`RemoteFishingLine.cs`, `IntroOfficeFarmer.cs` (new), `PlayerAnimationController.cs`, `PlayerAppearance.cs`, `CharacterMotor.cs` (rewritten),
`FarmerSpriteCatalog.cs`, `FarmerPortrait.cs`, `HorseRider.cs`, `FarmerHop.cs`, `FarmerEatingSequence.cs`,
`NetworkPlayerController.*.cs`, `FishingController.cs`, `ToolVisuals/`, `RemotePlayerPuppet.cs`, `RemoteFarmerRoster.cs`;
server `FarmerEmotes.cs`, `Worlds/WorldSessionEndpoints.cs`, `Items/GameObjectData.cs`; tests `PlayerAnimationParityTests.cs`.

The farmer was drawn by a Unity Animator with clips of ready-cut sprites. That could show only the frames that had a clip,
with times rounded to the clip and one offset for all. The clips are still in the project, but nothing plays them now:
`FarmerFrames` holds the original's lists (frame, ms, secondary arm, flip, offsets) and `FarmerLayers` draws the frame
from the original sheets.

**Drawing (FarmerRenderer.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| :29 featureYOffsetPerFrame[126], :158 featureXOffsetPerFrame[126] | Only some frames (0-23, 48-50, 98-113) | FIXED (both tables whole, FarmerFrames.FeatureY / FeatureX) |
| draw: base 16x32 of frame (n % 6 * 16, n / 6 * 32), arms +96 px (+192 with secondaryArm), pants (frame part of the pants sheet's own 192x688 cell) | Ready-cut sprites; secondary arm only inside some clips | FIXED |
| Layers: base 0, pants 1E-07 / 2E-07, shirt 1.8E-07, eyes 5E-08, facial hair 1.95E-05, hair 2.2E-05, accessory 2.9E-05, hat 3.9E-05, arms 4.9E-05; arms behind the body facing up | Hair over the arms, eyes missing, no hat | FIXED (FarmerLayers order) |
| :395-628 recolouring: skin 260-262, sleeves 256-258 (from the shirt's pixels), eyes 276-277, shoes 268-271 from shoeColors | Skin, eyes and sleeves; shoes always brown | FIXED (shoes from the boots worn, colour 2 without) |
| Eye lids: blink timer 2200 ms and 1% a tick, eyes 4 for 50 ms, 1, 4; (5, 16) or (256 + ..) pieces, closed 3 s after standing still in bed, heavy below 1 energy when exhausted; none over an action's frame except while the line is out, none after 26:00 | No blinking at all | FIXED -> VISUAL-CHECK |
| Shirt (0 / 8 / 16 / 24 rows for down / right / left / up), the dyed part at x + 128 in the shirt colour | Undyed part only | FIXED (dyeable part drawn; our farmers' shirts have no colour of their own, so white) |
| Hair: 16x32 of hairstyles.png or hairstyles2.png (HairData: tile, unique left, bald base), +4 px down for the male base, hidden style under a hat (coveredIndex) | Hair without the hat's rule and without bald bases | FIXED (FarmerPortrait.HairOf, now for the farmer in the world too) |
| Hat.cs draw: 20x20 of hats.png (row by facing), at (-8, -16) with features and hair offsets, hair draw types 0 full / 1 obscured / 2 hidden | Never on the farmer | FIXED -> VISUAL-CHECK |
| Accessory: 0-5 facial hair in the hair colour under the hair, others over it; not facing up; row by facing | Same, but at the hair's place and the layer of < 8 | FIXED |
| Shorts, skirts and "prismatic", sleeveless, dyeable flags of Data/ClothingInformation | Shirts.json and Pants.json of ours are empty | MISSING-DATA (the flags of each shirt and trousers; plain, sleeved, not prismatic assumed) |
| Bathing clothes (row 576, nude arms) and swimming (the lower half cut, ripples) | None | LEFT (the bath house and the pool are not open in this game) |
| Data/hats and Data/HairData: which hats hide or keep the hair, covered styles, unique left sides | Tables in FarmerPortrait.cs, from memory of 1.5 | MISSING-DATA |
| Farmer.cs:4175 draw: shadow 1 - min(8, abs(jump)) scale, not while swimming or on a horse; the farmer drawn a second time in glowingColor | Shadow; buffs coloured each part themselves | FIXED (one glow of the whole farmer, FarmerLayers) |
| Tile property "Shadow" darkens the farmer | Not read | MATCH (no .tbin map of ours has a tile with that property: all searched) |
| Farmer.draw: not drawn in the first half of each 100 ms while temporarilyInvincible | Same | MATCH (now one switch for all layers) |

**Walking (FarmerSprite.cs, Farmer.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Animations 0-24 walk: 4 frames of 200 ms; 32-56 run: 8 frames (90, 60, 120, 60; sideways 80, 10, 140, 100) with positionOffset -2 to -4 px and xOffset | Four clips of one speed; no walk, no bob | FIXED |
| 96-152 the same with secondaryArm while carrying | Clips of 24 frames | FIXED |
| Farmer.updateMovementAnimation: interval modifier 1 - speed * (0.03 running, 0.025 walking) * 1.25, floor 1; the frame goes on when the way changes | Animator speed fixed | FIXED (CharacterMotor.FrameIntervalModifier) |
| :5601 getMovementSpeed: (speed 5 run / 2 walk + addedSpeed) * 0.066 * 16.67 px a tick, x 0.7 on each axis diagonally, at least 1; temporarySpeedBuff; rider 2 + 4.6 | 4 tiles/s x factors; a diagonal had the straight speed | FIXED (4.95 tiles/s running, 1.98 walking, 6.5 on a horse) |
| setRunning: run button against "always run"; only walking at 0 energy, in events and when Slimed takes the speed away; a rider always runs | Always running | FIXED (GameKey.Run, option "Luôn chạy") |
| Diagonal: the farmer faces the side first pressed... updateMovementAnimation picks left or right before up and down | Kept the old way | FIXED |
| Running into a wall keeps the animation and the steps | Stopped | FIXED |
| :568 checkForFootstep: frames 0 and 4 of the running cycles, not walking, not farther than 384 px off the screen | A timer of our own | FIXED (the frame triggers it; others' steps too) |
| Paths and grass do not change the speed in 1.5 (only temporarySpeedBuff -1 in crops and tall grass) | Same | MATCH |
| Standing frames 0, 6, 12 (100 ms), with secondaryArm while carrying | CarryRun's first frame | FIXED |

**Tools and weapons (FarmerSprite.cs:817-1311, Game1.cs:16103 drawTool, MeleeWeapon.drawDuringUse)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| :947 animations 160 down 66-70 (150, 40, 40, 170 + 30 power, 75), 168 / 184 48-52 (100, 40, 40, 220 + 30, 75), 176 up 36, 37, 38, 63, 62 | Clips of the same times, a pause of its own for the power | MATCH (now from the table) |
| Stamina <= 0: every frame of a tool's swing twice as long | Same | MATCH; FIXED for other players (`Slowed` in the presence) |
| :955 watering 54, 54, 55, 25 / 58, 58, 59, 45 / 62, 62, 63, 46 (0, 75, 100, 500), the last one with the secondary arm | Same without the arm's change | FIXED |
| :4750 toolPowerIncrease: frames 72-77 raised with the power, jitter 0.25 / 0.5 / 1 / 2 / 3, stops as the tool lands | First frame held, no jitter | FIXED -> VISUAL-CHECK |
| drawTool: place, turn and sprite per facing and frame (hoe, axe, pickaxe, can, rod), shaken with the farmer; hidden behind the Front layer; colour of the rod's kind | Same poses; no shake, no Front rule | FIXED |
| A tool that is not in use is not drawn | An "equipped" pose for weapons | FIXED (removed) |
| :1055-1100 sword swipe 232 / 240 / 248 / 256: 24-29, 30-35, 36-41 with 55, 45, 25, 25, 25 ms and the last for 2 swing intervals, secondary arm; showSwordSwipe's nudge at 1 and 5, slash fading 0.07 a tick on frame 5 | Same times; slash did not fade | FIXED |
| Swing interval (400 - speed * 40 - addedSpeed * 40) * (1 - ring) / 8 (club 5, dagger 4) | addedSpeed not counted | FIXED |
| Dagger 272-278: 25, 27 / 34, 33 / 40, 38; a primary arm sideways; drawDuringUse for daggers | Frames of the sword's clip | FIXED |
| Specials: block (28, 34, 40 held 500 ms), club smash (160-184), dagger flurry 4 stabs | Same | MATCH |
| Scythe: the sword's swing, no special | Same | MATCH |
| Slingshot 42-44, back arm 0-20 px, FarmerRenderer pieces of the base sheet, sideways under the arms | Same; piece order | FIXED (order) |
| Milk pail 54/55, 58/59, 62/63 and shears 78-83, 4 frames of 400 ms; the effect at frame 1 (400 ms) and the end | A pause without the animation | FIXED (UseAnimalTool) |
| Pan 303: 123, 124, 123, 125 ... 15 frames of 150 (last 500), flipped | Same list | MATCH |
| Harvest 279-282 with showItemIntake: pictures at five places over 700 ms, the last shrinking | The item over the head | FIXED (FarmerItemIntake; "pickUpItem", "coin" after 300 ms) -> VISUAL-CHECK |
| Sowing: no animation of its own (a crop planted at once) | A throw | FIXED |
| tooHeavy: jitter 1 on a stump or boulder with too weak a tool | None | FIXED |
| Farmer on fire, frozen: no move, the ice block | Same | MATCH |

**Fishing (FishingRod.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Charging: 66 / 48 / 76 with armOffset 2 * sin; cast 295-298; the bobber flies as the swing ends: 28 / 89 / 39 | First cast frame | FIXED |
| Waiting 70 / 89 / 44 with armOffset; nibble the same; "HIT" the same | Last cast frame | FIXED |
| Fighting: 66 / 48 / 36; with the bar pushed 75 / 72 / 76, jitter 1, armOffset at random | FishingReel clips | FIXED |
| Pulling out 74 / 72 / 76; the catch: facing down, 57 while it flies, 84 held up | Same frames, no turn | FIXED |
| The rod's tip follows armOffset | No | FIXED |

**Eating, holding up, illness (Farmer.cs, FarmerSprite.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| :1028 eating 216: 0, 84 (250), 85 (400), 86 (1), 86 (400), 87 / 88 five times (250), 0 (250); :2301 showEatingItem: the item over the head, crumbs in its colours at each bite | Same pictures; times off by up to 200 ms | FIXED (FarmerFrames) |
| :1249 drinking 294: 90-93, "gulp" at the start of each 93 | Sound late | FIXED |
| Stardrop: frame 84 for 1000 ms, the icon turning, doneEating: 57, the glow, the words and favourite thing | A shorter show of ours | FIXED (FarmerEatingSequence.Stardrop) -> VISUAL-CHECK |
| Object.performUseAction asks for anything whose edibility is not -300; doneEating: edibility < 0 takes energy (ceil(e * 2.5) + quality * e), never health, no buffs; -20 of a red mushroom | Refused by client and server | FIXED (FoodData, GameObjectData.CanBeEaten, NetworkCharacterStats) |
| Edibility of -1..-299 for each item | Twelve values below 0 or 0 (FoodData.Unhealthy: sap -1, red mushroom -20, void egg -15, pufferfish -40 ...), from memory | MISSING-DATA (Data/ObjectInformation of 1.5) |
| :1042 sick 224: 104, 105 four times of 350 ms, emote 12, when edibility < 0 (doneEating) | None | FIXED (BeSick) |
| "Full" (Buff 6 / 7) refuses food | None | MATCH (nothing in 1.5 gives those buffs: dead code) |
| :2368 showHoldingItem: 2500 ms at (0, -124), craftable 32 px, hat, 0.1 px up a tick, sparkle row 10; :2454 holdUpItemThenMessage 57 0 + 2500 + 500, message after 750 + ... | Short pose, message at once | FIXED (PresentReward) |
| :1239 falling asleep on one's feet 293: 16, 0, 16, 4, 5, 5, 5 (1000, 500, 1000, 200, 2000 x3), sleep emote as 4 begins | Emote early | FIXED |
| 291, 292 tired sways | Emote at 24:00 and 25:00 only | MATCH (nothing in 1.5 starts these two animations) |
| Fainting at 0 health: frame 5, red glow, "death" | Same frame | MATCH |
| getHit: a push of 7 px a tick away from the monster, "ow", number, flicker, no frame of its own | Same | MATCH |
| Sleeping in bed: closed eyes (isInBed, timeWentToBed) | Open eyes | FIXED |
| Kissing and hugging a spouse (101, 107), sitting (107, 113, 117), mounting pose | Mounting only | LEFT (no marriage, no chairs to sit on) |
| Horse: showRiding 113 / 106 / 107 with bounce -4..4, xOffset; HorseFlute 98-100 flipped | Same frames with offsets of its own | FIXED (feature offsets; one drawing path) |
| Crab pots: placing and lifting (animateOnce 278 + facing) | None | LEFT (no crab pots in this game) |

**Emotes (Farmer.cs EMOTES, :1172 CanEmote, :1182 performPlayerEmote, :5828 EndEmoteAnimation, EmoteMenu.cs, EmoteSelector.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| 22 emotes with bubble rows 32, 28, 20, 16, 56, 24, 52, 8, 36, 40, 60, 12, 56, 36, 12, 56, 16, 56, 12, 40, 56, none; 10 of them with animations (frames, ms, arms) | None | FIXED (FarmerEmotes.cs, the same table) |
| Sounds at the frames (jingle1, cancel, croak, dustMeep x4, batScreech, give_gift, hitEnemy x3, clam_tone, fishingRodBend x2, coin), jitter 1 during a frame, jumpWithoutSound(4) | None | FIXED -> VISUAL-CHECK |
| playHarpEmoteSound: five tunes of miniharp_note by pitch, delays 150 + rand(35-50) * i, only for the player | None | FIXED; LEFT for the tune of players whose id divides by 111 (our ids are not numbers) |
| CanEmote: not in an event (festival walks count as free), not using a tool, eating, aiming, riding, bathing; 200 ms still; ended by walking, tools, food, picking up | None | FIXED |
| EmoteMenu: 256 px box centred (32, -64) from Position, kept on screen, ring opens to 96 px in 200 ms with the alpha, scale 5 to 4 at 10 a second, name on a scroll, hint icons after 250 ms, left click does it, right click changes it, key or menu key closes; time goes on | None | FIXED -> VISUAL-CHECK |
| EmoteMenu with the right stick of a gamepad | None | LEFT (menus of this game have no stick control yet; the mouse and the key do) |
| EmoteSelector: 880 x 744, three columns of 80x68 with names, other picture (x + 80) half the time, the current one at 40%, ring of 8 dots at the left, "shwip", "shiny4", "drumkit6", then the menu again | None | FIXED -> VISUAL-CHECK |
| GetEmoteFavorites: question, heart, yes, happy, pause, sad, no, angry; saved | None | FIXED (server: PlayerProgress.EmoteFavorites, /api/game/emotes/favorite) |
| Hidden emotes (blush, taunt, music, jar) appear once done with "/emote name" in the chat | None | LEFT (no chat box here): all 22 are in the list, or those four could never be used |
| Options "Emote Menu" key, Y | None | FIXED (GameKey.Emote, "Trình đơn biểu cảm") |
| Names of the emotes (Strings/UI Emote_*) | Vietnamese names of ours | MATCH (translated by meaning) |
| doEmoteEvent to the other players | None | FIXED (presence action "Emote" with the emote's name; the server takes only the 22 names, and forwards one every 500 ms at most: a limit of ours) |

**Other players (net fields and events of Farmer.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Position | The body's middle was put where the feet are: 0.75 tile too low | FIXED (RemotePlayerPuppet.UpdateTarget) -> VISUAL-CHECK |
| hat, boots (shoe colour), rod's upgradeLevel | Not sent; the copy showed the local farmer's | FIXED (presence Hat, Boots, RodLevel) |
| running, Stamina (slow swings, heavy eyes) | Always running at full strength | FIXED (Walking, Slowed) |
| facing while moving | From the way they moved | FIXED (the facing sent) |
| beginUsingTool with the tool held raised, toolPower jitter | Nothing until the swing | FIXED (Pose) |
| Rod: charging, bobber (NetPosition), line, fight, pull, the fish held up | First swing only, then a held pose for ever | FIXED (Pose, PoseX / PoseY, RemoteFishingLine.cs) -> VISUAL-CHECK |
| Slingshot aimPos, back arm | Nothing | FIXED (Pose, SlingshotPullView) |
| Swing speed of the weapon held | The standard speed | FIXED (SwingFrames of that weapon) |
| eat, drink, sick (with emote 12), passOut (with emote 24) events | Eating and drinking | FIXED |
| Horse and its hat, the flute | Same | MATCH |
| Steps of the others within 384 px of the screen | Everywhere on the map | FIXED |
| Buffs, farm data and the session keeper stay with the player's own farmer | The copy kept them (the session keeper took the place of the player's own) | FIXED |
| kissFarmerEvent, sitting, swimming, bathing clothes | None | LEFT (these do not exist here) |

**Cutscenes and special frames**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| CommunityCenter.cs:782, :814 final cutscene: frame 94, jump, jitter 1 then 2 | Jump and jitter only | FIXED (CommunityCenterRooms) -> VISUAL-CHECK |
| GrandpaStory.cs scene 5: the farmer at the Joja desk (3612, 572), eyes 1 / 4, jitter 1 at 3000 and 4000 ms for 500 ms, emote 28 at 4500, frame 33 at 8000, 10000 ms in all, desk piece (895, 735, 29, 36) in front | An empty desk | FIXED (IntroOfficeFarmer.cs; both frames composed from the sheets and looked at) -> VISUAL-CHECK |
| Rest of the opening: animated screens, parallax desk, no "breathout" | Simpler pan, that sound added | module 27 |
| Game1.cs:9759 "Eat X?": facing down, animation 304 (frame 84) while asked | Stood as before | FIXED (ConsumeFood) |
| Crop.cs:298 / :384 harvest by hand: 279 + facing, "harvest", "coin" after 260 ms, "dwoop" when doubled | Same (ShowHarvest) | MATCH |
| MineShaft.cs:2120 enterMineShaft / afterFall: jump, "fallDown" after 1200 ms, "clubSmash" after 2200, facing down with frame 5 until the message is read | Sound and message at once, no pose | FIXED (SkullCavernShaft) -> VISUAL-CHECK |
| WateringCan.cs:85 refilling: jitter 0.5 to the end of the animation | None | FIXED |
| Object.cs:2912 warp totem: frame 57 for 2000 ms, jitter 1 | No jitter | FIXED |
| Flower Dance, Winter Star, the wizard's and secret-note scenes: frames by number | Clips or none | FIXED (LoopFrames) |
| Event commands showFrame, animate, startJittering; HaleyCowPictures.cs farmer frames 0, 6, 89, 94 | Our events have commands of their own | module 27 |
| 2GameLocation.cs:1935 MagicSeal (jitter 2), :8385 evil shrines (frame 94, jitter 1) | None | LEFT (neither the seal nor the shrines exist here) |

**Menus and previews**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| CharacterCustomization.cs:2470 the farmer in the portrait box, turned by the arrows, all layers and colours | Same place; the layers of FarmerPortrait | FIXED (layer order, eyes, dye, hair and accessory offsets) -> VISUAL-CHECK |
| InventoryPage.cs:680 frame 0, hat, night shade from 1900 | Same | MATCH |
| SkillsPage.cs:400 frames 0, 1, 0, 2 of 150 ms while hovered | Same | MATCH |
| LoadGameMenu.cs:800 the saved farmer with hat and shoes | Without both | FIXED (from the farm's snapshot) |
| drawMiniPortrat on the tab and the map | Same | MATCH |


### 24. HUD: clock, money, energy/health, toolbar, buffs, messages

**Clock and money (DayTimeMoneyBox.cs, MoneyDial.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| DayTimeMoneyBox.cs:372 position (uiViewport.Width - 300, 8), box Cursors (333, 431, 71, 43) x4 | The authored prefab at the same place and rects; the canvas scale is now HudCanvas.Scale for every HUD part | MATCH |
| :208 season icon (406, 441 + 8 season, 12, 8) at (212, 68); :209 weather icon (317 + 12 i, 421, 12, 8) at (116, 68) | Sprites cut from the same rects (pixel-compared) | MATCH |
| weatherIcon 1 festival, 2 sun, 3 / 6 wind spring / fall, 4 rain, 5 storm, 7 snow; 0 wedding | Same, no wedding | MATCH; LEFT for 0 (no weddings in this game yet) |
| :367 hand (324, 477, 7, 19) at (88, 88), PI + min(PI, (time + interval - 600) / 2000 * PI), origin (3, 17) | clockHand | MATCH |
| :199 date "Mon. 1" (shortDayDisplayNameFromDayOfSeason, day 1 = Monday), centred at sourceRect.X * 0.55, y * 0.1 | "T2. 1", same text; its place a few pixels off | FIXED (prefab Date moved) -> VISUAL-CHECK |
| :340 time "6:10 am", 12 h, ten-minute steps, same centring | Place a little off, English am/pm | FIXED (SA / CH; prefab Time moved) -> VISUAL-CHECK |
| :348 red from 2400; half strength every other second while time stands still; timeShakeTimer +-2 px | DayTimeHud.Refresh | MATCH |
| Dialogue font line height used to centre the clock text | 51 px taken (from memory) | MISSING-DATA (SpriteFont1 LineSpacing of 1.5) |
| :112 counter (340, 472, 65, 17) at (28, 172); dial at (68, 196), digits 24 px apart, (286, 502 - 8 d, 5, 8) maroon | uGUI digits without the effects | FIXED (MoneyDial.cs, drawn by the HUD and by every menu that redraws it) |
| MoneyDial.cs:41 speed (target - value) / 100, sound every max(6, 100 / (speed + 1)) ticks and only upwards, 40% gold sparkle (rows 10-11) or falling coin pixel (356, 449), shine of 60 ms a digit at 4.3x, shake over 2000 | The roll was right; sound both ways, none of the effects | FIXED |
| moneyShakeTimer = 1000 when too poor (ShopMenu, PurchaseAnimalsMenu, GeodeMenu, JojaCD), 600 at the bundles | No shake | FIXED (MoneyDial.Shake in those five menus; in PurchaseAnimalsMenu it is only for the pig, on the farm: module 26) |
| Shared or separate wallets | One wallet per farmer, kept by the server | LEFT (no shared-money option; the server has no farm-wide purse) |
| :378 journal button at (212, 240), hit area 44x46, (383, 493, 11, 14) x4, shown while visibleQuestCount > 0; click only while the farmer can move | (220, 240), other art size | FIXED |
| :351 "!" (395, 497, 3, 8) for 1000 ms every 3000 ms when hasNewQuestActivity, scale 1 / (max(300, abs(t % 1000 - 500)) / 500), +-1 px while > 1 | Pulsed all the time | FIXED |
| :357 ping arrow (128 / 144, 208, 16, 16) at (-16, bottom + 8), 200 ms a frame, 6000 ms, on load, on completion and each morning while a reward waits; off when the journal opens | Shown for every new quest | FIXED |
| Farmer.addQuest "Farmer.cs.2011" message type 2 | Missing | FIXED ("Nhật ký có nhiệm vụ mới") |
| :44 zoom buttons (177 / 184, 345, 7, 8) at (92 / 124, 244), option, 0.75 to 2 in steps of 5%, half strength at the ends, "drumkit6", tooltips | Missing | FIXED (option "Hiện nút thu phóng"; CameraFollow.ZoomLevel) |
| :84 tooltips "Journal (F)", zoom in, zoom out in the dialogue font | Missing or other font | FIXED ("Nhật ký (J)", "Phóng to", "Thu nhỏ") |
| isOutdoorMapSmallerThanViewport moves the clock, bars and messages inside the map | Our camera never shows more than the map | MATCH (not reachable) |

**Energy and health (Game1.cs:15464 drawHUD)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| :15470 bar at (right - 56, bottom - 240 - (max - 270) * 0.625), (256, 408, 12, 16) top, (256, 424, 12, 16) stretched, (256, 448, 12, 16) foot | Same rects and growth, but in raw screen pixels, so another size than the clock and toolbar | FIXED (HUD pixels) |
| Fill 24 px wide from +12, +48; getRedToGreenLerpColor; 4 px darker lid (R, G - 50) | DrawFill | MATCH |
| staminaShakeTimer 1000 ms when a tool is raised at <= 20 energy; +-3 px; four sweat drops (366, 412, 5, 6) | Any loss of energy shook it; no drops | FIXED (ToolRaised; not for swords) |
| "x/y" with a border, white, left of the bar from the mouse at or right of its corner, 64 px further when health shows; red for health | Bold system font | FIXED (dialogue font) |
| exhausted icon (191, 406, 12, 11) 44 px above, hover "Exhausted" | Same, other font | FIXED (font; "Kiệt sức") |
| Health bar in MineShaft, Woods, SlimeHutch, Volcano or below maximum; 56 px left; (268, 408 / 424 / 448); 168 + max - 100 high; pink pulse below 20; hitShakeTimer 100 ms a point; every second under 20 a shake (250 ms, 500 at 10) with drops | Same bar; shown by map-name parts such as "Cave"; no drops | FIXED |

**Toolbar (Toolbar.cs, Game1 pressSwitchToolButton, Farmer.shiftToolbar)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Toolbar.cs:38, :157 slots at Width / 2 - 384 + 64 i, y - 88; box (0, 256, 60, 60) at -16, -16, 800x96; tiles 10 and 56 | uGUI bar with its own art and place | FIXED (ToolbarUI in HUD pixels) |
| :129 moves to the top (y 112) once the farmer is over a tile below the middle; pinned: 0.33 strength within 192 px of the bottom | Same rule, other heights (6% / 94% of the window); no pinning | FIXED (option "Ghim thanh công cụ") |
| :165 key labels tinyFont DimGray at (4, -8), not with a gamepad | Labels in another place | FIXED for place and colour; MISSING-DATA (Fonts/tinyFont is not in the content: small font at 0.5) |
| :172 drawInMenu at 0.9 selected, else scale * 0.8; hover swell +0.05 to 1.1, -0.025 a tick; shifted() ripple 0.03 a slot | Fixed-size icon | FIXED (ItemMenuDrawing.cs) |
| Object.drawInMenu: shadow, tiny digits (3x), quality star and iridium breath; big craftable, ring, boots, hat, furniture scales; WateringCan gauge (297, 420, 14, 5) and fill; MeleeWeapon cooldown block red 0.66 and swell; Slingshot ammo count | One uGUI icon for every kind of item | FIXED |
| :45 click: selects, "pickUpItem" for an object, else "stoneStep"; nothing while UsingTool | "toolSwap" for every change | FIXED |
| Number keys 1-0, -, = select without a sound | "toolSwap" | FIXED |
| Game1.pressSwitchToolButton: wheel and triggers skip empty slots, "toolSwap", inverted by invertScrollDirection; nothing while the farmer cannot move | Stopped on empty slots | FIXED (option "Đảo chiều cuộn thanh công cụ") |
| Farmer.shiftToolbar: Tab the next row, Ctrl + Tab the one before, "shwip", nothing with an empty bag | Tab opened the bag | FIXED (POST inventory/shift-toolbar turns the caller's own rows; I still opens the bag) |
| Hidden with a menu, in events, during the fishing game; drawToolTip of the hovered item | The bar stayed on in cutscenes and at the fishing bar | FIXED |
| Locked slots | The bag's rows only (12 slots are never locked) | MATCH |

**Buffs (BuffsDisplay.cs, Buff.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| BuffsDisplay.cs:59 288 px wide, right to left from the clock's left, 64 px icons, one icon per attribute (TileSheets/BuffsIcons 16x16 x4) | The food's own picture, one per food | FIXED |
| Food and drink slots: a new food or drink replaces the old one of its kind when it has any attribute (fullnessLeft is never set) | Same slots | MATCH |
| Buff.cs:65 which 12 Burnt, 13 Slimed, 14 Jinxed, 17 Tipsy, 18 Spooked, 19 Frozen, 20 Warrior, 21 Yoba, 22 Adrenaline, 23 Oil of Garlic, 26 Darkness, 27 Weakness, 28 Squid Ink Ravioli: values, times, glow colours | Debuffs and ring buffs in separate lists; no glow, no Tipsy, garlic or Ravioli | FIXED (one list, NetworkCharacterStats.Buffs.cs) |
| Sturdy Ring halves debuffs only; Ravioli and immunity stop them | No Ravioli | FIXED |
| Buff.cs:215 time left "m:ss"; blink once less than min(10 s, total / 10) is left; hover text: attribute lines, source, time | Same time and blink; the text of the whole food at once | FIXED (one attribute per icon) |
| Farmer.doneEating: minutes / 10 * 7000 ms, half again as long for quality; Life Elixir, Muscle Remedy, Oil of Garlic, coffee and tea as drinks | No quality factor, no garlic | FIXED |
| Effects and attributes gone at night (clearAllBuffs) | Same | MATCH |
| Data/ObjectInformation buff fields and minutes; the drink list | FoodData.cs, from memory of 1.5 | MISSING-DATA (ObjectInformation fields 6-8 of 1.5) |
| Monster Musk 24, Nauseous 25, ginger; oil of garlic on the volcano's spawns | None | LEFT (no Monster Musk, no island, no volcano) |
| Negative edibility (red mushroom, sap...) can be eaten: sickness animation | Refused | FIXED in module 23 |

**Messages (HUDMessage.cs, Game1.addHUDMessage)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| HUDMessage.cs:120 frame (293, 360, 26, 24), gold (163, 399) over 500g, strip (319, 360), end (323, 360) at (16, bottom - 112 (i + 1) - 64), 48 px higher under 1400 wide | Same art, other scale and place | FIXED (HUD pixels) |
| Types 1-6: (294, 392), (403, 496), (268, 470), (0, 411), (16, 411), Cursors2 (96, 32); 5250 ms; swell (t - 3000) / 900 | Only the red X | FIXED (all rects looked at) |
| Type 6 "screenshot saved" | The icon is ready | LEFT (no screenshot feature) |
| Items: merged by name, the count adds up and the 3500 ms start over; tiny digits; fade 0.02 a tick | Merged by item id | FIXED |
| Typed messages of the same text and type start over; noIcon boxes move to the end; no limit | At most five; boxes stayed in place | FIXED |
| showGlobalMessage: hover box, dialogue font, wrapped at 384 | One long line; the same text was not shown twice | FIXED |
| showRedMessage: "cancel", silent when the bag is full | No sound of its own; some callers played it | FIXED |
| "+n energy" / "+n health" (types 4, 5) after eating | Missing | FIXED |
| Achievement: "Thành tựu: " + name | English names from Achievements.json | FIXED (translated) |
| Messages stay in events and with F4; under the fade and menus | Over everything | FIXED (GUI depths in HudCanvas.cs) |

**Around the HUD (Game1.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| :15466 nothing during eventUp / farmEvent; F4 displayHUD with its message | Shown in cutscenes; no F4 | FIXED |
| _draw order: HUD, messages, fade, overlay sprites, menus, cursor | The fade (a canvas) could not cover the IMGUI parts | FIXED (HudFade) |
| :15530 Tracker arrows (412, 495, 5, 4) | Screen pixels, over menus | FIXED (HUD pixels, under menus) |
| Tracker arrow to the ore panning spot | None | LEFT (no panning spots in the client) |
| :15679 with an Object in hand the arrow cursor carries it 16 px right and below: drawInMenu, breathing (16 sin / 75) where it can go, else 0.5; hand cursors give way to it, villagers and far crops do not; rings, boots, hats and riders none | Bare icon; the hand hid it; only seeds were ever "valid" | FIXED (StardewCursorManager) |
| Object.cs:4217 drawPlacementBounds: Cursors (194 or 210, 388, 16, 16), the object at 0.5 over it except seeds and fertilizer, nothing where a machine takes the item | Missing | FIXED (PlacedObjectsView.Placement.cs, by the rules the click follows) -> VISUAL-CHECK |
| Furniture and wallpaper placement tiles | Neither can be placed by the farmer | LEFT (no furniture placement yet) |
| Tool.Source.txt:248 charge tiles (194, 388) under the tiles of toolPower | Missing | FIXED (ToolTileMarkers.cs) -> VISUAL-CHECK |
| Farmer.cs:4206 Left Shift, standing still: red frame tile 29 (448, 128, 64, 64) on the tool's tile; not rods, weapons, slingshots | Missing | FIXED -> VISUAL-CHECK |
| alwaysShowToolHitLocation, hideToolHitLocationWhenInMotion options | Their defaults (off, on) | MATCH |
| The mouse over toolbar, journal and zoom buttons does not reach the world | Clicks went through | FIXED (BlocksWorldInput) |
| Other farmers: no part of the HUD is drawn for them | Same | MATCH |
| Tooltip box geometry (drawHoverText) of a hovered item | HoverPlace as the original; the inside belongs to module 25 | LEFT (module 25) |
| "backpack full" letter (pierreBackpack) | None | LEFT (module 29, mail) |
| Morris's desk plays "cancel" when too poor | An extra sound of ours | FIXED in module 20 |

To check in Unity: every part at 1280x720, 1920x1080 and a wide window (sizes, the clock text's place, bars beside each other);
the counter rolling up and down, and shaking in a shop; the toolbar jumping to the top; Tab; buff icons, their hover text and glow;
all message kinds stacked; nothing showing in a cutscene; the fade covering the HUD; the green / red tile and the ghost of a chest,
a sapling, seeds and a machine; the charge tiles; the Shift frame; the three new options at the end of the options page.

Tests: HudParityTests.cs (2): shift-toolbar turns the bag's rows, keeps every item, needs a login; cooked food is eaten by its true
edibility and poison is refused. Endpoint: shift-toolbar only reorders the caller's own bag, so the place and time of the call gain nothing.
Checks: client check succeeded; full backend suite 444/444 (442 before, 2 new). No Unity Editor was connected: nothing was seen on screen.

### 25. Menus: inventory, tooltips, social, map, options, collections

All menus of this section are drawn in HUD pixels (HudCanvas, now times the "UI scale" option), so every size below is the original's own number. The texts of Strings/*.xnb are not in the content: the Vietnamese ones are written from the meaning (MISSING-DATA for the exact words, not repeated in each row).

**Shared drawing and tooltips (IClickableMenu.cs, Item / Object / Tool / Ring / Boots / MeleeWeapon)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| drawTextureBox: corners, stretched edges, shadow (-8, +8) at 40% | StardewUiAtlas.DrawTextureBox | MATCH |
| Game1.drawDialogueBox frame (MenuTiles 0-15 at 64 px, middle tile 9 at +28), visible top 64 px under the menu's y | DrawGameMenuFrame | MATCH |
| drawHorizontalPartition (MenuTiles 4, 6, 7; small: 24, 25, 26) | Only the inventory page had one, as scene images | FIXED (DrawHorizontalPartition) |
| initializeUpperRightCloseButton: (x + width - 36, y - 8, 48, 48), (337, 494, 12, 12), hover +0.5 at 0.04 a tick | Other places in each menu, no growth | FIXED (MenuComponent.CloseButton) |
| ClickableTextureComponent.tryHover 0.04 a tick, draw about the whole-pixel centre, drawShadow | Fixed-size buttons | FIXED (MenuComponent) |
| Fade behind: black at 40% (Game1.fadeToBlackRect * 0.4) | A panel of another strength | FIXED (DrawFade) |
| showMenuBackground: drawBackground's season sky, dark (639, 858, 1, 144) or rain (640, 858, 1, 184), hills (0, 737 / 886 / 1035, 639, 148) x4 at -120 and 2436 | Missing | FIXED (GameMenuPagesUI.DrawBehind, option) |
| drawHoverText: box (0, 256, 60, 60), width max(text, title) + 32, height max(60, lines + 32 + ...), at the mouse + 32, pushed in at the right (y + 16) and at the bottom (x + 16) | Boxes of other sizes, clamped by another rule | FIXED (GameText.HoverPlace, ItemTooltip) |
| Title in the dialogue font on its own box, rule under it, category line in getCategoryColor | Title and text only | FIXED |
| Item.getDescriptionWidth 272 or the name's width, Object.getDescription wrapped to it; artifacts and minerals not yet donated say so (Object.cs.13078) | Free width; descriptions of a few items only | FIXED (Data/ItemDescriptions.json in Vietnamese, ItemDescriptions.cs) |
| Healing lines: energy (0 / 192, 428, 10, 10), health (0, 438 / 192, 438), poison face for a negative value, Stardrop's max energy | One line in another font | FIXED |
| Buff lines with icons (10 + 10 i, 428, 10, 10), "+1 Farming" etc., duration not shown in 1.5 | Text only | FIXED |
| MeleeWeapon.drawTooltip: damage, speed, defense, crit chance, crit power, knockback with their icons and green or red; Boots defense and immunity; Ring | Text list | FIXED |
| Weapon forge level, enchantments, gems in the tooltip | Missing | LEFT (no Volcano forge in this game) |
| FishingRod and Slingshot attachments: slots of 64 px with tile 10 / 36 / 37 and the bait, tackle or ammo in them | Missing | FIXED |
| Money line at the bottom with (193 + ..., 373) coin, star token, Qi coin; trade item line | Coin only | FIXED (ItemTooltip.Currency) |
| Slingshot.getHoverBoxText: what is loaded, or what the held item would load | Missing | FIXED (BagCursor.HoverText) |
| Stack count in the tooltip ("x5") | Does not exist in 1.5 | MATCH (nothing drawn) |
| tinyFont, LineSpacing of SpriteFont1 (44) and SmallFont (30) | Small font at 0.5; 44 and 30 from the images | MISSING-DATA |

**Game menu (GameMenu.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| width 800 + 80, height 600 + 80, centred by whole pixels | 864x664, scaled by itself | FIXED (GameMenuPagesUI.cs, one partial file for each page) |
| Pages: social 36 px wider, collections and exit 80 narrower | 900 and 784 | FIXED |
| Eight tabs (16 i, 368, 16, 16) x4 at x + 64 + 64 i, y + 16, the open one 8 px lower, over the frame; the farmer's head at 3x on the second | Scene images, head cut from the portrait | FIXED |
| Tab tooltips in the small font | Missing | FIXED |
| changeTab: "smallSelect"; nothing while the page is not readyToClose | Same for crafting only | FIXED (every page) |
| Open "bigSelect", close "bigDeSelect" | Same | MATCH |
| Every opening is a new GameMenu on the inventory tab; page offsets start at 0 | Offsets stayed | FIXED |
| lastOpenedNonMapTab: a click on the map goes back to it | Same | MATCH |
| menuButton (Esc, E), mapButton (M) opens the map tab, M closes it; journalButton F | Only I | FIXED: Esc, I and Start open; Esc, E, I and B close; M opens and closes the map. E still interacts in the world and J is the journal: the keys of this game since module 1 -> LEFT |
| Triggers go one tab on or back | Missing | FIXED |
| Snappy gamepad cursor in every menu | Missing | LEFT (no menu of the game has a gamepad cursor; a system of its own, for all menus at once) |
| Time stands still in a menu (single player) or not (multiplayer) | It runs: the clock is the server's | LEFT (always the multiplayer rule) |

**Inventory page (InventoryPage.cs, InventoryMenu.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Slots 64 px, 12 a row, the first row 12 px apart from the second, 4 px between the rest; tile 10, locked tile 57 | Same steps from another corner | FIXED |
| Key labels 1-0, -, = above the first row, the tool in hand red | Bitmap font | FIXED (tinyFont MISSING-DATA) |
| Icons swell on hover to 1.1, 0.025 a tick | Missing | FIXED |
| leftClick: takes the stack, puts it down, adds to the same item, swaps; rightClick: one, with Shift half rounded up; the held stack hangs at the mouse + 16 | "Held" was only a mark on a slot of the client; no halves | FIXED (POST game/held: the server holds the item, HeldItemActions.cs) |
| Shift + click: to the first or the other rows; worn things to their slot | Missing | FIXED |
| Left click with bait, tackle or ammo on a rod or slingshot; right click with an empty hand takes it off | Attach by the slot only | FIXED |
| A taken-off tackle keeps its wear | Came back unused, so one tackle lasted for ever | FIXED (FishingRodState.TakenOffWear) |
| Equipment: hat, two rings, boots at (256, 320), (48, 320 / 384 / 448) with tiles 42, 41, 41, 40; shirt 69, pants 68; sounds "crit" for a ring, "grassyStep" for a hat, "sandyStep" twice 150 ms apart for boots, "dwop" taking off | One place off, other sounds | FIXED |
| Shirts and pants are items | They are the farmer's look | LEFT (no clothing items in the game; the tiles are drawn empty) |
| Trash can (564 + 18 level, 102, 18, 26), lid turns PI / 48 a tick to PI / 2, "trashcanlid", falls back twice as fast and shuts with "thudStep", refund by Utility.getTrashReclaimPrice with "Reclamation" tooltip and "coin"; Delete key | Lid and refund by other rules, no tooltip | FIXED |
| canBeTrashed: tools and quest things stay | Tools could be thrown away | FIXED (server) |
| Click outside the menu drops the held item, "throwDownITem" | Missing | FIXED (it lies on the ground, picked up again as any other) |
| Organize (162, 440, 16, 16) at (x + width, y + height / 3 - 64 + 8), "Ship", ItemGrabMenu.organizeItemsInList with Item.CompareTo | Another order | FIXED (server and test) |
| Community Center note (331, 374, 15, 14), beats when the hovered item is wanted by a bundle, until the center is whole | Shown, no beat | FIXED |
| The farmer over daybg / nightbg (from 19:00 with a blue shade), hat on | No hat, 1 px too high | FIXED (FarmerPortrait.cs, compared with a composite) |
| Level and title when the farmer is hovered | Missing | FIXED |
| Name, farm, funds, earnings centred at the original places in the dialogue font | Bitmap font, boxes | FIXED |
| Pet and horse with icon and name | The pet's name was read from an empty field and never shown | FIXED |
| Closing with a held item: back into the bag, on the ground when full; a lost connection keeps it | It never left the bag | FIXED (the server puts it back on the next load too) |
| Stardrop eaten from the menu | Missing | FIXED |

**Skills page (SkillsPage.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Farmer panel at (64, 72), walks on the spot while the mouse is on it, name and title under it | A still picture | FIXED |
| Skill rows 56 px apart in the order 0, 3, 2, 1, 4, icons, bars (129 / 145, 338) x4, NumberSprite of the level with buffs in green | Right rects, places a few pixels off | FIXED |
| Hover: level text by skill, professions with their picture in a box | Same texts, other boxes | FIXED |
| Special items at the bottom: each in its slot with its name (Rusty Key (145, 320), magnifying glass (208 in Cursors 1.5), dwarvish guide...) | An empty box | FIXED for what the game has: Dwarvish Translation Guide, Rusty Key, magnifying glass, magic ink |
| Game1.textColor (34, 17, 34) | Another brown in places | FIXED (GameText.TextColor) |
| Club card, Special charm, Skull Key, Dark talisman, bear's and spring onion's knowledge, town key | - | LEFT (these things do not exist in this game yet) |
| House and backpack pictures of 1.6 | - | MATCH (not in 1.5) |

**Social page and profile (SocialPage.cs, ProfileMenu.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Five rows of 112 px, 36 px wider page, sorted by friendship then name; people not met are "???" with a black picture | Alphabetical, all known | FIXED |
| Sprite (0, 0, 16, 24) x4, name centred at +252..., hearts (211 / 218, 428, 7, 6), locked ones half black from the ninth for a datable person | Other places | FIXED |
| Gifts this week two boxes (227 / 236, 425), talked today, icons from Cursors2 (166, 174, 14, 12) and (180, 175, 13, 11) | Same data, other places | FIXED |
| "(single)", "(boyfriend)", "(girlfriend)" under the name, bouquet beside it | Bouquet only | FIXED |
| Married, engaged, roommate, divorced labels; child rows | - | LEFT (no weddings yet: module 20's list) |
| Other farmers' rows | - | LEFT (every account has its own farm; friends are in their own window) |
| Scroll bar and arrows, "shiny4" / "shwip" | Other sizes and sounds | FIXED (ListScroll) |
| A click opens ProfileMenu: letterBG page, animated sprite, birthday, hearts, loved gifts by category, ticks for known tastes, arrows to the next person, exit | Missing | FIXED (GameMenuPagesUI.Profile.cs; the server keeps Farmer.giftedItems and sends birthdays) |
| Tastes learnt from dialogue (%revealtaste) and secret notes | - | FIXED in module 26 for dialogue, in module 22 for secret notes |

**Map (MapPage.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Picture 300x180 x4 in the middle of the window, frame 32 px around, no fade, no tabs; farm type overlay 131x61 at (0, 172) | Scaled to fit by itself | FIXED |
| 35 places with their tooltip: names, who lives there, opening hours | 16 places, names only | FIXED (GameMenuPagesUI.Map.cs) |
| "???" for the desert before the bus, the quarry before the bridge, the guild before day 5, the spa and railroad before the earthquake, the Secret Woods before the first visit | Names always | FIXED (the first visit to the woods is kept on the computer: LEFT to move it to the server with the other mail flags) |
| getPlayerMapPosition: the point of the place, or the thresholds of Town, Forest, Mountain | Same thresholds, places missing | FIXED |
| Leah, Haley and Emily, Sam and the saloon: no case in getPlayerMapPosition, so no head on the map there | The head stands on their house | LEFT on purpose (a hole in the original, invisible names) |
| drawMiniPortraits of every online farmer, two in a row 48 px apart | Only our own | FIXED for the farmers on the same map; farmers elsewhere are LEFT (the server sends each player only their own map) |
| Place name on a scroll under the map, raised when the window is low | Other scroll, other place | FIXED |
| Click: back to the last tab; "stoneCrack" on the Lonely Stone | No stone | FIXED |
| Ginger Island, movie theater, Pam's house pictures | - | LEFT (not in the game) |

**Collections (CollectionsPage.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Side tabs at x - 48 (+8 open), y + 128 + 64 i; order shipped, fish, artifacts, minerals, cooking, achievements, letters | 8 px off | FIXED |
| Cells 68 px apart, 10 x 7 = 70 a page, arrows (352 / 365, 495, 12, 11), "shwip" | (48, 48), "smallSelect" | FIXED |
| Found in colour with a shadow, a known dish DimGray at 40%, the rest black at 20%; pictures grow 0.02 a tick | Two shades | FIXED |
| "!" on pieces not donated | Does not exist in 1.5 | FIXED (removed) |
| createDescription: name, text, "Shipped / Caught / Found: n", biggest catch, price at the bottom | Name and count | FIXED (server: piecesFound, fishSizes) |
| Cooking: the dish's tooltip with its recipe | Name and count | FIXED |
| Achievements (192, 128, 64, 64) with the star (256 + 32 i, 128); hidden ones | Same | MATCH (name, blank line, text FIXED) |
| Letters received, (190, 423, 14, 11), opened again by a click | An empty page | FIXED for the calendar's letters; Clint's, Marlon's, recipe and passing-out letters are LEFT (the server forgets them once read) |
| Secret notes tab | - | FIXED in module 22 |
| Seaweed and algae in the fish tab | Not shown | MISSING-DATA (1.6 data exclude them; the 1.5 type field is not in the content) |

**Options (OptionsPage.cs, Options*.cs, Options.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Seven rows of 78 px, controls at (32, 16), labels in the dialogue font, small font on more lines when too long | Rows of 74 px, bitmap font | FIXED (GameMenuPagesUI.Options.cs) |
| Checkbox, slider 192 px in 100 steps, plus / minus (177 / 184, 345, 7, 8), drop-down (433, 451, 3, 3) with the list open while held, button (432, 439, 9, 9), "drumkit6" / "shwip" | Checkbox and another slider | FIXED |
| Always run, with Left Shift for the other gait | Always ran | FIXED (CharacterMotor.Walking) |
| Tool hit location: always, hidden in motion | Only with Shift | FIXED |
| Slingshot mode: hold and release, or pull back | The first | FIXED |
| Portraits, merchant portraits, advanced crafting information, pinned toolbar, zoom buttons, inverted scroll | Present | MATCH |
| Music 75, sound 100, ambient 75, footsteps 90 by default | 100 each, and a master volume that 1.5 does not have | FIXED (the mix is the same loudness at the defaults) |
| Bite chime default, 1 to 4; typing sounds; mute animal sounds (farm animals, cat and dog) | Missing | FIXED |
| Window mode, resolution (1280 and wider, only in full screen), vsync, UI scale 75-150, menu backgrounds, zoom 75-200, snow transparency, screen flash | Full screen and vsync | FIXED |
| Map screenshot at 25-100%, open the folder | Missing | FIXED (MapScreenshot) -> VISUAL-CHECK |
| Lighting quality, hardware cursor, pause when the window is inactive, controller options, stowing mode, rumble, server mode, invite codes, farmhand permissions, ready status | - | LEFT (no low-resolution lightmap; the cursor is always the hardware one; the server's clock does not pause; no rumble or stowing; hosting is the server's) |
| OptionsInputListener: "Set" button (294, 428, 21, 11), dark screen "press a new key", "breathin" / "coin" / "bigDeSelect", a key in use is refused, reset row; the menu can't be closed meanwhile | - | FIXED: new `GameKeys.cs` (PlayerPrefs) for 23 actions: act, tool, menu, journal, map, four directions, run, toolbar row, twelve slots. All files (28) that read E, I, J, M, WASD, Space, Tab, left Shift (running) or the digits ask it now |
| Keys still read directly | - | MATCH: the original keeps them fixed too: Esc, Enter, arrows, Delete, F4, left Shift and Ctrl for half stacks and five at once (BagCursor, NpcShop.Counter, CraftingPageView, ToolTileMarkers), B and Space on the title |
| The chat box and emote key rows | - | LEFT (no chat box and no farmer emotes in this game) |
| Defaults: act X, tool C, menu E, journal F, map M | act E, tool Space, menu I, journal J, map M | LEFT (this project's own keys from before; every one can be changed now) |

**Exit (ExitPage.cs)**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Two boxes 96 px high, label + 64 wide, y + 224 and y + 360, Wheat under the mouse with "Cowboy_gunshot", one click with "bigDeSelect" | Fixed widths, a second click to confirm | FIXED (GameMenuPagesUI.Exit.cs) |

**Chests** (ItemGrabMenu.cs, MenuWithInventory.cs, DiscreteColorPicker.cs, Objects/Chest.cs)

| Original | Ours before | Verdict |
| --- | --- | --- |
| MenuWithInventory:22 880 x 680, centred, 64 lower (menuOffsetHack), never over y 136 | A 940 x 700 picture with a scale of its own | FIXED (PlacedChestUI rewritten in HUD pixels) |
| ItemGrabMenu.draw: fade 50%; bag frame (-20, 264) 880 x 288, bag at (36, 312); chest frame (-24, -72) 880 x 320, places at (32, 0) | Two dialogue boxes with the chest's name on top, fade 60% | FIXED |
| The signs at the left: tab (16 / 21, 368) turned 270 degrees with the backpack (4, 372) and the chest (127, 412), the red one (137, 412) for a treasure | None | FIXED |
| OK (128, 256) at (884, 448), 0.05 a tick to 1.1; trash can at (884, 312), lid 1/48 of a half turn each tick | OK at another place, no trash can | FIXED |
| RepositionSideButtons: organize at y 162, fill stacks, colours or Junimo switch, bundles note above it, 80 px apart (72 from four), growing by 0.25 | Two buttons at other places | FIXED |
| DiscreteColorPicker: light grey box (0, -144) 796 x 68, 21 swatches of 28 px every 36, (295, 503) for none, chosen one framed with (375, 357), the chest beside it; "coin", toggled with "drumkit6" and remembered | No colours | FIXED (chests/color, ChestEntry.Color, kept in the save; only for wooden chests) |
| Chest.draw: grey body 168 and lid 169-173 tinted, plain feet (0, 725, 16, 11) and fittings 177-181 | One closed picture, standing 4 px too low | FIXED (PlacedPlayerChest.Pieces) |
| Chest.checkForAction: "openChest" (fridges "doorCreak"), lid up in 5-tick frames, the menu after 25 ticks; "doorCreakReverse" on closing. Mill, Junimo Hut and Auto-Grabber: at once, no sound | Menu at once, always "openChest" | FIXED |
| receiveLeftClick / RightClick: from the bag "dwop", from the chest "coin"; Shift and right click half; held button repeats after 650 ms every 50 (Game1.mouseClickPolling) | dwop both ways, no half, no repeat | FIXED (RightHold, also on the inventory page) |
| A full bag: the stack stays on the cursor; it goes into the chest, the can, or on the ground outside the menu | Refused | FIXED (chests/quick-move) |
| FillOutStacks: pictures rising 128 px/s for 0.15 s, the joined stacks shaking 0.5 s; "Ship" | Only the sound | FIXED |
| organizeItemsInList, Back on the gamepad for the bag, Delete, canExitOnKey, emergencyShutDown (held item into the bag) | Sorting only | FIXED |
| Stardrop taken from a chest is eaten; lost book read ("fireball") | Went into the bag | FIXED |
| FishingRod.openTreasureMenuEndFunction: the treasure chest rises, opens and shows a menu (source 3), Esc only once it is empty | Straight into the bag, what did not fit was lost | FIXED (chest "FishingTreasure" that only gives; what is left when it closes lies on the ground, so nothing is lost) |
| JunimoNoteMenu, LibraryMuseum, AdventureGuild rewards in the same menu | One click hands everything over; what does not fit waits on the server | LEFT for the Guild (the same items, no loss); the bundles' menu came with module 20, the museum's with module 21 |
| StorageContainer.cs, StorageFurniture (dressers), Mini-Shipping Bin, Junimo Chest, Hopper | No such feature | LEFT (StorageContainer is unused in 1.5 too) |
| Farmer.addItemsByMenuIfNecessary with a full bag | Items lie on the ground or are refused | LEFT (existing rule of each module; nothing lost) |

**Crafting page, kitchen, Workbench and Cookout Kit** (CraftingPage.cs, drawing; the rules are module 17)

| Original | Ours before | Verdict |
| --- | --- | --- |
| Standalone menu: 880 x 680 centred, frame from y + 64, close button at (width - 36, -8), no fade of its own | 864 x 656 with a scale of its own, fade 60% | FIXED (FarmhouseKitchen in HUD pixels) |
| Partition at 328 of the frame, bag at (56, 376), trash can at (884, 248), page arrows at (800, 56) and (800, 280) at 0.8 | Same page as the game menu | MATCH (section above; module 17) |
| Cells every 72 px, ghosted 35% black, short of ingredients DimGray 40%, the count made with NumberSprite at half size | MATCH | MATCH |
| Recipe tooltip: ingredients, "x" counts, red when short, owned and possible counts with the option, times made | MATCH | MATCH |
| Right button kept down repeats (Game1.mouseClickPolling) | One click only | FIXED |

**Small menus: calendar and help board, elevator, quest log, animal, pond, naming, questions and numbers** (`CalendarBillboard.cs`, `Locations/MineElevatorUI.cs`, `Quests/QuestLogMenu.cs`, new `AnimalQueryMenu.cs`, `AnimalHomePicker.cs`, `FishPondMenu.cs`, `NPC/NamingWidgets.cs`, new `MenuDialog.cs`)

| Original | Ours before | Verdict |
|---|---|---|
| Billboard: 1204 x 792 (calendar) / 1352 x 792 (board) in HUD pixels, a birthday's picture bobbing with a shadow, a festival day showing only the festival, past days shaded, the hover text in the dialogue font | its own scale, no shadows, both birthday and festival, small font | FIXED |
| "Accept Quest": Cursors (403,373) box, pink and 6x under the mouse, "Cowboy_gunshot" on hovering, "newArtifact" | no hover sound, other sizes | FIXED |
| Kent's birthday only from year 2 | always | FIXED |
| MineElevatorMenu: width min(220, stops x 44) + 80, height, half-size buttons with a 50% shadow, gold numbers, grey for the current floor; a click outside closes silently | own scale and size; other sounds | FIXED |
| QuestLog: 832 x 576, six rows with the new-quest "!" and the timer clock, page arrows, scroll with title, objectives with a pulsing arrow, reward box, cancel button, long texts scrolled | own scale, no shadows or pulse, long texts cut | FIXED |
| The project's extra "Lịch sự kiện" button in the journal | kept | LEFT: an addition of this project, not in the original |
| AnimalQueryMenu: 384 x 512 frame with name box, age in months, parent, 5 hearts with halves, mood; buttons for home, sell, babies, OK beside it; the animal's sound on opening; the farmer turns to it | a list of answers in a dialogue box ("Đổi tên", "Bán với giá", ...) | FIXED: new `AnimalQueryMenu.cs` |
| The typed name is taken on closing (OK, Esc, right click) when no other animal has it; Esc and E are typed text while the box has the keyboard | a separate name window | FIXED |
| Selling asks in a 320 x 256 box; "newRecipe" + "money" and green puffs (row 5, one for two pixels of width) | a dialogue choice, no puffs | FIXED (`SheetAnimationEffect` can rise now) |
| Moving: the farm, a prompt box at the top left, light green / red buildings at 80%, OK bottom right; OK, Esc and right click go back to the animal's menu | a scroll of another font and scale; going back closed everything | FIXED |
| PondQueryMenu: height 644 + extra text, name box, population, fish at 3/4 size every 52 px bobbing, status text, request under a partition with a swaying arrow, buttons by the 512 px centre, the question in a 400 px box | parchment boxes in its own scale, fish at full size every 64 px, no arrow movement | FIXED |
| A TextBox without a texture is `drawDialogueBox(X - 32, Y - 102, 336, 192)` | a dialogue parchment | FIXED for naming, buying an animal and the animal's menu |
| TextBox: "cowboy_monsterhit" for a letter, "hammer" for *, "slimeHit" for +, "crystal" for <, "coin" for =, "tinyWhip" for backspace; a letter that passes Width - 21 is dropped | silent, 20 letters | FIXED |
| "$" plays "money" | refused | LEFT: the server refuses it in names |
| NamingMenu can't be closed without a name | Esc closes it and it is asked again later | LEFT: a refused name or a lost connection must not lock the farmer in |
| NumberSelectionMenu (Star Tokens at 50g, the wheel's bet): max(text, 600) + 80 wide, arrows, box, price in red when too dear, OK, cancel | a free text entry with an error message afterwards | FIXED: new `MenuDialog.AskNumber` |
| ConfirmationDialog: leaving a festival asks first | no question | FIXED: `MenuDialog.Confirm` |
| ChooseFromListMenu | not there | LEFT: only jukeboxes use it, and this project has none |

**Night menus, geodes, and menus of features that are not here** (`Inventory/UI/NightResultsMenu.cs`, new `NPC/GeodeMenu.cs`, `GameStateEndpoints.Services.cs`)

| Original | Ours before | Verdict |
|---|---|---|
| LevelUpMenu: 960 wide in HUD pixels, 256 + 48 a line + 64 / 128 a recipe high (a profession choice keeps that top and is 512 high), the wooden frame, icons with shadow, title in the dialogue font without shadow | a light box in its own 1120 x 840 canvas | FIXED |
| Professions: the whole half below the partition is the button and turns green (0,128,0); icon at the right of the name; nothing chosen before the mouse or a key does | two cards with a yellow wash, the left one chosen from the start | FIXED |
| OK right of the frame (width + 4, height - 104), kept on the screen; Esc or the menu key is OK, except while a profession must be chosen | inside the box; Esc did nothing | FIXED |
| Little stars: 3% a tick, seven frames of 80 ms around the banner | 24 stars always falling | FIXED |
| "Saved to the account, can't be changed" under the professions | shown always | FIXED: gone; only a failed save shows a line |
| ShippingMenu / SaveGameMenu drawn on a canvas of 1080 px height | layout exact since module 18, but it ignored the interface size and other window shapes | FIXED: HUD pixels, rows a page = (height - 96) / 68 |
| GeodeMenu: 880 x 680 over the bag, geode carried on the cursor to the anvil, 25g, 2.7 s, frames 8-12, "stoneStep", "hammer" + "stoneCrack" ("woodWhack" for a trove), gem rising 1-2 px a tick, "discoverMineral" with a sparkle over 75g else "newArtifact", trash can, description that wiggles, bag not full | a click on a slot chose the geode; other layout, no trash can, always "discoverMineral" | FIXED: new `GeodeMenu.cs`, endpoint takes slot -1 (the cursor) |
| The trove's chest pieces (temporary_sprites_1 388,123), dust and chips | a stone breaking | FIXED |
| What comes out goes into the bag when the animation ends | the server puts it there at once | FIXED: the bag hides it until then |
| An artifact from a geode before the first artifact was found is 5 stones | an artifact | FIXED (server) |
| TailoringMenu, DyeMenu | not there | LEFT: no sewing machine, spool, dye pots or dyeable clothes in this project (module 17) |
| ForgeMenu | not there | LEFT: the Volcano forge and enchantments do not exist (Ginger Island) |
| EmoteMenu / EmoteSelector (the farmer's emotes) | not there | LEFT: farmers have no emotes yet: 22 emotes with their own animations sent to the other players, a feature of its own, not a menu over an existing one |
**Title screen** (TitleMenu.cs, LoadGameMenu.cs, CharacterCustomization.cs; `StartupMenuFlow.cs`, `StartupTitleScene.cs`, new `StartupTitleScene.Surprises.cs`, `StartupTitleParts.cs`, `StartupLoadScreen.cs`, `StartupCharacterScreen.cs` rewritten)

| Original | Ours before | Verdict |
|---|---|---|
| Developer splash, fade from white, 3.5 s pause, rise, swipe of the logo, buttons one by one with "Cowboy_gunshot", clouds, birds, gusts of leaves | the same | MATCH |
| setUpIcons: four signs of 222 x 174 every 246 px from (width - 960) / 2, 24 px over the bottom | uGUI buttons of another size and place | FIXED (TitleSign) |
| Hover: lit picture, 3 to 3.25 at 0.04 a tick, "Cowboy_Footstep" | a tint | FIXED |
| performButtonAction: logo and signs slide out to the right, clouds shift 8 px a tick, the next menu opens after; the way back the same | the menu replaced the title at once | FIXED |
| Night sky behind the saved games, "title_night"; "CloudCountry" at the farmer; "spring_day_ambient" on going back | the day title, other music | FIXED |
| "Loading..." scroll at (84, height - 64) while sliding | - | FIXED |
| Mute button (16, 16) and window button (width - 52, 16), "drumkit6" | - | FIXED |
| Back sign (width - 246, height - 105, 198 x 81), 3 to 3.25; B on the gamepad, not Esc | a small text button | FIXED; "BACK" on the picture is painted over with "Quay lại" |
| Clicks on the logo: E and the alien, leaves and Junimos, screw and butterflies, the loose corner with parrots | - | FIXED (new asset Startup/TitleParrots, a copy of LooseSprites/parrots) |
| Exit: half a second of fading without music | at once | FIXED |
| startupMessage by the number of starts | - | MISSING-DATA (Strings) |
| LoadGameMenu: 1180 x 680, four rows of 174, wheat colour and "Cowboy_gunshot" under the mouse, farmer, name, date, farm, money, time played; "select", 2.15 s of flashing, fading in the last second | went straight into the game | FIXED |
| Farmer.millisecondsPlayed | not kept | FIXED: the server adds the time between two saves of a session (45 s at the most); what the client sends is ignored |
| Delete button of a row and its question | - | LEFT (no endpoint deletes a farmer, and one that does needs its own confirmation of the account's owner) |
| CharacterCustomization: 712 x 792 (with the frame 64 px down), all places, two-column rows, arrows, labels, colour bars 128 x 20 with 0 to 100, farm box with 88 px rows | 672 x 690, other steps, an extra title | FIXED |
| Start colours: eyes (122, 68, 52), hair (193, 90, 50), trousers (46, 85, 183) | others | FIXED |
| 4 trousers, 112 shirts, 20 accessories, 74 hairs, 24 skins; hair 16 for a woman | 10 trousers, some of which do not exist | FIXED |
| Random button: its 15 sounds, no beard for a woman, darker colours half the time, never the trousers' style | other rules | FIXED |
| Sounds of each arrow, typing, tick box, OK "smallSelect" + "coin"; growth under the mouse | one click sound | FIXED |
| Names: labels red while missing, OK dark until all three are there | the same | MATCH |
| Other farms, cabins, profit margin, AdvancedGameOptions | locked with a padlock and a word why | LEFT (the server has the riverland farm only) |
| About menu, language menu, Co-op menu | - | LEFT (Vietnamese only; one shared server: the Co-op sign stays grey) |
| New with a farmer already there | the sign is grey | LEFT (one farmer an account) |
| "$" and a quotation mark in names | refused | LEFT (server rule) |
| New, Load, Co-op, Exit, "Level Up", "SET", "NEW!", "DONE" are letters in the pictures | English | VISUAL-CHECK: kept as the original's art; there is no Vietnamese picture |

Protection of the item on the cursor. It lives in the save on the server (`PlayerProgress.HeldItem`), so an item is always either in a slot or in the hand, and each request moves it in one transaction.

| Request | Refused when | Sent twice | Full bag |
|---|---|---|---|
| held click / take / shift / attach | slot outside the bag, empty slot, another item in the hand | answered from RequestId, nothing moves | swaps or stays in the hand |
| held equip | wrong place, more than one | same | what was worn goes to the hand |
| held trash / drop | tools, pendant, flute, lent things | same, one refund | - |
| held stow | - | same | the rest lies where the farmer stands; off the map or a tool stays in the hand |
| crafting / cooking to the cursor | another item or a full stack in the hand | same | in the hand |
| chests quick-move slot -1 and from the chest | not beside the chest, hand not empty | same | the rest to the hand or stays in the chest |
| blacksmith geode slot -1 | not at Clint's, money, no free slot | same reward and one payment | refused |

Menu closed (Esc, warp, event, night): `BagCursor.Stow` sends "stow". Connection lost: the item is in the save and the first state after signing in is followed by "stow" (OnlineGameState). Day ending: `day/advance` stows it before the morning.

To check in Unity: every menu at 1280x720, 1920x1080 and a wide window with the interface at 75, 100 and 150%; the game menu's tabs and tooltips at the screen's edges; the chest's colour picker; the map marker; key rows of the options (set, refuse, Esc); the title: slide, night sky, painted back sign, corner surprises, saved games, farmer screen with hats of hair on both sexes; level-up and geode animations.

Tests: MenuParityTests.cs (11): equipment, shift-click, rod and slingshot, organize, trash rules, gift log, museum counts, chests, geode, play time, the held item through a repeat, a new sign-in, the day's end and a full bag. FishingTreasureTests.cs: the chest that only gives.

Checks: client check succeeded; full backend suite 455/455 (444 before). No Unity Editor was connected: nothing was seen on screen.

### 26. Dialogue box and portraits

Round started 2026-12-22. Everything is in HUD pixels (HudCanvas), so the numbers are the original's. W and H are the window in HUD pixels. A tick is 16 ms for the original's integer timers, so 30 ms is 2 ticks and 250 ms is 16.

**The box (Menus/DialogueBox.cs, Game1.drawDialogue*, drawObject*)**

| Original (file:line, value/branch) | Ours (NPC/NpcConversation.cs) | Verdict |
|---|---|---|
| DialogueBox(Dialogue): 1200 x 384 at (W/2 - 600, H - 384 - 64) | Another size, scaled by itself | FIXED |
| DialogueBox(string): min(1240, text + 64) wide, text height + 4 high, wrapped at width - 20 | One size | FIXED (SetScreen) |
| DialogueBox(List<string>) and the next messages: min(1200, text + 64), wrapped at width - 16 | One size | FIXED |
| DialogueBox(string, responses): 1200 wide, setUpQuestions = question + answers + 16 each + 40; a villager's question grows upwards from his box | A list of buttons in a box of its own | FIXED (a question is a page of the same box) |
| drawBox: parchment (306, 320, 16, 16), edges and four corners of Cursors | Same rects | MATCH (StardewUiAtlas.DrawStardewDialogueBox) |
| No dark layer behind any box | - | MATCH |
| Transition: from the middle, 3 px a ms on each side, height in proportion; "breathin"; first letter 90 ms after | Appeared at once | FIXED (Move) |
| beginOutro: back to the middle at the same speed, "breathout" | Disappeared at once | FIXED |
| A box so flat that it never rises: transitionY stays | - | FIXED (such a box opens anyway: the original would hang) |
| closeDialogue of a message: gone at once with "smallSelect", no shrinking | - | FIXED |
| safetyTimer 750 ms, 200 less for up to 20 letters: no click closes before | Closed at once | FIXED |
| receiveLeftClick: missing letters first (all but the last one), then the answer, the next page, the end; the whole window takes the click, right button too | Only one button and key | FIXED |
| receiveKeyPress: action key; menu key only with a gamepad; Esc does not close a villager's box | Esc closed | FIXED |
| '#' splits a message (drawObjectDialogue / multipleDialogues) | One text | FIXED (ShowNotice) |
| gameWindowSizeChanged: laid out again at the bottom | - | FIXED (Place, every tick; the message keeps its own size, which the original loses) |
| Window narrower than 1232 | The original runs out of it | FIXED (shrunk as a whole; `Fit`) |
| aboveDialogueImage | Ginger Island only | LEFT (no island) |
| drawLetterMessage | The guild's list was a page of dialogue | FIXED (ShowLetter); the letter itself is module 29 |
| Portrait box closed: doneFacingPlayer | SetTalking(false) | MATCH |
| Night, knockout, warp close it | GameUi.CloseMenus, now also in the settling state | FIXED |
| Time stands still while a box is open | Each farmer's own clock (StopsTime) | MATCH |
| The farmer stands still, also while the box shrinks after an answer | Could walk | FIXED (IsSettling) |

**The text (BellsAndWhistles/SpriteText.cs)**

| Original (file:line, value/branch) | Ours (NPC/NpcBitmapText.cs, Inventory/UI/SpriteText.cs) | Verdict |
|---|---|---|
| fontPixelZoom 3, 8 x 16 glyphs, 18 a line | Same | MATCH |
| getWidthOfString: offsets of a letter and the one before, widest line | Sum of the widths | FIXED |
| getHeightOfString = (18 (n - 1) + 16) x 3 | n x line | FIXED |
| positionOfNextSpace: a word that reaches the width goes on the next line | One pixel more was allowed | FIXED |
| getSubstringBeyondHeight: pages of a villager's text at 720 x 368 | By a number of letters | FIXED (BeyondHeight; same cut, one letter more on the first page as in checkDialogue) |
| drawString: text (4 - zoom) x 4 = 4 px under y | Same | MATCH |
| drawString without a width: x + width > W - 4, so the text lies 4 px to the left | Not done | FIXED (SpriteText.Draw; every menu with it) |
| Scroll type 0: (325, 318, 12, 18), (337, 318, 1, 18), (338, 318, 12, 18) at y - 8, its text at y + 8 | Text 4 px too high | FIXED |
| drawStringWithScrollCenteredAt: whole-pixel halves, the text itself not moved | Moved | FIXED |
| drawStringWithScrollBackground with a placeholder: text at the left of a wider scroll | Centred | FIXED (animal shop's name and price) |
| Scroll type 1 (bubble): (324 / 331 / 332, 299), tail (341, 308, 6, 5), 28 px inside the map | A box of another art | FIXED (DrawBubble) |
| Scroll type 2 (mine floor): (327 / 330 / 333, 281), zoom 3, coloured from the white font | Zoom 2, the brown font tinted, 12 px off | FIXED (DrawPlaque) |
| Skull beside it breathes, dialogueButtonScale / 25 | Still | FIXED |
| getColorFromIndex 1-8 | - | FIXED (ColorOf) |
| Night results: names, values, date scroll | Own copy without the 4 px | FIXED (uses SpriteText) |
| CarpenterMenu name, "$", placing hint, paint region; PurchaseAnimalsMenu title, name, price (50% when too dear) | Zoom 2.2 to 2.6 with own scrolls | FIXED |
| JunimoNoteMenu area name (88%) and reward scroll | Dialogue font | FIXED |
| "Loading..." scroll (64, H - 64), sized for three dots | Text 4 px too high, not in the interface's scale | FIXED |
| '<' heart, '>' arrow, '=' star, '@' farmer, '$' coin, '+', '*' special glyphs | Drawn from the same cells | MATCH |
| Vietnamese letters: not in the original's Latin sheet | Fonts/VietnameseSpriteText, all accents, upper and lower case | MATCH (all 146 letters have a cell) |
| '-' variants, the middle dot, tick, arrow and heart signs | Holes in the text | FIXED (en and em dash cells, others mapped) |
| A letter the sheet lacks | The dialogue font draws the whole text | MATCH (nothing is lost) |
| junimoText (rows + 224): only the bundle note before "canReadJunimoText" | SpriteText.DrawJunimo | FIXED in module 20 |
| Dwarf text: convertToDwarvish | DialogueText.ToDwarvish | MATCH |

**Typing, icons**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| A letter every 30 ms (2 ticks) | By seconds, other speed | FIXED |
| "dialogueCharacter" from the second letter with the option on; "dialogueCharacterClose" at the last, always | Other rule | FIXED |
| Question mark (330, 357, 7, 13) 6 x 100 ms at (right - 40, bottom - 44) | Missing | FIXED |
| End (289, 342, 11, 12) 11 x 80 ms, same place, still | Static | FIXED |
| More (232, 346, 9, 9) 6 x 90 ms at bottom - 40 | Static | FIXED |
| yPeriodic: 8 px in 1500 ms; 492 px to the left beside a portrait | Missing | FIXED |
| Drawn only when the text is out | Same | MATCH |

**Portraits**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Divider (278, 324, 9, 1), (278, 313, 10, 7), (278, 328, 10, 8); board (583, 411, 115, 97) x4 | Same rects, other places | FIXED |
| Face 64 x 64 x4 at board + 92, middle + 24 | Other place | FIXED |
| Name centred at board + 222, middle + 312, in SpriteText | Other font size | FIXED |
| Index to rect: 2 a row | Same | MATCH |
| Index outside the sheet: frame 0 | Nothing drawn | FIXED (NpcSprites.PortraitFrame) |
| shouldPortraitShake: Pam 3, Abigail 7, Haley 5, Maru 9 always; new face 50 ms, 250 ms for face 1; 1 px | Missing | FIXED |
| Jewel (140 + 11 i, 532 + 11 (hearts / 2)) 250 ms a frame, (269, 494) from 10 hearts; not in events, questions, for strangers or the Henchman | Missing | FIXED |
| Its tooltip "n/max" with a heart, max 8 until dating | Missing | FIXED |
| "Show portraits" off: name and ": " in front, text over the whole width | Half done | FIXED |
| '%' in front: narration without portrait | Same | MATCH |
| Work portraits (UniquePortrait): Maru_Hospital, Shane_JojaMart, Sam_JojaMart | World sheet only, Sam missing | FIXED (NpcWorkSheets.asset) |
| UniquePortrait / UniqueSprite map properties | Not in the 1.6 maps; taken from the names of the art | MISSING-DATA |
| Beach portraits | Island only | LEFT (no island) |
| _Winter portraits and sheets in the content | 1.6 only, 1.5 has none | MATCH (not used) |
| overridePortrait of events and festivals | portraitOverride | MATCH |
| Mouth movement while speaking | Does not exist in 1.5: a villager stands and looks | MATCH |

**Questions**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Answers 48 px under the question, 16 px apart, 60% until chosen, (375, 357, 3, 3) x4 around the chosen one | Buttons | FIXED |
| Chosen by the mouse's height only and stays; "Cowboy_gunshot" | Hover of a button | FIXED |
| Answers appear when the question is out; a message's question is there at once | - | FIXED |
| Esc, menu key and N: the last answer; Y: the first when it is "Yes"; not in events nor a villager's question | Esc closed without an answer | FIXED (lists without a way out got one: "Thôi", "Đóng") |
| Click: "smallSelect", the answer acts, then 200 ms (600 in events) out of sight; a key shrinks the box | Closed first | FIXED (Answer) |
| Villager's question: the reply in the same box, chooseResponse, points | A second box | FIXED (points: server, module 13) |
| Quick question "$y": reply without points | - | FIXED (IsQuick) |
| Gamepad: first answer chosen at once, A, B, D-pad | Partly | FIXED |
| Snappy cursor over other menus | - | LEFT (no menu of the game has one; a system for all at once, see section 25) |
| Number keys | Do not exist in 1.5 | MATCH |
| More answers than fit the window | Runs out in the original | FIXED (wheel and arrows; our lists are longer) |
| Bed: "Sleep" question; TV channels; Tent | Panels of their own | FIXED (standard box) |
| Admin panel, auction and market pages | This game's own menus | LEFT (nothing to compare with) |

**Commands of Dialogue.cs on screen** (choice of lines: section 13)

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| #$b#, #$e#, $k, $q, $r, $p, $c, $d, $1, $y, ^, @, % words, [items], $h $s $u $l $a $0-99 | See section 13 | MATCH |
| isCurrentStringContinuedOnNextScreen: the "more" icon | Always the end | FIXED |
| Face of a page that was split stays | Same page data | FIXED (AddScreens) |
| $t (gone in 1.5) | - | MATCH (not parsed) |
| %revealtaste + villager + item (ParseGiftReveals) | The mark was taken out | FIXED: the server reads it from its own copy of the line when it is told (HearLine, KnowTaste) |
| Tastes from secret notes | /notes/read | FIXED in module 22 |

**Bubbles (NPC.showTextAboveHead 879, drawAboveAlwaysFrontLayer 3890)**

| Original (file:line, value/branch) | Ours (DailyEvents/FestivalActorFx.cs, NPC/NpcActor.cs) | Verdict |
|---|---|---|
| 3000 ms, preTimer, alpha +0.1 a tick, -0.04 in the last 500 ms; style 0 jitters, but no caller asks for it | Other fade | FIXED |
| Centred at the standing point, sprite height x 4 + 64 px above it, over everything of the world | Other height, under roofs | FIXED |
| arriveAt: "Map_Entry", every second time | Same | MATCH |
| Lines a villager says to himself on his way: preTimer 0-3 s | At once | FIXED |
| Festival and event speech bubbles | Same helper | MATCH |
| sayHiTo / getHi between villagers | Characters.json has no manners, age or family; Strings not in the content | MISSING-DATA |
| GameLocation.resetLocalState: Morris, Robin, Maru, Lewis, Pierre, Sandy, Elliott, Gunther, Gus, Leah, Marlon, Marnie (SpeechBubbles) | - | MISSING-DATA (the rolls and conditions are in 2GameLocation.cs:3580-4075, the words are not in the project) |
| Saloon sports room bubbles, Bouncer's two texts, Junimo texts | - | MISSING-DATA (Strings) |
| NPC.shake: a sleeper 250 ms; pushed for 400 ms 50 ms each, let through after 1500 ms | Same | MATCH |
| Shake of event and festival actors: -1, 0 or 1 whole px | Quarter pixels | FIXED |

**Emotes (Character.doEmote 638, updateEmote 651, drawEmote)**

| Original (file:line, value/branch) | Ours (NPC/NpcEmote.cs) | Verdict |
|---|---|---|
| Opens 4 frames of 20 ms (2 ticks), 4 frames of 250 ms (16 ticks), closes 4 of 20 ms | By seconds | FIXED |
| A second emote while one shows is ignored | It replaced the first | FIXED |
| Rows 4 to 60 of TileSheets/emotes, 16 x 16 x4 | Same | MATCH |
| Place: 2.5 tiles over the standing point (its middle), sorted with the character | Other height | FIXED |
| In events over everything, 140 px up (women 10, children 32 lower) | As in the world | FIXED |
| "emote" command waits for the end | Own time | FIXED (ShowEmoteAsync) |
| No sound from doEmote itself | Same | MATCH |

**Marnie's animals (Menus/PurchaseAnimalsMenu.cs, Utility.getPurchaseAnimalStock 6385, AnimalQueryMenu.cs moving part)**

The constructor passes 448 + 80 by 320 + 40 and then adds 64, and draw() uses that: 528 x 424 at (W/2 - 304, (H - 400) / 4). Game1.drawDialogueBox leaves the first 64 px empty, so the visible frame is 528 x 360, 64 px lower.

| Original (file:line, value/branch) | Ours (NPC/NpcShop.Animals.cs) | Verdict |
|---|---|---|
| Place and size as above, MenuTiles frame, 75% black behind | 464 x 384 in the dialogue box's art, scaled by itself | FIXED (HUD pixels) |
| Title scroll at (x + 96, y), drawn before the frame | Other place | FIXED |
| Grid: x + 40 + 128 i, y + 96 + 20 + 85 row, cells 128 x 64 | Same steps from another corner | FIXED |
| Rects (32 i, 448 + 16 row, 32, 16), from index 9 Cursors2 (128 + 32 i, 16 row) | First sheet only | FIXED (seven animals: the second sheet is never reached in 1.5 either) |
| Pictures of what can be bought have a shadow; the rest black at 40% without one | No shadow | FIXED |
| Hover: +0.05 a tick to 4.1, back by 0.025, also for what cannot be bought | At once, not for those | FIXED |
| Object.Type: only the building of that size has to stand, one sentence, dialogue font wrapped at 320 | Four reasons ("full" and "being built" too), another font | FIXED; the exact words are MISSING-DATA |
| Name scroll (x + 80, y + h + 24) as wide as "Truffle Pig", price scroll (x + 144, y + h + 120) as wide as "$99999999g", 50% when too dear | From another corner | FIXED |
| Description in the small font at 320 under a bold title, two lines | One line | FIXED |
| okButton is tile 47 (192, 256) at (x + w + 4, y + h - 104), 1.1 by 0.05 a tick, "bigDeSelect"; Esc the same | Grew at once | FIXED |
| Money box drawn over the frame | StardewUiAtlas.DrawHudMoneyBox | MATCH |
| No sound on opening | "bigSelect" | FIXED |
| Click on what cannot be bought: nothing. Too dear: a plain message, no sound, no shaking | "cancel", shaking, red text in the menu | FIXED |
| Bought: "smallSelect", globalFadeToBlack, the farm, globalFadeToClear (0.02 a tick); nothing drawn or clicked meanwhile | Cut at once | FIXED (ScreenFade, also for Robin's farm tasks and the move-home view) |
| View starts at (3136, 320); 8 px a tick within 64 px of an edge, 4 px for a key, clamped to the map | About the same middle, 12 tiles a second, edge 32 screen pixels | FIXED (FarmPan, shared with Robin, whose right edge is 128) |
| Prompt "Choose a {house} for your new {type}", scroll at y 16 | Another scale | FIXED |
| Building under the mouse: LightGreen or Red x 0.8; Robin: Lime or Red | Other colours | FIXED |
| Which building: type contains "Coop" / "Barn", any size, not full | A coop or barn of the size asked for in the shop | FIXED (client and server; section 4 had it for moving only) |
| Red messages: full, or cannot live there, with "cancel" | A box of its own | FIXED (HudToast.ShowError) |
| harvestType 2 (the pig): no name, money asked (shake), paid at once, its sound, "bought", and the farm stays for the next one | Was named like the others | FIXED |
| Others: the animal's sound at 1200 +- 200 and a random name in the box | Same | MATCH |
| Naming: 75% black, box (cx - 256, cy - 224, 512, 192), label (cx - 216, cy - 120), text box (cx - 192, cy) | Same numbers, another scale | FIXED |
| doneNamingButton (cx + 100, cy - 8), 1.1 by 0.05; randomButton (cx + 168, cy + 4), bounds 64 x 64, to 4.5 by 0.04, "drumkit6" | Grew at once, dice 40 x 40 | FIXED (NamingWidgets, also for NamingMenu) |
| OK: "smallSelect"; Enter: no sound; an empty name does nothing; a taken one: red message | "smallSelect" for both, "cancel" for empty | FIXED |
| okButton at (W - 128, H - 128) on the farm, over the naming box too: "smallSelect", back to the shop | (W - 96, H - 96), hidden while naming | FIXED |
| Esc on the farm: back without a sound; while naming: nothing (the keyboard is the text box's); gamepad B there: back with "smallSelect" | Esc left the naming with "bigDeSelect" | FIXED |
| marnieAnimalPurchaseMessage: Marnie speaks, his or her new home | A Vietnamese notice | FIXED (villager's box, in English); the exact words are from memory, StringsFromCSFiles 11311 / 11314 are MISSING-DATA |
| Name up to the box's width | The server takes 18 letters | LEFT (server rule since module 4) |
| AnimalQueryMenu moving: prompt frame (32, -64, text + 96, 208), text (72, 44), colours, right click, OK at (W - 128, H - 128) | AnimalHomePicker.cs: same | MATCH |
| Its prompt names the species, its button grows by 0.05, it fades | The animal's own name, 0.04, no fade | FIXED |

Extras of ours that the original lacks: arrows and Enter in questions, the scrolling answer list, `Fit`, moving the move-home view with the keys.

POST game/ranch/buy: still only at Marnie's open counter, the building of the right size has to stand, the home must be the farmer's, of the right kind, finished and with room; price and count in one transaction.

Security of the changed endpoint (POST game/npc/line): what is learnt comes from the server's own text of the villager's line of that day, not from the client; learning twice changes nothing; no friendship, item or money is given.

Handed on: junimo text and "???" names of the bundle note to module 20; LetterViewerMenu to module 29.

To check in Unity: a villager's box at 1280x720, 1920x1080 and a wide window with the interface at 75, 100 and 150%; growing and shrinking; the face's shaking; the jewel and its tooltip; a long Vietnamese message over several pages; questions with the mouse, keys and gamepad (bed, TV, furnace, journal); bubbles at the edge of a map; emotes in the world and in a cutscene; the mine's floor plaque; the night's results; Robin's scrolls; the bundle note; Marnie's menu at 75, 100 and 150% (frame, grid, scrolls), the fades to the farm and back, the building colours, moving the view, naming, two pigs in a row.

Tests: DialogueParityTests.cs (+2: the screen with %revealtaste is the one that teaches it and the mark never reaches the text; a line teaches the taste once, and only on a day it can be said, without friendship points). AnimalParityTests.cs (+1): a goat needs a Big Barn to be sold and may then live in a small one, never in a coop or a full barn, and is paid once.

Checks: client check succeeded; full backend suite 459/459 (456 before). No Unity Editor was connected: nothing was seen on screen.

### 27. Festivals and events

Round started 2026-12-23. `Data/Events`, `Data/Festivals`, `Strings/StringsFromCSFiles`, `Strings/StringsFromMaps` and `Data/NPCDispositions` are not in the project (`Assets/Content/Data` has Quests, mail, ExtraDialogue and the like), so what only they hold is MISSING-DATA with the value used. Paths are below `Assets/Scripts/Runtime` for the client and `Backend/GameBackend` for the server.

**Every festival: days, hours, entering, staying, leaving**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Utility.isFestivalDay 153: spring 13, 24; summer 11, 28; fall 16, 27; winter 8, 25. The Night Market (winter 15-17) is not one | DailyEvents/Calendar.json days 13, 24, 39, 56, 72, 83, 92, 109; market 99-101 | MATCH |
| "conditions": Town, Forest or Beach; 9:00-14:00, fair 9:00-15:00, jellies and Spirit's Eve from 22:00 | Calendar `start`, `end` | MATCH where the code shows it; the hours themselves are from memory (MISSING-DATA, listed below) |
| Utility.getStartTimeOfFestival 149, Game1.cs:4971: at the opening hour the clock's message with the place | FarmDayClock.FestivalOpening | MATCH |
| Game1 weather for tomorrow: a festival day is always "Festival" (never rain or storm); Object.cs:2841 a Rain Totem fails the day before | FarmWeather.Festival | MATCH |
| Game1.cs:8327 warp to the festival's map before it opens: pushed back with "2973" (from the Hospital to BusStop 34,23) | The farmer walked in or nothing was said | FIXED (DailyEventPlayer.TurnsBackBeforeFestival, called by both LocationManager.WarpFarmer) |
| tryToLoadFestival 2660: warp to the map between the hours loads the festival; no question at the edge when entering | DailyEventPlayer entry through the same warps, server action `visit` (day, hour, place) | MATCH |
| tryToLoadFestival: festivalScore = 0, clock stopped (Game1.shouldTimePass false while eventUp) | FarmDayClock stops at a festival | MATCH |
| "set-up" music of each festival | The season's outdoor music played over it every 5 s | FIXED (GameAudio.FestivalSongs); song names MISSING-DATA: event1, spring_day_ambient, event1, ocean, fallFest, spirits_eve, event1, christmasTheme |
| Who stands where: Set-Up layer of the festival's map | FestivalCast (same layer and character order) | MATCH |
| Festival walkers: populateWalkLocationsList 3313 | FestivalWanderer | MATCH |
| checkAction 8726: the villager's festival line once, then nothing; the day's conversation points | NpcTalk.TalkAtFestival, RecordTalk | MATCH |
| checkAction: the host says his own line first; the question comes with a one-page line or on the next click | Lewis's question opened at once and hid his line | FIXED (DailyEventPlayer.Places.cs HostQuestion) |
| Host questions 1521 egg, 1524 dance, 1527 luau, 1531 jellies, 1535 fair, 1548 ice; none on Spirit's Eve and Winter Star | One list menu for everything | FIXED |
| All other actions at a festival go to Event.checkAction: no tools (canPlayerUseTool 8718: only the ice contest), no eating, no gifts, no doors | Tools, food and gifts worked | FIXED (NetworkPlayerController.ItemUse.cs) |
| "Shop" tiles of each festival map open the stall | A menu line | FIXED (FestivalTiles: egg 20-21,53; dance 28-29,37; luau 43,7; jellies 10-11,6; eve 25-26,49; ice 55-56,31; star 18-19,61) |
| Sold out: message 1714 | Empty shop | FIXED |
| "Message" tiles of the festival maps | Dead tiles | FIXED; StringsFromMaps is MISSING-DATA, short texts of ours |
| Winter 8 tiles 1009, 1010, 1012, 1013: "pig" | Silent | FIXED (58-59,31) |
| checkForCollision 9224: walking off the map asks (1758) before leaving | A line in the journal's menu; walking out ended it without a question | FIXED (CheckFestivalEdge, AskToLeave) |
| exitEvent: 22:00, or 24:00 for summer 28 and fall 27; the farmer before the house; machines work through the skipped time; freezePause 1500 | EndFestival, server skips the same minutes | MATCH |
| forceEndFestival 9201: everyone home, music none | EndFestival | MATCH |
| AreStoresClosedForFestival 2GameLocation.cs:9032: shops shut if the festival starts before 19:00 | Server ShopHours, same rule | MATCH |
| Building.cs:581, 599: Robin does not build on a festival day | FarmRanch.cs | MATCH |
| Billboard.cs:65: the calendar's flag; the letter the day before | CalendarBillboard, Calendar.json letters | MATCH |
| Multiplayer: ready check and FarmerTeam.festivalScoreStatus | Every farmer has a calendar and clock of their own, so nobody waits for anybody | LEFT (design of the game) |
| The year-2 maps ("Town-EggFestival2" and the like) | Files present, not used | MATCH (they belong to 1.6) |

**Egg Festival (spring 13)**

| Original | Ours | Verdict |
|---|---|---|
| setUpPlayerControlSequence "eggHunt": 52000 ms, the 32 eggs of the Paths layer | EggFestivalHunt, server EggHunt.cs (same 32 tiles) | MATCH |
| checkAction 9171: one point an egg, "coin" | Server `egg_pick` checks place, hour and distance | MATCH |
| drawAfterMap: box (32, 32, 224, 160) at half black, time in Yellow at (64, 64), eggs in Pink at (64, 128), time cut to whole seconds | Time rounded up, screen pixels instead of HUD pixels, a new array each frame | FIXED |
| eggHuntWinner 9751: 9 eggs alone, 6 for two, 5 for three, 4 for four, 12 for more; ties all win | EggHuntWinningScore | MATCH |
| awardFestivalPrize: Straw Hat the first time ("Egg Festival"), then 1000g with "money" | AwardEggHunt | MATCH |
| Pierre's stall: strawberry seeds 100g, the other goods | data-shops.json, `strawberry` | MATCH |

**Flower Dance (spring 24)**

| Original | Ours | Verdict |
|---|---|---|
| danceAsk 8553: a yes needs 1000 points (4 hearts) and nobody else's hand; +250 friendship | No points | FIXED (server `activity` dance) |
| Asking after the villager's own line; a refusal may be asked again; no second partner | Asked at once | FIXED (Places.cs), test ADanceIsWorthAHeart |
| The dance: couples, farmer frames, music | FlowerDanceShow | MATCH (checked in module 23) |
| The river without trash after the Trash Bear: tiles (62,29), (64,29), (72,49) | Always dirty | FIXED (ValleyPlaces) |
| Another farmer took the same partner (1635) | Own calendars | LEFT |

**Luau (summer 11)**

| Original | Ours | Verdict |
|---|---|---|
| "LuauSoup" tiles, the bag with highlightLuauSoupItems (edibility not -300, no dish; 789 and 71 allowed), once | Through Lewis's list | FIXED (35-36,12 and 36,13, FestivalItemMenu, "dropItemInWater") |
| governorTaste 9709: score 0-6 by quality, price and edibility | AddToLuauSoup | MATCH |
| +120, +60, 0, -50 with the whole Town when the Governor tastes | Given when the item went in | FIXED (`soup_taste`, once a year) |
| Poison: -100 on top of what the price gave (a silver Red Mushroom: +60 - 100) | -100 alone | FIXED (test ADearPoisonIsStillPoison) |
| Nothing in the pot: 5; the Mayor's shorts: 6, given back | Same | MATCH |

**Moonlight Jellies (summer 28)**

| Original | Ours | Verdict |
|---|---|---|
| Question 1531, the boat, the jellies, "moonlightJellies" | FestivalJellyShow; the song played already on arrival | FIXED (only from the scene on) |
| Ends at 24:00 | Same | MATCH |

**Stardew Valley Fair (fall 16)**

| Original | Ours | Verdict |
|---|---|---|
| buyStarTokens 9649: 50g each, up to 999 at a time, 9999 in all | `tokens_buy` | MATCH |
| Token box: (16, 16, 128 or 144 above 999, 64) at 0.75 black, star at (32, 32); the money box | FairTokenHud | FIXED |
| Wheel (WheelSpinGame): start pi/16 + 0..14 * pi/256, + pi/64 half the time, slowing 0.000628; Orange, Green, "no" | Picture landed on the wrong half; other order | FIXED (FairWheelSpin; the server draws the colour, 50/50) |
| The wheel's nudge by LuckLevel / 15 and / 20 | The server does not know buffed luck: 0 | LEFT |
| Result as a sparkling text, "reward" or "fishEscape" | A box | FIXED |
| StrengthGame: only from tile x 29 (1684), bar 20 x 136 at (2008, 3624), puff and sparkles, one token, also below power 2 | Anywhere, no token below 2 | FIXED (FairStrengthGame) |
| Its lines by band of power | StringsFromCSFiles | MISSING-DATA (own texts) |
| FishingGame: 50g when "Play" is chosen; 100 s after 1 s, whistles; a lent rod with bait 690 and tackle 687, the farmer walks and casts | Paid at the end, cast by itself | FIXED (`fishing_start`, FairFishingGame, FishingController.Loan.cs) |
| Tokens (score + 5) / 10 * 6, twice; bonus for 3 fish and 3 perfect | Half | FIXED |
| Results in steps at 11, 9, 7 and 5 s, a click skips; back at (24, 71) | A box | FIXED (FairGameResults) |
| TargetGame: 50g, lent slingshot at (8, 13), targets by the second, "tickTock", accuracy with shots - 1, tokens (score * 2 - 30) / 10 * 2.5, twice, 500 at most; back at (24, 63) | Drawn box, click to shoot, paid at the end | FIXED (`slingshot_start`, FairShootingGallery) |
| Grange: nine places on the stand (37-39, 59), one item each, highlightSmallObjects, shown on the stand | A list chosen beside Lewis | FIXED (GrangeDisplay.cs, GrangeMenu, GrangeStand) |
| judgeGrange 8437: 14 + points by quality and price (20, 90, 200, 300, 400), categories 5 each up to 30, plus 9 - 2 for each empty place | JudgeGrangeDisplay | MATCH |
| Lewis goes round (2 0 0 7 8 0 4 3000 ...) while the farmer walks, Marnie, Pierre and Willy get new lines, then "judged" | A frozen scene | FIXED (GrangeJudgingWalk) |
| The farmer talks to Lewis for 1000 / 500 / 250 / 50 tokens, 750 for the shorts | Tokens at once | FIXED (`grange_prize`, once) |
| FarmerTeam 846: what stays on the stand goes to the lost and found | Kept in the bag | FIXED (GrangeMorning) |
| Fortune teller 100g, by the highest skill and friend; burger free (eatObject 241) | FairFortune, DailyEventPlayer.Fair.cs | MATCH |
| starTokenShop: fixed goods, the Stardrop once, one drawn by the farm and year; Rarecrow | FairTokenShopStock | MATCH |

**Spirit's Eve (fall 27), Festival of Ice (winter 8), Winter Star (winter 25)**

| Original | Ours | Verdict |
|---|---|---|
| Spirit's Eve: the chest at (33, 13) with the Golden Pumpkin, once a year | Server `activity` maze near the tile | MATCH |
| Pierre's stall on the eve, Jack-O-Lantern recipe and Rarecrow | data-shops.json | MATCH |
| Ice contest: 120 s, own steps with a lent rod (tackle 687), counted inside x < 79, y < 43, "newArtifact" | Cast by itself | FIXED (IceFishingContest) |
| Rivals: Willy every 29.9 s, Pam 45.9, Elliott 59.9, shaking 500 ms, "dwop", a fish going up | Other motion | FIXED |
| Box (16, 16, 128, 128), fish icon (112, 432), count, m:ss | Other box | FIXED |
| The fish of the contest: from Data/Locations | Index 145, sizes from its data | MISSING-DATA |
| iceFishingWinner: 5 fish and nobody better; Sailor's Cap, Dressed Spinner, Barbed Hook, Magnet, then 2000g | FinishIceFishing; at least 115 s after the start, 40 fish at most | MATCH |
| Winter Star 8230: friend and giver by the farm and year, never the same | SecretVillagers | MATCH |
| Clicking the friend asks every time; the bag with highlightSantaObjects | A list | FIXED |
| chooseSecretSantaGift 9478: the gift's taste five times | ContributeFestivalItem | MATCH |
| Utility.getGiftFromNPC 1595: by giver, children, adults | SecretSantaGift | MATCH |

**Night Market (BeachNightMarket.cs, MermaidHouse.cs, Submarine.cs)**

| Original | Ours | Verdict |
|---|---|---|
| The map stands in for the Beach on winter 15-17, stalls from 17:00, message NowOpen | Message missing | FIXED |
| "ocean" before 17:00, then "night_market" | One song | FIXED |
| Magic boat, decoration boat, travelling merchant: stock by day | Shops/NightMarketShops.cs | MATCH |
| Painting 1200g, 1838 + (day - 15) * 2 + (year - 1) % 3 * 6, one a day; free coffee once a night | `painting`, `coffee`; now held up | MATCH |
| Warper 250g: Warp Totem: Farm (Object 688) | Went to the Desert | FIXED (WizardMagic.WarpHome) |
| The bridge and the shortcuts on the market's beach | No planks | FIXED (BeachBridge); shortcuts MATCH |
| Submarine: 1000g, question to dive and to rise, sea floor, bubbles, fish, jellies, mermaid's shadow; own fish with the rod | Flat view | FIXED (SubmarineView, SeaDrifter); fish list MATCH (FishChooser) |
| Submarine "in use" (another farmer dives) | Everyone has a submarine of their own | LEFT |
| fishSplashPoint in the submarine | No splash points there | LEFT (Fishing/* is being changed on another branch) |
| MermaidHouse: the show of 68 s (93 frames of 769.23 ms, curtains, big mermaid 30-52.3 s, swimmers, final) with "mermaidSong" | Missing | FIXED (MermaidShow) |
| The five clams, tones 300, 600, 800, 1000, 1200, only after the show; secret note 15's order 1 5 4 2 3, the echo, the pearl once | A list of numbers | FIXED; the server checks the order and gives the pearl once |

**Event engine: commands (Event.cs 119-2635)**

| Original | Ours (Cutscenes) | Verdict |
|---|---|---|
| move, advancedMove, speed, faceDirection, jump, emote, pause, halt, waitForAllStationary, proceedPosition | move, guide, face, jump, emote, wait, sequence | MATCH |
| speak, message, splitSpeak, question, quickQuestion, fork, switchEvent, catQuestion, nameSelect | speak, question with branches, name | MATCH |
| playSound, playMusic, stopMusic | sound, music | MATCH |
| fade, globalFade, globalFadeToClear | fade in, out | MATCH |
| showFrame, farmerAnimation, animate, stopAnimation, ignoreMovementAnimation | Only animate for villagers | FIXED (showFrame, frames, stopFrames, also for the farmer) |
| startJittering, stopJittering, shake | - | FIXED (jitter, shake) |
| viewport (absolute, move), screenFlash | - | FIXED (viewport, flash) |
| cutscene haleyCows | - | FIXED (cowPictures) |
| warp, makeInvisible, addTemporaryActor, removeSprite, loadActors | appear, vanish, actors of the scene | MATCH |
| temporarySprite, specificTemporarySprite, addObject, addProp, changeMapTile, removeTile | WorldSprite, MapOverride, per scene | MATCH for the scenes that exist; the others' pictures belong to scripts that are missing |
| addCraftingRecipe, addCookingRecipe, addQuest, addTool, money, friendship, addMailReceived, mail, addConversationTopic, awardFestivalPrize, rustyKey, grandpaEvaluation | Done by the server when the scene ends (MilestoneEndpoints, ValleyStory.cs) | MATCH |
| skippable, unskippable | Every scene can be skipped | MISSING-DATA (the word stands in the scripts) |
| textAboveHead, eyes, glow, ambientLight, swimming, elliottbooktalk, showKissFrame, addLantern, farmerEat, itemAboveHead, tutorialMenu, animalNaming, positionOffset and the other 30 | No script here uses them | LEFT (nothing to show or test them with) |
| requestMovieEnd, weddingSprite, showRivalFrame, tossConcession | No movies, no marriage | LEFT |

**Event engine: conditions (2GameLocation.cs:11569 checkEventPrecondition)**

| Original | Ours (EventConditions.cs, CutsceneDirector.cs) | Verdict |
|---|---|---|
| Seen events never again; e, k (seen, not seen) | Milestones.Seen, `seen` | MATCH |
| t: both ends included | `time`; end excluded, so the windows end 10 later | MATCH |
| w sunny, rainy | `weather` | MATCH |
| f friendship points | `friendship` | MATCH |
| n, l, Hn, Hl, *n, *l letters and flags | `mail`, `seen` | MATCH |
| i item in the bag, S secret note, z season | `item`, `note` (module 21), `season` | FIXED (season) |
| m earned, j days played | `progress` earnings, day | MATCH |
| C, X, J community center or Joja | `center`, `reward` | FIXED |
| (addQuest) an open quest | `quest` | FIXED |
| a where the farmer arrived | Arrival window of the location | MATCH |
| F, U, M, c, D, b, r, s, q, N, L, d, o, O, R, v, p, B, y, g, h, A, x, u | No script here uses them | LEFT |

**Event engine: skipping and ending**

| Original | Ours | Verdict |
|---|---|---|
| skipBounds 7663: arrows Cursors (205, 406, 22, 15) at (W - 96, H - 64), half clear under the mouse | No button | FIXED (CutsceneSkipButton) |
| Game1.cs:14354, 4013: the journal's key and the gamepad's Back skip | K and Start only | FIXED (both added; not while a name is typed) |
| skipEvent 7681: "drumkit6" | Silent | FIXED |
| skipEvent gives the same as the whole scene (recipes, items, flags) | The server's completion is the same for Skipped and Completed | MATCH |
| Cases 19 Cookies, 26 Wild Bait, 900553 Garden Pot, 980558 Mini-Jukebox | Not learnt anywhere (Wild Bait by hearts) | FIXED (ValleyScenes) |
| Case 112 canReadJunimoText; 60367 begin; 100162 Rusty Sword; 739330 rod and place (43, 36); 992553 Furnace and quest 11; 191393 trophy | Wizard's scene; intro; mine, rod, Clint and ceremony scenes | MATCH (modules 7, 20, 22) |
| Case 404798 Copper Pan at the Mountain | Sold by Willy (module 14) | MISSING-DATA (the scene) |
| Case 690006 slime egg, 558292, 611173 (Pam's house), 2123343, 3091462, 3918602 | Heart events and Pam's house, no script | MISSING-DATA |
| Cases -888999, -666777, -157039427, -78765, 6497428 (Ginger Island) | No island | LEFT |
| endBehaviors: position, warpOut, invisible, dialogue, newDay, bed | `skipPosition`, `endPosition`, visibility put back | MATCH |
| endBehaviors: wedding, credits, Leo, islandDepart, tunnelDepart | No marriage, credits or island | LEFT |
| exitEvent: seen, music of the event off, farmer free | Stage.Dispose, server Seen; frames, jitter, camera put back | MATCH |
| HUD, clock and held item during an event | HudCanvas.IsEventUp, IsCutscenePaused | MATCH |
| Friends' scenes at the same time | Private scenes, the others see the farmer stand (module 26) | MATCH |

**Farm night events (Utility.cs:6132, 6215, Events/*.cs)**

| Original | Ours | Verdict |
|---|---|---|
| pickFarmEvent: order and chances (fairy, witch, meteorite, owl, capsule) | Secrets.cs RandomFarmEvent | MATCH |
| Day 31: the earthquake (sound 4, "thunder_small") at night, before the repairs | "thunder" in the morning | FIXED (kind earthquake) |
| SoundInTheNight: sound at 1.5 s, message at 7 s; the owl has none | Message 1 s after the sound, one for the owl | FIXED |
| Meteorite: one try for its place, removes tilled soil and grass; owl and capsule 50 tries | 50 tries for the meteorite | FIXED |
| FairyEvent.setUp: not in the rain, never to wild seeds; the crops around ripen | Came in the rain, to any crop | FIXED (FairyTarget, test) |
| The fairy's flight: from the right, 0.1 px a ms, frames of 250 ms, four loops with "yoba" and growing crop, ten "batFlap", up 0.2 px a ms | From the left, with a message | FIXED (FarmNightFlyers) |
| WitchEvent: 0.4 px a ms, "cacklingWitch" at 3.2 s, spell of 75 sparks, ambient (200, 190, 40), no message; an egg (void) in a coop without one | Other flight and a message | FIXED |
| Witch over a Slime Hutch; the golden witch (Perfection) | Neither exists in the game | LEFT |
| QuestionEvent(2), BirthingEvent of barn animals | AnimalBirthPrompt | MATCH (module 4) |
| SoundInTheNight(2) dogs: an animal left out | Animals come in at night here | LEFT |
| QuestionEvent(1), BirthingEvent, PlayerCoupleBirthingEvent, DiaryEvent, MovieTheaterScreeningEvent | No marriage, children, diary or movies | LEFT |
| WorldChangeEvent 0-12: Joja's and the Junimos' repairs, theater | CommunityRewardScenes | MATCH (module 20) |
| WorldChangeEvent 13, 14 (boat, Leo) | No island | LEFT |

**Intro (Minigames/GrandpaStory.cs, Intro.cs)**

| Original | Ours (StartupIntroPresentation.cs) | Verdict |
|---|---|---|
| Sky to black at 0.0003 a ms, in 2 s; music none | 0.45 s | FIXED |
| Grandpa: fire, room, his mouth in the first half of each ten seconds, the hand that gave the letter and beckons | No mouth, no hands; "cracklingFire", which the code does not play | FIXED |
| Lines at 3, 10, 20, 25, 30, 40, 50, 60 s | StartupIntro.json | MATCH |
| The letter: -0.6 + 0.001 a ms, 0.01 aside, growing by 1/800 a ms, "coin" when it leaves | A fixed arc, no sound | FIXED |
| "Years later" 4 s without a fade, office sound after 2.6 s | Fades | FIXED |
| The office from above with four animated workers, 9 s, melting into the desks from 7 s on | A still, a fade | FIXED |
| Along the desks at 0.2 px a ms to -3200, five animated screens | To the picture's end, no screens | FIXED |
| The farmer: eyes, shudders, emote 28, asleep at 8 s, cut at 10 s | IntroOfficeFarmer, then "breathout" and a fade | FIXED ("breathout" removed) |
| The desk: layers in parallax (107 px in 0.9 s after 2 s), the drawer opens by itself at 5 s with "doorCreak", mouse onto the letter at 6 s | A still, a hint and a drawer to click | FIXED (PlayDesk) |
| The letter: "newRecipe", "musicboxsong", three pictures; the paper grows, any click or the cross closes; out into the sky colour in 3.3 s | Smaller, only the cross, to black | FIXED |
| Its text | StringsFromCSFiles | MISSING-DATA (own text) |
| Intro: from the sky down to the road (max(0.5, pan / 100) a tick) | A pan of 1.3 s | FIXED (IntroBusRide) |
| Road, hedge, dashes, clouds, hills at 1/12 and 1/6 | Other speeds and heights | FIXED |
| Trees, bushes and fences drawn at random; cars with coloured bodies | Boxes for fences, no trees, a car without a body | FIXED |
| After 7.7 s the bus leaves ("busDriveOff"), the road stops within 7 s before the sign, a bird lands on it ("SpringBirds"), black after 14 s | The sign flew past | FIXED |
| Balloons: clicking gives "coin" but nothing draws them | - | MATCH (invisible there too) |
| Escape skips one part, "bigDeSelect" | Same | MATCH |

**Valley stories and the club**

| Original | Ours | Verdict |
|---|---|---|
| Quests 21 and 22 (Marnie's carrot, Jodi's dinner) | Never given | FIXED (ValleyStory.cs, scenes in Milestones.json); hours, hearts and words MISSING-DATA |
| Quest 28: the dark talisman: Krobus, his spell, the seal that throws the farmer back, the chest of the bug lair | Missing | FIXED (ValleyPlaces) |
| Quest 27: the statue at the Railroad, the Henchman, Void Mayonnaise, his way up the path (performRemoveHenchman) | Missing | FIXED |
| Skills page: the talisman's icon, sixth place | Missing | FIXED |
| Caroline's tea and her letter: Tea Sapling | Missing | FIXED |
| HaleyCowPictures.cs: photographs every 5 s, "cameraNoise", farmer frames 0, 6, 89, 94, fade 0.007 a tick | Missing | FIXED (scene 14) |
| Bouncer: without the card back to (17, 4) with a lit bomb; pushing him 1.5 s; with the card "explosion", flash, he is gone | Missing | FIXED (ValleyPlaces.BarsClub) |
| Sandy's and Mister Qi's news of the member (ExtraDialogue) | Missing; Mister Qi was not in the club | FIXED (NpcTalk.SetNews); his place (8, 4) is MISSING-DATA |
| Trash Bear: Forest (102, 95), year 3 on, dry days, no festival; what he wants; four gifts; the magic; Town-TrashGone, the dog, the clean river | Missing | FIXED (TrashBearActor, `/api/game/secrets/trash-bear`) |
| Special orders of Robin, Willy, Linus and Evelyn: scenes after them | Only in Data/Events | MISSING-DATA |
| Fairy Dust from Birdie | Ginger Island | LEFT |
| Heart events and their gifts (paintings, boombox, clothes) | Only in Data/Events | MISSING-DATA |

**MISSING-DATA, with the value used**

| What | Value | Verdict |
|---|---|---|
| Festival hours of Data/Festivals | 900-1400, fair 900-1500, summer 28 and fall 27 2200-2400 | MISSING-DATA |
| Festival songs | See the first table | MISSING-DATA |
| Visits: 19 JoshHouse 9:00-20:00, Evelyn 4 hearts; 26 Mountain 20:00-24:00, Linus 4; 900553 Farm in the morning after the greenhouse; 980558 Gus 5; tea Caroline 2; 14 Haley 8, Forest 10:00-16:00, not in winter; Marnie 3; Jodi 4 | ValleyScenes | MISSING-DATA |
| Lines of Krobus, the Henchman, the Bouncer, the seal, the story scenes | Vietnamese texts of ours | MISSING-DATA |

**Server and performance**

Prices, prizes, scores and limits are the server's: the egg count is what it saw picked up; the wheel's colour is drawn there; the fishing, slingshot and ice scores need a start on the server and are bounded by the time since it and by a maximum; the strength token has a limit a fair; the stand's items live on the server and the prize is given once; the pearl, chest and first prizes once; every request is remembered by RequestId; the day comes from the save and the hour from the request, as for every other endpoint. A forged but possible score of a minigame that runs on the client cannot be told from a real one (LEFT by design).

The score boxes build their texts only when a number changes; the intro's quads reuse their lists; nothing destroys a shared AtlasSprites sprite; the lent rod, the farmer's frames, the camera and the ambient light are given back when a scene is skipped or the map changes.

Extras of ours that stay: K and the gamepad's Start skip a scene; Enter opens and closes grandpa's letter.

Changed old tests: FairTests (the slingshot game now needs `slingshot_start`: Event.answerDialogue takes the 50g on "Play"); FestivalMainEventTests (the grange is filled through the stand and pays when Lewis is spoken to: Event.checkAction 9056).

Tests: FestivalParityTests.cs (new).

To check in Unity: the whole intro; the skip arrows; every festival's stall and message tiles and the question at the map's edge; the lent rod in the ice contest and the fair; the shooting gallery; the wheel; the stand and Lewis's round; the mermaid's show and clams; the submarine; the market's bridge; the fairy, the witch and the earthquake; Haley's photographs; Krobus' spell, the seal, the statue, the Henchman; the Bouncer and the bomb; Mister Qi at (8, 4); the Trash Bear and the clean town.

Checks: client check succeeded; full backend suite 522/522 (511 before). No Unity Editor was connected: nothing was seen on screen.

### 28. Critters, weather visuals, lighting

Files: see row 28.

**Lighting**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Game1.getAmbientLight / UpdateGameClock: outdoor light by starting-to-get-dark, moderately dark and truly dark times, 1 step a tick, evening colour (255,255,0), in winter (245,225,170), x 0.93 | Curve and colours of our own | FIXED (WorldLightingController.OutdoorStrength and the evening colour) |
| Game1.isStartingToGetDarkTime by season | StartingDarkTime | FIXED |
| Rain: ambient (255,200,80) taken off at 0.3, desert left white; evening in the rain | Blue of our own | FIXED |
| Lightmap: scene minus lightmap | URP 2D lights multiply; `WorldLightSource.Kept` bends the factor to the same brightness | LEFT (URP has no subtractive light pass; VISUAL-CHECK) |
| LightSource.cs: textures 1-8, radius, colour = what is taken off, contexts, fade by map | `WorldLightSource` (new): same type, radius and taken colour | FIXED |
| GameLocation.resetLocalState: map property AmbientLight, Light, NightTiles, DayTiles, WindowLight | Ambient read; window light at our own places | FIXED (ArriveIndoors, night tiles) |
| Indoors: ambient chosen on arrival and kept; rain; FarmHouse, Greenhouse, Shed bright until re-entered | Changed while inside | FIXED |
| addLightGlows: Cursors (21,1695,41,67) at tiles 256, 257, 405, 469, 1224 ... day/night | Glow from a drawn gradient | FIXED (`WindowGlow` in MapFireplaces.cs) |
| Fireplaces of the houses: SeedShop, museum, guild, AnimalShop, Saloon from 17:00, Leah's in cold or rain, community center, Wizard | Only the farm house | FIXED (MapFireplaces) with "fireplace" by distance |
| Farm house fireplace and furniture lamps, sconces: type 4, two flames | One invented light | FIXED (FarmFireplace, FarmHouseFurnishings) |
| The television gives no light | A blue glow | FIXED (removed) |
| Object.initializeLightSource: torch, brazier, campfire, lamps, furnace, Strange Capsule: radius and colour | One radius for all | FIXED (PlacedObjectsView.Lights) |
| Torch.cs: base, flame, glow, ashes; walking over it; braziers put out and lit by action ("fireball", "woodyHit") | Whole sprite; not switched | FIXED (server: PlacedObjects.ToggleGate takes 143-151) |
| Rings 516 r5, 517 r10, 527, 888 r10: colours, both hands together, of every farmer | One ring, own farmer only | FIXED (WorldLightingController.Farmers; rings sent with presence) |
| Held torch, Jack-o-lantern and lamps shine while carried, also those of others | Missing | FIXED |
| Darkness (buff 26) | Missing | FIXED |
| MineShaft.loadLevel: ambient per area, dark levels, elevator lamp, lava lights, tile lights at the tile's corner | Colours of our own | FIXED |
| MineShaft.drawLightGlows 689-740 | MineGlowColor | MATCH |
| Woods.updateWoodsLighting | Missing | FIXED |
| Night market: the submarine's dive (black to (200,150,100)), one step a tick | Fixed colour | FIXED (SubmarineView) |
| JunimoHut lamp r 0.5, fireflies, Junimo note, ghosts, theater, event sprites (TemporaryAnimatedSprite.light at +32, +32) | Radii in units of our own | FIXED (all through WorldLightSource) |
| SetAmbientLight in events | SetCutsceneAmbient takes the colour taken off | FIXED |

**Critters** (`AmbientCritters.CritterWorld`, `CritterKinds.cs`; rolled by each player's own game, as in the original)

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| 2GameLocation.cs tryToAddCritters: size = clamp(w x h / 15000, 0.15, 0.5); birds and butterflies x 1, bunnies and squirrels / 2, woodpecker / 8, clouds x 2; nothing in the rain or an event; Beach clouds only; stops over 10 critters (summer 20); owl 1% when dark | TryToAddCritters: same | MATCH |
| Called on arrival, and with onlyIfOnScreen every ten minutes | ResetLocalState, OnTimeTick | MATCH |
| Game1.IsRainingHere for critters: the Desert has the valley's weather | The Desert was always dry | FIXED (IsRaining) |
| addClouds:3061 summer, up to 100 before dusk, off the screen by 1280 px, no two overlapping; from the right or lower edge when timed | AddClouds | MATCH |
| Cloud.cs: Cursors (128,0,146,99) x 4-6, turned at random, over everything, removed past the edge | Cloud | MATCH |
| addWoodpecker:3137 before dusk, on arrival, not Town or Desert, 3 picks, tree of stage 5, not maple | AddWoodpecker | MATCH (on the Farm tilled soil is not among the picks) |
| Woodpecker.cs: frame 320, 2-7 pecks ("Cowboy_gunshot"), 1000-3000 ms between, off at 6 tiles ("batFlap") | Woodpecker | MATCH |
| addSquirrels:3172 before dusk, on arrival, not Farm, Town, Desert; grown tree, 4-6 clear tiles | AddSquirrels | MATCH |
| Squirrel.cs: frame 60, nibbles 2-7 times, runs at 12 tiles, climbs, shakes the tree ("leafrustle"); layer y + 64 (+ 128 climbing) + x / 100 | x left out of the layer | FIXED (order of two at the same y); the rest compared the same |
| addBunnies:3229 on arrival, not Farm or Desert, bush, 5-11 tiles | AddBunnies | MATCH |
| Rabbit.cs: frame 54, winter 74; runs 6 px a tick once in view (isOnScreen -32) | Rabbit | MATCH |
| addButterflies:3274 spring and summer before 15:00 (summer: fireflies when dark), chance x 1.5 up to 0.8, 40% for each more within 2 tiles | AddButterflies | MATCH |
| Butterfly.cs: spring 128 / 148 (+ 0, 4, 8), summer 160 / 180 (+ 0, 3, 6), flap 45-79 ms, pause 195-205 ms | Butterfly | MATCH |
| Firefly.cs: drift by 0.1 a tick, light type 4, radius 0.4-0.5, purple x 0.8 at its position | Green light of our own strength, 2 px off | FIXED (WorldLightSource) |
| addBirdies:3301 before 15:00, not summer, Desert, Railroad, Farm; 1-3 birds on a clear 5 x 5; spring 25, fall 45 | AddBirdies | MATCH |
| Birdie.cs: 1-4 pecks ("shiny4"), hop, walk, sleep, off at 4 tiles (85% "SpringBirds"), 6 px and 2 px a tick | Birdie | MATCH |
| Critter.cs draw: layer y / 10000 + x / 100000, shadow under the feet at (y - 1) | x left out, shadow sorted by the body | FIXED |
| Distance to a farmer: Farmer.Position and tile of the feet | Measured from the middle of the body | FIXED (StandingPosition; the known bug) |
| Every farmer on the map frightens them (Utility.isThereAFarmerOrCharacterWithinDistance), also villagers | Other players from their middle | FIXED (RemotePlayerPuppet.StandingPosition, villagers and pet) |
| addFrog:3355 rain, not winter, 3 picks, water with water above and no "Passable" tile over it, first dry tile within 10; Forest, Mountain | A building tile on the water was refused | FIXED |
| Frog.cs: leaps at 6 tiles, "croak" 1%, "dropItemInWater" with a splash | Frog | MATCH |
| Beach.cs:262 gulls 0-5 in a cluster below row 12, half of those on water left out; Seagull.cs: off at 4 tiles (25% "seagulls"), ripple 0.5% | AddSeagulls, Seagull | MATCH |
| BoatTunnel.cs:500 CrabCritter 10% each at (128,640) and (576,672), off at 7 tiles | CrabCritter | MATCH |
| Owl.cs: frames 83-86 at 100 ms, down 0.2 and right 0.05 px a ms, less 0.15 of the view's movement, MediumBlue | Owl | MATCH |
| Crow.cs on the tile of each crop eaten: 1-4 pecks, hops, sleeps, may leave by itself, off at 4 tiles of any farmer (85% "crow") | Only pecked and flew from the own farmer; no hop, sleep or shadow; frames of 40 ms at any frame rate | FIXED (AmbientCritters.Crow in place of FarmCrow) |
| Caroline's sunroom: butterflies kept in the room, 50% for each more | ResetLocalState | MATCH |
| Tree.shake: 1% in spring and summer for butterflies, 80% for each more | ShakeTreeButterflies | MATCH |
| Event start, change of map, new day: list cleared | Clear | MATCH |
| Birdies 125 / 135 and OverheadParrot after "Farm_Eternal" (perfection) | - | LEFT (perfection cannot be reached here) |
| Ginger Island critters, SandDuggy, CalderaMonkey, parrots, SuspensionBridge | - | LEFT (the island does not exist) |
| EmilysParrot, SebsFrogs | - | LEFT (event 463391 has no script here; no spouse rooms) |
| PerchingBirds and butterflies of the movie theater | - | LEFT (the theater cannot be entered) |

**Weather**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Game1.cs:5677 rain: 70 drops, a step every 70 ms by (i x 8 / 70 - 16, 32 - i x 8 / 70), 10% splash of 4 frames, then a new place | WorldRainView | MATCH |
| Game1.cs:6110 drops move with the view and wrap at 64 px | Same | MATCH |
| Game1.cs:15308 rain and snow drawn before the lightmap: the night darkens them | Unlit, bright at night | FIXED (lit material, ScreenEffects.WeatherOrder) |
| Rain: Color.Blue x 0.2 over the view outdoors, after the lightmap | None | FIXED (ScreenEffects) |
| Game1.cs:5672 snow: 64 px cells, Cursors (368 + 16 i, 192), 1200 ms, moves with the view | Same | MATCH |
| No rain, snow or leaves over the Desert, indoors or in the mines | Same | MATCH |
| Game1.cs:6223 leaves: Next(16, 64), spring petals, fall leaves, winter flakes; WeatherDebris.update and its 3x frames | WeatherDebrisField | MATCH (step by step) |
| The same leaves all day | New ones at each change of map | FIXED |
| updateDebrisWeatherForMovement: one edge at a time, 64 + 16 px | Upper edge at 64 | FIXED |
| Off the edge they come back only when no fade runs | Always | FIXED |
| Gusts in fall: 0.1% a tick, x 1.02 up to -5, 0.7% to stop; globalWind back by 0.015 | Same | MATCH |
| "wind" plays with a gust, Volume and Frequency = -globalWind x 20, stops at -0.5 | Silent | FIXED (WindSound); its curves: MISSING-DATA |
| Summer has no windy days (green leaves only in the Woods) | Same | MATCH |
| Woods.cs: 25-99 specks of light and as many leaves, none in rain, no leaves in winter or an event | Missing | FIXED (WorldRainView.Debris) |
| Festival days: the weather of the day is sunny | Weather from the server | MATCH |
| Rain in night scenes (WorldChangeEvent) | WorldRainView.CutsceneRain | FIXED |
| MineShaft fog 206-300: 0.01 a tick, (640,0,64,64) x 4 drifting, colour by area, "bugLevelLoop", music stops | Missing | FIXED (HazeView) |
| Sewer.cs:172 steam (200,255,200) x 0.75, up 0.1 px a ms | Missing | FIXED (HazeView) |
| BathHousePool.cs:80 steam, white x 0.8 | Code ready in HazeView | LEFT (the baths' map is not built here) |
| Game1.makeCelebrationWeatherDebris:13406 | - | LEFT (called by nothing but the debug command "end") |
| Summit: weather and clouds of its own | - | LEFT (the map cannot be reached) |

**Lightning**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Utility.cs:4223 rolled once for all with luck and rods, every ten minutes, before 24:00 | Each game rolled its own flash; a rod filled at night did not match | FIXED (server: LightningReport.cs, the rolls of the day in the snapshot) |
| Farm.cs:1780 big flash 0.5-1.5, "thunder" at once, outdoors, not Desert, only in a storm | Same values, but shown at other times to each player | FIXED (all see the strike of the same ten minutes) |
| Small flash 10% of the rest, 50% a second flash 0.3-1.3 after 500-1000 ms, "thunder_small" after 500-1500 ms | Same; the 10% is each player's own | MATCH |
| Game1.cs:15219 white x min(1, flashAlpha), - 0.1 a tick; option for flashes | Second flash kept the greater of the two; drawn over the HUD | FIXED (ScreenEffects.Flash) |
| Utility.drawLightningBolt: Cursors (644,1078,37,57) x 4 up to the top, 200 ms late, fades 0.025 a tick, light 2 | Missing | FIXED (LightningFlashView.Bolt), only for who is on the Farm |
| Rod struck: shakes 1000 ms, holds a Battery Pack until the morning | Filled only at night | FIXED (PlacedObjectsView.StrikeRod shows it; the item is the server's) |
| performLightningUpdate:4258 crop, tree or fruit tree struck by day: bolt there, burst 362 | Flash and thunder only; the damage is settled at night | LEFT (the list of targets is `LightningTargets.cs` of the other branch) |
| overnightLightning:4309 | FruitTrees.StrikeFruitTrees | MATCH |
| Object.cs:2838 Rain Totem: "thunder", screen glow (SlateBlue, 0.6), clouds, "rainsound" after 2 s | screenGlowOnce with its own rates | FIXED (ScreenEffects.Glow) |

**Water**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| 2GameLocation.cs:2195 frame + 1 every 200 ms, 10 frames; Farm 0.1 px a tick, others (sin(ms / 1000) + 1) x 0.15; flips at 64 | MapWaterView.Update | MATCH |
| drawWaterTile:11100 two strips 2064 / 2192 in a chessboard, cut at the upper and lower shore | UpdateMesh | MATCH |
| waterColor 4422: spring (120,200,255), summer (60,240,255), fall (255,130,200), winter (130,80,255), all x 0.5 | Right colours at 0.2-0.28 | FIXED (shader takes the original's strength) |
| Beach.cs:247 green x 0.4 on summer 12-14 | Missing | FIXED |
| Sewer.cs:209 LimeGreen x 0.75 | Season colour | FIXED |
| MineShaft.cs:2524 (50,100,200) x 0.5, lava red x 0.8 on 80-120 | Season colour | FIXED |
| Hour of the day, Desert, Witch's swamp, night market: no colour of their own, only the light | Same | MATCH |
| Waterfalls: animated tiles of the maps | Tile animations | MATCH |
| Fish splash (temporarySprite row 51, 10 x 80 ms, looping) | Same | MATCH |
| 2GameLocation.cs fishSplashAnimation: 2% a tick a faint ripple of random size | Missing | FIXED (FishSplashSpot) |
| Ore panning sparkle (orePanPoint) | - | LEFT (panning does not exist here; the pan is only sold) |
| Volcano, Caldera, Island cave water | - | LEFT (the island does not exist) |

**The train and what the places do**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| Railroad.cs:171 DayUpdate: 20% of days, Next(900, 1800), only once the Railroad is open, not on a festival | Missing | FIXED (server RailroadTrain.cs, same for all players) |
| setTrainComing(15000): message and "distantTrain" for all outdoors; "trainWhistle" and the train after 15 s; "trainLoop" in and out | Missing | FIXED (TrainView) |
| Train.cs, TrainCar.cs: kind, 8-24 cars, colours, decals, loads, speed, wheels, smoke, shaking, hits a farmer (20 damage, thrown 8 px a tick), blocks the way | Missing | FIXED (TrainView) |
| Things fall from open cars by their load | Missing | FIXED (server rolls and caps them) |
| Mountain.cs:27 rocks before the Railroad until the earthquake, (640,1453) or in spring (640,2176), 4 x 5 tiles, solid | Only the refusal at the exit | FIXED (RailroadRubble) |
| Mountain.cs landslide, its miner, his hammer and pile | Shadow missing | FIXED (MineEntranceBlock) |
| Farm.cs:1811 chimney every 500 ms while a fire burns | Missing | FIXED (PlaceAmbience); the lit fire is known for the session only |
| Forest.cs:306 chimneys of Marnie and the cart, Wizard's; lights off at 20:00 | Missing | FIXED |
| Desert.cs trader: animations, chimney, camel, lamps when dark, "camel" when petted | A still picture | FIXED |
| Town.cs:605, BusStop.cs:146, Mountain.cs:182 minecart steam when repaired | Missing | FIXED |
| Clint's machine every ten minutes by day; Trash Bear in Town | Missing | FIXED |
| Town garbage cans: lid flies, open can, 5 scraps, dust | Shake only | FIXED (TrashCanLid) |
| Shadow Guy's tracks in winter; visitors of the broken capsule 1% at night; sea monster 1e-6 a tick | Missing | FIXED |
| Woods statue flames 16 at their places; bats' cave eyes; Grandpa's candles | Fewer, or still pictures | FIXED (SecretsView, FarmCaveView, MilestoneWorldView) |
| Object smoke, kiln, furnace, cookout: puffs over the Front layer | Behind roofs | FIXED (MachineEffects) |
| Leaves falling from shaken and felled trees | Module 3 | MATCH |
| Footstep dust and snow prints: frames, fade, random height | Dust at a fixed height | FIXED (FootstepEffects) |
| TemporaryAnimatedSprite: motion before acceleration, alphaFadeFade, xStop / yStop, shake | Acceleration first, rest missing | FIXED (WorldSprite) |
| Cabins' chimneys, Wicked Statue light, Butterfly Hutch, ScienceHouse and SeedShop signs of the island visit, BoatTunnel's boat | - | LEFT (cabins, wilderness farm, the hutch and the island do not exist here) |

**Screen effects**

| Original (file:line, value/branch) | Ours | Verdict |
|---|---|---|
| ScreenFade.cs:56 warps: 0.0019 a ms from 0 to 1.1 and back | 250 ms and a hold of 50 | FIXED (LocationManager.FadeScreen) |
| ScreenFade.cs:88 GlobalFade 0.02 a tick or the speed given | Same in events and menus | MATCH |
| Game1.cs:5534 screenGlow: held by its rate to its maximum, else 0.03 up to 0.6 and 0.01 down | Glows of our own in each place | FIXED (ScreenEffects.Glow for the totems, stardrop, statue, community center, death, events) |
| GameLocation.LightLevel: lamp out before 20:00, dark for 600 ms, then the sleep | Missing | FIXED (NetworkPlayerController.Night) |
| Death outside the mines: Hospital (20,12) | Farm house or mine | FIXED |
| Viewport shake of hits and stamina | Module 24 | MATCH |
| ScreenSwipe.cs (bundles) | JunimoNoteMenu | MATCH |
| SparklingText.cs: duration, amplitude, sparks; fishing "Perfect!" and the save line | Plain text | FIXED (FishingHud, NightResultsMenu) |
| Game1.newLevelSparklingTexts | - | LEFT (nothing in the original ever adds to it) |

**Performance and leaks**

| Point | Ours | Verdict |
|---|---|---|
| One path a kind of weather | Rain and snow in WorldRainView, leaves in WeatherDebrisField, clouds of mist in HazeView, washes in ScreenEffects | FIXED (leaves and flash had their own) |
| No sprites made or destroyed on changing maps | Sprites from AtlasSprites (shared), renderers kept and switched | FIXED (rain, snow and leaves cut and destroyed theirs) |
| No allocations each frame | Leaves are structs in an array; lights and rings found only on events, not each frame | FIXED (critters look for villagers every 200 ms and only when there are critters) |
| Everything cleared on changing maps | Critters, fires, train, steam, animations are children of the map or cleared by Clear | MATCH |

MISSING-DATA: the XACT curves of the variables Volume and Frequency of "wind", "trainLoop", "distantTrain" and "bugLevelLoop" (used: volume straight from 0 to 100, pitch unchanged).

Handed to module 30: "seagulls" 0.3% a tick on the Beach, "cavedrip" in sewer and mines, the ambient sounds of places (AmbientLocationSounds).

VISUAL-CHECK (not seen running): brightness of the lights against the original's evening, water strength in each season, fog of a dark mine floor and steam of the sewer, train on its track, bolt over a lightning rod, rain and snow at night, lid of the garbage can.
