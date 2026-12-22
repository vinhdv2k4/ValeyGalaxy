/// <summary>One farm test command from the admin panel's "Nông trại" tab.</summary>
public record AdminFarmRequest(Guid RequestId, string? Id, string? Name, int Points, int X, int Y);

/// <summary>
/// Admin test commands for the farm features (pet, farm cave, house upgrade, fruit trees, giant crops,
/// crows, Rarecrow Society). Each one runs the game's own rules where it can, only skipping the wait
/// or the luck, so what the tester sees is what a player would get.
/// </summary>
public static partial class GameStateEndpoints
{
    /// <summary>A Random whose NextDouble always passes a chance roll (0.0); Next stays random.</summary>
    private sealed class AlwaysLucky : Random
    {
        public AlwaysLucky(int seed) : base(seed) { }
        public override double NextDouble() => 0.0;
    }

    private static void MapAdminFarm(WebApplication app) =>
        app.MapPost("/api/admin/farm", async (HttpRequest request, AdminFarmRequest input, GameDb db, IItemCatalog catalog) =>
            await AdminChange(request, db, input.RequestId, doc => AdminFarm(doc, db, input, catalog)));

    private static string? AdminFarm(StateDocument doc, GameDb db, AdminFarmRequest input, IItemCatalog? catalog = null)
    {
        var milestones = doc.Progress.Milestones;
        switch (input.Id)
        {
            // ── Pet ─────────────────────────────────────────────────
            case "pet":
                if (input.Name is not ("cat" or "dog")) return "Chọn mèo hoặc chó.";
                milestones.Pet = input.Name;
                milestones.PetName = string.IsNullOrWhiteSpace(milestones.PetName) ? "Milo" : milestones.PetName;
                milestones.Seen.Add("pet_adoption");
                return null;
            case "pet_reset":
                milestones.Pet = milestones.PetName = "";
                milestones.PetFriendship = milestones.PetLastPettedDay = milestones.PetBowlWateredDay = 0;
                milestones.Seen.Remove("pet_adoption");
                return null;
            case "pet_friendship":
                milestones.PetFriendship = Math.Clamp(input.Points, 0, 1000);
                milestones.PetLastPettedDay = 0;
                return null;

            // ── Secrets (Secrets.cs) ────────────────────────────────
            case "night_event":
            {
                if (input.Name is not ("fairy" or "witch" or "meteorite" or "owl" or "capsule"))
                    return "Chọn tiên, phù thủy, thiên thạch, cú đá hoặc capsule.";
                var crops = db.FarmCropStates.Where(crop => crop.UserId == doc.UserId).ToList();
                // A night roll gives up after its tries (a meteorite needs a clear 2x2 spot); the panel
                // asks for the event, so it keeps rolling, then walks fixed seeds, until one fits.
                if (TryFarmEvent(doc, crops, doc.GameDay, input.Name, new Random(Environment.TickCount), db)) return null;
                for (int seed = 1; seed <= 200; seed++)
                    if (TryFarmEvent(doc, crops, doc.GameDay, input.Name, new Random(seed), db)) return null;
                return "Sự kiện không tìm được chỗ (không có cây đang lớn, chuồng gà lớn chưa đầy, hoặc ô trống).";
            }
            case "capsule_open":
                foreach (int i in Enumerable.Range(0, doc.Progress.PlacedObjects.Count))
                    if (doc.Progress.PlacedObjects[i].ItemId == "big_craftable_96")
                        doc.Progress.PlacedObjects[i] = doc.Progress.PlacedObjects[i] with { ReadyAt = 1 };
                CapsuleMorning(doc);
                return null;
            case "trash_reset":
                if (doc.Progress.Secrets != null) doc.Progress.Secrets.TrashMask = 0;
                return null;
            case "trash_veteran":
                Secrets(doc).TrashCansChecked = Math.Max(Secrets(doc).TrashCansChecked, 21);
                return null;
            case "secrets_reset":
                milestones.Seen.Remove(GalaxySwordFlag);
                milestones.Seen.Remove(CannoliFlag);
                milestones.Seen.Remove(CapsuleFlag);
                return null;

            // ── Farm cave ───────────────────────────────────────────
            case "cave":
                if (input.Name is not ("mushrooms" or "bats")) return "Chọn hang nấm hoặc hang dơi.";
                milestones.Cave = input.Name;
                milestones.CaveItems.Clear();
                milestones.Seen.Add("farm_cave");
                CaveMorning(doc, doc.GameDay);
                return null;
            case "cave_morning":
                if (milestones.Cave.Length == 0) return "Chưa chọn hang.";
                // A new seed every time, so each press is another morning.
                CaveMorning(doc, Environment.TickCount);
                return null;
            case "cave_reset":
                milestones.Cave = "";
                milestones.CaveItems.Clear();
                milestones.Seen.Remove("farm_cave");
                return null;

            // ── House ───────────────────────────────────────────────
            case "house_upgrade":
            {
                // One more level at once (0 -> 1 -> 2 -> 3), with the same morning moves.
                int houseLevel = HouseLevel(doc, doc.GameDay);
                if (houseLevel >= 3) return "Nhà đã được nâng cấp tối đa.";
                doc.Progress.HouseLevelBase = houseLevel;
                doc.Progress.HouseUpgradeDay = doc.GameDay;
                FinishHouseUpgrade(doc, houseLevel + 1);
                return null;
            }

            // ── Fruit trees ─────────────────────────────────────────
            case "trees_mature":
            case "trees_year":
            case "trees_lightning":
            {
                var trees = doc.Progress.FruitTrees;
                if (trees.Count == 0) return "Chưa trồng cây ăn quả nào.";
                for (int i = 0; i < trees.Count; i++)
                {
                    var tree = trees[i];
                    if (tree.Stump) continue;
                    trees[i] = input.Id switch
                    {
                        "trees_mature" => tree with { DaysUntilMature = Math.Min(tree.DaysUntilMature, 0), GrowthStage = 4, FruitsOnTree = 3 },
                        "trees_year" => tree with { DaysUntilMature = Math.Min(tree.DaysUntilMature, 0) - 112, GrowthStage = 4 },
                        _ => tree with { LightningDays = 4, FruitsOnTree = tree.GrowthStage >= 4 ? 3 : 0 }
                    };
                }
                return null;
            }

            // ── Crops, giant crops, crows ───────────────────────────
            case "crops_ripe":
            {
                var crops = FarmCrops(doc, db);
                if (crops.Count == 0) return "Chưa có cây trồng nào trên nông trại.";
                foreach (var crop in crops)
                    if (!crop.IsDead && crop.DaysToGrow > 0) crop.GrowthDays = crop.DaysToGrow;
                return null;
            }
            case "giant_form":
            {
                // Crop.newDay with the 1% roll always passing: every ripe 3x3 of one giant kind merges.
                var crops = FarmCrops(doc, db);
                var formed = FarmPestRules.FormGiantCrops(crops,
                    crop => !crop.IsDead && !crop.HasHarvested && crop.DaysToGrow > 0 && crop.GrowthDays >= crop.DaysToGrow,
                    (_, _) => 0.0);
                if (formed.Count == 0)
                    return "Cần 9 cây súp lơ, dưa lưới hoặc bí ngô đã chín xếp kín ô 3x3 trên nông trại.";
                var pests = Pests(doc);
                foreach (var (giant, merged) in formed)
                {
                    pests.GiantCrops.Add(giant);
                    foreach (var crop in merged) db.FarmCropStates.Remove(crop);
                }
                return null;
            }
            case "giant_here":
            {
                // A giant crop centred on the farmer's tile (X, Y are map tiles; crops are stored a row up).
                string harvest = input.Name switch { "melon" => "object_254", "pumpkin" => "object_276", _ => "cauliflower" };
                int left = input.X - 1, top = input.Y - 1 - 1;
                foreach (var crop in FarmCrops(doc, db))
                    if (crop.TileX >= left && crop.TileX < left + 3 && crop.TileY >= top && crop.TileY < top + 3)
                        db.FarmCropStates.Remove(crop);
                Pests(doc).GiantCrops.Add(new GiantCropState(Guid.NewGuid(), harvest, left, top, FarmPestRules.GiantCropHealth));
                return null;
            }
            case "crows":
            {
                // Farm.addCrows now, every crow's 30% roll passing (still at most min(4, crops / 16),
                // still kept off by scarecrows).
                var crops = FarmCrops(doc, db);
                if (crops.Count < 16) return "Quạ chỉ đến khi có ít nhất 16 cây trồng (cứ 16 cây thêm 1 con, tối đa 4).";
                var pests = Pests(doc);
                int otherFeatures = doc.Progress.FarmSoil.Values.Count(soil => !InGreenhouse(soil.TileX, soil.TileY) &&
                                        !crops.Any(crop => crop.TileX == soil.TileX && crop.TileY == soil.TileY)) +
                                    doc.Progress.FruitTrees.Count(tree => tree.Location == "Farm");
                var scarecrows = doc.Progress.PlacedObjects
                    .Where(placed => placed.Location == "Farm" && FarmPestRules.IsScarecrow(placed.ItemId)).ToList();
                var (eaten, scared) = FarmPestRules.AddCrows(crops, otherFeatures, scarecrows,
                    crop => FarmPestRules.PastSecondPhase(crop, crop.GrowthDays, CropPhases(crop.HarvestItemId)),
                    new AlwaysLucky(Environment.TickCount));
                foreach (Guid id in scared) pests.ScarecrowCrows[id] = pests.ScarecrowCrows.GetValueOrDefault(id) + 1;
                foreach (var crop in eaten) db.FarmCropStates.Remove(crop);
                pests.CrowDay = doc.GameDay;
                pests.CrowTiles = eaten.Select(crop => new FarmTileRef(crop.TileX, crop.TileY)).ToList();
                return null;
            }
            case "rarecrow_letter":
            {
                var pests = Pests(doc);
                pests.RarecrowLetterDay = doc.GameDay;
                pests.RarecrowLetterRead = false;
                return null;
            }
            // ── Stable and horse ────────────────────────────────────
            case "stable":
                return AdminPlaceStable(doc, db, input.X, input.Y);
            // ── Fish Pond (FishPonds.cs) ────────────────────────────
            case "fishpond" when catalog != null:
                return AdminFishPond(doc, db, catalog, input.X, input.Y, input.Name, input.Points);
            case "fishpond_days" when catalog != null:
                return AdminFishPondDays(doc, catalog, input.Points);
            case "fishpond_request" when catalog != null:
                return AdminFishPondRequest(doc, catalog);
            // ── Coop and barn equipment (CoopBarnEquipment.cs) ──────
            case not null when input.Id.StartsWith("coop_", StringComparison.Ordinal) && catalog != null:
                return AdminCoopEquipment(doc, db, catalog, input);
            // ── Wizard's buildings and totems (WizardBuildings.cs) ──
            case not null when input.Id.StartsWith("wizard_", StringComparison.Ordinal) && catalog != null:
                return AdminWizard(doc, db, catalog, input);
            default:
                return "Lệnh nông trại không hợp lệ.";
        }
    }

    private static List<FarmCropState> FarmCrops(StateDocument doc, GameDb db) =>
        db.FarmCropStates.Where(crop => crop.UserId == doc.UserId).ToList()
            .Where(crop => !InGreenhouse(crop.TileX, crop.TileY)).ToList();
}
