#nullable disable
using System;
using System.Collections.Generic;

// Plain C#: the game and the backend (GameBackend.csproj) compile the same file.
namespace NpcSchedules
{
    /// <summary>What a walking villager meets on the farmer's screen; off screen nothing is in the way.</summary>
    internal interface INpcSurroundings
    {
        /// <summary>A farmer's box overlaps the box the villager is about to take.</summary>
        bool FarmerInTheWay(int left, int top, int width, int height);
        /// <summary>Another walking villager whose name sorts first overlaps this one: this one waits.</summary>
        bool MustWait();
    }

    /// <summary>
    /// A villager's day, tick by tick (60 a second): NPC.checkSchedule, PathFindController.moveCharacter and
    /// handleWarps, NPC.randomSquareMovement and returnToEndPoint. Positions are the original's pixels, 64 a tile.
    /// </summary>
    internal sealed class NpcWalker
    {
        internal const int TicksPerStep = 420, FrameTicks = 6;
        private const float TickMilliseconds = 1000f / 60f;
        private const int BoxLeft = 8, BoxTop = 16, BoxWidth = 48, BoxHeight = 32;

        private readonly NpcDayPlan plan;
        private readonly NpcPathWorld world;
        private readonly Random random;
        private readonly Func<string, int> outroFrames;
        private readonly Queue<NpcWalk> due = new Queue<NpcWalk>();
        private int nextWalk, routeIndex, checkedTime = 600, outroTicks;
        private List<NpcTile> route;
        private NpcWalk walk;
        private float blocked;

        // The square around the place the walk ended (walkInSquare).
        private int squareWidth, squareHeight, squareFacing = -1, squareLeft, squareTop;
        private NpcTile squareTile;
        private bool hasSquareTile, inSquare, returning;
        private float squareWait, squareWaitTotal;

        /// <param name="outroFrames">How many frames end an animation before the villager walks on.</param>
        internal NpcWalker(NpcDayPlan plan, NpcPathWorld world, Func<string, int> outroFrames, int seed)
        {
            this.plan = plan;
            this.world = world;
            this.outroFrames = outroFrames;
            random = new Random(seed);
            Map = plan.StartMap;
            X = plan.StartTile.X * 64;
            Y = plan.StartTile.Y * 64;
            Facing = plan.StartFacing;
        }

        internal string Map { get; private set; }
        private NpcPathMap Here => world.Map(Map == "Trailer" && plan.PamHouse ? NpcScheduleDay.BigTrailer : Map);
        /// <summary>Character.Position: the top left corner of the sprite's tile, in pixels.</summary>
        internal int X { get; private set; }
        internal int Y { get; private set; }
        internal int Facing { get; private set; }
        internal bool IsMoving { get; private set; }
        /// <summary>After five seconds in someone's way a villager runs through at twice the speed.</summary>
        internal bool IsCharging { get; private set; }
        /// <summary>The end-of-route behaviour under way ("penny_read"), with its age; null while walking.</summary>
        internal string Behavior { get; private set; }
        internal int BehaviorTicks { get; private set; }
        /// <summary>The behaviour whose closing frames play before the next walk.</summary>
        internal string Ending { get; private set; }
        internal int EndingTicks { get; private set; }
        internal string Message { get; private set; }
        internal bool IsWalkingRoute => route != null;
        internal NpcTile Tile => new NpcTile(Floor(X + 32), Floor(Y + 32));

        /// <summary>3 s in the way: the "?" or "!" bubble (emote 8 or 40).</summary>
        internal event Action<int> Emoted;
        /// <summary>A door tile crossed, on the map left or the map entered: "doorClose".</summary>
        internal event Action<string, NpcTile> DoorClosed;
        internal event Action<string> Warped;

        private static int Floor(int pixels) => pixels >= 0 ? pixels / 64 : -((63 - pixels) / 64);

        /// <summary>checkSchedule at a ten-minute step of the clock.</summary>
        internal void CheckSchedule(int time)
        {
            // Walks that become due are kept, even while the villager is still on the way somewhere else.
            while (nextWalk < plan.Walks.Count && plan.Walks[nextWalk].Time <= time && checkedTime < time)
                due.Enqueue(plan.Walks[nextWalk++]);
            checkedTime = Math.Max(checkedTime, time);
            if (returning || route != null || due.Count == 0) return;
            // prepareToDisembarkOnNewSchedulePath: the closing frames play first, and a villager who strolls in
            // a square goes back to its middle and leaves at the next step of the clock.
            if (Behavior != null)
            {
                Ending = Behavior;
                EndingTicks = 0;
                outroTicks = Math.Max(0, outroFrames(Behavior)) * FrameTicks;
                Behavior = null;
            }
            Message = null;
            Halt();
            if (inSquare)
            {
                returning = true;
                return;
            }
            walk = due.Dequeue();
            route = walk.Route;
            routeIndex = 0;
            if (route == null || route.Count == 0) Arrive();
        }

