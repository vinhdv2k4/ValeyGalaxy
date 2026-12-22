#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;

// Plain C#: the game and the backend (GameBackend.csproj) compile the same file.
namespace NpcSchedules
{
    /// <summary>Where a villager starts the day (Game1.loadForNewGame).</summary>
    internal sealed class NpcHome
    {
        internal readonly string Map;
        internal readonly NpcTile Tile;
        internal readonly int Facing;
        internal readonly bool Female;

        private NpcHome(string map, int x, int y, int facing, bool female = false)
        {
            Map = map;
            Tile = new NpcTile(x, y);
            Facing = facing;
            Female = female;
        }

        internal static readonly IReadOnlyDictionary<string, NpcHome> All =
            new Dictionary<string, NpcHome>(StringComparer.Ordinal)
            {
                ["George"] = new NpcHome("JoshHouse", 16, 22, 0), ["Evelyn"] = new NpcHome("JoshHouse", 2, 17, 1, true),
                ["Alex"] = new NpcHome("JoshHouse", 19, 5, 3), ["Emily"] = new NpcHome("HaleyHouse", 16, 5, 2, true),
                ["Haley"] = new NpcHome("HaleyHouse", 8, 7, 1, true), ["Jodi"] = new NpcHome("SamHouse", 4, 5, 0, true),
                ["Sam"] = new NpcHome("SamHouse", 22, 13, 1), ["Vincent"] = new NpcHome("SamHouse", 10, 23, 2),
                ["Kent"] = new NpcHome("SamHouse", 8, 13, 2), ["Clint"] = new NpcHome("Blacksmith", 3, 13, 2),
                ["Lewis"] = new NpcHome("ManorHouse", 8, 5, 0), ["Caroline"] = new NpcHome("SeedShop", 22, 5, 2, true),
                ["Abigail"] = new NpcHome("SeedShop", 1, 9, 3, true), ["Pierre"] = new NpcHome("SeedShop", 4, 17, 2),
                ["Gus"] = new NpcHome("Saloon", 18, 6, 2), ["Pam"] = new NpcHome("Trailer", 15, 4, 2, true),
                ["Penny"] = new NpcHome("Trailer", 4, 9, 1, true), ["Harvey"] = new NpcHome("HarveyRoom", 13, 4, 1),
                ["Elliott"] = new NpcHome("ElliottHouse", 1, 5, 0), ["Maru"] = new NpcHome("ScienceHouse", 2, 4, 3, true),
                ["Robin"] = new NpcHome("ScienceHouse", 21, 4, 1, true), ["Demetrius"] = new NpcHome("ScienceHouse", 19, 4, 1),
                ["Sebastian"] = new NpcHome("SebastianRoom", 10, 9, 1), ["Linus"] = new NpcHome("Tent", 2, 2, 2),
                ["Wizard"] = new NpcHome("WizardHouse", 3, 17, 2), ["Marnie"] = new NpcHome("AnimalShop", 12, 14, 2, true),
                ["Shane"] = new NpcHome("AnimalShop", 25, 6, 3), ["Jas"] = new NpcHome("AnimalShop", 4, 6, 2, true),
                ["Leah"] = new NpcHome("LeahHouse", 3, 7, 3, true), ["Sandy"] = new NpcHome("SandyHouse", 2, 5, 2, true),
                ["Gunther"] = new NpcHome("ArchaeologyHouse", 3, 8, 2), ["Marlon"] = new NpcHome("AdventureGuild", 5, 11, 2),
                ["Willy"] = new NpcHome("FishShop", 5, 4, 2), ["Dwarf"] = new NpcHome("Mine", 43, 6, 2),
                ["Krobus"] = new NpcHome("Sewer", 31, 17, 2)
            };

        /// <summary>Kent comes home in year 2; Willy is away on the farm's first day.</summary>
        internal static bool IsInTown(string npc, int absoluteDay) =>
            npc == "Kent" ? absoluteDay > 112 : npc != "Willy" || absoluteDay >= 2;
    }

    /// <summary>What NPC.getSchedule asks the day and the farmer's save for.</summary>
    internal sealed class NpcScheduleDay
    {
        /// <summary>Stats.DaysPlayed: 1 is spring 1 of year 1.</summary>
        internal int AbsoluteDay = 1;
        internal bool Raining;
        /// <summary>The "rain2" roll when it is already known.</summary>
        internal bool? SecondRain;
        /// <summary>Friendship points with a villager (250 a heart).</summary>
        internal Func<string, int> Friendship = _ => 0;
        /// <summary>Mail flags and world states: "ccVault" (the bus runs), "beachBridgeFixed", "saloonSportsRoom".</summary>
        internal Func<string, bool> Flag = _ => false;
        /// <summary>Event 191393: the community center is open and JojaMart has closed.</summary>
        internal bool CommunityCenterOpen;

