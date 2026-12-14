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

| # | Module | Original files | Our files (filled by the agent) | Status |
|---|---|---|---|---|
| 1 | Crops: growth, regrowth, seasons, giant crops, harvest quality, fertilizer, watering | Crop.cs, TerrainFeatures/HoeDirt.cs, Objects/Object.cs (seeds, fertilizer) | server: CropRules.cs (new), GameStateEndpoints.Farming.cs, FarmLand.cs, GameStateEndpoints.cs (overnight), SeasonWither.cs, GiantCropsCrows.cs, MillJunimo.cs, Items/ObjectItemIds.cs; data: Assets/Resources/DailyEvents/Calendar.json (crops), DailyEventCalendar.cs; client: DailyEventAssets.cs, CropDefinition.cs, CropPlot.cs, PlayerFarmingInteractor.cs, NetworkPlayerController.ItemUse.cs, PlacedObjectsView.cs, CharacterMotor.cs, OnlineGameSnapshot.cs, OnlineGameState.Farm.cs; admin: AdminFarm.cs (forced night event); tests: CropParityTests.cs, FarmDebrisTests.cs | DONE (2026-12-14): 11 matched / 31 fixed / 9 left / 9 visual |
| 2 | Farming tools: hoe, watering can, axe, pickaxe, scythe, charge levels, energy cost, upgrade areas | Tools/Hoe.cs, WateringCan.cs, Axe.cs, Pickaxe.cs, MeleeWeapon.cs (scythe), Tool.cs, Farmer.cs (stamina) | | TODO |
| 3 | Trees, fruit trees, stumps, rocks, weeds, debris, resource drops | TerrainFeatures/Tree.cs, FruitTree.cs, ResourceClump.cs, Objects/Object.cs (stone/weeds), Debris.cs, Game1.createRadialDebris | | TODO |
| 4 | Farm animals: buying, mood, happiness, friendship, produce, quality, aging, coop/barn, auto-feed, petting | FarmAnimals/FarmAnimal.cs, Buildings/Coop.cs, Barn.cs, AnimalHouse location | | TODO |
| 5 | Pets and horse | Characters/Pet.cs, Cat.cs, Dog.cs, Horse.cs | | TODO |
| 6 | Fishing: rod, bait, tackle, cast, bite timing, fish choice, treasure, minigame | Tools/FishingRod.cs, Menus/BobberBar.cs, Locations/GameLocation.getFish, Data/Fish use | | TODO |
| 7 | Mines: floor generation, stones/ores/gems, ladders, monsters per floor, treasure chests, elevator | Locations/MineShaft.cs | | TODO |
| 8 | Monsters: stats, movement, attacks, drops, XP, hit/death | Monsters/*.cs | | TODO |
| 9 | Combat: weapons, damage, crit, defense, knockback, rings, slingshot | Tools/MeleeWeapon.cs, Slingshot.cs, Farmer.takeDamage, Objects/Ring.cs | | TODO |
| 10 | Skills, XP, levels, professions | Farmer.cs (gainExperience, professions), Menus/LevelUpMenu.cs | | TODO |
| 11 | NPC gifts, friendship, birthdays, decay, hearts | NPC.cs (receiveGift, tryToReceiveActiveObject), Farmer.resetFriendshipsForNewDay, Friendship.cs | | TODO |
| 12 | NPC schedules and pathing | NPC.cs (schedule parsing), PathFindController.cs, SchedulePathDescription.cs | | TODO |
| 13 | NPC dialogue selection | NPC.cs (dialogue keys), Dialogue.cs | | TODO |
| 14 | Shops, prices, stock rules | Utility.cs (getShopStock etc.), Menus/ShopMenu.cs, Locations/SeedShop.cs etc. | | TODO |
| 15 | Shipping, sell prices, professions price multipliers | Objects/Object.cs (sellToStorePrice), Farm shipping, Game1 newDay shipping | | TODO |
| 16 | Machines and artisan goods | Objects/Object.cs (performObjectDropInAction, minutesElapsed, DayUpdate), Cask.cs | | TODO |
| 17 | Crafting and cooking recipes | CraftingRecipe.cs, Menus/CraftingPage.cs | | TODO |
| 18 | Day cycle: time, pass-out, sleep, new day order, weather, luck | Game1.cs (newDayAfterFade, performTenMinuteClockUpdate), Farmer.cs | | TODO |
| 19 | Buildings: Robin construction, upgrades, house, cellar | BluePrint.cs, Buildings/*.cs, Locations/FarmHouse.cs | | TODO |
| 20 | Community Center bundles and Joja | Menus/JunimoNoteMenu.cs, Bundle*, Locations/CommunityCenter.cs, JojaMart | | TODO |
| 21 | Museum and collections | Locations/LibraryMuseum.cs, Menus/CollectionsPage.cs | | TODO |
| 22 | Quests and special orders | Quests/*.cs, SpecialOrder.cs | | TODO |
| 23 | Player rendering and animation | FarmerRenderer.cs, FarmerSprite.cs | | TODO |
| 24 | HUD: clock, money, energy/health, toolbar, buffs, messages | Menus/DayTimeMoneyBox.cs, Toolbar.cs, BuffsDisplay.cs, HUDMessage.cs, Game1 draw | | TODO |
| 25 | Menus: inventory, tooltips, social, map, options, collections | Menus/*.cs | | TODO |
| 26 | Dialogue box and portraits | Menus/DialogueBox.cs | | TODO |
| 27 | Festivals and events | Event.cs, Events/*.cs | | TODO |
| 28 | Critters, weather visuals, lighting | BellsAndWhistles/*.cs, WeatherDebris.cs, RainDrop.cs, Game1 lighting | | TODO |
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
