# Farm feature tasks (one agent each)

Launch prompt for every task (model: opus; at most 5 agents at the same time):

> First read d:\DoAn\DoAN\tools\agents\BRIEF.md completely and follow it. Your agent name: <name>.
> <the task text below>

## 1. fruit-trees
FRUIT TREES, end to end, faithful to 1.5. Pierre sells the six saplings (ids like "cherry_sapling",
objects 628-633) but they cannot be planted. Planting (Object.canBePlacedHere / placementAction for
saplings; FruitTree rules): Farm and anywhere inside the Greenhouse incl. edges, not on tilled soil, the
8 surrounding tiles free (no adjacent tree/object/building); consume the sapling; persist server-side.
Growth (GalaxyPlay/TerrainFeatures/FruitTree.cs): 28 days, stages and sprites from
Content/TileSheets/fruitTrees.png (Data/FruitTrees.json is intact); growth stops when surroundings get
blocked. Fruiting: mature + in season (any season in the Greenhouse) one fruit a day up to 3, drawn on
the tree; quality rises each year after maturity (silver/gold/iridium per the code). Harvest with the
action button (shake, sounds as original). Axe chopping: health/stump/wood as performToolAction;
seasonal visuals. Lightning optional. Backend new files + one-line morning hook; client view drawing
trees from the snapshot, interaction, trunk colliders. Tests: FruitTreeTests.cs.

## 2. giant-crops-crows
GIANT CROPS + CROWS + SCARECROWS (GiantCrop.cs, HoeDirt.cs, Crop.cs, Farm.addCrows, Object.cs
scarecrow). Giant crops: fully grown cauliflower/melon/pumpkin filling 3x3 on the Farm (not greenhouse)
merge overnight with the original chance into one 3x3 clump needing the axe (health as original),
dropping 15-21 of the crop; sprites from the sheet GiantCrop.cs uses; collider. Crows: Farm.addCrows each
morning with the original formula/maximum, unprotected crops eaten; crows drawn if feasible. Scarecrows
(big craftable 8, Deluxe/Rarecrows if in 1.5): crafting availability, placing on the farm, radius 8
(Deluxe 16, check), "crows scared" count if original. Crops data is stripped: use backend crop code and
the decompile. Tests: GiantCropCrowTests.cs.

## 3. machines-a
Bee House (10: outdoors, honey every 4 days except winter, flavour from nearest grown flower within 5
tiles via Utility.findCloseFlower, Wild Honey otherwise), Worm Bin (154: daily bait, exact numbers from
code), Crystalarium (21: replicate a gem/mineral forever on the original timer), Lightning Rod (9) +
storms (strikes on the Farm per original; a rod hit gives a Battery Pack 787 next day; crops hit only
if original; skip fruit trees). Check existing weather (backend WeatherForDay/FarmWeather, client
FarmWeather/WorldRainView); add storm handling minimally if missing. Machines are data driven
(Assets/Resources/Data/Artisan.json, PlacedObjects.cs, PlacedObjectsView.cs, ArtisanData.cs).
Crafting availability as original. Tests: MachinesATests.cs.

## 4. house-cellar
HOUSE UPGRADES 2 AND 3, CELLAR, CASKS. Today only level 1 exists: backend Progress.HouseUpgradeDay
(Robin in GameStateEndpoints.Services.cs, 3 days), client LocationManager.GetOrCreateLocation picks
prefab FarmHouse1; FarmHouseFurnishings.cs (lvl1: double bed 21,3, the rest +6); backend
GameStateEndpoints.Inventory.cs ShiftHouseForUpgrade (+6) and ValidChestTile. Add levels 2 and 3 at
Robin (original prices/materials/days), generalise HouseUpgradeDay into a level (old saves = level 1),
moveObjectsForHouseUpgrade/setMapForUpgradeLevel shifts for 1->2 and 2->3 server-side and for starter
furniture, bed/entry per level, the cellar (stairs, prefabs exist), Cask 163 only in the cellar with
Cask.cs aging rates and quality thresholds, early removal at current quality. Do not touch cooking.
Tests: HouseCellarTests.cs.

## 5. cooking
COOKING IN THE KITCHEN. FarmHouse1+ kitchen stove opens the cooking menu (FarmHouse.cs checkAction
"kitchen", CraftingPage cooking=true), fridge (FarmHouse.fridge chest). IMGUI Stardew-style menu
(see GameMenuPagesUI crafting page): known recipes, ingredients from backpack AND fridge, hover
ingredients/buffs, click cooks one. Data/CookingRecipes.json intact; backend CookingRecipeBook.cs
exists: add a cook endpoint (known recipe, ingredients from backpack+fridge, dish given, Cooking
collection/stats), fridge storage (reuse chest system: ChestActions.cs, PlacedChestUI/FarmhouseChests).
Learning: starting recipe(s), Queen of Sauce TV (InteractableTV.cs), friendship mail if simple, Gus
recipes optional. Do not change house upgrades. Tests: CookingTests.cs.