        internal int DayOfMonth => (AbsoluteDay - 1) % 28 + 1;
        internal string Season => Seasons[(AbsoluteDay - 1) / 28 % 4];
        internal string Weekday => Weekdays[(AbsoluteDay - 1) % 7];
        internal int Hearts(string npc) => Math.Max(0, Friendship(npc)) / 250;

        private static readonly string[] Seasons = { "spring", "summer", "fall", "winter" };
        private static readonly string[] Weekdays = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };

        /// <summary>Game1.isLocationAccessible.</summary>
        internal bool IsAccessible(string location) => location switch
        {
            "CommunityCenter" => CommunityCenterOpen,
            "JojaMart" => !CommunityCenterOpen,
            "Railroad" => AbsoluteDay > 31,
            _ => true
        };

        /// <summary>The map as it is today: the Beach with its bridge repaired, the restored community center.</summary>
        internal string PathMap(string location) =>
            location == "Beach" && Flag("beachBridgeFixed") || location == "CommunityCenter" && CommunityCenterOpen
                ? location + "+" : location == "Trailer" && PamHouse ? BigTrailer : location;

        internal const string BigTrailer = "Trailer_Big";
        /// <summary>"pamHouseUpgrade": Robin has turned the trailer into a house; its door leads to (13, 24).</summary>
        internal bool PamHouse => Flag("pamHouseUpgrade");
        internal static NpcTile Arrival(NpcPathLink link, bool pamHouse) =>
            pamHouse && link.Target == "Trailer" ? new NpcTile(13, 24) : new NpcTile(link.TargetX, link.TargetY);

