#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;

// Plain C#: the game and the backend (GameBackend.csproj) compile the same file.
namespace NpcSchedules
{
    internal readonly struct NpcTile : IEquatable<NpcTile>
    {
        internal readonly int X, Y;
        internal NpcTile(int x, int y) { X = x; Y = y; }
        public bool Equals(NpcTile other) => X == other.X && Y == other.Y;
        public override bool Equals(object other) => other is NpcTile tile && Equals(tile);
        public override int GetHashCode() => X * 1000 + Y;
        public override string ToString() => $"({X}, {Y})";
    }

    /// <summary>A map warp or a door on the Buildings layer, with the tile it leads to.</summary>
    internal sealed class NpcPathLink
    {
        internal int X, Y, TargetX, TargetY;
        internal string Target;
    }

    /// <summary>One map as PathFindController.isPositionImpassableForNPCSchedule sees it.</summary>
    internal sealed class NpcPathMap
    {
        internal string Name;
        internal int Width, Height;
        internal readonly List<NpcPathLink> Warps = new List<NpcPathLink>(), Doors = new List<NpcPathLink>();
        internal readonly List<string> Rows = new List<string>();

        internal bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
        internal bool IsBlocked(int x, int y) => !Contains(x, y) || Rows[y][x] == '#';
        /// <summary>getPreferenceValueForTerrainType: stone -7, wood -4, dirt -2, grass -1.</summary>
        internal int Preference(int x, int y) => -(Rows[y][x] - '0');

        internal NpcPathLink DoorAt(int x, int y) => Doors.Find(door => door.X == x && door.Y == y);

        /// <summary>GameLocation.getWarpPointTo: the first warp to <paramref name="target"/>, else the first door.</summary>
        internal NpcPathLink LinkTo(string target) =>
            Warps.Find(warp => warp.Target == target) ?? Doors.Find(door => door.Target == target);

        /// <summary>getWarpPointTarget: the first link on that tile, warps before doors.</summary>
        internal NpcPathLink LinkAt(int x, int y) => Warps.Find(warp => warp.X == x && warp.Y == y) ?? DoorAt(x, y);
    }

    /// <summary>
    /// The maps villagers walk through (Resources/Data/NpcPathMaps.txt, made by tools/make_npc_path_maps.py),
    /// the routes between them (NPC.populateRoutesFromLocationToLocationList) and the paths inside them
    /// (PathFindController.findPathForNPCSchedules).
    /// </summary>
    internal sealed class NpcPathWorld
    {
        private const int StepLimit = 30000;
        private readonly Dictionary<string, NpcPathMap> maps = new Dictionary<string, NpcPathMap>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<string>[]> routes = new Dictionary<string, List<string>[]>();
        private readonly Dictionary<(string, int, int, int, int), List<NpcTile>> paths =
            new Dictionary<(string, int, int, int, int), List<NpcTile>>();

        internal NpcPathWorld(string data)
        {
            NpcPathMap map = null;
            foreach (string raw in data.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0) continue;
                if (line[0] != '@' && line[0] != 'W' && line[0] != 'D') { map.Rows.Add(line); continue; }
                string[] f = line.Split(' ');
                if (line[0] == '@')
                {
                    map = new NpcPathMap { Name = f[0].Substring(1), Width = Number(f[1]), Height = Number(f[2]) };
                    maps.Add(map.Name, map);
                }
                else (line[0] == 'W' ? map.Warps : map.Doors).Add(new NpcPathLink
                {
                    X = Number(f[1]), Y = Number(f[2]), Target = f[3], TargetX = Number(f[4]), TargetY = Number(f[5])
                });
            }
        }

        private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

        internal IEnumerable<NpcPathMap> Maps => maps.Values;
        internal NpcPathMap Map(string name) => name != null && maps.TryGetValue(name, out NpcPathMap map) ? map : null;

        /// <summary>
        /// NPC.getLocationRoute: the maps from <paramref name="start"/> to <paramref name="end"/>, the first one a
        /// depth-first walk over the warps and doors meets. The locker rooms only let their own gender through.
        /// </summary>
        internal List<string> Route(string start, string end, bool female)
        {
            string key = start + ">" + end;
            List<string>[] found;
            lock (routes)
            {
                if (!routes.TryGetValue(key, out found))
                {
                    found = new List<string>[2];
                    // The walk starts anywhere but the Farm and the Backwoods.
                    if (start != "Farm" && start != "Backwoods" && maps.ContainsKey(start))
                    {
                        found[0] = Explore(start, end, "BathHouse_WomensLocker", new List<string>());
                        found[1] = Explore(start, end, "BathHouse_MensLocker", new List<string>());
                    }
                    routes.Add(key, found);
                }
            }
            return found[female ? 1 : 0];
        }