        internal void Tick(INpcSurroundings surroundings = null)
        {
            BehaviorTicks++;
            EndingTicks++;
            if (Ending != null && EndingTicks >= outroTicks) Ending = null;
            if (returning) ReturnToSquareMiddle(surroundings);
            else if (route != null && Ending == null) FollowRoute(surroundings);
            else if (inSquare) StrollInSquare(surroundings);
        }

        /// <summary>Whether ticking now can change anything but the animation; the day is run ahead with it.</summary>
        internal bool IsIdle => !returning && route == null && !inSquare;

        private void Halt()
        {
            IsMoving = false;
            IsCharging = false;
        }

        private void FollowRoute(INpcSurroundings surroundings)
        {
            NpcTile target = route[routeIndex];
            int left = target.X * 64 + 2, right = target.X * 64 + 62, top = target.Y * 64, bottom = top + 64;
            int boxLeft = X + BoxLeft, boxTop = Y + BoxTop, boxRight = boxLeft + BoxWidth, boxBottom = boxTop + BoxHeight;
            if (boxLeft >= left && boxRight <= right && boxTop >= top && boxBottom <= bottom - 2)
            {
                if (++routeIndex < route.Count) return;
                Halt();
                Facing = walk.Facing;
                Arrive();
                return;
            }
            if (surroundings != null && surroundings.MustWait())
            {
                Halt();
                return;
            }
            int direction = boxLeft < left && boxRight < right ? 1
                : boxRight > right && boxLeft > left ? 3
                : boxTop <= top ? 2 : 0;
            Move(direction, surroundings, false);
            HandleWarps();
        }

        private void Move(int direction, INpcSurroundings surroundings, bool throughWallsOnly)
        {
            int step = IsCharging ? 4 : 2;
            int dx = direction == 1 ? step : direction == 3 ? -step : 0, dy = direction == 2 ? step : direction == 0 ? -step : 0;
            int left = X + BoxLeft + dx, top = Y + BoxTop + dy;
            // Without a route the Buildings layer stops the villager (shouldCollideWithBuildingLayer).
            if (throughWallsOnly && !IsCharging && HitsWall(left, top))
            {
                Halt();
                return;
            }
            if (!IsCharging && surroundings != null && surroundings.FarmerInTheWay(left, top, BoxWidth, BoxHeight))
            {
                IsMoving = false;
                blocked += TickMilliseconds;
                if (blocked >= 3000f && blocked <= 3750f)
                {
                    Emoted?.Invoke(random.NextDouble() < 0.5 ? 8 : 40);
                    blocked = 3750f + TickMilliseconds;
                }
                else if (blocked >= 5000f)
                {
                    IsCharging = true;
                    blocked = 0f;
                }
                return;
            }
            X += dx;
            Y += dy;
            Facing = direction;
            IsMoving = true;
        }

        private bool HitsWall(int left, int top)
        {
            NpcPathMap map = Here;
            if (map == null) return false;
            for (int x = Floor(left); x <= Floor(left + BoxWidth - 1); x++)
                for (int y = Floor(top); y <= Floor(top + BoxHeight - 1); y++)
                    if (map.IsBlocked(x, y)) return true;
            return false;
        }