## 6. mill-junimo
MILL, WELL, JUNIMO HUT (Mill.cs, JunimoHut.cs, JunimoHarvester.cs, Building.cs, CarpenterMenu/BluePrint).
Mill at Robin (original cost/days): Wheat->Wheat Flour, Beet->Sugar, Unmilled Rice->Rice overnight,
output box; Content/Buildings/Mill.png (sails if simple). Well at Robin: refills the watering can.
Junimo Hut: placed by the Wizard menu (agent obelisks-totems) as building kind "JunimoHut"; YOU make it
work: Junimos harvest ready crops within radius 8 into the hut chest (not rain/winter, original limits),
chest opens from the door, optional Junimo sprites. Buildings: backend FarmRanch.cs, client
FarmRanchView.cs/FarmRanchAssets.cs/NpcShop.Carpenter.cs (others add entries too: small, data-driven
edits). Tests: MillJunimoTests.cs.

## 7. stable-horse
STABLE + HORSE (Stable.cs, Horse.cs, Farmer mount/dismount, FarmerRenderer riding). Stable at Robin
(original cost/days); horse appears, named on first interaction (NamingWidgets/ShowTextEntry like the
pet); mount/dismount with the action button, original speed bonus, can't enter buildings (waits outside),
follows outdoor warps while ridden, back to the stable overnight; Content/Animals/horse.png frames,
seated farmer; multiplayer visibility if reasonable; persist stable/name/position. Robin menu shared
(small edits). Tests: StableHorseTests.cs.

## 8. slime-hutch
SLIME HUTCH (SlimeHutch.cs, GreenSlime.cs, Object.cs 156 Slime Incubator / 158 Slime Egg-Press,
slime ball 56). Robin: 10,000g, 500 stone, 10 refined quartz, 1 iridium bar; interior prefab
Assets/Prefabs/Maps/Farm/Interiors/SlimeHutch entered like coops/barns; water troughs (watering can,
empty overnight, slime balls when watered); slimes from the incubator (colour per egg), wandering,
capacity 20, original damage behaviour; egg-press 100 slime -> egg; slime ball drops. Reuse slime
visuals from MineMonsterInstance. Robin menu shared (small edits). Tests: SlimeHutchTests.cs.

## 9. fish-pond
FISH POND (FishPond.cs, JumpingFish.cs, PondFishSilhouette.cs, pond query menu). Robin: 5,000g, 200
stone, 5 seaweed, 5 green algae, 2 days; 5x5, Content/Buildings/Fish Pond.png. Put a fish in, population
grows per spawn time, capacity 3 raised by population-gate item quests (FishPondData stripped: derive a
faithful table from the decompile, document it), daily produce (roe/special), fishing removes one,
empty pond, water colour, silhouettes/jumping fish. Fishing code: Runtime/Fishing/*,
GameStateEndpoints.Fishing.cs. Robin menu shared. Tests: FishPondTests.cs.

## 10. crab-pots
CRAB POTS (CrabPot.cs, Object.cs, Mariner 10 / Luremaster 11). Recipe (Fishing 3) and Willy stock if
original; place on water next to land on any outdoor map (WaterDetector/MapWaterMask/FishingWater);
bait; daily catch per CrabPot.DayUpdate (ocean: lobster, crab, shrimp, clam, cockle, mussel, oyster;
fresh: crayfish, snail, periwinkle; trash unless Mariner; Luremaster no bait); collect with fishing XP;
pick up when empty; bobbing pot and ready item visuals. Placed objects system (small shared edits).
Tests: CrabPotTests.cs.

## 11. coop-barn-equipment
INCUBATOR (101; Big/Deluxe Coop; white/brown/large -> chicken, duck egg -> duck, void -> void chicken,
dinosaur -> dinosaur; original time, Coopmaster halves; naming like bought animals; needs room),
AUTO-GRABBER (165: collects products each morning), HEATER (104: no winter mood loss). Integrate with
existing coop/barn levels (FarmRanch.cs, FarmAnimals.cs, FarmRanchView.cs, FarmAnimalActor.cs,
OnlineGameState.Ranch.cs, NpcShop.Animals.cs). Tests: CoopBarnEquipmentTests.cs.

## 12. obelisks-totems
WIZARD BUILDING MENU (WizardHouse book, magical CarpenterMenu: instant): Earth/Water/Desert Obelisk,
Junimo Hut (place only, kind "JunimoHut"; behaviour by mill-junimo), Gold Clock; original prices and
conditions (simplest faithful condition if the Magic Ink quest is missing). Obelisks warp to
Mountain/Beach/Desert; Gold Clock stops overnight farm debris if simple. Totems: recipes (Foraging
levels), Warp Totems Farm 688 / Mountain 689 / Beach 690 / Desert 261 with original effect/sound, Rain
Totem 681 makes tomorrow rainy (not festival days). LocationManager.WarpFarmer; weather WeatherForDay/
AdminWeather/FarmWeather. Tests: WizardBuildingsTotemsTests.cs.

## 13. farm-critters (client only)
AMBIENT CRITTERS (BellsAndWhistles/*: Birdie, Butterfly, Seagull, Squirrel, Rabbit, Firefly, Frog,
Woodpecker, Owl, Cloud, CrabCritter, Crow as ambience; GameLocation.addCritters & co. + map overrides):
original seasonal/time/weather spawn rules, Content/TileSheets/critters.png frames, flee behaviour,
fireflies glowing on summer nights, summer cloud shadows, original sounds only. Per player, no
collisions, cleaned up on LocationManager.LocationChanged. New files (e.g. Runtime/Critters/*), one hook.
Only check_client.sh needed.