        private List<string> Explore(string name, string end, string closed, List<string> route)
        {
            if (name == closed || route.Contains(name) || !maps.TryGetValue(name, out NpcPathMap map)) return null;
            route.Add(name);
            if (name == end && route.Count > 1) return route;
            foreach (NpcPathLink warp in map.Warps)
                if (warp.Target != "Farm" && warp.Target != "Woods" && warp.Target != "Backwoods" && warp.Target != "Tunnel" &&
                    Explore(warp.Target, end, closed, route) != null) return route;
            foreach (NpcPathLink door in map.Doors)
                if (Explore(door.Target, end, closed, route) != null) return route;
            route.RemoveAt(route.Count - 1);
            return null;
        }

        private struct Node
        {
            internal int X, Y, Parent;
            internal byte G;
        }

        /// <summary>findPathForNPCSchedules: the tiles from start to end, both included; null when there is no way.</summary>
        internal List<NpcTile> Path(string mapName, NpcTile start, NpcTile end)
        {
            var key = (mapName, start.X, start.Y, end.X, end.Y);
            lock (paths) if (paths.TryGetValue(key, out List<NpcTile> known)) return known;
            List<NpcTile> path = maps.TryGetValue(mapName, out NpcPathMap map) ? FindPath(map, start, end) : null;
            lock (paths) paths[key] = path;
            return path;
        }

        private static List<NpcTile> FindPath(NpcPathMap map, NpcTile start, NpcTile end)
        {
            // Priorities are g (a byte, as in the original) plus a distance, less at most 9.
            const int lowest = 16;
            var buckets = new Queue<int>[lowest + 256 + 600];
            var queued = new HashSet<long>();
            var closed = new HashSet<int>();
            var nodes = new List<Node>();
            int first = int.MaxValue, waiting = 0;

            int Id(int x, int y) => 100000 * x + y;
            int Distance(int x, int y) => Math.Abs(end.X - x) + Math.Abs(end.Y - y);
            void Enqueue(Node node, int priority)
            {
                int bucket = Math.Min(priority + lowest, buckets.Length - 1);
                if (!queued.Add(((long)bucket << 32) ^ (uint)Id(node.X, node.Y))) return;
                nodes.Add(node);
                (buckets[bucket] ??= new Queue<int>()).Enqueue(nodes.Count - 1);
                first = Math.Min(first, bucket);
                waiting++;
            }

            Enqueue(new Node { X = start.X, Y = start.Y, Parent = -1 }, Distance(start.X, start.Y));
            Node before = nodes[0];
            for (int steps = 0; waiting > 0 && steps < StepLimit; steps++)
            {
                while (buckets[first] == null || buckets[first].Count == 0) first++;
                int index = buckets[first].Dequeue();
                waiting--;
                Node node = nodes[index];
                queued.Remove(((long)first << 32) ^ (uint)Id(node.X, node.Y));
                if (node.X == end.X && node.Y == end.Y)
                {
                    var path = new List<NpcTile>();
                    for (int i = index; i >= 0; i = nodes[i].Parent) path.Add(new NpcTile(nodes[i].X, nodes[i].Y));
                    path.Reverse();
                    return path;
                }
                closed.Add(Id(node.X, node.Y));
                for (int direction = 0; direction < 4; direction++)
                {
                    int x = node.X + (direction == 0 ? -1 : direction == 1 ? 1 : 0);
                    int y = node.Y + (direction == 2 ? 1 : direction == 3 ? -1 : 0);
                    if (closed.Contains(Id(x, y))) continue;
                    bool isEnd = x == end.X && y == end.Y;
                    if (!isEnd && map.IsBlocked(x, y)) continue;
                    byte g = (byte)(node.G + 1);
                    // Two tiles in one line with the tile looked at before this one are 2 cheaper.
                    bool straight = x == node.X && x == before.X || y == node.Y && y == before.Y;
                    Enqueue(new Node { X = x, Y = y, Parent = index, G = g },
                        g + (map.Contains(x, y) ? map.IsBlocked(x, y) ? 0 : map.Preference(x, y) : 0) +
                        Distance(x, y) + (straight ? -2 : 0));
                }
                before = node;
            }
            return null;
        }
    }
}
