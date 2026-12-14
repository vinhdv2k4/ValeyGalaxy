using System.Globalization;

public static partial class GameStateEndpoints
{
    private static void MapMineProgress(WebApplication app)
    {
        app.MapPost("/api/game/mine/arrive", async (HttpRequest request,
            MineArrivalRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                // The Skull Cavern (levels 121+) is reached through its door and its shafts skip floors.
                if (IsSkullCavernFloor(input.Floor))
                {
                    if (!doc.Progress.Milestones.Seen.Contains("skull_door"))
                        return "Hãy mở cửa Hang Đầu Lâu trước.";
                    if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, input.Floor.ToString(CultureInfo.InvariantCulture)))
                        return GameErrors.PositionNotSynced;
                    doc.DeepestMineFloor = Math.Max(doc.DeepestMineFloor, input.Floor);
                    return null;
                }
                if (input.Floor is < 1 or > 120 || doc.GameDay < EventCalendar.Value.Find("mine_open")!.day)
                    return "Mỏ chưa mở hoặc tầng không hợp lệ.";
                if (input.Floor <= doc.DeepestMineFloor) return null;
                if (input.Floor != doc.DeepestMineFloor + 1)
                    return "Hãy xuống mỏ lần lượt bằng thang.";
                string floor = input.Floor.ToString(CultureInfo.InvariantCulture);
                string source = input.Floor == 1 ? "Mine" :
                    (input.Floor - 1).ToString(CultureInfo.InvariantCulture);
                if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, floor) &&
                    !WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, source))
                    return GameErrors.PositionNotSynced;
                doc.DeepestMineFloor = input.Floor;
                return null;
            }));

        // When knocked out in the mines, the farmer wakes at the entrance having
        // lost some gold (a fifth to a quarter, at most 5000g, rounded down to 100g) and, with a 25%
        // chance each, items from the backpack. Tools, the scythe, the Galaxy Sword and rings are kept.
        app.MapPost("/api/game/mine/knockout", async (HttpRequest request,
            MineKnockoutRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (input.Floor is < 1 or > 120 && input.Floor != 77377 && !IsSkullCavernFloor(input.Floor)) return "Tầng mỏ không hợp lệ.";
                if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, input.Floor.ToString(CultureInfo.InvariantCulture)))
                    return GameErrors.PositionNotSynced;
                var random = new Random(HashCode.Combine(doc.UserId, doc.GameDay, input.RequestId));
                long low = doc.Money / 20, high = doc.Money / 4;
                long lost = Math.Min(high > low ? low + (long)(random.NextDouble() * (high - low)) : low, 5000);
                lost -= lost % 100;
                doc.Money = Math.Max(0, doc.Money - lost);
                // Event.command_minedeath: the list is replaced at each knockout (Marlon's recovery stock),
                // one entry per lost stack, from the last slot down; each stack goes with 0.25 - daily luck.
                doc.Progress.ItemsLostLastDeath.Clear();
                double loseChance = 0.25 - DailyLuck.For(doc.UserId, doc.GameDay);
                foreach (var stack in doc.Inventory.OrderByDescending(stack => stack.Slot).ToList())
                {
                    if (!CanLoseInMine(stack, catalog) || random.NextDouble() >= loseChance) continue;
                    doc.Inventory.Remove(stack);
                    doc.Progress.ItemsLostLastDeath.Add(new StackEntry { ItemId = stack.ItemId, Amount = stack.Amount });
                }
                doc.Progress.LastMineKnockout = new MineKnockout(doc.GameDay, lost);
                return null;
            }));
    }

    /// <summary>Mine levels 121 and down are the Skull Cavern's floors.</summary>
    internal static bool IsSkullCavernFloor(int floor) => floor is >= 121 and <= 1120;

    private static bool CanLoseInMine(StackEntry stack, IItemCatalog catalog)
    {
        if (string.IsNullOrEmpty(stack.ItemId) || stack.Amount <= 0) return false;
        if (!catalog.TryGet(stack.ItemId, out var item)) return false;
        if (item.IsTool || item.Category == "Tool") return false;
        // Scythe and Galaxy Sword are never lost; rings are kept too.
        if (stack.ItemId is "weapon_47" or "weapon_4") return false;
        return !RingObjects.Contains(stack.ItemId);
    }

    // Object ids of the rings in Data/ObjectInformation (type "Ring").
    private static readonly HashSet<string> RingObjects = new(
        new[] { 516, 517, 518, 519, 520, 521, 522, 523, 524, 525, 526, 527, 528, 529, 530, 531, 532, 533, 534,
                801, 810, 811, 839, 859, 860, 861, 862, 863, 867, 868, 887, 888 }
            .Select(id => "object_" + id), StringComparer.Ordinal);
}

public sealed record MineArrivalRequest(Guid RequestId, int Floor);
public sealed record MineKnockoutRequest(Guid RequestId, int Floor);
/// <summary>Gold taken when knocked out in the mines on <paramref name="Day"/>.</summary>
public sealed record MineKnockout(int Day, long GoldLost);
/// <summary>An item bought back from Marlon: in the mailbox from <paramref name="ReadyDay"/>.</summary>
public sealed record RecoveredItem(string ItemId, int Amount, int ReadyDay);
/// <summary>Gold taken when passing out away from home at 2 AM, charged on the morning of <paramref name="Day"/>.</summary>
public sealed record PassOutCharge(int Day, long GoldLost, string Location);
