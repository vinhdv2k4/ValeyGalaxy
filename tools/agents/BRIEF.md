# Brief for every farm-feature agent (read fully before starting)

You are one of up to 5 agents working AT THE SAME TIME in the same working tree `d:\DoAn\DoAN`
(a Stardew Valley 1.5 remake: Unity 6 client + ASP.NET backend, multiplayer, server-authoritative).
Each agent owns one feature. Make your feature work end to end (backend + client), faithful to the
original game, then report.

## The project

- Client: `Assets/Scripts/Runtime` (Unity 6, C#). Backend: `Backend/GameBackend` (ASP.NET, .NET 10,
  SQLite). Tests: `Backend/GameBackend.Tests` (xUnit).
- Reference: the decompiled original game in `Assets/Scripts/GalaxyPlay` (wrapped in `#if false`,
  never compiled). Take rules, numbers, timings, sprite rectangles, sounds from it. Existing code
  comments name the original method they follow (e.g. "FarmCave.DayUpdate: ..."); do the same.
- Original data: `Assets/Content/Data/*.json`. WARNING: many are stripped to empty values
  (Machines, BigCraftables, Crops, GiantCrops, FishPondData, Buildings). FruitTrees.json and
  CookingRecipes.json are intact. When data is empty, use the decompiled code (1.5 hard-codes most).
  Textures: `Assets/Content/**` (e.g. `Content/TileSheets/Craftables.png`, `Content/Maps/springobjects.png`,
  `Content/LooseSprites/Cursors.png`, `Content/Buildings/*.png`, `Content/TerrainFeatures/*.png`).
  Maps: `Assets/Content/Maps/*.tbin`, Unity map prefabs in `Assets/Prefabs/Maps/**`.
- All player-facing text is Vietnamese.

## Conventions you must follow

- Tiles use Stardew coordinates (x right, y down). World centre of tile (x, y) is
  `GameLocation.TileCenter(x, y)` = (x + 0.5, 0.5 - y): tile row r spans world y from -r to 1 - r.
  `NpcPathfinder.WorldToTile(world)` goes back. Backend presence checks use
  `WorldSessionEndpoints.IsPlayerNearPosition(userId, location, x + 0.5f, 0.5f - y, radius)`.
- Server is authoritative. Endpoints follow `await Change(request, db, input.RequestId, doc => ...)`
  returning an error string (Vietnamese) or null. Save data lives in `StateDocument doc` /
  `doc.Progress` (`PlayerProgress`, JSON; add properties with defaults so old saves load).
  The morning-of-a-new-day hooks run in `GameStateEndpoints.cs` right after `doc.GameDay = input.Day;`
  (see `PetMorning`, `CaveMorning`): add ONE line there calling your own method.
  The client mirror of the snapshot is `Assets/Scripts/Runtime/OnlineGameSnapshot.cs` (camelCase fields).
  Client calls go through `OnlineGameState*.cs` + `StartupApiClient*.cs`.
- Placed objects / machines: backend `PlacedObjects.cs`, machine rules in
  `Assets/Resources/Data/Artisan.json` (+ `Inventory/ArtisanData.cs` on the client), drawn by
  `PlacedObjectsView.cs` (big craftables, ready bubbles, sprinklers).
- Farm buildings (Robin): client `NPC/NpcShop.Carpenter.cs`, `FarmRanchView.cs`, `FarmRanchAssets.cs`;
  backend `FarmRanch.cs`, `FarmAnimals.cs`. Crops: `CropPlot.cs`, `PlayerFarmingInteractor.cs`,
  backend `GameStateEndpoints.Farming.cs`, `FarmLand.cs`. Tools/item use: `NetworkPlayerController.ItemUse.cs`.
- Sprites: cut with `AtlasSprites.FromTop/Get/Cell` (a shared cache: NEVER Destroy those sprites).
  Sorting: `WorldSortOrder.GetOrder(worldY)`. Sounds: `GameAudio.Play("cue")` (files in `Assets/Audio`).
  Atlases: `Resources.Load<NpcCatalog>("NpcCatalog")` (craftablesAtlas, furnitureAtlas, toolsAtlas...),
  `StardewUiAtlas.Cursors`, `Resources.Load<Texture2D>("Maps/springobjects")`.
- To reference a texture from a ScriptableObject asset, use the GUID in the texture's `.meta` file.
  Do not create `.meta` files for new scripts (Unity makes them).

## Rules for working alongside the other agents (important)

1. Put your feature in NEW files wherever you can (e.g. `Backend/GameBackend/FruitTrees.cs` as
   `public static partial class GameStateEndpoints`, `Assets/Scripts/Runtime/FruitTreeView.cs`).
   Keep edits to shared files to small hooks.
2. Shared/existing files: edit ONLY with the Edit tool, with a small unique `old_string`, and Read
   the region right before editing (others change these files while you work). NEVER rewrite an
   existing file with Write, python, sed or any script; never reformat or reorder code you do not own.
   If an Edit fails because the text moved, re-read and retry.
3. Do not undo, "fix" or reformat other agents' work. If code you do not own breaks your build, wait a
   minute and retry (they are mid-edit); if it persists, mention it in your report.
4. No git commands that change anything (no commit/checkout/stash/reset/restore/add). `git diff` is fine.
5. Do not start/stop the backend (port 5055) and do not try to use the Unity editor. Build and test ONLY
   with these scripts (they use private output folders, so nothing collides):
   - `bash "d:/DoAn/DoAN/tools/agents/check_client.sh" <your-agent-name>`
     (compiles all client scripts; "Build succeeded" = OK)
   - `bash "d:/DoAn/DoAN/tools/agents/test_backend.sh" <your-agent-name> ["FullyQualifiedName~YourTests"]`
6. Add backend tests for your rules in a NEW test file (`Backend/GameBackend.Tests/<Feature>Tests.cs`),
   following `MilestoneTests.FruitBatsLeaveFruitThatIsPickedAsForage` (DatabaseTestServer.Create,
   register, GET /api/game/state once to create the save, edit state via GameDb, call endpoints).
   Run your tests, and the whole suite once at the end.
7. Scope: only your feature. If it needs something another agent owns, use a minimal stub/hook and say so.

## Report (your final message, in Vietnamese, concise)
- What now works, and what differs from the original or is left out.
- Files created; shared files edited (list each and what you added).
- Test results (your tests + full suite), client compile result.
- Anything the lead must do (restart backend, open Unity to import assets, manual checks).