        private void HandleWarps()
        {
            if (route == null) return;
            int step = IsCharging ? 4 : 2;
            int left = X + BoxLeft + (Facing == 1 ? step : Facing == 3 ? -step : 0);
            int top = Y + BoxTop + (Facing == 2 ? step : Facing == 0 ? -step : 0);
            int x1 = Floor(left), x2 = Floor(left + BoxWidth), y1 = Floor(top), y2 = Floor(top + BoxHeight);
            NpcPathMap map = Here;
            NpcPathLink link = map.Warps.Find(warp => (warp.X == x1 || warp.X == x2) && (warp.Y == y1 || warp.Y == y2)) ??
                map.Doors.Find(door => (door.X == x1 || door.X == x2) && (door.Y == y1 || door.Y == y2));
            if (link == null) return;
            if (map.DoorAt(link.X, link.Y) != null) DoorClosed?.Invoke(Map, new NpcTile(link.X, link.Y));
            NpcTile arrival = NpcScheduleDay.Arrival(link, plan.PamHouse);
            Map = link.Target;
            X = arrival.X * 64;
            Y = arrival.Y * 64;
            IsCharging = false;
            blocked = 0f;
            Warped?.Invoke(Map);
            if (Here?.DoorAt(arrival.X, arrival.Y - 1) != null)
                DoorClosed?.Invoke(Map, new NpcTile(arrival.X, arrival.Y - 1));
            // The tiles up to the arrival on the new map are done.
            routeIndex++;
            while (routeIndex < route.Count && (Math.Abs(route[routeIndex].X - arrival.X) > 1 ||
                                                Math.Abs(route[routeIndex].Y - arrival.Y) > 1)) routeIndex++;
            if (routeIndex >= route.Count) Arrive();
        }

        /// <summary>The end of a route: the behaviour named in the schedule starts.</summary>
        private void Arrive()
        {
            route = null;
            Behavior = walk.Behavior;
            BehaviorTicks = 0;
            Message = walk.Message;
            if (Behavior == null || !Behavior.Contains("square_")) return;
            string[] size = Behavior.Split('_');
            if (size.Length < 3 || !int.TryParse(size[1], out squareWidth) || !int.TryParse(size[2], out squareHeight)) return;
            squareFacing = size.Length > 3 && int.TryParse(size[3], out int facing) ? facing : -1;
            squareLeft = Tile.X * 64;
            squareTop = Tile.Y * 64;
            inSquare = true;
            hasSquareTile = false;
        }

        private void StrollInSquare(INpcSurroundings surroundings)
        {
            if (!hasSquareTile)
            {
                squareWait = 0f;
                squareWaitTotal = random.Next(12000, 18000);
                squareTile = new NpcTile(squareLeft / 64 - squareWidth / 2 + random.Next(squareWidth),
                    squareTop / 64 - squareHeight / 2 + random.Next(squareHeight));
                hasSquareTile = true;
                return;
            }
            bool there = StepInto(squareTile.X * 64, squareTile.Y * 64, surroundings);
            if (there && squareFacing != -1) Facing = squareFacing;
            squareWait += TickMilliseconds;
            if (there && squareWait >= squareWaitTotal) hasSquareTile = false;
        }

        private void ReturnToSquareMiddle(INpcSurroundings surroundings)
        {
            if (!StepInto(squareLeft, squareTop, surroundings)) return;
            inSquare = returning = hasSquareTile = false;
        }

        /// <summary>Walks until the box, 2 px wider on every side, is inside the tile at (left, top).</summary>
        private bool StepInto(int left, int top, INpcSurroundings surroundings)
        {
            int boxLeft = X + BoxLeft - 2, boxTop = Y + BoxTop - 2;
            int boxRight = boxLeft + BoxWidth + 4, boxBottom = boxTop + BoxHeight + 4;
            if (boxLeft >= left && boxRight <= left + 64 && boxTop >= top && boxBottom <= top + 64)
            {
                Halt();
                return true;
            }
            Move(boxLeft <= left ? 1 : boxRight >= left + 64 ? 3 : boxTop <= top ? 2 : 0, surroundings, true);
            return false;
        }

        /// <summary>
        /// Runs the day from 6:00 up to <paramref name="ticks"/> ticks with nobody in the way: a save resumed in the
        /// afternoon finds everyone where they would be. <paramref name="visit"/> sees every ten-minute step.
        /// </summary>
        internal void RunAhead(long ticks)
        {
            for (long tick = 1; tick <= ticks; tick++)
            {
                if (tick % TicksPerStep == 0) CheckSchedule(TimeAt(tick));
                if (IsIdle)
                {
                    long skip = Math.Min(ticks, (tick / TicksPerStep + 1) * TicksPerStep - 1) - tick;
                    BehaviorTicks += (int)skip;
                    EndingTicks += (int)skip;
                    tick += skip;
                }
                Tick();
            }
        }

        /// <summary>The clock (hhmm) after that many ticks of the day.</summary>
        internal static int TimeAt(long ticks)
        {
            int minutes = 360 + (int)Math.Min(ticks / TicksPerStep, 120) * 10;
            return minutes / 60 * 100 + minutes % 60;
        }
    }
}
