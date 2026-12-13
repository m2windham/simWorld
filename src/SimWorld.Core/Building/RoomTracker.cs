using System;
using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// Flood-fills <see cref="Room"/>s and <see cref="RoomGroup"/>s from the edifice/roof grids, lazily —
    /// only when something that could change a room's shape has happened (RimWorld: <c>Verse.RegionAndRoomUpdater</c>).
    /// <para/>
    /// <b>Incremental, as RimWorld's is.</b> An edifice or a roof changing marks its cells
    /// (<see cref="Notify_DirtyCell"/>), and the next tick re-floods only the rooms those cells and their
    /// cardinal neighbours belonged to (<see cref="RegenerateDirtyRooms"/>); every other room keeps its
    /// <see cref="Room"/>, its <see cref="RoomGroup"/> and its temperature. A room is a connected run of
    /// non-wall cells, so a change can only join or split the rooms beside it, and re-flooding them from their
    /// lowest cell gives the rooms a whole-map flood would, in the same order with the same cells, walls and
    /// roofs (RoomIncrementalRebuildTests holds it to that). Two things differ. The temperature of a room nothing
    /// touched: a whole-map rebuild recomputed it as its own weighted mean, a rounding step away from where it
    /// was, and now it simply stays. And the order of the cells in a room open to the map's edge: that room is
    /// most of the map, and nearly every change borders it (a rock face mined, a wall raised in the open), so a
    /// cell joining or leaving it is patched in rather than the whole map re-flooded
    /// (<see cref="TryPatchEdgeRoom"/>). Its cells are then the same cells in a different order; it has no
    /// walls or roof shares to sum, and the roof offers refuse it. <see cref="Notify_Dirty"/> still asks for the
    /// whole map, for a load and a roof collapse.
    /// <para/>
    /// A region graph now exists (<c>Map.RegionGrid</c>/<c>Map.RegionAndRoomUpdater</c>) and updates
    /// incrementally, so this could be rebuilt on top of it — but rooms and regions answer different
    /// questions (thermal enclosure vs. reachability partitioning), and this tracker was deliberately left
    /// alone rather than turned into a second consumer of the graph in the same pass that introduced it.
    /// An earlier version of this comment said rooms made "the same trade-off <c>AI.Reachability</c> already
    /// makes"; that stopped being true the moment reachability moved onto the region graph.
    /// </summary>
    public sealed class RoomTracker
    {
        /// <summary>RimWorld (<c>RoomGroupTempTracker</c>, B18-era decompile): per-tick pull toward outdoor air
        /// through a constructed or thin rock roof, per unit of the room's thin-roofed share.</summary>
        public const float ThinRoofEqualizationRate = 5e-5f;

        /// <summary>RimWorld: per-tick pull toward <see cref="DeepEqualizationTemperature"/> under thick rock
        /// roof, only while the room is warmer than that (<c>RoomGroupTempTracker.DeepEqualizationTempChangePerInterval</c>,
        /// read from <c>josh-m/RW-Decompile/Verse/RoomGroupTempTracker.cs</c>: <c>num = 15f - temperature; if
        /// (num &gt; 0f) return 0f;</c>). The earth cools a hot room and never warms a cold one. This port had it
        /// the other way round until the shelter lane read the source.</summary>
        public const float DeepEqualizationRate = 5e-5f;

        /// <summary>RimWorld: the temperature thick rock settles a cold room toward.</summary>
        public const float DeepEqualizationTemperature = 15f;

        /// <summary>RimWorld: per-tick exchange through one wall cell, divided by the room's cell count.</summary>
        public const float WallEqualizationRate = 0.00017f;

        /// <summary>RimWorld: an outdoor difference beyond this many degrees counts five times over.</summary>
        public const float OutdoorDifferenceKnee = 100f;

        public const float OutdoorDifferenceBeyondKneeFactor = 5f;

        /// <summary>RimWorld (<c>Building_Door</c>): a shut door exchanges heat with its neighbours every 375
        /// ticks, an open one every 34, at rate 1 (each neighbouring room moves gap / its cell count toward
        /// the neighbours' mean).</summary>
        public const int ClosedDoorEqualizeIntervalTicks = 375;

        public const int OpenDoorEqualizeIntervalTicks = 34;

        private readonly Map.Map map;
        private readonly List<Room> rooms = new List<Room>();
        private readonly List<RoomGroup> groups = new List<RoomGroup>();
        // The room of each cell by cell index, and the one before the last rebuild, for the temperature carry-over.
        // Arrays rather than dictionaries keyed by cell: every rebuild visits every cell of the map, and hashing
        // forty thousand cells into a dictionary and a visited set was most of what a rebuild cost (perf, host
        // views lane). Allocated on the first rebuild, when the map's size is known.
        private Room?[] cellToRoom = Array.Empty<Room?>();
        private Room?[] previousCellToRoom = Array.Empty<Room?>();
        private bool[] visited = Array.Empty<bool>();
        private int[] floodQueue = Array.Empty<int>();
        private readonly HashSet<Door> seenDoors = new HashSet<Door>();
        private readonly HashSet<IntVec3> tmpWalls = new HashSet<IntVec3>();
        private readonly HashSet<RoomGroup> tmpPreviousGroups = new HashSet<RoomGroup>();
        private readonly List<CompHeatPusherPowered> heatPushers = new List<CompHeatPusherPowered>();
        private readonly List<Door> doors = new List<Door>();
        private readonly List<RoomGroup> tmpDoorGroups = new List<RoomGroup>();

        private bool dirty = true;

        // Cells changed since the last rebuild (Notify_DirtyCell), marked so each is listed once, and the cells an
        // incremental rebuild re-floods. Both allocated with the room arrays.
        private readonly List<int> dirtyCells = new List<int>();
        private bool[] cellDirty = Array.Empty<bool>();
        private bool[] refloodCell = Array.Empty<bool>();
        private readonly HashSet<Room> tmpAffectedRooms = new HashSet<Room>();
        private readonly List<Room> tmpAffectedList = new List<Room>();
        private readonly List<Room> tmpNewRooms = new List<Room>();
        private readonly List<Room> tmpMergedRooms = new List<Room>();
        private readonly List<int> tmpSlowCells = new List<int>();
        private readonly List<int> tmpPatchCells = new List<int>();

        // The map-edge room TryPatchEdgeRoom patched this rebuild, which the flood leaves alone.
        private Room? patchedRoom;

        // Set by Notify_EdificeChanged: the roof offers run on the next tick though no room was rebuilt.
        private bool offerRoofs;

        // The eight cells round a cell, clockwise from north; the even ones are its cardinal neighbours.
        private static readonly int[] RingX = { 0, 1, 1, 1, 0, -1, -1, -1 };
        private static readonly int[] RingZ = { 1, 1, 0, -1, -1, -1, 0, 1 };

        private List<int>? pendingSeedX;
        private List<int>? pendingSeedZ;
        private List<float>? pendingSeedTemp;

        public RoomTracker(Map.Map map)
        {
            this.map = map ?? throw new ArgumentNullException(nameof(map));
        }

        public IReadOnlyList<Room> Rooms => rooms;
        public IReadOnlyList<RoomGroup> Groups => groups;

        public Room? RoomAt(IntVec3 cell)
        {
            int sizeX = map.Size.x;
            if (cell.x < 0 || cell.z < 0 || cell.x >= sizeX || cell.z >= map.Size.z) return null;
            int index = cell.z * sizeX + cell.x;
            return index < cellToRoom.Length ? cellToRoom[index] : null;
        }

        private int IndexOf(IntVec3 cell) => cell.z * map.Size.x + cell.x;

        /// <summary>
        /// Whether an edifice of <paramref name="def"/> coming or going can change what a room rebuild produces.
        /// A room is bounded by Fillage-Full edifices only, and its walls, doors and pit walls are all Full, so
        /// anything less — a bed, a table, a conduit — changes no room, no wall sum and no door. One thing
        /// besides walls reads the edifice grid when rooms are rebuilt: the roof offers
        /// (<see cref="AutoBuildRoofAreaSetter"/>) count an impassable thing on a room's border as a holder
        /// whose faction can claim or veto the roof, so an impassable edifice counts too. Every other edifice
        /// change used to re-flood the map regardless (RoomSkipRebuildTests holds the skip to that).
        /// </summary>
        public static bool CanAlterRooms(ThingDef def) =>
            def.Fillage == FillCategory.Full || def.passability == Traversability.Impassable;

        /// <summary>Re-flood the whole map on the next tick.</summary>
        public void Notify_Dirty() => dirty = true;

        /// <summary>
        /// Something that decides rooms changed on <paramref name="cell"/>: an edifice came or went, or its roof
        /// did (RimWorld feeds <c>RegionAndRoomUpdater</c> the same way, through <c>RegionDirtyer</c>). The rooms
        /// round it are re-flooded on the next tick.
        /// </summary>
        public void Notify_DirtyCell(IntVec3 cell)
        {
            // Before the first flood there is nothing to patch; the whole map is flooded anyway.
            if (dirty || cellDirty.Length == 0) return;
            int index = IndexOf(cell);
            if (cellDirty[index]) return;
            cellDirty[index] = true;
            dirtyCells.Add(index);
        }

        internal void RegisterHeatPusher(CompHeatPusherPowered pusher) => heatPushers.Add(pusher);
        internal void DeregisterHeatPusher(CompHeatPusherPowered pusher) => heatPushers.Remove(pusher);

        /// <summary>
        /// One tick of the room temperature model (RimWorld: <c>RoomGroupTempTracker.EqualizeTemperature</c>
        /// for roofs and walls, and <c>Building_Door</c>'s exchange through the door).
        /// <para/><b>Translation.</b> RimWorld applies the roof and wall terms every 120 ticks at 120 times the
        /// per-tick rate, and a door's exchange every 375 (shut) or 34 (open) ticks at full strength; this port
        /// spreads the same rates evenly over every tick, which needs no interval phase to save. Not ported:
        /// the share of open sky (a room here uses outdoor air outright once any cell is unroofed, so RimWorld's
        /// no-roof term is always zero), RimWorld's sampling of a fifth of the wall cells per pass (all are
        /// averaged here every tick), and vents and coolers.
        /// </summary>
        /// <summary>An edifice that cannot change a room (<see cref="CanAlterRooms"/>) came or went: no room is
        /// re-flooded, but the roof offers run again on the next tick. They read more than a room's shape (which
        /// cells are roofed already, and how far each is from a holder), and when every edifice change rebuilt the
        /// map they ran on each one; a town renewing its benches relied on those second offers to roof what an
        /// earlier offer had found out of reach (RenewalLaterErasTests).</summary>
        public void Notify_EdificeChanged() => offerRoofs = true;

        public void RoomTrackerTick()
        {
            bool rebuilt = dirty || dirtyCells.Count > 0;
            if (rebuilt)
            {
                if (dirty) RegenerateAllRooms();
                else RegenerateDirtyRooms();
                dirty = false;
                for (int i = 0; i < dirtyCells.Count; i++) cellDirty[dirtyCells[i]] = false;
                dirtyCells.Clear();
                ReapplyPendingTemperatures();
            }
            if (rebuilt || offerRoofs)
            {
                offerRoofs = false;

                // RimWorld: Room.Notify_RoomShapeOrContainedBedsChanged queues each changed room, and
                // RoomGroupTempTracker.RoomChanged resolves the queue. Every room is offered here, the ones an
                // incremental rebuild kept as well as the ones it re-flooded, as this port did when every rebuild
                // was a whole-map one, so a room is roofed exactly when it was; AutoBuildRoofAreaSetter refuses
                // what is open to the map's edge, too big, or not a settlement's.
                for (int i = 0; i < rooms.Count; i++)
                {
                    if (!rooms[i].touchesMapEdge) map.autoBuildRoofAreaSetter.TryGenerateAreaFor(rooms[i]);
                }
                map.autoBuildRoofAreaSetter.ResolveQueuedGenerateRoofs();
            }

            float outdoor = map.outdoorTemperature;
            for (int i = 0; i < groups.Count; i++)
            {
                RoomGroup group = groups[i];
                if (group.UsesOutdoorTemperature)
                {
                    group.temperature = outdoor;
                    continue;
                }
                group.pendingDelta = RoofAndWallDelta(group, outdoor);
            }
            for (int i = 0; i < groups.Count; i++)
            {
                RoomGroup group = groups[i];
                if (group.UsesOutdoorTemperature) continue;
                group.temperature = GenMath.Clamp(group.temperature + group.pendingDelta, -273.15f, 2000f);
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            for (int i = 0; i < doors.Count; i++)
            {
                Door door = doors[i];
                if (door.Destroyed || !door.Spawned) continue;
                if (AnyPawnAt(door.Position)) door.Notify_Occupied(now);
                int interval = door.IsOpenAt(now) ? OpenDoorEqualizeIntervalTicks : ClosedDoorEqualizeIntervalTicks;
                EqualizeThroughDoor(door, 1f / interval);
            }

            for (int i = 0; i < heatPushers.Count; i++)
            {
                heatPushers[i].PushHeat(this);
            }

            // People and animals warm the room they are in (backlog 94 and 122).
            BodyHeat.Tick(map);
        }

        /// <summary>RimWorld's outdoor difference, counted five times over beyond 100 degrees.</summary>
        private static float AdjustedOutdoorDifference(float diff)
        {
            float abs = Math.Abs(diff);
            if (abs <= OutdoorDifferenceKnee) return diff;
            float adjusted = OutdoorDifferenceKnee + (abs - OutdoorDifferenceKnee) * OutdoorDifferenceBeyondKneeFactor;
            return diff < 0f ? -adjusted : adjusted;
        }

        private float RoofAndWallDelta(RoomGroup group, float outdoor)
        {
            float t = group.temperature;
            float delta = AdjustedOutdoorDifference(outdoor - t) * group.thinRoofShare * ThinRoofEqualizationRate;
            if (t > DeepEqualizationTemperature)
            {
                // RimWorld's deep term, over thick rock roof and (SimWorld) earthen roof. Earth-banked walls join
                // it at the wall rate: the far side of a dug wall is the same earth the roof is, so it is sampled
                // as the deep temperature under the same rule rather than as outdoor air (translation: a pit house,
                // see ThingDef.earthBanked).
                float deep = group.thickRoofShare * DeepEqualizationRate
                    + group.earthBankedWallCells * WallEqualizationRate / Math.Max(1, group.CellCount);
                delta += (DeepEqualizationTemperature - t) * deep;
            }

            List<IntVec3> beyond = group.wallBeyondCells;
            if (beyond.Count > 0)
            {
                // mean difference x wall-cell count = the plain sum of differences.
                float sum = 0f;
                for (int i = 0; i < beyond.Count; i++)
                {
                    sum += AirBeyondWall(group, beyond[i], outdoor) - t;
                }
                delta += sum * WallEqualizationRate / Math.Max(1, group.CellCount);
            }
            return delta;
        }

        /// <summary>The air on the far side of a wall: that room's air, outdoor air off the map's edge, and the
        /// midpoint of this room and outdoors when the far side is more wall or this same room (RimWorld's
        /// fallback for a cell with no air of its own).</summary>
        private float AirBeyondWall(RoomGroup group, IntVec3 beyond, float outdoor)
        {
            if (!GenGrid.InBounds(beyond, map)) return outdoor;
            Room? room = RoomAt(beyond);
            if (room == null || room.Group == group) return (group.temperature + outdoor) / 2f;
            return room.Group.Temperature;
        }

        private bool AnyPawnAt(IntVec3 cell)
        {
            IReadOnlyList<Thing> things = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Pawns.Pawn) return true;
            }
            return false;
        }

        /// <summary>
        /// Pulls the rooms around a door toward the plain mean of its cardinal neighbours' air (RimWorld:
        /// <c>GenTemperature.EqualizeTemperaturesThroughBuilding</c>, as described from the decompile: each
        /// neighbour cell counts once, so a room touching the door on two sides counts twice; outdoor air
        /// counts toward the mean but never moves; each room moves its gap times <paramref name="rate"/> over
        /// its cell count, all scaled back together so that none overshoots the mean).
        /// <para/>At a door's rates (1/34 and 1/375) the scale-back never binds, since no room moves more than its
        /// gap; RimWorld keeps it for the faster callers of the same method (its vent passes a rate of 14).
        /// Internal so a test can hold it to that at such a rate.
        /// </summary>
        internal void EqualizeThroughDoor(Door door, float rate)
        {
            tmpDoorGroups.Clear();
            float sum = 0f;
            for (int i = 0; i < 4; i++)
            {
                IntVec3 c = door.Position + GenAdj.CardinalDirections[i];
                if (!GenGrid.InBounds(c, map)) continue;
                Room? room = RoomAt(c);
                if (room == null) continue;
                tmpDoorGroups.Add(room.Group);
                sum += room.Group.Temperature;
            }
            if (tmpDoorGroups.Count < 2)
            {
                tmpDoorGroups.Clear();
                return;
            }
            float mean = sum / tmpDoorGroups.Count;

            float scale = 1f;
            for (int i = 0; i < tmpDoorGroups.Count; i++)
            {
                RoomGroup g = tmpDoorGroups[i];
                if (g.UsesOutdoorTemperature) continue;
                float gap = mean - g.temperature;
                float step = gap * rate / Math.Max(1, g.CellCount);
                if (step != 0f && Math.Abs(step) > Math.Abs(gap))
                {
                    float f = Math.Abs(gap / step);
                    if (f < scale) scale = f;
                }
            }
            for (int i = 0; i < tmpDoorGroups.Count; i++)
            {
                RoomGroup g = tmpDoorGroups[i];
                if (g.UsesOutdoorTemperature) continue;
                g.temperature += (mean - g.temperature) * scale * rate / Math.Max(1, g.CellCount);
            }
            tmpDoorGroups.Clear();
        }

        /// <summary>Re-floods the whole map (RimWorld's own room updater does the same on a full rebuild;
        /// this port never does the cheaper incremental region-patch RimWorld's <c>RegionAndRoomUpdater</c>
        /// can, for the reason in this class's remarks).</summary>
        private void RegenerateAllRooms()
        {
            // The rooms being replaced, kept for the temperature carry-over in BuildRoomGroups.
            (previousCellToRoom, cellToRoom) = (cellToRoom, previousCellToRoom);
            rooms.Clear();
            groups.Clear();
            int cellCount = map.Size.x * map.Size.z;
            if (cellToRoom.Length != cellCount) cellToRoom = new Room?[cellCount];
            else Array.Clear(cellToRoom, 0, cellCount);
            if (visited.Length != cellCount) visited = new bool[cellCount];
            else Array.Clear(visited, 0, cellCount);
            if (floodQueue.Length != cellCount) floodQueue = new int[cellCount];
            if (cellDirty.Length != cellCount) cellDirty = new bool[cellCount];
            if (refloodCell.Length != cellCount) refloodCell = new bool[cellCount];
            // The first rebuild swaps in the empty array the tracker started with; an incremental one writes into it.
            if (previousCellToRoom.Length != cellCount) previousCellToRoom = new Room?[cellCount];

            // Seeds in map.AllCells order (z, then x: cell-index order) and a first-in-first-out flood, so every
            // room, its cell order and its boundary order come out as they always have; the order matters, since
            // the wall sums and the roof offers below walk them. What changed is the bookkeeping (perf, tick-cost
            // lane): every cell is queued at most once per rebuild, so one array of cell indices serves as every
            // room's queue, and once a room's flood ends the run it queued is that room's cells in visiting order,
            // copied into a list of exactly that size. The flood used to allocate a neighbour iterator per cell, a
            // queue per room and a doubling cell list — most of the garbage a Bronze-age town made per tick.
            int sizeX = map.Size.x;
            int tail = 0;
            for (int seed = 0; seed < cellCount; seed++)
            {
                if (visited[seed]) continue;
                if (IsFullEdifice(new IntVec3(seed % sizeX, 0, seed / sizeX))) continue;
                rooms.Add(FloodRoom(seed, ref tail));
            }

            BuildRoomGroups();
        }

        /// <summary>
        /// Floods one room from <paramref name="seed"/>, its lowest cell, through every cardinally connected cell
        /// that is not a Fillage-Full edifice and not yet <see cref="visited"/>, queueing into
        /// <see cref="floodQueue"/> from <paramref name="tail"/>.
        /// </summary>
        private Room FloodRoom(int seed, ref int tail)
        {
            int sizeX = map.Size.x;
            int sizeZ = map.Size.z;
            IntVec3[] dirs = GenAdj.CardinalDirections;
            var room = new Room();
            int head = tail;
            int start = tail;
            floodQueue[tail++] = seed;
            visited[seed] = true;

            while (head < tail)
            {
                int index = floodQueue[head++];
                int x = index % sizeX;
                int z = index / sizeX;
                var cur = new IntVec3(x, 0, z);
                cellToRoom[index] = room;
                if (!map.roofGrid.Roofed(cur)) room.anyCellUnroofed = true;
                if (x == 0 || z == 0 || x == sizeX - 1 || z == sizeZ - 1) room.touchesMapEdge = true;

                for (int d = 0; d < dirs.Length; d++)
                {
                    int nx = x + dirs[d].x;
                    int nz = z + dirs[d].z;
                    if (nx < 0 || nx >= sizeX || nz < 0 || nz >= sizeZ)
                    {
                        room.touchesMapEdge = true;
                        continue;
                    }
                    var n = new IntVec3(nx, 0, nz);
                    Thing? edifice = map.edificeGrid[n];
                    if (edifice != null && edifice.def.Fillage == FillCategory.Full)
                    {
                        room.boundaryEdifices.Add(edifice);
                        continue;
                    }
                    int nIndex = nz * sizeX + nx;
                    if (visited[nIndex]) continue;
                    visited[nIndex] = true;
                    floodQueue[tail++] = nIndex;
                }
            }

            room.cells.Capacity = tail - start;
            for (int i = start; i < tail; i++)
            {
                int index = floodQueue[i];
                room.cells.Add(new IntVec3(index % sizeX, 0, index / sizeX));
            }
            return room;
        }

        /// <summary>
        /// Re-floods the rooms <see cref="dirtyCells"/> touch and leaves the rest alone (RimWorld:
        /// <c>RegionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms</c>, which does the same over regions).
        /// <para/>
        /// A room's cells, walls, edge flag and roof shares are all read off its own cells and their cardinal
        /// neighbours, so a change to a cell can alter only the room on it and the rooms beside it: those are
        /// emptied, and their cells and the changed cells are flooded again in cell-index order, which is the
        /// order the whole-map flood seeds in. Each new room therefore starts from its lowest cell and comes out
        /// cell for cell as the whole-map flood would make it, and the room list, kept in order of each room's
        /// first cell, is the list it would make. The flood cannot leak into an untouched room: two
        /// neighbouring open cells were in one room unless one of them changed, and then both rooms are here.
        /// </summary>
        private void RegenerateDirtyRooms()
        {
            int sizeX = map.Size.x;
            int sizeZ = map.Size.z;
            IntVec3[] dirs = GenAdj.CardinalDirections;
            int lo = int.MaxValue, hi = -1;

            patchedRoom = TryPatchEdgeRoom();
            List<int> slowCells = patchedRoom != null ? tmpSlowCells : dirtyCells;

            for (int i = 0; i < slowCells.Count; i++)
            {
                int index = slowCells[i];
                AddAffected(cellToRoom[index]);
                int x = index % sizeX;
                int z = index / sizeX;
                for (int d = 0; d < dirs.Length; d++)
                {
                    int nx = x + dirs[d].x;
                    int nz = z + dirs[d].z;
                    if (nx < 0 || nx >= sizeX || nz < 0 || nz >= sizeZ) continue;
                    AddAffected(cellToRoom[nz * sizeX + nx]);
                }
            }
            for (int i = 0; i < slowCells.Count; i++) MarkReflood(slowCells[i], ref lo, ref hi);
            for (int r = 0; r < tmpAffectedList.Count; r++)
            {
                List<IntVec3> cells = tmpAffectedList[r].cells;
                for (int i = 0; i < cells.Count; i++) MarkReflood(cells[i].z * sizeX + cells[i].x, ref lo, ref hi);
            }

            tmpNewRooms.Clear();
            int tail = 0;
            for (int seed = lo; seed <= hi; seed++)
            {
                if (!refloodCell[seed] || visited[seed]) continue;
                if (IsFullEdifice(new IntVec3(seed % sizeX, 0, seed / sizeX))) continue;
                tmpNewRooms.Add(FloodRoom(seed, ref tail));
            }
            for (int seed = lo; seed <= hi; seed++) refloodCell[seed] = false;

            // The kept rooms and the new ones, merged in order of first cell: both lists already are.
            tmpMergedRooms.Clear();
            int k = 0;
            for (int i = 0; i < rooms.Count; i++)
            {
                Room kept = rooms[i];
                if (tmpAffectedRooms.Contains(kept)) continue;
                int keptFirst = IndexOf(kept.cells[0]);
                while (k < tmpNewRooms.Count && IndexOf(tmpNewRooms[k].cells[0]) < keptFirst) tmpMergedRooms.Add(tmpNewRooms[k++]);
                tmpMergedRooms.Add(kept);
            }
            while (k < tmpNewRooms.Count) tmpMergedRooms.Add(tmpNewRooms[k++]);
            rooms.Clear();
            rooms.AddRange(tmpMergedRooms);
            tmpMergedRooms.Clear();

            // A kept room keeps its group; a new one has none yet (Room.Group is set by RoomGroup.AddRoom only).
            groups.Clear();
            for (int i = 0; i < rooms.Count; i++)
            {
                Room room = rooms[i];
                groups.Add(room.Group ?? MakeGroup(room));
            }
            tmpNewRooms.Clear();
            tmpAffectedRooms.Clear();
            tmpAffectedList.Clear();
            tmpSlowCells.Clear();
            tmpPatchCells.Clear();
            patchedRoom = null;
            CollectDoors();
        }

        private void AddAffected(Room? room)
        {
            if (room != null && room != patchedRoom && tmpAffectedRooms.Add(room)) tmpAffectedList.Add(room);
        }

        /// <summary>
        /// Patches the room open to the map's edge in place for every dirty cell that borders it, when that can be
        /// done exactly, and returns it; the cells left for the flood are in <see cref="tmpSlowCells"/>. Null, with
        /// nothing changed, when it cannot, and every dirty cell is flooded as usual.
        /// <para/>
        /// It can when the changes are a few cells apart (so no two of them meet), one edge room is concerned, and
        /// each change is one of: a cell opening beside that room and no other (it joins); a cell inside it
        /// closing, away from the map's edge and not its first cell, whose open neighbours still meet round the
        /// eight cells about it (it leaves, and the room cannot have split); a cell of it whose roof changed; or a
        /// wall beside it swapped for another (rooms on its far side are flooded as usual). The room keeps its
        /// first cell, so its place in the list, and stays at the map's edge, so it stays outdoors with no walls
        /// or roof shares to keep. Its boundary is the set a flood would find: the walls beside a cell that joins
        /// are added, a wall that left the grid is dropped, and a wall beside a cell that leaves is dropped
        /// unless it still touches the room.
        /// </summary>
        private Room? TryPatchEdgeRoom()
        {
            tmpSlowCells.Clear();
            tmpPatchCells.Clear();
            int sizeX = map.Size.x;
            int sizeZ = map.Size.z;
            IntVec3[] dirs = GenAdj.CardinalDirections;

            for (int i = 0; i < dirtyCells.Count; i++)
            {
                for (int j = i + 1; j < dirtyCells.Count; j++)
                {
                    int dx = Math.Abs(dirtyCells[i] % sizeX - dirtyCells[j] % sizeX);
                    int dz = Math.Abs(dirtyCells[i] / sizeX - dirtyCells[j] / sizeX);
                    if (dx < 3 && dz < 3) return null;
                }
            }

            Room? edge = null;
            for (int i = 0; i < dirtyCells.Count; i++)
            {
                int index = dirtyCells[i];
                int x = index % sizeX;
                int z = index / sizeX;
                bool open = !IsFullEdifice(new IntVec3(x, 0, z));
                Room? old = cellToRoom[index];
                Room? edgeHere = old != null && old.touchesMapEdge ? old : null;
                bool other = old != null && !old.touchesMapEdge;
                for (int d = 0; d < dirs.Length; d++)
                {
                    int nx = x + dirs[d].x;
                    int nz = z + dirs[d].z;
                    if (nx < 0 || nx >= sizeX || nz < 0 || nz >= sizeZ) continue;
                    if (IsFullEdifice(new IntVec3(nx, 0, nz))) continue;
                    Room? r = cellToRoom[nz * sizeX + nx];
                    if (r == null) return null;
                    if (!r.touchesMapEdge) other = true;
                    else if (edgeHere == null) edgeHere = r;
                    else if (edgeHere != r) return null;
                }
                if (edgeHere == null)
                {
                    tmpSlowCells.Add(index);
                    continue;
                }
                if (edge == null) edge = edgeHere;
                else if (edge != edgeHere) return null;

                int first = IndexOf(edge.cells[0]);
                if (open && old == null)
                {
                    if (other || index < first) return null;
                }
                else if (!open && old == edge)
                {
                    bool onEdge = x == 0 || z == 0 || x == sizeX - 1 || z == sizeZ - 1;
                    if (other || index == first || onEdge || !OpenNeighboursMeetRoundRing(x, z)) return null;
                }
                else if (open && old == edge)
                {
                    if (other) return null;
                }
                else if (!open && old == null)
                {
                    if (other) tmpSlowCells.Add(index);
                }
                else
                {
                    return null;
                }
                tmpPatchCells.Add(index);
            }
            if (edge == null) return null;

            bool sweep = false;
            for (int i = 0; i < tmpPatchCells.Count; i++)
            {
                int index = tmpPatchCells[i];
                int x = index % sizeX;
                int z = index / sizeX;
                var cell = new IntVec3(x, 0, z);
                bool open = !IsFullEdifice(cell);
                Room? old = cellToRoom[index];
                if (open && old == null)
                {
                    edge.cells.Add(cell);
                    cellToRoom[index] = edge;
                    visited[index] = true;
                    for (int d = 0; d < dirs.Length; d++)
                    {
                        IntVec3 n = cell + dirs[d];
                        if (GenGrid.InBounds(n, map) && IsFullEdifice(n)) edge.boundaryEdifices.Add(map.edificeGrid[n]!);
                    }
                    sweep = true;
                }
                else if (!open && old == edge)
                {
                    edge.cells.Remove(cell);
                    cellToRoom[index] = null;
                    visited[index] = false;
                    edge.boundaryEdifices.Add(map.edificeGrid[cell]!);
                    for (int d = 0; d < dirs.Length; d++)
                    {
                        IntVec3 n = cell + dirs[d];
                        if (!GenGrid.InBounds(n, map) || !IsFullEdifice(n)) continue;
                        Thing wall = map.edificeGrid[n]!;
                        if (!StillBounds(wall, edge)) edge.boundaryEdifices.Remove(wall);
                    }
                }
                else if (!open)
                {
                    edge.boundaryEdifices.Add(map.edificeGrid[cell]!);
                    sweep = true;
                }
            }
            if (sweep) edge.boundaryEdifices.RemoveWhere(t => !t.Spawned || !ReferenceEquals(map.edificeGrid[t.Position], t));

            edge.anyCellUnroofed = false;
            for (int i = 0; i < edge.cells.Count && !edge.anyCellUnroofed; i++)
            {
                if (!map.roofGrid.Roofed(edge.cells[i])) edge.anyCellUnroofed = true;
            }
            return edge;
        }

        /// <summary>Whether the open cardinal neighbours of (<paramref name="x"/>, <paramref name="z"/>) lie on one
        /// unbroken run of open cells round the eight about it, so they still meet without it. Two runs may still
        /// meet further off; that is left to a flood.</summary>
        private bool OpenNeighboursMeetRoundRing(int x, int z)
        {
            Span<bool> open = stackalloc bool[8];
            int start = -1;
            for (int i = 0; i < 8; i++)
            {
                var c = new IntVec3(x + RingX[i], 0, z + RingZ[i]);
                open[i] = GenGrid.InBounds(c, map) && !IsFullEdifice(c);
                if (!open[i] && start < 0) start = i;
            }
            if (start < 0) return true;
            int runs = 0;
            bool inRun = false, runHasCardinal = false;
            for (int k = 1; k <= 8; k++)
            {
                int i = (start + k) % 8;
                if (open[i])
                {
                    if (!inRun) runHasCardinal = false;
                    inRun = true;
                    if (i % 2 == 0) runHasCardinal = true;
                }
                else if (inRun)
                {
                    if (runHasCardinal) runs++;
                    inRun = false;
                }
            }
            return runs <= 1;
        }

        /// <summary>Whether some cell of <paramref name="wall"/> still has a cardinal neighbour in <paramref name="room"/>.</summary>
        private bool StillBounds(Thing wall, Room room)
        {
            IntVec3[] dirs = GenAdj.CardinalDirections;
            foreach (IntVec3 c in wall.OccupiedRect().Cells)
            {
                for (int d = 0; d < dirs.Length; d++)
                {
                    IntVec3 n = c + dirs[d];
                    if (GenGrid.InBounds(n, map) && RoomAt(n) == room) return true;
                }
            }
            return false;
        }

        /// <summary>Queues a cell for the incremental flood: forgets its room, remembering it for the temperature
        /// carry-over, and clears its visit so the flood may take it again.</summary>
        private void MarkReflood(int index, ref int lo, ref int hi)
        {
            if (refloodCell[index]) return;
            refloodCell[index] = true;
            previousCellToRoom[index] = cellToRoom[index];
            cellToRoom[index] = null;
            visited[index] = false;
            if (index < lo) lo = index;
            if (index > hi) hi = index;
        }

        private bool IsFullEdifice(IntVec3 cell)
        {
            Thing? edifice = map.edificeGrid[cell];
            return edifice != null && edifice.def.Fillage == FillCategory.Full;
        }

        /// <summary>
        /// One <see cref="RoomGroup"/> per <see cref="Room"/>: a door separates temperatures, as a closed door
        /// does in RimWorld, and heat crosses it only through <see cref="EqualizeThroughDoor"/>. (This port used
        /// to merge rooms through every door, so any house with a door to the outside simply was the outdoors.)
        /// Also records each group's roof shares and the far side of each of its wall cells, and the doors.
        /// </summary>
        private void BuildRoomGroups()
        {
            foreach (Room room in rooms) groups.Add(MakeGroup(room));
            CollectDoors();
        }

        private RoomGroup MakeGroup(Room room)
        {
            var group = new RoomGroup(map);
            group.AddRoom(room);
            // An outdoor group takes outdoor air outright and nothing reads its roof shares or walls (only
            // RoomTrackerTick's indoor half does), and a group stays outdoor until the next rebuild replaces it.
            // Skipping it skips the map's largest room, the open ground, on every rebuild.
            if (!group.UsesOutdoorTemperature) RegenerateEqualizationData(group, room);
            if (!group.UsesOutdoorTemperature && TryGetAverageCachedRoomGroupTemp(group, out float carried))
            {
                group.temperature = carried;
            }
            return group;
        }

        /// <summary>Every door bounding a room, in thing-id order.</summary>
        private void CollectDoors()
        {
            doors.Clear();
            seenDoors.Clear();
            foreach (Room room in rooms)
            {
                foreach (Thing edifice in room.boundaryEdifices)
                {
                    if (edifice is Door door && seenDoors.Add(door)) doors.Add(door);
                }
            }
            doors.Sort((a, b) => a.thingIDNumber.CompareTo(b.thingIDNumber));
            seenDoors.Clear();
        }

        /// <summary>
        /// The air a rebuilt group starts with: the mean of the groups its cells belonged to before the rebuild,
        /// each weighted by its whole cell count (RimWorld: <c>TemperatureCache.TryGetAverageCachedRoomGroupTemp</c>,
        /// read from <c>josh-m/RW-Decompile/Verse/TemperatureCache.cs</c>, over the per-cell
        /// <c>CachedTempInfo</c> it records before regions are rebuilt). An outdoor group counts at outdoor air.
        /// False when none of its cells had a room, as when a wall's footprint opens up; the group then keeps the
        /// outdoor air it was made with, as RimWorld's does.
        /// <para/>Without this every rebuild — any edifice placed or removed anywhere on the map, and now any
        /// roof built — reset every enclosed room to outdoor air, so a house kept its own temperature only
        /// until somebody finished a frame.
        /// </summary>
        private bool TryGetAverageCachedRoomGroupTemp(RoomGroup group, out float result)
        {
            tmpPreviousGroups.Clear();
            int cells = 0;
            float weighted = 0f;
            for (int r = 0; r < group.rooms.Count; r++)
            {
                List<IntVec3> roomCells = group.rooms[r].cells;
                for (int i = 0; i < roomCells.Count; i++)
                {
                    int index = IndexOf(roomCells[i]);
                    Room? old = index < previousCellToRoom.Length ? previousCellToRoom[index] : null;
                    if (old == null) continue;
                    RoomGroup oldGroup = old.Group;
                    if (!tmpPreviousGroups.Add(oldGroup)) continue;
                    int n = oldGroup.CellCount;
                    cells += n;
                    weighted += oldGroup.Temperature * n;
                }
            }
            tmpPreviousGroups.Clear();
            result = cells > 0 ? weighted / cells : 0f;
            return cells > 0;
        }

        /// <summary>Roof shares and wall cells for the roof and wall terms (RimWorld:
        /// <c>RoomGroupTempTracker.RegenerateEqualizationData</c>). Each wall cell is counted once, by the first
        /// room cell to reach it, and sampled on its far side; a doorway is not a wall.</summary>
        private void RegenerateEqualizationData(RoomGroup group, Room room)
        {
            int thick = 0, thin = 0;
            HashSet<IntVec3> walls = tmpWalls;
            walls.Clear();
            group.wallBeyondCells.Clear();
            group.earthBankedWallCells = 0;
            foreach (IntVec3 cell in room.cells)
            {
                RoofDef? roof = map.roofGrid.RoofAt(cell);
                if (roof != null)
                {
                    if (roof.isThickRoof || roof.isEarthen) thick++;
                    else thin++;
                }
                for (int d = 0; d < 4; d++)
                {
                    IntVec3 dir = GenAdj.CardinalDirections[d];
                    IntVec3 wall = cell + dir;
                    if (!GenGrid.InBounds(wall, map) || !IsFullEdifice(wall)) continue;
                    if (map.edificeGrid[wall] is Door) continue;
                    if (!walls.Add(wall)) continue;
                    if (map.edificeGrid[wall]!.def.earthBanked) group.earthBankedWallCells++;
                    else group.wallBeyondCells.Add(wall + dir);
                }
            }
            int n = Math.Max(1, room.cells.Count);
            group.thickRoofShare = (float)thick / n;
            group.thinRoofShare = (float)thin / n;
        }

        // ---- Scribe ----
        // Room/RoomGroup shape is pure geometry, deterministically re-derived by RegenerateAllRooms — like
        // AI.Reachability's own cache, it is never saved. Only the temperature each enclosed group actually
        // reached is real simulation state; it is saved as (a representative cell, that group's temperature)
        // per group and reattached once rooms regenerate after load.

        public void ExposeTemperatures()
        {
            List<int>? seedX;
            List<int>? seedZ;
            List<float>? seedTemp;

            if (Scribe.mode == LoadSaveMode.Saving && pendingSeedX != null)
            {
                // Loaded, and saved again before a tick has rebuilt the rooms: the loaded temperatures are still
                // waiting in the pending seeds, and the groups list is empty, so write the seeds back as they came.
                seedX = pendingSeedX;
                seedZ = pendingSeedZ;
                seedTemp = pendingSeedTemp;
            }
            else if (Scribe.mode == LoadSaveMode.Saving)
            {
                seedX = new List<int>();
                seedZ = new List<int>();
                seedTemp = new List<float>();
                foreach (RoomGroup group in groups)
                {
                    if (group.UsesOutdoorTemperature || group.Rooms.Count == 0 || group.Rooms[0].Cells.Count == 0) continue;
                    IntVec3 c = group.Rooms[0].Cells[0];
                    seedX.Add(c.x);
                    seedZ.Add(c.z);
                    seedTemp.Add(group.temperature);
                }
            }
            else
            {
                seedX = null;
                seedZ = null;
                seedTemp = null;
            }

            Scribe_Collections.Look(ref seedX, "roomTempSeedX", LookMode.Value);
            Scribe_Collections.Look(ref seedZ, "roomTempSeedZ", LookMode.Value);
            Scribe_Collections.Look(ref seedTemp, "roomTempSeedTemp", LookMode.Value);

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                pendingSeedX = seedX;
                pendingSeedZ = seedZ;
                pendingSeedTemp = seedTemp;
                dirty = true;
            }
        }

        private void ReapplyPendingTemperatures()
        {
            if (pendingSeedX == null || pendingSeedZ == null || pendingSeedTemp == null) return;
            int count = Math.Min(pendingSeedX.Count, Math.Min(pendingSeedZ.Count, pendingSeedTemp.Count));
            for (int i = 0; i < count; i++)
            {
                var cell = new IntVec3(pendingSeedX[i], 0, pendingSeedZ[i]);
                Room? room = RoomAt(cell);
                if (room != null && !room.TouchesOutside)
                {
                    room.Group.temperature = pendingSeedTemp[i];
                }
            }
            pendingSeedX = null;
            pendingSeedZ = null;
            pendingSeedTemp = null;
        }
    }
}
