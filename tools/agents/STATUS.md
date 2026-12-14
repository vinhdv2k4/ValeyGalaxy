# Farm features: handoff status (read this first in a new session)

Last updated: 2026-12-05 (all farm tasks done or skipped; backend 193/193)

## How the work is run
- 13 farm tasks, specs in `tools/agents/TASKS.md`; every agent first reads `tools/agents/BRIEF.md`.
- Run ONE agent at a time (user's rule: 13 at once, then 5 at once, ran out of tokens). Model: opus (user's choice).
  Stopped agents keep their transcript: resume them with SendMessage instead of starting new ones.
- All agents share the working tree (346+ uncommitted files, so no worktrees). Build/test only with
  `tools/agents/check_client.sh <name>` and `tools/agents/test_backend.sh <name> [filter]`.
- After each batch the lead: runs check_client.sh + full test_backend.sh, fixes conflicts, restarts
  the backend (port 5055: stop the listener, `cd Backend/GameBackend && dotnet run --launch-profile GameBackend`),
  updates this file.
- UnityMCP was not connecting; client compile is checked with check_client.sh instead.

## Task status
| # | Task | Status |
|---|------|--------|
| 1 | fruit-trees | DONE (+lead fixes: lightning on storm days -> coal 4 days via StrikeFruitTrees in FruitTrees.cs [rods/crops hits left for machines-a]; bombs hit trees (ExplodeFruitTrees, hook in PlacedObjects.ThrowBomb); full bag -> FruitTreeDrops on the ground, auto pickup, cleared overnight). FruitTreeTests 5 |
| 2 | giant-crops-crows | DONE incl. follow-ups: giant crop full bag -> ground drops (FruitTreeDrops), Dwarf shop stock (Rarecrow #6), scarecrow crow count kept on pickup (CarriedScarecrowCrows), Rarecrow Society letter in the mailbox. Missing only where the place doesn't exist: Casino (#3), Traveling Cart (#4), Night Market magic boat (#7/#8). GiantCropCrowTests 10 |
| 3 | machines-a | DONE: bee house honey by nearest flower (5 tiles), winter stop; worm bin 2-5 bait; crystalarium copies gems forever, ejects gem on pickup; lightning rods -> Battery Pack, lightning kills crops (in StrikeFruitTrees, computed next morning); day machines finish at 6:00. Missing: real-time strikes, bolt drawing at target, gem/full-honey sprites. MachinesATests 5. Backend 136/136, client compiles. |
| 4 | house-cellar | DONE: Robin upgrades 1-3 (10k+450 wood, 50k+150 hardwood, 100k), HouseLevelBase, shifts 0->1 (+6,0), 1->2 (+18,+19); lvl 3 cellar overlay + warp, 33 casks, cask aging (Cask.cs). Stopgap replaced (HouseCellar.cs). Not visually checked in Unity. Missing: fairy dust, marriage map, cabin cellars. HouseCellarTests 3. Backend 139/139. |
| 5 | cooking | DONE: kitchen (house lvl 1+) cooking menu, fridge as chest Location "Fridge", /api/game/cook, achievements, Queen of Sauce TV recipes (schedule from memory, unverified), collection counts. Missing: item on cursor, Qi seasoning, mini-fridge, friendship recipe letters, Gus recipe shop. CookingTests 5. Backend 144/144. |
| 6 | mill-junimo | DONE: Mill (Robin, hopper, overnight flour/rice/sugar, output chest), Well (refills can), Junimo Hut (kind "JunimoHut", Robin refuses it -> obelisks-totems must place it via Wizard: Level 0, TargetLevel 1, ReadyDay today), junimos harvest radius 8 into hut chest. Follow-up: JunimoPathfinder (PathFindController port), noHarvest toggle (/api/game/junimo/toggle), gem colours (tag table from memory), hopper has no UI like 1.5; idle anims + jumps as JunimoHarvester; tea bushes skipped (user); gem tag data not in repo; junimos per-owner farm so no sync needed. MillJunimoTests 4. Backend 148/148. |
| 7 | stable-horse | DONE: Robin stable (1 per farm, paint), horse naming/hat/riding/gate squeeze/warp offset/auto-dismount/morning return, horse flute (no source: Qi shop absent; admin gives it), parked horses in shared maps + flute broadcast, WorldAnnouncements toasts, admin stable button. StableHorseTests 8. Backend 163/163. |
| 8 | slime-hutch | SKIPPED (user, 2026-12-02) |
| 9 | fish-pond | DONE: Robin pond, stocking, spawn/capacity gates 4/6/8/10, roe (tinted, aged roe/caviar), fishing in pond, PondQueryMenu + personality lines, signs, water colours, ripples, thrown arcs, FullCrabPond Willy pearl, admin buttons. FishPondData reconstructed from memory (repo file empty). Material match by item index (object_152 = fish_152). FishPondTests 8. Backend 171/171. |
| 10 | crab-pots | SKIPPED (user, 2026-12-02) |
| 11 | coop-barn-equipment | DONE (incubators, ostrich incubator [admin only], auto-grabber overnight only, heater per-species drain, auto-petter, hay hopper, deluxe feeding, upgrade shifts, mayo/loom rules, professions, admin section). Backend 187/187. |
| 12 | obelisks-totems | DONE (2026-12-05, agent a118f833374ba5db5). Backend (WizardBuildings.cs: /wizard/build at book WizardHouse (2,13) needs Magic Ink flag "hasPickedUpMagicInk" (/wizard/magic-ink at WitchHut 4,11), instant Level 0->1 ReadyDay today; plans EarthObelisk/WaterObelisk/DesertObelisk/GoldClock + JunimoHut fiber fix in RanchShop.json, textures in FarmRanchAssets.asset; Robin refuses them, move/demolish also from the book; Gold Clock gates spawnWeedsAndStones (FarmDebris*.cs); /totem/use consumes, Rain Totem -> WeatherOverrides tomorrow w/ getWeatherModificationsForDate, festival eve no-op; admin wizard_*; fixed RanchSiteError treating two door-less buildings as colliding (NoDoorstep==NoDoorstep). WizardBuildingsTotemsTests 4 pass). Client DONE: WizardMagic.cs (book/ink/obelisk clicks, magical construction rise+sparkles, obelisk & totem warp sequences, rain totem clouds, Gold Clock hands, WitchHut ink tile 113), NpcShop.Wizard.cs (magical CarpenterMenu: blue/gold, 5 blueprints, no paint, instant), AdminPanel.Wizard.cs; hooks in ItemUse/NetworkPlayerController/FarmRanchView, DailyEventPlayer.AtFestival. Missing (not in repo): Magic Ink quest chain (Dark Talisman/goblin) -> ink picked straight from WitchHut; Island Obelisk (no island); fence decay/perfection don't exist; Strings texts -> own Vietnamese. Totems unusable while riding (HorseRider takes the use button). Lead: restart backend, open Unity to import obelisk/clock textures. Client compiles, backend 191/191. |
| 13 | farm-critters | DONE (2026-12-05, agent a9b8a89f40f49b99e, client only). Runtime/Critters/{CritterWorld,Critter,CritterKinds}.cs, self-bootstrapping (RuntimeInitializeOnLoadMethod), per player, no colliders, cleared on map change/new day/cutscene/festival. Ports GameLocation.tryToAddCritters (map-size chances, rain stop, 10/20 cap, on arrival + every 10 min at screen edges), addClouds (summer cloud shadows, Cursors 128,0,146,99), addBirdies (brown, blue in fall; not summer/Farm/Railroad/Desert; before 15:00), addButterflies (spring/summer before 15:00; fireflies on summer nights with a Light2D glow), addBunnies (from bushes, bush shakes), addSquirrels (from trees, climb + shake + 1% butterflies), addWoodpecker (not tree type 2), addOwl (night, 1%), Beach seagulls (walk/swim ripple/fly), Forest+Mountain addFrog (rain, leaps into water + splash), jumper frog 2% from cut weeds, Sunroom butterflies, BoatTunnel crabs (CrabCritter). Original critters.png frames, timings, flee rules, sounds. Hooks: NpcCatalog.shadowTexture (+NpcCatalog.asset line, LooseSprites/shadow GUID), FarmWeed.OnBreak 1 line. Skipped: Farm_Eternal green/red birds (no perfection tracking), island critters/parrots (island unreachable), Butterfly Hutch (furniture can't be placed). Client compiles. Follow-up DONE: squirrel shake = Tree.shake (FarmTree.ShakeFromUse: sway pi/128 + 66% 1-5 falling leaves) and server seed drop (Backend CritterShakes.cs POST /api/game/critters/tree-shake: player within 14 tiles, tree not stump/felled per NaturalResources, hasSeed 5%/day stable hash, once per tree per day in Progress.TreeSeedsShaken; 309/310/311, maple -> hazelnut 408 from fall 14) into FruitTreeDrops; rabbit bush shake = DailyEvents action "critter_forage" (same berry-season rules and daily bush key as player forage, sight radius 14, berries dropped on the ground) via DailyEventPlayer.CritterShookBush; FruitTreeView now draws/picks up ground drops on every outdoor map. CritterShakeTests 2; backend 193/193. Lead: restart backend. |

The first attempt (all 13 at once) stopped on the usage limit before changing any file.

After giant-crops-crows follow-ups: backend 131/131 tests pass, client compiles, backend restarted.

Admin test tab "Nông trại" (F1): Backend/GameBackend/AdminFarm.cs (/api/admin/farm), Runtime/Admin/AdminPanel.Farm.cs.

## Done earlier in this session (already in the working tree, tested)
- Slingshot reticle (64x64 Cursors tile 43); Stardew-style naming menu (NamingWidgets, RandomName);
  question box/notice box layout as DialogueBox; popups unified (no GUILayout fallback); TV economy menu
  Vietnamese + bid box.
- Farmhouse exterior was 1 tile too low (fixed). Pet adoption event at the door, on arrival only.
- Pet: PetActor (Cat/Dog behaviours, collider), indoors on rain/after 20:00, pet bowl (53,7) with
  watering + rain, petting once a day (+12, love at 1000), +6 for a full bowl, hearts on the character page.
- Monsters that walk have solid bodies (fliers don't). House upgrade lvl1: furniture kept (+6 shift),
  placed objects/chests shifted server-side.
- Farm cave: 6 mushroom boxes / bat fruit (CaveItems, CaveMorning), bats ambience, cave lighting,
  foraging XP for fruit; Demetrius event at the door on arrival.
- Backend tests: 116 passing at the end of that work.

## Bug fixes (not farm tasks)
- DONE seasonfix (agent af3a5bda15b0d0d6b, 2026-11-30; SeasonalMapView/SeasonalTextures, SeasonWither.cs, DailyEventPlayer.NightMarket.cs, NightMarketShops.cs, WinterStarScene.cs; backend 152/152): winter farm look + crops dying at season change, Night Market characters/shops broken, Winter Star main event not playing after talking to Lewis.
- Also done 2026-11-30: Crystalarium recipe removed; museum mineral50 reward -> Prismatic Shard; leaderboard top 10 win diamonds (LeaderRewards.DiamondsFor 10/7/5/3x3/1x4).
- 2026-12-01 seasonfix follow-ups DONE: night market full (cart stock limits, visuals, villagers, submarine), Winter Star gift picker, server-validated egg hunt, Luau/Grange/Ice main events, multi-season crops, monthly + nightly weeds/stones/grass (FarmDebris*.cs, FarmDebrisTiles.txt, marker grass adopted server-side). Impossible: winter25/summer11/winter8 scripts + Strings not in repo. Backend 155/155.
- DONE shops review incl. follow-ups (training rod, sewer grate, lost items per stack, Krobus/Dwarf verified; backend 180/180) (agent abe2aafa2114af7c4, started 2026-12-02; was queued after fish-pond, before coop-barn-equipment): review ALL town shops (Pierre, JojaMart, Blacksmith, Saloon, Carpenter, Ranch, Fish shop, Hospital, Wizard? , Adventurer guild, Krobus, Dwarf, Sandy/Oasis, Desert trader, Traveling cart, Bookseller? only 1.5) vs 1.5: stock by season/year/day, prices, opening hours/days, closed doors, special services (tool upgrade, geodes, Gus recipes, Clint, Marlon item recovery), and fix everything wrong/missing.
  - done: server stock for every shop (Backend/GameBackend/Shops/TownShops.cs): Pierre (seasons/year/day 15, Wed + festival closed, stocklist x1.5, shelf resale), Joja (x2.5/x2 member, closed after CC), Gus (dish of the day, recipes), Harvey, Sandy, Krobus (limits), Dwarf (needs canUnderstandDwarves), Desert trader (barter), Traveler (seed), Hat Mouse, ice cream, Marnie/Willy extras; sell categories per shop; Clint geodes (getTreasureFromGeode port, 275 troves).
  - done: Marlon item recovery (ItemsLostLastDeath on knockout, MarlonRecovery shop, mail next day /api/game/marlon/recovered-mail).
  - done client: all shops use server stock/buys/closed, barter UI, shelf buy, recipe names, keeper-at-counter rules + Robin/Marnie Tuesday notes, locked doors (festival, Pierre Wed) in Vietnamese, NpcShop.Places.cs (ice cream, sewer grates/ladder, Krobus, cart, Hat Mouse, desert trader, Dwarf sprites + colliders), Pierre stocklist hand-over.
  - check_client shops OK; test_backend shops 179/179.
  - round 2 done: Training Rod (rod_training 25g, level 1: no attachments, bigger bar < fishing 5, slower escape, smallest size); sewer grate opens once ("OpenedSewer", /api/game/sewer/open, openBox) then warps; lost items kept per stack (+ daily luck in loss chance); Krobus (31,17)/Dwarf (43,6) verified in Game1.loadForNewGame, no schedules; Marnie animals closed on festival days; hours/Joja/Clint/catalogue verified = 1.5. test_backend 180/180.
- DONE security audit (8 fixes: IP rate bucket, login lockout, 64KB body limit, auction name leak, shelf buyback earnings, land claim cap, safe names, prod error handler+headers, admin pw>=12; .dockerignore secret leak + missing files fixed; backend 205/205) (agent aed9f2a44ccb31e66, started 2026-12-05): authz/IDOR, input validation, cheat vectors, rate limits behind tunnel, production hygiene, sessions. Self-host via tools/server/start-server.ps1 + Backend/SELF_HOST_CLOUDFLARE.vi.md already done (server-url.txt, Database__UseSqlite, WAL).

## Whole-project review (2026-12-05)
- Phase 1a/1b DONE: all 131 client API calls have a server route with the right method; body fields match (only dynamic-route noise); GameSnapshot + nested DTOs and other JsonUtility responses match the client mirrors (only server-only fields missing: RanchAnimal.AutoPetted, ShopOffer extras in GuildResale). Baseline backend 205/205.
- Phase 1c DONE: item ids OK except monster loot: server /resources/collect rejected every Data/Monsters drop (slime, bat wing, bug meat, essences...) -> added MonsterLoot whitelist (limit 4/tile in mines) + test; WorldItemDrop retried forever on Vietnamese daily-cap errors -> now drops. Special floor rewards (weapons/boots/rings ring_xxx) still rejected server-side (left).
- Phase 1d DONE: overnight hooks order OK (independent; crops removed by crows/giant crops are EF-Deleted and later queries only touch them harmlessly). Fixed: shipping past the 999,999,999 cap returned an error and blocked the day from ever advancing -> clamp. Admin /day jump intentionally skips the overnight update (documented).
- Phase 1e DONE: no GetComponent??AddComponent; destroyed sprites never come from the AtlasSprites cache except SlingshotPullView (cache re-creates destroyed entries, safe); static events OK; mill bubble Resources.Load per frame -> cached. Not checked: coroutines on disabled objects (needs play mode).
- Phase 1f DONE: backend 0 warnings; client warnings only CS0649 on [SerializeField]/DTO fields, Spine obsolete APIs, 2 CS0108 + 1 CS0414 (noise). Nothing to fix.
- Phase 2 DONE (partial depth: Trading, Inventory/chests/craft, Cooking, MachinesA, FruitTrees, HouseCellar/casks, PlacedObjects, Wizard/totems, FishPond fishing, Leader rewards claim, player gifts, PlayerProgress FromJson). Fixed: FromJson now also ??= FarmPests and ItemsLostLastDeath. Noted (left): many backend error strings still English (client matches some of them by substring), chest transfer has no proximity check.
- Phase 3 (in progress): OnlineGameState retries the first state load when the server comes back (bag stayed locked forever); static request-pending flags (9 views) + WizardMagic.Busy reset on scene load (a request cut by returning to title blocked the feature / froze the farmer until restart).
- Phase 3 DONE. Phase 4 (in progress): harvesting a regrowing crop un-watered it (regrow took +1 day, also with sprinklers) -> fixed + test (ReviewFixTests); Agriculturist (profession 5, +10% growth) was missing -> added to SpeedUp at planting; money-cap test added.
- Phase 4 DONE (gameplay-critical paths: day advance, shipping/money, inventory/chests/craft, farming harvest/fertilizer, fishing start/catch/pond, mine knockout, NPC gifts, player gifts, session resume). Also fixed: NPC gift week now starts on Sunday like WorldDate.TotalSundayWeeks (server + social page). Final: backend 209/209, client compiles. Left for later: ~200 English server error strings (client matches some substrings), fish picked uniformly (no location/season tables), monster special rewards (weapons/boots/rings) refused by /resources/collect, chest transfer without proximity check, no +10 friendship bonus for 2 gifts in a week.
- Follow-up (coordinator) DONE: (1) weekly +10 friendship for 2 gifts in a gift week (Farmer.resetFriendshipsForNewDay) - WeeklyGiftMorning in the overnight hooks + lazy WeeklyGiftReset in /npc/gift (covers admin day jumps); paid once because the count is cleared. (2) Speed-Gro on a planted seed recomputed from the crop's own phases (CropPhases) with fertilizer + Agriculturist once, float sum and the 3-pass phase loop of HoeDirt.applySpeedIncreases. (3) chest quick-move/fill-stacks/transfer need the farmer within 4 tiles of the chest (fridge: inside FarmHouse; building boxes and unplaced old chests exempt), Vietnamese error. Tests in ReviewFixTests (+ AccountFlowTests now syncs presence before transfer). Backend 212/212, client compiles.

## Leaderboard by daily earnings (2026-12-05)
- DONE (agent daily): TV leaderboard + midnight prizes rank gold EARNED TODAY (Vietnam day, UTC+7), not TotalEarnings - RentDebt. TotalEarnings unchanged (achievements/milestones still use it).
- Backend/GameBackend/DailyEarnings.cs: ledger TodayKey/TodayEarnings/PrevKey/PrevEarnings ("yyyy-MM-dd"); Add rolls the day over (old day -> Prev), clamps overflow; Deduct clamps at 0; ScoreFor(day). PlayerState columns + Postgres/SQLite ALTERs, Persist/Decode, admin checkpoint restore.
- Single entry points GameStateEndpoints.Earn/Unearn (GameStateEndpoints.cs): shipping at day advance, shop sell (Trading.cs), quest gold rewards (also earnings), shelf buyback (TownShops.cs -> Unearn).
- TvEconomyEndpoints.LoadLeaderboard(db, day): score = day's tally (Today or Prev slot), rent debt ignored; RentDebt dropped from TvLeaderboardEntry (client TvRank too); name-tag cache only for today; RanksForDay used by LeaderRewards.Settle(D) (post-midnight sale keeps D in Prev). Score > 0 rule + admin exclusion kept.
- Client: TV page header/rows (InteractableTV.cs), LibraryBooks.cs leaderboard book, reward popup wording. DailyEarningsTests 2 (+ LeaderReward/TvEconomy/TownShop updated). Backend 214/214, client compiles. Lead: restart backend (new columns migrate on start).

## Fishing by location/season/time (2026-12-05)
- DONE (agent fish). Before: /api/game/fish/start picked a fish uniformly from the whole catalog (crab-pot creatures included, no location/season/time/weather/level).
- Server picks (Backend/GameBackend/Fishing/FishChooser.cs = GameLocation.getFish 1.5): season list shuffled, per fish time window, rainy/sunny (Game1.IsRainingHere: outdoor maps, never the Desert/mines/Sewer/BugLand), Training Rod skips difficulty >= 50 and x1.1, min fishing level, chance = spawn - max(0, maxDepth - depth) * depthMult * spawn + level/50 (cap 0.9), Curiosity Lure (856) floor, Magic Bait (object_908, now attachable as bait on server+client) = all seasons' fish ignoring time/weather/zone; trash 167-172 fallback; first ever catch (FishCaught empty) -> Sunfish. Overrides: Town (Angler fall, player Y<15, lvl 3, 20%; bobber x<30,y<30 -> wood/stone or Decorative Trash Can), Forest (zones: player x<53,y<43 = pond 1 else river 0; Glacierfish winter at player tile 58,87, lvl 6, depth 3, 50%; Iridium Krobus once at bobber y>108, flag caughtIridiumKrobus in Milestones.Seen), Mountain (Legend spring+rain, lvl 10, depth 4, 10%), Beach/BeachNightMarket (Crimsonfish summer, player x>=82, lvl 5, depth 3, 18%; magic bait 798-800), Sewer (Mutant Carp 10%/+8%), Desert/Woods/Railroad furniture paintings, WitchSwamp Void Mayonnaise 25% (henchman quest absent), mine floors (MineShaft.getFish: area 0/10 Stonefish, 40 Ice Pip, 80 Lava Eel or trash, else "UndergroundMine" lists). Submarine keeps SubmarineCatch. Legendaries once per farmer (FishCaught), x5 XP on catch.
- Data: Fish.json (repo) gives difficulty/motion/time/weather/depth/spawn/level. Data/Locations fish lists RECONSTRUCTED in Fishing/FishLocations.cs (repo Locations.json is all "{}"): membership from memory of 1.5, seasons of Town/Forest/Mountain/Beach fish from Fish.json field 6; Woods/Sewer/BugLand/WitchSwamp/Desert/UndergroundMine all seasons; Farm (standard)/Railroad/others no list -> trash.
- Request: StartFishingRequest(Location, BobberX, BobberY, WaterDepth, Minute). Server checks IsPlayerNear(bobber, 10 tiles) on the presence map, player tile via new WorldSessionEndpoints.TryGetPlayerTile, day/season/weather from server, time of day from the client's clock (server keeps none; clamped 6:00-2:00), depth clamped 0-6 (client-reported, no server water map). 8 s cooldown kept. Pulled items (trash, algae, seaweed, furniture, Void Mayo, wood/stone) go straight to the bag with Pulled=true (+3 XP except furniture); fish go through the bobber bar as before.
- Client: FishingController sends location, bobber tile (LocationWaterMap.TileAt), clearWaterDistance (+1 in a splash spot), PlacedObjectsView.MinuteOfDay(); minigame already uses Fish.json difficulty/motion of the server's fish. Fish ponds untouched.
- Tests: FishChooserTests 10 (+ FishingGear/FishingTreasure tests now sync presence and send the body). Backend 224/224, client compiles. Lead: restart backend.

## Server errors in Vietnamese (2026-12-05)
- DONE (agent errs). Every player-visible server error is Vietnamese; client decisions use codes, not text.
- Mechanism: `ApiError(string Error)` now also has `Code` (JSON "code"), filled from `GameErrors.CodeOf(Error)` (Backend/GameBackend/GameErrors.cs). Messages the client acts on are constants there (BagFull, StateChanged, AlreadyProcessed, PositionNotSynced, VegetationChanged, FishCatchInvalid, ResourceClaimInvalid, ResourceCollected, DailyResourceLimit, MineFloorLimit, MineGemLimit, FarmerExists, JojaNotEnoughMoney, ToolNotReady + FarmerNames.TakenMessage); return the constant, never retype the text. Other messages have no code (shown only).
- Client: Runtime/ApiErrorCodes.cs (same code values; ErrorCodeTests checks parity). StartupApiClient.Send reads "code" and tags the error string (ConditionalWeakTable keyed by the string instance); client failures tagged too (offline, session_expired, invalid_request, tool_not_ready). Check with `ApiErrorCodes.Is(error, ApiErrorCodes.X)`. Never compare error text again.
- Switched: FishingController (bag full), WorldItemDrop (fish/resource drops), OnlineGameState.Farm (vegetation retry/reload), OnlineGameState.Progress + CutsceneDirector (position/state retry), NpcShop.Blacksmith (tool not ready, now also the server's refusal), JojaMorrisDesk (not enough money), StartupMenuFlow (farmer exists / name taken), FarmShippingBin (dropped its English switch; server text is the friendly one).
- Translated: 127 server literals (89 distinct) + 2 Results.Problem (now ApiError 500) + client API-layer errors (Not signed in x36, connection/401/429/5xx fallbacks, account load, startup-menu errors, mine reward, shop sign-in, exhausted tool).
- Follow-up DONE (2026-12-06), the remaining English UI:
  - Startup menu: labels set from code (StartupMenuFlow.TranslatePrefabTexts + ShowAuth/RefreshAccountState): ĐĂNG NHẬP/ĐĂNG KÝ/ĐĂNG XUẤT, "Tài khoản: khách", server status, placeholders, progress lines. Prefab Text uses the built-in dynamic font (fileID 10102 = LegacyRuntime.ttf, same as NpcConversation/uGUI elsewhere), so Vietnamese glyphs render. Character screen: StardewBitmapText (SmallFont) is ASCII-only, so StartupCharacterScreen.Bitmap() now makes word labels with LegacyRuntime (bold + shadow); digits and the typed-ASCII overlay keep the bitmap font (BitmapGlyphs). Farm suffix label removed: the farm shows as "Nông trại X" (GameMenuPagesUI.FarmTitle).
  - TV: channel names, intros, weather, fortune, Livin' Off The Land placeholder.
  - Pierre backpack dialog; Gil's board pages + line (NpcConversation.TryGuildBoard).
  - ASP.NET bad JSON / missing body: RouteHandlerOptions.ThrowOnBadRequest + middleware in Program.cs -> ApiError "Yêu cầu không hợp lệ." code invalid_request (413 -> "Yêu cầu quá lớn."); test in AccountFlowTests.
  - Sweep: game menu (skills, map place names + AreaName fallback, collections tabs, options, exit buttons, profile funds/earnings), CharacterSheetUI, sleep prompt (Có/Không), letter "Nhận nhiệm vụ", food buff labels, HUD weekdays -> T2..CN (clock font is ASCII).
- Left English on purpose: SQL/PRAGMA, SecureIdHasher startup exception, logs, editor gizmos, GameObject/mesh names, lookup keys (fish manners, item-name switch keys, tool tiers, sound cues); item names (Data/ItemNames.json + OnlineItems assets are English for all 1909 items: a data translation job of its own) and NPC/proper names; TV parcel names stored in the DB ("Rental Plot 001"); title-screen buttons New/Load/Co-op/Exit and the logo are sprite art; hidden legacy prefab texts (PlacedChestPanel children are disabled and drawn by OnGUI; InventoryCanvas placeholders are replaced at runtime).
- Tests: ErrorCodeTests 2 (messages Vietnamese, unique codes, client parity) + AccountFlowTests asserts codes end-to-end and the bad-JSON reply. Backend 226/226, client compiles. Lead: restart backend; in Unity look at the startup/character screens (label sizes) and the HUD date.

## Second review: bugs + performance (2026-12-06)
- Phase A (backend perf) DONE. Probe (in-process, 8 farmers, 40 KB saves; script kept outside the repo):
  before: Change p99 788 ms / max 1103 ms, heartbeat and session save p99 ~950 ms (SQLite writers polling for the lock
  with Microsoft.Data.Sqlite's long retry sleeps); after: Change p99 41 ms / max 43 ms, heartbeat max 10 ms, session max 18 ms,
  Change throughput 198 -> 363 req/s, 0 failures. Presence ~2 ms (3900 req/s), state ~4 ms: unchanged, fine.
  - Database/SqliteConnectionTuning.cs (interceptor, SQLite only): busy_timeout=15000 + synchronous=NORMAL (WAL) per connection.
  - Database/GameTransaction.cs: db.BeginGameTransactionAsync() replaces every BeginTransactionAsync (12 sites); on SQLite writers
    queue on an in-process FIFO SemaphoreSlim (per DB; 20 s wait cap, then SQLite arbitrates). Heartbeat + session save also use it.
  - Database/Housekeeping.cs: at day advance (inside its transaction) the farmer's ProcessedGameRequests older than 1 day,
    ResourceClaims of earlier game days and FishingAttempts (+treasure/bonus rows) older than 1 day are deleted (tables grew for ever).
  - Presence resolves the user AsNoTracking. Indexes checked: every hot filter is a PK prefix or has an index.
  - Tests: SecondReviewTests (housekeeping, 6 farmers writing concurrently all succeed).
- Backend after Phase A: 228/228. Final after Phase C: 229/229, client compiles.
- Phase B (client perf) DONE. Hot paths mostly already cached/throttled (crop refresh versioned, presence one-in-flight, leader
  rewards 60 s, heartbeat 15 s, autosave timer). Fixed: StardewCursorManager ran FindObjectsByType<NpcActor> every frame
  (new array per frame) -> cached 0.5 s; MineMonsterInstance made a fresh Sprite set for every spawned variant monster, never
  freed -> shared per (sheet, frame); EnergyBarHud tooltip GUIStyle per GUI event -> cached. Client compiles.
- Phase C (bugs) DONE. Fixed: Help Wanted delivery refused the asked item in silver/gold/iridium quality (server QuestJournal.TurnInFor
  + client QuestTurnIns compare the base id, like ItemDeliveryQuest); barter (desert trader, recipe trades) counted/took only
  normal quality (TakeAnyQuality, client CountInBag); client Send handed a 200 non-JSON reply (proxy/captive page) to callers
  whose FromJson threw before their callback ran, leaving "pending" flags stuck -> answered as an offline error.
  Checked OK: PlayerProgress round-trip (reflection over 76 types: no fields/get-only data), day/season/year arithmetic,
  pass-out fee, tool upgrade timing (2 days, slot/bars/money), shared-object writes (gifts hold "accepting" + both versions
  checked in one transaction; auction refund bumps the outbid farmer's version), all 865 JSON data files parse.
  Tests: SecondReviewTests 3, QuestTests delivery now uses a gold-star item.
- Final: backend 229/229, client compiles. Lead: restart the backend (SQLite pragmas/queue take effect on start).
  Left (estimated impact): presence reply carries every other farmer's full FarmerDto 10x/s (~5 KB/reply, ~0.5 MB/s upload
  for 10 players over the tunnel; needs a protocol change: send appearance only when it changes); every Change decodes/encodes
  the whole save and builds the full snapshot (~3 ms CPU at 40 KB; fine for 10 players); CollectWithFreshPresence sends one
  extra presence sync per pickup; GET /api/game/state re-runs legacy hydration queries until the first change is saved;
  ~25 FindFirstObjectByType<OnlineGameState>() lookups in UI paths (cheap, not per-frame loops); LeaderRanks cache refresh
  can stampede once every 10 s (cheap query).

## UI/HUD/animation audit (2026-12-06)
- Phase 1 (player) DONE. Checked against FarmerSprite.getAnimationFromIndex / Game1.drawTool / MeleeWeapon.drawDuringUse /
  Farmer.showRiding: walk/run/carry, tool 160-190 (frames+ms), watering, sword/dagger, harvest, shear/milk (283+/287+facing),
  eat 216, drink 294, sick, tired/pass-out 293, fishing cast 295-298 / reel 44,89,70 / done 299-302, pan 303, cheer 97,
  hold-up 57, riding 113/106/107, tool overlay offsets for generic tools + watering can + sword swipe: all match.
  Fixed: (a) hair drawn 1 px up for male style>=16 (and 100+), 1 px down for female style<16 (FarmerRenderer hair Y term):
  FarmerSpriteCatalog.HairDrawShift + Hair(style, dir, shift), used in PlayerAppearance.ApplyCreatedFarmer;
  (b) watering can last frame 45/46 now uses the secondary arm (PlayerAppearance.UpdateRecoloredBody).
  Left: hold frame 69/51 of a charged tool lasts 170/220 ms + toolPower*30 in the original (clip fixed); left harvest
  last frame 200 ms vs 100; eat has an extra 1 ms frame 86 (invisible).
- Phase 3 (animals) partly: FarmAnimalActor walked left on row 3 (sleep/idle frames) -> now row 1 flipped like FarmAnimal.draw;
  eating plays 16-19 (barn) / 24-27 (coop) at 100 ms once; truffle dig 1/3,5/7,9/11 at 250 ms; walk frames 175 ms,
  speed 1.875 tiles/s (Character.speed 2); pet heart = NpcEmote (pop 0-3 20 ms, 20-23 250 ms, fold) at the original height.
  PetActor heart emote timing fixed the same way. Critters (CritterKinds) spot-checked: faithful port. Monster damage
  numbers colours match (255,130,0 / yellow crit / green heal). Client compiles.
- Phase 5 (HUD) part 1 DONE, compiles. DayTimeHud: MoneyDial roll (step (target-shown)/100 +1 per 60 Hz tick, "moneyDial"
  every max(6,100/(|step|+1)) ticks; first value instant), time text red at >= 2400 and half-strength blink while a cutscene
  stops time (ClockBitmapText.SetMainColor). Clock hand, weather/season icons already matched. Quality star flush with the
  slot's bottom-left corner (was 2 px in) in InventorySlotUI + ItemQuality.DrawStar. EnergyBarHud: shake only when energy is
  spent at <= 20 (1 s, +-3 px) instead of every spend/always when low; bars grow with max energy (0.625 px/point over 270)
  and max health (1 px/point over 100); original red-to-green colours; 50-darker 4 px lip; health shake on hit
  (100 ms/point) and every second under 20 hp; pink pulsing frame under 20 hp; tired icon (191,406) when exhausted; hover
  numbers as outlined text (white energy / red health) like Game1.drawWithBorder. HudToast: count digits at slot+51 left-
  aligned. Dialogue: 30 chars/s (was 35), "dialogueCharacter" per char + "dialogueCharacterClose" on the last, next-page arrow
  animates 6x90 ms and bobs 8 px/1500 ms, close icon animates 11x80 ms.
- Phase 5 part 2 + phases 2/4 (partial) DONE, compiles. Toolbar moves to the top once the farmer is more than one tile
  below the screen middle (Toolbar.draw), was only near the bottom (0.22). NPC emote middle 2.75 tiles over the sprite
  bottom (HeadHeight 1.65 -> 1.75). Watering splash flips at random like the original TAS. NPC walk 175 ms frames and
  left row already matched; NPC speed 2 vs 1.875 tiles/s left.
  Left/not covered: buff icons (ours: boxed 56 px icons with time text, left-to-right from width-454; original: bare 64 px
  icons right-aligned at Right-352, blinking near expiry, no time text), HUD message gold frame for items worth > 500
  (no sell price on client ItemData), stack digits tucked inside the slot (original spills 3-4 px over the edge; kept on
  purpose), monster frame timings per prefab and the hit flash colour, tooltips/shop/crafting/collections/social/map
  pages, fishing bar drawing, level-up screen, weather/lighting, machine glow, tree fall/debris. Lead: open Unity and run the
  "check in Unity" list from the report.
- Follow-up block A DONE, compiles. Charged hoe swing holds its 4th frame +30 ms per power level (PlayerAnimationController
  stops the Animator at 230/180 ms for ToolPower*30 ms, ActionProgress skips the pause, UseItem waits it after impact);
  Farmer_Harvest_Left.anim last frame 200 ms (end keys 0.4 -> 0.5, generator spec updated); watering splash starts 200 ms
  late (FarmingVfx.Play delay); NPC speed 1.875 tiles/s (travel-time estimate NpcActor:507 derives from moveSpeed, no
  serialized overrides, nothing else assumes 2); buff icons rebuilt like BuffsDisplay (64 px bare icons, right to left from
  Right-640+256, 72 px pitch, 5 a row, blink (cos(t/100)+3)/4 under min(10 s, total/10), twice as fast under
  min(2 s, total/20), hover = text + "Thời gian còn lại: m:ss"). Gold HUD frame for items > 500g: NOT possible, the client
  has no sell prices (Content/Data/Objects.json entries are empty, prices live on the server / per shop only).
- Follow-up block B DONE, compiles. Hover box (GameText.DrawTooltip): title gets its own shadowless box closed by the menu
  divider (44,300), body starts 16 px under it, stat rows 34 px apart with the text at x+54. Category line and price/coin:
  NOT possible (client ItemData has no category or sell price). Social page: datable villagers' hearts 9-10 = full heart
  at Black*0.35 (no dating exists); "talked today" box missing (no server data). Crafting: not learned Black*0.35,
  missing ingredients DimGray*0.4 (was black 0.3 for both). Bobber bar: out-of-bar alpha 0.25*(round(sin(ms/100),2)+2);
  progress strip at source x 31, rows 1..146, no lip. Shop, LevelUp, Collections, Map: already ported with original
  rects (spot-checked shop rows 384,396 / Wheat hover / coin 193,373), not re-measured.
- Follow-up block C DONE, compiles. Snow now drawn (WorldRainView.UpdateSnow: Cursors (368+16*((ms%1200)/75),192) tiled
  per tile, white*0.8, world-anchored; was missing). Windy-day WeatherDebris now drawn (WorldRainView.UpdateDebris: 16-63
  petals/leaves/flakes by season, Cursors rows 1184/1200/1216 or (391+4n,1236), 3x, globalWind -0.25 + fall gusts,
  60 Hz WeatherDebris.update port; was missing). Night tint timing already matches UpdateGameClock (start/truly dark
  1800/1700/1600 +200, 0.3+t*0.00225 / 0.75+t*0.000625, cap 0.93); colour is a URP approximation. Machines: working pulse
  now Object.getScale (width +0..20 px, height +0..10 px, bottom/centre fixed, 100-tick triangle; not Bee House/Tapper/
  Auto-Grabber/231) instead of a 4% y sine; Furnace/Charcoal Kiln/Geode Crusher show sprite+1 until collected. Trees:
  shake is Tree.tickUpdate ping-pong (pi/600 a tick to maxShake pi/128, decay 0.001022654), was a 0.055 rad sine; fall is
  shakeRotation += maxShake^2, maxShake += 0.001533981 a tick until pi/2 (~1.7 s), was 0.85 s ease; falls away from the
  farmer's x (was facing); wood lands 4 tiles out (was 2). Stones (FarmRock, MineRock): rows 47 gray + 46 white, 10x80 ms.
  Weeds: row 50 Color.Green + three 0.75-scale copies (0/50/100 ms, scattered). Item drops: Debris chunk physics (pop
  220-250/40 px a tick up when hit sideways, 150-200 down, 350-400 up; gravity 0.4; bounce 2/3, x halves, rests after 3,
  shiny4 each landing; magnet after 600 ms, 0.8 px/tick^2 per axis up to 8, pick-up within 1 tile). Hoe dirt already row 12
  8x50 ms. Crop harvest by hand: coin 260 ms after harvest; non-regrowing crops leave rows 17 (7x125 ms) + 14 (7x50 ms).
  Left: radial stone/wood chunks (createRadialDebris 12/14 visual chunks), Loom wheel, falling-tree leaves burst at the
  end of the fall, debris hats/secret notes.
- Follow-up block D DONE, compiles. Monster hit flash: was a (1,0.45,0.45) tint for 80 ms; now the Character glow of
  setInvincibleCountdown(450/2): red rising 0.25 a tick to 1 and back (8-tick cycle) for 225 ms, as a tint (no shader;
  dagger's 150 ms not distinguished). Frame cycles: every prefab carried 6 frames at 180 ms, so frames 4-5 (right row)
  flashed into the loop; now frames 0-3 (AnimateDown) with Bat/FrostBat 80 ms, Fly 75 ms, DustSpirit 45 ms, the rest
  (Bug, Ghost, CarbonGhost, IridiumCrab, Grub, crabs, MetalHead, RockGolem, Shadow Brute/Shaman, Skeleton, SquidKid,
  slimes) 175 ms (MineMonsterInstance.ApplyWalkCycle). Left: per-direction rows for prefab monsters (they don't turn),
  RockGolem/RockCrab wake and shell states, Ghost Putrid frames, Mummy/PepperRex 180 vs 175 ms.
- Correction part 1 (item data) DONE, compiles, backend tests 229/229. StartupApiClient.CatalogItem now reads buyPrice,
  sellPrice, edibility, isDrink, canShip, isTool and a new objectCategory (backend ItemDefinition.ObjectCategory, the
  Data/ObjectInformation number from object-gift-data.json; needs a backend restart to appear, the client falls back
  to mapping the coarse category string). ItemCatalogInfo (OnlineItemCatalog.cs) loads the catalog once in
  OnlineGameState.Initialize. HUD item toast: gold frame (163,399) when one item's sellToStorePrice
  (price*(1+quality*0.25)) > 500. Tooltips: category line in the original colours with Vietnamese names inside the
  title box (inventory, toolbar, chests, shop); price + coin at the bottom where the original passes
  moneyAmountToDisplayAtBottom: shop stock (buy price) and shop sell hover (what the shop pays), collections (found
  items' price). Food rows fall back to the catalog's edibility. Left: preserves ("#" ids) have no client price, so no
  gold frame/price for wine, jelly...; trash-can reclamation price (no trash can upgrade on the client).
- Correction part 2 (monsters) DONE, compiles. Prefab monsters cut their whole sheet (MineMonsterInstance.SheetFrames)
  and face the way they move: rows down 0 / right 4 / up 8 / left 12 (Bug, Ghost, Carbon Ghost, Fly, Grub, crabs,
  Metal Head, Stone Golem, Shadow Brute/Shaman, Skeleton, Squid Kid); Bat/Frost Bat/Dust Spirit/slimes keep one row
  like the original. RockCrab/LavaCrab/IridiumCrab: 40% (Iridium always) wait in the shell, others hide until the
  farmer is within 3 tiles (Iridium 1); in the shell they show the row's frame 0 and take 0 damage ("crafting");
  crawling skips frame 0; a pickaxe hit (PlayerFarmingInteractor.TryHitResource) costs a shell point ("hammer"),
  five break it ("stoneCrack", stone chunks), a bomb too; a bare crab uses frames 16-19 and runs away. Stone Golem:
  frame 16 until the farmer is within 3 tiles, then "rockGolemSpawn" and 16-23 at 75 ms before it walks. Mummy and
  Pepper Rex 175 ms. Left: Putrid Ghost (no such monster spawns here, the sheet is unused), crab shake on a pickaxe
  hit and cyan glow of a bare crab.
- Correction part 3 (radial debris) DONE, compiles. RadialDebris (SheetAnimationEffect.cs): createRadialDebris CHUNKS
  from TileSheets/debris (NpcCatalog.debrisAtlas added + asset reference), four groups thrown from the origin, wood 12
  tinted (170,106,46), stone 14 white, debris bounce physics, gone after 600 ms. Used for stones (2-4 a pickaxe hit and
  on breaking, farm and mine), sapling axe hits (10-20), the felled tree's landing (12 at +-4 tiles), stumps (30-40),
  crab shells.

- Lead fix (2026-12-06): preserve prices on the client. ItemCatalogInfo.SellPrice now prices "out#source" ids with the same Artisan.json preserve rules as JsonItemCatalog.TryGetPreserved (x quality for aged). Get() maps a preserve to its output item for category and edibility. HUD gold frame and tooltip price now cover wine, jelly, pickles, juice, honey and roe.

- Lead (2026-12-07) secrets DONE: Backend/GameBackend/Secrets.cs (+SecretsTests 5; backend 234/234): Town trash cans
  (/api/game/secrets/trash, 8 cans once a day, loot table + Garbage Hat after 20, witness -25 / Linus +5), Statue of
  Uncertainty in Sewer (dog-statue, 10,000g, professions re-chosen at night), Galaxy Sword (Desert 37,11 holding Prismatic
  Shard), Old Master Cannoli (Woods 8-9/7, Sweet Gem Berry -> Stardrop), random night events in the morning hook after the
  leaderboard fairy (fairy 1% / witch 1% Void Egg in Big+ coop / meteorite 1% FarmDebris kind "meteorite" 2x2, gold pickaxe,
  server drops 6 iridium ore, 6 stone, 2 geodes / Stone Owl 0.5% / Strange Capsule 0.8% year 2+ once, opens to Empty Capsule).
  Client: SecretsView.cs, Cutscenes/FarmNightEvents.cs, admin "Bí mật" section. Lewis's shorts quest already existed
  (Calendar.json summer_3_1). Spouse Stardrop NOT done: no marriage system (Progress.Spouse never set, friendship capped 2500).
