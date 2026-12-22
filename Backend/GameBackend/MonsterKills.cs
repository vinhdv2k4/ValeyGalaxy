using System.Globalization;
using System.Text.Json;

/// <summary>
/// A mine monster killed by the farmer (GameLocation.damageMonster's death branch): the server checks the
/// kill could have happened (the kind lives on that floor, the farmer is there and near, a cap per floor
/// visit), then does what the original does on the farmer's side: the slay-quest count, Stats.monsterKilled,
/// MineShaft / GameLocation.monsterDrop rolled here (the client's amounts are never trusted) and
/// gainExperience(4, ExperienceGained).
/// </summary>
public static partial class GameStateEndpoints
{
    private const string MonsterKillClaim = "mine_kill", MonsterSpecialClaim = "mine_special", MonsterHeldClaim = "mine_held";
    // populateLevel lays up to ~2% of a floor's tiles with monsters (2.5% on infested floors), and the fog
    // brings a flier every 4 s: a cap per floor visit against made-up kills.
    private const int MaxMonsterKillsPerVisit = 150;
    // A floor's special item is carried by 0.175% / 1% of its monsters: one a visit at most.
    private const int MaxSpecialItemsPerVisit = 1;
    // BigSlime.heldObject (1%, drawn inside it, so the client that spawned it says so): one a visit at most,
    // only a BigSlime from mine area 40 down.
    private const int MaxHeldObjectsPerVisit = 1;
    private const int CombatSkill = 4;
    /// <summary>GreenSlime.makePrismatic, for the Wizard's special order.</summary>
    internal const string PrismaticKind = "PrismaticSlime";

