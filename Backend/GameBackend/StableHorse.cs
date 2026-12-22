/// <summary>
/// The farm's horse (Characters/Horse.cs), kept by the Stable (Buildings/Stable.cs). One per farm:
/// CarpenterMenu offers the Stable only while the farm has fewer stables than cabins + 1.
/// Position is the horse's standing point (the middle of its 96 x 32 bounding box) in Unity world
/// units, the same space as world presence, in <see cref="Location"/>.
/// </summary>
public sealed class HorseState
{
    /// <summary>The Stable this horse belongs to; a rebuilt stable brings a new horse (Stable.grabHorse).</summary>
    public Guid StableId { get; set; }
    /// <summary>Horse.Name. Kept when the stable is demolished: Farmer.horseName names the next horse.</summary>
    public string Name { get; set; } = "";
    public string Location { get; set; } = "Farm";
    public float X { get; set; }
    public float Y { get; set; }
    /// <summary>Character.FacingDirection: 0 up, 1 right, 2 down, 3 left.</summary>
    public int Facing { get; set; } = 3;
    /// <summary>Farmer.mount: the farmer is riding it, and it goes where the farmer goes.</summary>
    public bool Ridden { get; set; }
    /// <summary>Horse.hat: a "hat_N" item worn by the horse.</summary>
    public string? Hat { get; set; }
}

public sealed record HorseStatus(string StableId, string Name, string Location, float X, float Y, int Facing,
    bool Ridden, string? Hat, bool Exists = true);
/// <summary>A horse standing on a shared map, seen by the other farmers there.</summary>
public sealed record ParkedHorse(Guid OwnerId, string Name, string Location, float X, float Y, int Facing, string? Hat);

/// <summary>
/// Where every farmer's horse stands when nobody rides it (Horse is an NPC in its location, which all
/// farmers there see). Kept up to date whenever the owner's game state is sent.
/// </summary>
public static class ParkedHorses
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, ParkedHorse> Horses = new();

    public static void Set(Guid owner, ParkedHorse? horse)
    {
        if (horse == null) Horses.TryRemove(owner, out _);
        else Horses[owner] = horse;
    }

    public static ParkedHorse[] On(string location, Guid viewer) => Horses.Values
        .Where(horse => horse.OwnerId != viewer && string.Equals(horse.Location, location, StringComparison.Ordinal))
        .ToArray();
}

public sealed record HorseNameRequest(Guid RequestId, string? Name);
public sealed record HorseMountRequest(Guid RequestId);
public sealed record HorseDismountRequest(Guid RequestId, string? Location, float X, float Y, int Facing);
public sealed record HorseHatRequest(Guid RequestId, int Slot);
/// <summary>The Horse Flute played on map tile (TileX, TileY) of Location.</summary>
public sealed record HorseFluteRequest(Guid RequestId, string? Location, int TileX, int TileY);

public static partial class GameStateEndpoints
{
    internal const string StableKind = "Stable";
    private const float HorseReach = 2.5f;

    private static void MapStableHorse(WebApplication app)
    {
        app.MapPost("/api/game/horse/name", async (HttpRequest request, HorseNameRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => NameHorse(doc, input)));
        app.MapPost("/api/game/horse/mount", async (HttpRequest request, HorseMountRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => MountHorse(doc)));
        app.MapPost("/api/game/horse/dismount", async (HttpRequest request, HorseDismountRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => DismountHorse(doc, input)));
        app.MapPost("/api/game/horse/hat", async (HttpRequest request, HorseHatRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => HatHorse(doc, input)));
        app.MapPost("/api/game/horse/flute", async (HttpRequest request, HorseFluteRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => FluteHorse(doc, input)));
    }

    private static RanchBuilding? ReadyStable(StateDocument doc) =>
        doc.Progress.RanchHomes.FirstOrDefault(home => home.Kind == StableKind && home.LevelOn(doc.GameDay) >= 1);