        /// <summary>
        /// Game1.random.NextDouble() &lt; 0.5 for "rain2": rolled from the day and the name, so a save resumed in
        /// the middle of the day and the server both find the villager on the same round.
        /// </summary>
        internal bool SecondRainRoute(string npc)
        {
            if (SecondRain.HasValue) return SecondRain.Value;
            uint roll = 2166136261;
            foreach (char c in npc) roll = (roll ^ c) * 16777619;
            roll = (roll ^ (uint)AbsoluteDay) * 16777619;
            roll ^= roll >> 15;
            return (roll * 2654435761 >> 16 & 1) == 0;
        }
    }

    /// <summary>SchedulePathDescription: a walk that starts at <see cref="Time"/>.</summary>
    internal sealed class NpcWalk
    {
        internal int Time;
        internal string Location;
        internal NpcTile Tile;
        internal int Facing;
        internal string Behavior, Message;
        /// <summary>The maps walked through, the first and the last included.</summary>
        internal IReadOnlyList<string> Maps;
        /// <summary>The tiles of every map one after the other; null when there is no way.</summary>
        internal List<NpcTile> Route;
    }

    /// <summary>A villager's day: the starting place and the walks, in time order.</summary>
    internal sealed class NpcDayPlan
    {
        /// <summary>The schedule entry used (dayScheduleName); null when the villager stays at home all day.</summary>
        internal string Key;
        internal string StartMap;
        internal NpcTile StartTile;
        internal int StartFacing;
        internal bool PamHouse;
        internal readonly List<NpcWalk> Walks = new List<NpcWalk>();

        /// <summary>Whether the villager is on <paramref name="map"/> at some moment of the day.</summary>
        internal bool Visits(string map)
        {
            if (StartMap == map) return true;
            foreach (NpcWalk walk in Walks)
                foreach (string visited in walk.Maps)
                    if (visited == map) return true;
            return false;
        }
    }

    /// <summary>NPC.getSchedule, parseMasterSchedule and changeScheduleForLocationAccessibility.</summary>
    internal sealed class NpcScheduleRules
    {
        private readonly string npc;
        private readonly NpcHome home;
        private readonly IReadOnlyDictionary<string, string> entries;
        private readonly NpcScheduleDay day;
        private readonly NpcPathWorld world;
        private readonly Func<string, bool> hasAnimation;
        private readonly bool mapsOnly;
        private string lastKey;

        private NpcScheduleRules(string npc, NpcHome home, IReadOnlyDictionary<string, string> entries, NpcScheduleDay day,
            NpcPathWorld world, Func<string, bool> hasAnimation, bool mapsOnly)
        {
            this.npc = npc;
            this.home = home;
            this.entries = entries;
            this.day = day;
            this.world = world;
            this.hasAnimation = hasAnimation;
            this.mapsOnly = mapsOnly;
        }

        /// <param name="entries">The villager's schedule file; null for one who never leaves home.</param>
        /// <param name="mapsOnly">Leaves the tiles of the walks (and so the "a" times) out.</param>
        /// <param name="hasAnimation">Whether Data/animationDescriptions has that behaviour ("abigail_sleep").</param>
        internal static NpcDayPlan Plan(string npc, IReadOnlyDictionary<string, string> entries, NpcScheduleDay day,
            NpcPathWorld world, Func<string, bool> hasAnimation, bool mapsOnly = false)
        {
            if (!NpcHome.All.TryGetValue(npc, out NpcHome home)) return null;
            var plan = new NpcDayPlan { StartMap = home.Map, StartTile = home.Tile, StartFacing = home.Facing, PamHouse = day.PamHouse };
            if (entries == null) return plan;
            var rules = new NpcScheduleRules(npc, home, entries, day, world, hasAnimation, mapsOnly);
            string key = rules.Choose();
            if (key == null || !rules.Parse(key, plan, 0)) return plan;
            plan.Key = rules.lastKey;
            return plan;
        }

        /// <summary>The entry NPC.getSchedule starts from, before any GOTO.</summary>
        internal static string ChooseKey(string npc, IReadOnlyDictionary<string, string> entries, NpcScheduleDay day) =>
            new NpcScheduleRules(npc, null, entries, day, null, null, true).Choose();

        private string Choose()
        {
            string season = day.Season, weekday = day.Weekday;
            string date = day.DayOfMonth.ToString(CultureInfo.InvariantCulture);
            if (entries.ContainsKey(season + "_" + date)) return season + "_" + date;
            if (WithHearts(date) is string close) return close;
            if (entries.ContainsKey(date)) return date;
            if (npc == "Pam" && day.Flag("ccVault")) return "bus";
            if (day.Raining)
            {
                if (entries.ContainsKey("rain2") && day.SecondRainRoute(npc)) return "rain2";
                if (entries.ContainsKey("rain")) return "rain";
            }
            if (WithHearts(season + "_" + weekday) is string friend) return friend;
            if (entries.ContainsKey(season + "_" + weekday)) return season + "_" + weekday;
            if (entries.ContainsKey(weekday)) return weekday;
            if (entries.ContainsKey(season)) return season;
            if (entries.ContainsKey("spring_" + weekday)) return "spring_" + weekday;
            // The original joins the season and "spring" here: "summer_spring_4".
            if (WithHearts(season + "_spring") is string spring) return spring;
            return entries.ContainsKey("spring") ? "spring" : null;
        }

        private string WithHearts(string key)
        {
            for (int hearts = day.Hearts(npc); hearts > 0; hearts--)
                if (entries.ContainsKey(key + "_" + hearts)) return key + "_" + hearts;
            return null;
        }

        private static bool Is(string word, string expected) => string.Equals(word, expected, StringComparison.OrdinalIgnoreCase);

        private bool Parse(string key, NpcDayPlan plan, int depth)
        {
            plan.Walks.Clear();
            if (key == null || depth > 12 || !entries.TryGetValue(key, out string raw)) return false;
            lastKey = key;
            string[] segments = raw.Split('/');
            int index = 0;
            if (segments[0].Contains("GOTO"))
            {
                string target = GoTo(segments[0]);
                if (!entries.TryGetValue(target, out raw)) return Parse("spring", plan, depth + 1);
                lastKey = target;
                segments = raw.Split('/');
            }
            string[] header = segments[0].Split(' ');
            if (segments[0].Contains("NOT"))
            {
                if (header.Length > 1 && Is(header[1], "friendship"))
                {
                    for (int i = 2; i + 1 < header.Length; i += 2)
                        if (int.TryParse(header[i + 1], out int hearts) && day.Hearts(header[i]) >= hearts)
                            return Parse("spring", plan, depth + 1);
                    index++;
                }
            }
            else if (segments[0].Contains("MAIL")) index += day.Flag(header[1]) ? 2 : 1;
            if (index >= segments.Length) return false;
            if (segments[index].Contains("GOTO"))
            {
                string target = GoTo(segments[index]);
                return !Is(target, "no_schedule") && Parse(target, plan, depth + 1);
            }
            return ParseWalks(segments, index, plan, depth);
        }

        private string GoTo(string segment)
        {
            string target = segment.Split(' ')[1];
            return Is(target, "season") ? day.Season : target;
        }

        private bool ParseWalks(string[] segments, int index, NpcDayPlan plan, int depth)
        {
            string from = home.Map, startMap = home.Map;
            NpcTile at = home.Tile, startTile = home.Tile;
            int earliest = 610;
            // A single entry is no day at all: the original's loop wants more than one.
            for (; index < segments.Length && segments.Length > 1; index++)
            {
                string[] f = segments[index].Split(' ');
                bool arriveBy = f[0].Length > 0 && f[0][0] == 'a';
                if (f.Length < 2 || !int.TryParse(arriveBy ? f[0].Substring(1) : f[0], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out int time)) continue;
                string location = f[1], behavior = null, message = null;
                int x, y, facing = 2, next;
                if (location == "bed")
                {
                    if (!TryFindBed(out location, out x, out y))
                    {
                        location = startMap;
                        x = startTile.X;
                        y = startTile.Y;
                    }
                    next = 2;
                    string sleep = npc.ToLowerInvariant() + "_sleep";
                    if (hasAnimation(sleep)) behavior = sleep;
                }
                else
                {
                    next = 2;
                    if (int.TryParse(location, out _))
                    {
                        location = from;
                        next = 1;
                    }
                    if (f.Length < next + 2 || !int.TryParse(f[next], out x) || !int.TryParse(f[next + 1], out y)) continue;
                    next += 2;
                    if (f.Length > next && int.TryParse(f[next], out int direction))
                    {
                        facing = direction;
                        next++;
                    }
                }
                if (!day.IsAccessible(location))
                {
                    if (location == "CommunityCenter" || !entries.TryGetValue(location + "_Replacement", out string other))
                        return Parse(entries.ContainsKey("default") ? "default" : "spring", plan, depth + 1);
                    string[] r = other.Split(' ');
                    location = r[0];
                    x = int.Parse(r[1], CultureInfo.InvariantCulture);
                    y = int.Parse(r[2], CultureInfo.InvariantCulture);
                    facing = int.Parse(r[3], CultureInfo.InvariantCulture);
                }
                if (next < f.Length)
                {
                    int quote = segments[index].IndexOf('"');
                    if (quote >= 0) message = segments[index].Substring(quote).Replace("\"", "");
                    if (f[next].Length > 0 && f[next][0] != '"') behavior = f[next];
                }
                var tile = new NpcTile(x, y);
                if (time == 0)
                {
                    startMap = from = location;
                    startTile = at = tile;
                    continue;
                }
                var walk = new NpcWalk
                {
                    Time = time, Location = location, Tile = tile, Facing = facing, Behavior = behavior, Message = message
                };
                FindRoute(walk, from, at);
                if (arriveBy) walk.Time = Math.Max(Minus(time, TravelMinutes(walk.Route)), earliest);
                earliest = walk.Time;
                plan.Walks.Add(walk);
                at = tile;
                from = location;
            }
            plan.StartMap = startMap;
            plan.StartTile = startTile;
            return true;
        }

        /// <summary>"bed": the end of the "default" entry, else of "spring".</summary>
        private bool TryFindBed(out string location, out int x, out int y)
        {
            location = null;
            x = y = 0;
            if (!entries.TryGetValue("default", out string raw) && !entries.TryGetValue("spring", out raw)) return false;
            string[] f = raw.Substring(raw.LastIndexOf('/') + 1).Split(' ');
            if (f.Length <= 3 || !int.TryParse(f[2], out x) || !int.TryParse(f[3], out y)) return false;
            location = f[1];
            return true;
        }

        /// <summary>pathfindToNextScheduleLocation: the way through every map between the two places.</summary>
        private void FindRoute(NpcWalk walk, string from, NpcTile at)
        {
            List<string> maps = from == walk.Location ? new List<string> { from } : world.Route(from, walk.Location, home.Female);
            walk.Maps = maps ?? (IReadOnlyList<string>)new[] { walk.Location };
            if (maps == null || mapsOnly) return;
            var tiles = new List<NpcTile>();
            for (int i = 0; i < maps.Count; i++)
            {
                NpcPathLink link = i + 1 < maps.Count ? MapAt(maps[i]).LinkTo(maps[i + 1]) : null;
                NpcTile goal = link == null ? walk.Tile : new NpcTile(link.X, link.Y);
                List<NpcTile> path = world.Path(day.PathMap(maps[i]), at, goal);
                if (path == null) return;
                tiles.AddRange(path);
                if (link == null) continue;
                at = NpcScheduleDay.Arrival(MapAt(maps[i]).LinkAt(link.X, link.Y), day.PamHouse);
            }
            walk.Route = tiles;
        }

        private NpcPathMap MapAt(string location) =>
            world.Map(location == "Trailer" && day.PamHouse ? NpcScheduleDay.BigTrailer : location);

        /// <summary>The walk at 2 px a tick, in steps of ten game minutes (420 ticks), as "a" entries count it.</summary>
        internal static int TravelMinutes(IReadOnlyList<NpcTile> route)
        {
            int pixels = 0;
            if (route != null)
                for (int i = 1; i < route.Count; i++)
                    if (Math.Abs(route[i].X - route[i - 1].X) + Math.Abs(route[i].Y - route[i - 1].Y) == 1) pixels += 64;
            return (int)Math.Round(pixels / 2 / 420.0) * 10;
        }

        private static int Minus(int time, int minutes)
        {
            int total = time / 100 * 60 + time % 100 - minutes;
            return total / 60 * 100 + total % 60;
        }
    }
}