    private static string? MonsterKilled(GameDb db, StateDocument doc, IItemCatalog items, MonsterKillRequest input)
    {
        string floor = input.Floor.ToString(CultureInfo.InvariantCulture);
        var kill = MonsterRules.Resolve(input.Kind, input.Floor);
        // MineShaft.populateLevel: a prismatic slime a floor at most, only while the Wizard's order asks for one.
        bool prismatic = input.Kind == PrismaticKind;
        if (prismatic && (SpecialOrders.Running(doc.Progress, "Wizard2") == null || db.ResourceClaims.Any(c => c.UserId == doc.UserId &&
                c.Location == input.Floor.ToString(CultureInfo.InvariantCulture) + "#" + input.Visit.ToString(CultureInfo.InvariantCulture) &&
                c.ItemId == PrismaticKind)))
            return "Không ghi nhận được quái vật này.";
        if (kill == null || input.Floor < 1 || input.Floor > 120 && input.Floor != 77377 && !IsSkullCavernFloor(input.Floor) ||
            !MonsterRules.LivesOn(input.Kind!, input.Floor) || input.Visit == 0 ||
            input.TileX is < 0 or > 512 || input.TileY is < 0 or > 512 ||
            !WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, floor))
            return "Không ghi nhận được quái vật này.";
        // Weapons reach a couple of tiles, bombs and the slingshot further: the farmer must be close.
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, floor, input.TileX, input.TileY, 10f))
            return "Không ghi nhận được quái vật này.";
        string day = doc.GameDay.ToString(CultureInfo.InvariantCulture);
        string location = floor + "#" + input.Visit.ToString(CultureInfo.InvariantCulture);
        var visitClaims = db.ResourceClaims.Where(c => c.UserId == doc.UserId && c.Day == day && c.Location == location);
        if (visitClaims.Count(c => c.ItemId == MonsterKillClaim) >= MaxMonsterKillsPerVisit)
            return "Không ghi nhận được quái vật này.";
        var visitsToday = db.ResourceClaims.Where(c => c.UserId == doc.UserId && c.Day == day && c.Location.Contains("#"))
            .Select(c => c.Location).Distinct().ToList();
        if (!visitsToday.Contains(location) && visitsToday.Count >= MaxMineVisitsPerDay)
            return GameErrors.MineFloorLimit;
        string key = "kills/" + day;
        int killed = doc.Progress.FestivalScores.GetValueOrDefault(key);
        if (killed >= MaxMonsterKillsPerDay) return null;
        bool special = input.Special &&
            visitClaims.Count(c => c.ItemId == MonsterSpecialClaim) < MaxSpecialItemsPerVisit;
        bool held = input.Held && input.Kind == "BigSlime" && MonsterRules.MineArea(input.Floor) >= 40 &&
            visitClaims.Count(c => c.ItemId == MonsterHeldClaim) < MaxHeldObjectsPerVisit;

        var random = new Random(HashCode.Combine(doc.UserId, input.RequestId));
        var equipment = doc.Progress.Equipment;
        bool burglar = equipment?.LeftRing == "object_526" || equipment?.RightRing == "object_526";
        int hotJava = (equipment?.LeftRing == "object_860" ? 1 : 0) + (equipment?.RightRing == "object_860" ? 1 : 0);
        var finds = MonsterRules.RollDrops(kill, input.Kind!, input.Floor, special, input.Color,
            doc.DeepestMineFloor >= 120, burglar, input.TileX, input.TileY, doc.GameDay, random, held, hotJava);
        // GreenSlime.getExtraDropItems: a prismatic slime gives its jelly in place of a slime's extras; Ghost's: ectoplasm
        // one time in ten and a half while the Wizard asks for it and none was found.
        if (prismatic) finds.Add(new ArtifactDigResult("object_" + SpecialOrders.PrismaticJelly, 1));
        else if (input.Kind is "Ghost" or "CarbonGhost" && SpecialOrders.Running(doc.Progress, "Wizard") != null &&
            !doc.Progress.Milestones.Seen.Contains(SpecialOrders.EctoplasmDrop))
            for (int roll = 0; roll < (burglar ? 2 : 1); roll++)
                if (random.NextDouble() < 0.095) finds.Add(new ArtifactDigResult("object_" + SpecialOrders.Ectoplasm, 1));
        // GameLocation.monsterDrop: a secret note.
        if (FindSecretNote(doc, 0.033) is string note) finds.Add(new ArtifactDigResult(note, 1));
        // What does not fit in the bag is left out (in the original it would lie on the floor); the kill
        // still counts.
        var granted = new List<ArtifactDigResult>();
        foreach (var find in finds)
            if (GrantMineFinds(doc, items, [find]) == null && doc.MineFinds != null) granted.AddRange(doc.MineFinds);
        doc.MineFinds = granted.ToArray();

        foreach (string old in doc.Progress.FestivalScores.Keys.Where(k => k.StartsWith("kills/", StringComparison.Ordinal) && k != key).ToArray())
            doc.Progress.FestivalScores.Remove(old);
        doc.Progress.FestivalScores[key] = killed + 1;
        // The claims only count kills: keyed by the request, not the tile, as several monsters can die on one
        // tile in a visit (the claim key includes the tile).
        int slot = input.RequestId.GetHashCode() & 0x7fffffff;
        void Claim(string item) => db.ResourceClaims.Add(new ResourceClaim { UserId = doc.UserId, Day = day,
            Location = location, TileX = -1, TileY = slot, ItemId = item, Amount = 1 });
        Claim(MonsterKillClaim);
        if (special) Claim(MonsterSpecialClaim);
        if (prismatic) Claim(PrismaticKind);
        if (held) Claim(MonsterHeldClaim);
        // checkForQuestComplete(..., character.Name, 4): the slay quests.
        QuestJournal.OnMonsterKilled(doc.Progress, kill.Name);
        // Stats.monsterKilled(character.Name), the slayer goals' counts.
        doc.Progress.MonstersKilled[kill.Name] = doc.Progress.MonstersKilled.GetValueOrDefault(kill.Name) + 1;
        // who.gainExperience(4, character.ExperienceGained), off the farm.
        GainExperience(doc, CombatSkill, kill.Experience);
        return null;
    }
}