    /// <summary>
    /// Stable.grabHorse: the horse stands at tile (tileX + 1, tileY + 1), the passable middle of the
    /// stable's bottom row; its bounding box (Position + (8, 16), 96 x 32) centres 1.875 tiles right
    /// of the stable's left edge and 1.5 tiles below its top.
    /// </summary>
    private static (float X, float Y) StableSpot(RanchBuilding stable) => (stable.X + 1.875f, -0.5f - stable.Y);

    /// <summary>The horse of the finished stable, made (or brought back to a rebuilt stable) on first use.</summary>
    private static HorseState? EnsureHorse(StateDocument doc)
    {
        var stable = ReadyStable(doc);
        if (stable == null) return null;
        var horse = doc.Progress.Horse;
        if (horse == null || horse.StableId != stable.Id)
        {
            var spot = StableSpot(stable);
            // Stable.performActionOnDemolition removed the old horse with its hat; the name stays
            // with the farmer (Farmer.horseName) and goes to the new one (updateHorseOwnership).
            doc.Progress.Horse = horse = new HorseState
            {
                StableId = stable.Id, Name = horse?.Name ?? "", Location = "Farm", X = spot.X, Y = spot.Y, Facing = 3
            };
        }
        return horse;
    }

    private static HorseStatus? HorseStatusFor(StateDocument doc)
    {
        var status = HorseStatusOf(doc);
        // Farms are each farmer's own: only a horse left on a shared map is shown to others.
        ParkedHorses.Set(doc.UserId, status == null || status.Ridden || status.Location is "Farm" or "FarmCave" ? null :
            new ParkedHorse(doc.UserId, status.Name, status.Location, status.X, status.Y, status.Facing, status.Hat));
        return status;
    }

    private static HorseStatus? HorseStatusOf(StateDocument doc)
    {
        var stable = ReadyStable(doc);
        if (stable == null) return null;
        var horse = doc.Progress.Horse;
        if (horse == null || horse.StableId != stable.Id)
        {
            var spot = StableSpot(stable);
            return new HorseStatus(stable.Id.ToString(), horse?.Name ?? "", "Farm", spot.X, spot.Y, 3, false, null);
        }
        return new HorseStatus(stable.Id.ToString(), horse.Name, horse.Location, horse.X, horse.Y, horse.Facing,
            horse.Ridden, horse.Hat);
    }

    /// <summary>
    /// Stable.dayUpdate → grabHorse and Horse.dayUpdate: every morning the horse is back in its
    /// stable facing left, nobody on it (Game1 dismounts the farmer at 2:00 and when passing out).
    /// </summary>
    private static void HorseMorning(StateDocument doc)
    {
        var horse = EnsureHorse(doc);
        var stable = ReadyStable(doc);
        if (horse == null || stable == null) return;
        var spot = StableSpot(stable);
        horse.Location = "Farm";
        horse.X = spot.X;
        horse.Y = spot.Y;
        horse.Facing = 3;
        horse.Ridden = false;
    }