/// <summary>
/// Data/Monsters and the mine monster constructors (GreenSlime, Bat, Bug, BigSlime, RockGolem, Skeleton,
/// Serpent, Mummy, DinoMonster) as far as the drops and the experience go.
/// </summary>
public static class MonsterRules
{
    /// <summary>A Data/Monsters entry: experience, whether it is a mine monster, and its objectsToDrop rolls.</summary>
    public sealed record Entry(string Name, int Health, int Damage, int Experience, bool MineMonster,
        (int Id, double Chance)[] Drops);

    /// <summary>The monster a kind is on a floor: its name (the kill counts), its data entry, its experience.</summary>
    public sealed record Kill(string Name, Entry Data, int Experience);

    private static readonly Lazy<Dictionary<string, Entry>> All = new(Load);

    public static Entry? Data(string name) => All.Value.GetValueOrDefault(name);

    private static Dictionary<string, Entry> Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "Monsters.json");
        var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new();
        var result = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var (name, value) in raw)
        {
            string[] fields = value.Split('/');
            if (fields.Length < 14) continue;
            int Int(int index) => int.TryParse(fields[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
            var drops = new List<(int, double)>();
            string[] pairs = fields[6].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i + 1 < pairs.Length; i += 2)
                if (int.TryParse(pairs[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) &&
                    double.TryParse(pairs[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double chance))
                    drops.Add((id, chance));
            // parseMonsterInfo: an experience field that does not parse gives 1.
            int experience = int.TryParse(fields[13], NumberStyles.Integer, CultureInfo.InvariantCulture, out int xp) ? xp : 1;
            result[name] = new Entry(name, Int(0), Int(1), experience,
                string.Equals(fields[12], "true", StringComparison.OrdinalIgnoreCase), drops.ToArray());
        }
        return result;
    }

    /// <summary>MineShaft.getMineArea: 0, 10, 40, 80, 121 for the Skull Cavern, 77377 for the quarry.</summary>
    public static int MineArea(int floor) => floor == 77377 ? 77377 : floor > 120 ? 121 :
        floor >= 80 ? 80 : floor >= 40 ? 40 : floor >= 10 ? 10 : 0;

    private static bool Skull(int floor) => floor > 120 && floor != 77377;

    public static Kill? Resolve(string? kind, int floor)
    {
        string? name = MineMonsterNames.For(kind, floor);
        if (name == null) return null;
        // Bat(position, 77377): parseMonsterInfo("Lava Bat") renamed "Haunted Skull".
        // A prismatic slime is the floor's own slime, renamed.
        Entry? data = Data(name == "Haunted Skull" ? "Lava Bat" : name == SpecialOrders.PrismaticSlime ? MineMonsterNames.For("GreenSlime", floor)! : name);
        if (data == null) return null;
        int experience = data.Experience;
        // BigSlime(position, mineArea): experience x2 at 40, x3 at 80 and in the Skull Cavern.
        if (kind == "BigSlime")
            experience *= MineArea(floor) switch { 40 => 2, 80 or 121 => 3, _ => 1 };
        return new Kill(name, data, experience);
    }

    /// <summary>
    /// MineShaft.getMonsterForThisLevel and the floor's other spawns (flying monsters, the infested floors'
    /// bat, a Big Slime's slimes, a Grub's fly): whether the kind can be met on the floor at all.
    /// </summary>
    public static bool LivesOn(string kind, int floor)
    {
        bool skull = Skull(floor), quarry = floor == 77377;
        bool upper = !skull && !quarry && floor <= 29, mid = !skull && !quarry && floor is >= 40 and <= 79,
            deep = !skull && !quarry && floor is >= 80 and <= 120;
        return kind switch
        {
            "GreenSlime" or GameStateEndpoints.PrismaticKind => true,
            // Slime-area infested floors and the Skull Cavern.
            "BigSlime" => skull || !quarry && floor <= 120,
            "Bat" => true,
            "Bug" => upper || skull,
            "Duggy" or "RockCrab" or "Grub" or "Fly" => upper,
            "RockGolem" => !skull && !quarry && floor is >= 30 and <= 39,
            "FrostBat" or "DustSpirit" or "Skeleton" => mid,
            "Ghost" => !skull && !quarry && floor is >= 50 and <= 79,
            "RedSlime" or "MetalHead" or "ShadowBrute" or "ShadowShaman" or "LavaCrab" => deep,
            "SquidKid" => !skull && !quarry && floor is >= 90 and <= 120,
            "Serpent" or "Mummy" or "CarbonGhost" => skull,
            "IridiumCrab" => skull && floor >= 146,
            "PepperRex" => skull && floor >= 126,
            _ => false
        };
    }

    /// <summary>
    /// MineShaft.monsterDrop: the floor's special item instead of everything else; otherwise
    /// GameLocation.monsterDrop: objectsToDrop (parseMonsterInfo's rolls, the constructor's and
    /// InitializeForLocation's additions), the Burglar's Ring rolling the data drops again, then
    /// getExtraDropItems (twice with the Burglar's Ring). A negative index is a resource debris
    /// (Debris type 4 Coal, 6 Gold Ore...) of 1-3 pieces. Each Hot Java Ring worn
    /// (Ring.onMonsterSlay 860, before monsterDrop) adds a Coffee 25% of the time, else a Triple Shot
    /// Espresso 10%; a monster carrying the floor's special item drops only that.
    /// </summary>
    public static List<ArtifactDigResult> RollDrops(Kill kill, string kind, int floor, bool special, int color,
        bool reachedBottom, bool burglar, int tileX, int tileY, int day, Random random, bool held = false,
        int hotJavaRings = 0)
    {
        var finds = new List<ArtifactDigResult>();
        if (special)
        {
            finds.Add(new ArtifactDigResult(GameStateEndpoints.SpecialMineItem(floor, tileX, tileY, day), 1));
            return finds;
        }
        var objects = new List<int>();
        bool hauntedSkull = kill.Name == "Haunted Skull";
        // parseMonsterInfo; the Haunted Skull clears its list.
        if (!hauntedSkull) RollData(kill.Data, objects, random);
        // GreenSlime(position, mineLevel > 120): Iridium Ore while 8%, an Iridium Bar 0.9%.
        if (kind is "GreenSlime" or GameStateEndpoints.PrismaticKind && Skull(floor))
        {
            while (random.NextDouble() < 0.08) objects.Add(386);
            if (random.NextDouble() < 0.009) objects.Add(337);
        }
        // InitializeForLocation: after the mine's bottom, a mine monster carries a Diamond or Prismatic Shard 0.1%.
        if (reachedBottom && kill.Data.MineMonster && random.NextDouble() < 0.001)
            objects.Add(random.NextDouble() < 0.5 ? 72 : 74);
        for (int ring = 0; ring < hotJavaRings; ring++)
        {
            if (random.NextDouble() < 0.25) objects.Add(395);
            else if (random.NextDouble() < 0.1) objects.Add(253);
        }
        if (burglar) RollData(kill.Data, objects, random);
        foreach (int index in objects)
        {
            if (index < 0) finds.Add(new ArtifactDigResult(ObjectId(DebrisResource(-index)), random.Next(1, 4)));
            else finds.Add(new ArtifactDigResult(ObjectId(index), 1));
        }
        finds.AddRange(ExtraDrops(kind, floor, color, random, held));
        if (burglar) finds.AddRange(ExtraDrops(kind, floor, color, random, held));
        return finds;
    }

    private static void RollData(Entry data, List<int> objects, Random random)
    {
        foreach (var (id, chance) in data.Drops)
            if (random.NextDouble() < chance) objects.Add(id);
    }

    /// <summary>Debris(type, n, ...): the resource a debris type number stands for.</summary>
    public static int DebrisResource(int type) => type switch
    {
        0 => 378, 2 => 380, 4 => 382, 6 => 384, 10 => 386, 12 => 388, 14 => 390, _ => type
    };

    private static string ObjectId(int index) => "object_" + index.ToString(CultureInfo.InvariantCulture);

    /// <summary>The getExtraDropItems of each kind.</summary>
    public static List<ArtifactDigResult> ExtraDrops(string kind, int floor, int color, Random random, bool held = false)
    {
        var extra = new List<ArtifactDigResult>();
        void Add(int index, int amount = 1) => extra.Add(new ArtifactDigResult(ObjectId(index), amount));
        switch (kind)
        {
            case "GreenSlime" or "RedSlime":
                if (color < 0 || !SlimeColorPlausible(floor, color)) break;
                int r = color >> 16 & 255, g = color >> 8 & 255, b = color & 255;
                if (r < 80 && g < 80 && b < 80)
                {
                    Add(382);
                    if (random.NextDouble() < 0.05) Add(553);
                    if (random.NextDouble() < 0.05) Add(539);
                }
                else if (r > 200 && g > 180 && b < 50) Add(384, 2);
                else if (r > 220 && g > 90 && g < 150 && b < 50) Add(378, 2);
                else if (r > 230 && g > 230 && b > 230)
                {
                    if (r % 2 == 1)
                    {
                        Add(338);
                        if (g % 2 == 1) Add(338);
                    }
                    else Add(380);
                    if (r % 2 == 0 && g % 2 == 0 && b % 2 == 0 || r == 255 && g == 255 && b == 255) Add(72);
                }
                else if (r > 150 && g > 150 && b > 150) Add(390, 2);
                // specialNumber = Next(100); a first-generation slime needs it to be a multiple of 4.
                else if (r > 150 && b > 180 && g < 50 && random.Next(100) % 4 == 0)
                {
                    Add(386, 2);
                    if (random.NextDouble() < 0.005) Add(485);
                }
                break;
            case "Bug":
                // The Armored Bug (area 121): a Bug Steak (874) 10%.
                if (Skull(floor) && random.NextDouble() <= 0.1) Add(874);
                break;
            case "Skeleton":
                // MeleeWeapon(5), the Bone Sword, 4%.
                if (random.NextDouble() < 0.04) extra.Add(new ArtifactDigResult("weapon_5", 1));
                break;
            case "Serpent" or "Mummy":
                if (random.NextDouble() < 0.002) Add(485);
                break;
            case "BigSlime":
                // getExtraDropItems: the heldObject when it has one, the Pink Cake (221) its constructor gave
                // 1% of them from mine area 40 down (rolled where it spawned, where it is drawn).
                if (held && MineArea(floor) >= 40) Add(221);
                break;
            case "PepperRex":
                if (random.NextDouble() < 0.1) Add(107);
                else Add(random.Next(3) switch { 0 => 580, 1 => 583, _ => 584 });
                break;
        }
        return extra;
    }

    /// <summary>
    /// Whether a slime colour is one GreenSlime(position, mineLevel) can give on the floor: the band's
    /// formula (g / Next(2, 10) and the 1% / 10% variants), the special item's colour (x 0.7), the gold
    /// slime (255, 255, 50), the Skull Cavern's BlueViolet shifted up to 20 a channel.
    /// </summary>
    public static bool SlimeColorPlausible(int floor, int color)
    {
        int r = color >> 16 & 255, g = color >> 8 & 255, b = color & 255;
        if (r == 255 && g == 255 && b == 50 && !Skull(floor)) return true;
        static bool Divided(int value, int of)
        {
            for (int k = 2; k < 10; k++) if (value == of / k) return true;
            return false;
        }
        if (floor == 77377) return false;
        if (Skull(floor)) return Math.Abs(r - 138) <= 21 && Math.Abs(g - 43) <= 21 && Math.Abs(b - 226) <= 21;
        if (floor < 40)
            return r == 143 && g == 178 && b == 0 || g >= 200 && Divided(r, g) && (b == 255 || b == 255 - g);
        if (floor < 80)
            return r == 0 && g == 0 && b == 0 || b >= 200 && (r == 180 || Divided(r, b)) && (g == 255 || g == 255 - b / 3);
        return r == 35 && g == 7 && b == 35 || r >= 200 && (g == 255 || g == 255 - r) && Divided(b, r);
    }
}

public sealed record MonsterKillCount(string Name, int Count);