    private static bool NearHorse(StateDocument doc, HorseState horse) =>
        WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, horse.Location, horse.X, horse.Y, HorseReach);

    /// <summary>Horse.nameHorse (the NamingMenu shown on the first checkAction of an unnamed horse).</summary>
    private static string? NameHorse(StateDocument doc, HorseNameRequest input)
    {
        var horse = EnsureHorse(doc);
        if (horse == null) return "Bạn chưa có chuồng ngựa.";
        if (horse.Name.Length > 0) return "Chú ngựa đã có tên rồi.";
        if (!horse.Ridden && !NearHorse(doc, horse)) return "Hãy đến gần chú ngựa.";
        string name = input.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 20 || !FarmerNames.IsSafeText(name))
            return "Tên ngựa phải có từ 1 đến 20 ký tự.";
        // nameHorse: a villager's name gets a trailing space so the two never mix up.
        if (QuestVillagers.Contains(name, StringComparer.Ordinal)) name += " ";
        horse.Name = name;
        // Strings\UI:Chat_HorseNamed, through Multiplayer.globalChatInfoMessage.
        WorldAnnouncements.Post($"{WorldSessionEndpoints.DisplayNameOf(doc.UserId) ?? "Một nông dân"} đã đặt tên cho ngựa của mình là '{name.TrimEnd()}'.");
        return null;
    }

    /// <summary>Horse.checkAction with nobody riding: the farmer jumps on (the horse must have a name first).</summary>
    private static string? MountHorse(StateDocument doc)
    {
        var horse = EnsureHorse(doc);
        if (horse == null) return "Bạn chưa có chuồng ngựa.";
        if (horse.Ridden) return "Bạn đang cưỡi ngựa.";
        if (horse.Name.Length == 0) return "Hãy đặt tên cho chú ngựa trước.";
        if (!NearHorse(doc, horse)) return "Hãy đến gần chú ngựa.";
        horse.Ridden = true;
        return null;
    }

    /// <summary>
    /// Horse.dismount: the horse stays where the farmer got off (Game1 also dismounts before a warp
    /// into a building, so the horse waits outside the door). A farmer whose presence is already on
    /// the other side of the door may still leave the horse at the door it came from.
    /// </summary>
    private static string? DismountHorse(StateDocument doc, HorseDismountRequest input)
    {
        var horse = EnsureHorse(doc);
        if (horse == null) return "Bạn chưa có chuồng ngựa.";
        if (!horse.Ridden) return "Bạn không cưỡi ngựa.";
        string location = input.Location?.Trim() ?? "";
        if (location.Length is < 1 or > 64 || !location.All(c => char.IsLetterOrDigit(c) || c is '_' or '-') ||
            !float.IsFinite(input.X) || !float.IsFinite(input.Y) || MathF.Abs(input.X) > 10_000 ||
            MathF.Abs(input.Y) > 10_000 || input.Facing is < 0 or > 3)
            return "Vị trí ngựa không hợp lệ.";
        bool presenceHere = WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, location, input.X, input.Y, 100_000f);
        if (presenceHere && !WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, location, input.X, input.Y, 3f))
            return "Hãy xuống ngựa ở chỗ bạn đang đứng.";
        horse.Location = location;
        horse.X = input.X;
        horse.Y = input.Y;
        horse.Facing = input.Facing;
        horse.Ridden = false;
        return null;
    }

    /// <summary>
    /// Horse.checkAction with a Hat as the current item: a horse already wearing one drops it
    /// (Game1.createItemDebris at the horse's Position: on the ground by its tile, picked up like any
    /// debris) and the held hat stays in hand; otherwise the held hat goes on the horse ("dirtyHit").
    /// </summary>
    private static string? HatHorse(StateDocument doc, HorseHatRequest input)
    {
        var horse = EnsureHorse(doc);
        if (horse == null) return "Bạn chưa có chuồng ngựa.";
        if (horse.Ridden) return "Bạn đang cưỡi ngựa.";
        if (horse.Name.Length == 0) return "Hãy đặt tên cho chú ngựa trước.";
        if (!NearHorse(doc, horse)) return "Hãy đến gần chú ngựa.";
        var stack = doc.Inventory.Find(s => s.Slot == input.Slot);
        if (stack == null || stack.Amount < 1 || !EquipmentRules.Fits("hat", stack.ItemId)) return "Hãy cầm một chiếc mũ.";
        if (horse.Hat != null)
        {
            // The horse's Position is the tile its box starts on: the standing point's tile.
            Drop(doc, horse.Location, (int)MathF.Floor(horse.X), -(int)MathF.Floor(horse.Y), horse.Hat, 1);
            horse.Hat = null;
            return null;
        }
        horse.Hat = stack.ItemId;
        stack.Amount--;
        if (stack.Amount == 0) doc.Inventory.Remove(stack);
        return null;
    }

    /// <summary>
    /// Object.performUseAction for the Horse Flute (911) and FarmerTeam.OnRequestHorseWarp: the
    /// horse comes to the farmer's tile (Game1.warpCharacter puts its Position on the tile). The
    /// flute is not used up. Utility.GetHorseWarpRestrictionsForFarmer: a named horse that nobody
    /// rides; the client checks the outdoors and the room for it.
    /// </summary>
    private static string? FluteHorse(StateDocument doc, HorseFluteRequest input)
    {
        if (!doc.Inventory.Any(stack => stack.ItemId == HorseFluteId && stack.Amount > 0))
            return "Bạn cần Sáo gọi ngựa.";
        var horse = EnsureHorse(doc);
        if (horse == null || horse.Name.Length == 0) return "Bạn không có ngựa.";
        if (horse.Ridden) return "Ngựa đang được cưỡi.";
        string location = input.Location?.Trim() ?? "";
        if (location.Length is < 1 or > 64 || !location.All(c => char.IsLetterOrDigit(c) || c is '_' or '-') ||
            input.TileX is < 0 or > 1000 || input.TileY is < 0 or > 1000)
            return "Vị trí không hợp lệ.";
        if (!WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, location, input.TileX + 0.5f, 0.5f - input.TileY, 1.5f))
            return "Hãy đứng yên khi thổi sáo.";
        horse.Location = location;
        horse.X = input.TileX + 0.875f;
        horse.Y = 0.5f - input.TileY;
        return null;
    }

    private const string HorseFluteId = "object_911";

    /// <summary>
    /// Admin "Nông trại" tab: a finished Stable right above the farmer's map tile (X, Y), so the
    /// farmer stands in front of its open middle; the same site rules as Robin's.
    /// </summary>
    private static string? AdminPlaceStable(StateDocument doc, GameDb db, int x, int y)
    {
        if (doc.Progress.RanchHomes.Any(home => home.Kind == StableKind)) return "Nông trại đã có chuồng ngựa.";
        int left = x - 1, top = y - 2;
        string? site = RanchSiteError(doc, db, StableKind, left, top, Guid.Empty);
        if (site != null) return site;
        doc.Progress.RanchHomes.Add(new RanchBuilding(Guid.NewGuid(), StableKind, left, top, 0, 1, doc.GameDay));
        ClearGrassUnder(doc, StableKind, left, top);
        EnsureHorse(doc);
        return null;
    }

    /// <summary>CarpenterMenu: the Stable is offered only while the farm has none (no cabins here).</summary>
    private static string? StableOrderError(StateDocument doc, string kind) =>
        kind == StableKind && doc.Progress.RanchHomes.Any(home => home.Kind == StableKind)
            ? "Nông trại đã có chuồng ngựa." : null;

    /// <summary>
    /// BuildableGameLocation.isBuildable: weeds, stones, twigs and wild trees (isTileOccupiedForPlacement)
    /// stop any building; grass is passable and is cleared from under the new site.
    /// </summary>
    private static bool FarmDebrisBlocks(StateDocument doc, Func<int, int, bool> blocked) =>
        doc.Progress.FarmDebris.Any(debris => debris.Kind != "grass" && blocked(debris.X, debris.Y));

    private static void ClearGrassUnder(StateDocument doc, string kind, int x, int y)
    {
        var footprint = FootprintOf(kind);
        doc.Progress.FarmDebris.RemoveAll(debris => debris.Kind == "grass" &&
            Covers(x, y, footprint.Width, footprint.Height, debris.X, debris.Y));
        // isBuildable: an artifact spot (590) does not stop a building, and buildStructure removes it.
        doc.Progress.ArtifactSpots.RemoveAll(spot => spot.Location == "Farm" &&
            Covers(x, y, footprint.Width, footprint.Height, spot.X, spot.Y));
    }
}
