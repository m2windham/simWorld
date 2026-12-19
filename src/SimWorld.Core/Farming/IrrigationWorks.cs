using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Farming
{
    /// <summary>The irrigation content (<c>Buildings_Irrigation.xml</c>, <c>Terrain_Irrigated.xml</c>) and the research
    /// that unlocks it, bound in their own <c>[DefOf]</c> class.</summary>
    [DefOf]
    public static class IrrigationDefOf
    {
        public static ThingDef IrrigationChannel = null!;
        public static TerrainDef IrrigatedSand = null!;
        public static ResearchProjectDef Irrigation = null!;
    }

    /// <summary>
    /// Tuning for <see cref="IrrigationWorks"/>. RimWorld has no irrigation, so every figure is this port's own, argued
    /// from practice at its declaration and pinned by behaviour, not as a literal (CLAUDE.md).
    /// </summary>
    public static class IrrigationTuning
    {
        /// <summary>How often the works are looked at: once an hour. A ditch is not urgent by the minute, and the
        /// silt (<see cref="IrrigationWorks.SiltUp"/>) falls on the pass whose hour opens the year.</summary>
        public const int PassIntervalTicks = GenDate.TicksPerHour;

        /// <summary>
        /// How far from a channel its water reaches, in cells: four. A field ditch waters the strip on either side of
        /// it through furrows a farmer opens by hand, so field ditches stand a few strides apart; with this a straight
        /// channel waters a band nine cells wide. Unsourced; pinned by <c>IrrigationTests</c> as "ground beside a
        /// channel is watered and ground well away from one is not".
        /// </summary>
        public const float Reach = 4f;

        /// <summary>
        /// The longest run of channel, in cells from open water, that still carries water: forty. An unlined ditch in
        /// hot sand loses its water to the ground and the sun as it goes, and a spring or an oasis gives only so much;
        /// so the watered land is a band round the water, not the desert. Unsourced; pinned as "a channel past the run
        /// is not dug and carries nothing".
        /// </summary>
        public const int MaxRun = 40;

        /// <summary>Channels being dug at once: this many, plus one for every <see cref="CitizensPerChannelUnderway"/>
        /// citizens. A town digs a few lengths at a time and finishes them before it lays out more, so the plan keeps
        /// pace with the hands.</summary>
        public const int BaseChannelsUnderway = 3;

        /// <summary>See <see cref="BaseChannelsUnderway"/>.</summary>
        public const int CitizensPerChannelUnderway = 10;

        /// <summary>
        /// The share of a channel's hit points one year's silt takes: half. Its hit points stand for how clear it is,
        /// and it carries water at <see cref="FlowingShare"/> of them or more, so a channel left one year still
        /// carries water and one left two does not. Clearing it is the ordinary repair job. Unsourced; pinned as "a
        /// channel nobody clears for two years stops carrying water, and a cleared one carries it again".
        /// </summary>
        public const float SiltShareEachYear = 0.5f;

        /// <summary>The share of its hit points (its clearness) a channel needs to carry water.</summary>
        public const float FlowingShare = 0.5f;
    }

    /// <summary>
    /// Translation: <b>irrigation</b>, the Agrarian research Irrigation made real. RimWorld has none: its player sows
    /// whatever fertile ground the map has and no more. simWorld's arc is one town on one site through eight eras, and
    /// a town founded in a desert would otherwise live on its patch of stony ground for ever.
    /// <para/>
    /// <b>Real-world blueprint.</b> The farmers of Mesopotamia, Egypt and the Indus dug channels from a river or an
    /// oasis to make dry ground farmland. The watered land lay beside the channels, near the water, and spread outward
    /// only as more channels were dug, which took labour: digging, and clearing the silt out every year. Land whose
    /// channel was not kept went back to desert.
    /// <para/>
    /// <b>What it does.</b> Once Irrigation is known, a town whose food field wants more ground than its map can sow
    /// (<see cref="GroundShortfall"/>) lays out channel blueprints, one cell of ditch at a time, out from open water or
    /// on from a channel already dug, each where it would water the most dry sand the field could use, within
    /// <see cref="IrrigationTuning.MaxRun"/> cells of the water (<see cref="Plan"/>). Colonists dig them through the
    /// ordinary blueprint, frame and construction jobs: a ditch costs no material and real work. Every pass, sand within
    /// <see cref="IrrigationTuning.Reach"/> of a finished channel that carries water, through channels back to open
    /// water, becomes irrigated ground (<see cref="IrrigationDefOf.IrrigatedSand"/>), which the food field and the
    /// crop fields then take like any other sowable ground; irrigated ground no channel waters goes back to sand and
    /// leaves the field it was in (<see cref="Water"/>).
    /// <para/>
    /// <b>Upkeep.</b> Once a year silt takes half of every channel's hit points (<see cref="SiltUp"/>), and a channel
    /// at less than half carries no water, nor does any channel beyond it. Builders clear it by the ordinary repair job,
    /// which works only inside the home area; a channel marks home area round itself as any building does.
    /// <para/>
    /// <b>Limits.</b> No water within reach, no irrigation: a channel starts beside open water. The run limit keeps the
    /// watered land a band round the water, and channels are only dug while the field is short of ground, so the desert
    /// stays desert. Not modelled: qanats tapping groundwater, salt building up in watered ground, a river's flood
    /// season, and a crop chosen for the irrigated ground on a map with no sowable ground at all
    /// (<see cref="FarmingInitiative.CropFor"/> reads the ground as it stands).
    /// <para/>
    /// <b>No state of its own.</b> Channels are buildings and irrigated ground is terrain, both saved with the map; the
    /// plan and the watering are re-derived every pass.
    /// </summary>
    public static class IrrigationWorks
    {
        /// <summary>Called from every farming pass (<see cref="FarmingInitiative.Run"/>) with the cells the food field
        /// wants; does its work once an hour (<see cref="IrrigationTuning.PassIntervalTicks"/>).</summary>
        public static void TickPass(Map.Map map, Settlement? settlement, int fieldCellsWanted)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (Find.TickManager.TicksGame % IrrigationTuning.PassIntervalTicks != 0) return;
            if (Find.TickManager.TicksAbs % GenDate.TicksPerYear < IrrigationTuning.PassIntervalTicks) SiltUp(map);
            Run(map, settlement, fieldCellsWanted);
        }

        /// <summary>The ungated pass: water what the channels reach, then plan more if the field is short of ground.
        /// Returns the channels planned.</summary>
        public static int Run(Map.Map map, Settlement? settlement, int fieldCellsWanted)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            bool known = IrrigationDefOf.Irrigation.IsFinished;
            if (!known && map.listerThings.ThingsOfDef(IrrigationDefOf.IrrigationChannel).Count == 0) return 0;
            Water(map, settlement);
            return known ? Plan(map, settlement, fieldCellsWanted) : 0;
        }

        // -------------------------------------------------------------------------------------------
        // The water.
        // -------------------------------------------------------------------------------------------

        /// <summary>Whether a channel is clear enough to carry water (<see cref="IrrigationTuning.FlowingShare"/>).</summary>
        public static bool IsClear(Thing channel)
        {
            if (channel == null) throw new ArgumentNullException(nameof(channel));
            return channel.HitPoints >= channel.MaxHitPoints * IrrigationTuning.FlowingShare;
        }

        /// <summary>Whether any cell beside <paramref name="cell"/> (the four sides) is open water.</summary>
        public static bool BesideWater(Map.Map map, IntVec3 cell)
        {
            for (int i = 0; i < GenAdj.CardinalDirections.Length; i++)
            {
                IntVec3 n = cell + GenAdj.CardinalDirections[i];
                if (GenGrid.InBounds(n, map) && map.terrainGrid.TerrainAt(n).IsWater) return true;
            }
            return false;
        }

        /// <summary>
        /// The run from open water of each cell in <paramref name="channelCells"/> that water reaches through them: 1
        /// beside water (beside a well, further along: <see cref="Building.WellWater.RunStartBesideWell"/>), one more
        /// for each channel cell after it, the shortest where two sources reach it, side by side, never past
        /// <see cref="IrrigationTuning.MaxRun"/>. A cell not in the result is cut off.
        /// </summary>
        public static Dictionary<int, int> RunsFromWater(Map.Map map, HashSet<int> channelCells)
        {
            var run = new Dictionary<int, int>();
            var queue = new Queue<int>();
            var starts = new List<int>(channelCells);
            starts.Sort(); // map order, so the walk is a pure function of the map
            foreach (int i in starts)
            {
                IntVec3 cell = map.cellIndices.IndexToCell(i);
                // Open water starts a channel at the head of its run; a well part-way along it, so it feeds a short
                // run only (works lane, Building.WellWater).
                int start = BesideWater(map, cell) ? 1 : Building.WellWater.RunStartBesideWell(map, cell);
                if (start == 0) continue;
                run[i] = start;
                queue.Enqueue(i);
            }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                int d = run[i];
                if (d >= IrrigationTuning.MaxRun) continue;
                IntVec3 c = map.cellIndices.IndexToCell(i);
                for (int k = 0; k < GenAdj.CardinalDirections.Length; k++)
                {
                    IntVec3 n = c + GenAdj.CardinalDirections[k];
                    if (!GenGrid.InBounds(n, map)) continue;
                    int ni = map.cellIndices.CellToIndex(n);
                    // Sources start at different runs, so a cell a nearer source reaches is shortened when found again.
                    if (!channelCells.Contains(ni) || (run.TryGetValue(ni, out int had) && had <= d + 1)) continue;
                    run[ni] = d + 1;
                    queue.Enqueue(ni);
                }
            }
            return run;
        }

        /// <summary>The cells of the finished channels on <paramref name="map"/> clear enough to carry water.</summary>
        private static HashSet<int> ClearChannelCells(Map.Map map)
        {
            var cells = new HashSet<int>();
            IReadOnlyList<Thing> channels = map.listerThings.ThingsOfDef(IrrigationDefOf.IrrigationChannel);
            for (int i = 0; i < channels.Count; i++)
            {
                if (channels[i].Spawned && IsClear(channels[i])) cells.Add(map.cellIndices.CellToIndex(channels[i].Position));
            }
            return cells;
        }

        /// <summary>Every cell within <see cref="IrrigationTuning.Reach"/> of a channel that carries water, by index.</summary>
        public static bool[] WateredCells(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            var watered = new bool[map.cellIndices.NumGridCells];
            Dictionary<int, int> runs = RunsFromWater(map, ClearChannelCells(map));
            foreach (int i in runs.Keys) MarkReach(map, map.cellIndices.IndexToCell(i), watered);
            return watered;
        }

        private static void MarkReach(Map.Map map, IntVec3 centre, bool[] into)
        {
            foreach (IntVec3 c in GenRadial.RadialCellsAround(centre, IrrigationTuning.Reach, true))
            {
                if (GenGrid.InBounds(c, map)) into[map.cellIndices.CellToIndex(c)] = true;
            }
        }

        /// <summary>Whether <paramref name="cell"/> is dry ground water would make irrigated ground now: the ground
        /// irrigated ground is made from, open to the sky, with no building on it.</summary>
        public static bool CanIrrigate(Map.Map map, IntVec3 cell)
        {
            TerrainDef irrigated = IrrigationDefOf.IrrigatedSand;
            if (!ReferenceEquals(map.terrainGrid.TerrainAt(cell), irrigated.underTerrain)) return false;
            if (map.roofGrid.Roofed(cell)) return false;
            return map.edificeGrid[cell] == null;
        }

        /// <summary>
        /// Turns dry ground the channels water into irrigated ground, and irrigated ground no channel waters back into
        /// what it was made from, taking it out of any field whose crop cannot then be sown in it. Writes a letter when
        /// water reaches a town's ground where none was irrigated, and when irrigated ground dries out. Returns
        /// (cells irrigated, cells dried out).
        /// </summary>
        public static (int irrigated, int dried) Water(Map.Map map, Settlement? settlement)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            TerrainDef irrigated = IrrigationDefOf.IrrigatedSand;
            TerrainDef dry = irrigated.underTerrain ?? TerrainDefOf.Sand;
            bool[] watered = WateredCells(map);

            int before = 0, made = 0, dried = 0;
            int n = map.cellIndices.NumGridCells;
            for (int i = 0; i < n; i++)
            {
                TerrainDef here = map.terrainGrid.TerrainAt(i);
                IntVec3 c = map.cellIndices.IndexToCell(i);
                if (ReferenceEquals(here, irrigated))
                {
                    before++;
                    if (watered[i]) continue;
                    map.terrainGrid.SetTerrain(c, dry);
                    LeaveFieldIfUnsowable(map, c, dry);
                    dried++;
                }
                else if (watered[i] && CanIrrigate(map, c))
                {
                    map.terrainGrid.SetTerrain(c, irrigated);
                    made++;
                }
            }

            if (settlement != null)
            {
                if (made > 0 && before == 0) LetterWaterArrives(map, settlement, made);
                if (dried > 0) LetterGroundDries(map, settlement, dried);
            }
            return (made, dried);
        }

        private static void LeaveFieldIfUnsowable(Map.Map map, IntVec3 cell, TerrainDef ground)
        {
            if (map.zoneManager.ZoneAt(cell) is Zone_Growing field
                && field.plantDefToGrow?.plant != null
                && !(ground.fertility >= field.plantDefToGrow.plant.sowMinFertility))
            {
                map.zoneManager.RemoveCell(field, cell);
            }
        }

        /// <summary>
        /// One year's silt: every finished channel loses <see cref="IrrigationTuning.SiltShareEachYear"/> of its hit
        /// points, never below one (a choked ditch is still a ditch, and clearing it is cheaper than digging it).
        /// Called once a year, on the pass whose hour opens the year.
        /// </summary>
        public static void SiltUp(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            IReadOnlyList<Thing> channels = map.listerThings.ThingsOfDef(IrrigationDefOf.IrrigationChannel);
            for (int i = 0; i < channels.Count; i++)
            {
                Thing ch = channels[i];
                int loss = (int)Math.Ceiling(ch.MaxHitPoints * IrrigationTuning.SiltShareEachYear);
                ch.HitPoints = Math.Max(1, ch.HitPoints - loss);
            }
        }

        // -------------------------------------------------------------------------------------------
        // The plan.
        // -------------------------------------------------------------------------------------------

        /// <summary>
        /// Cells the food field wants beyond what it holds and what sowable ground is left free for it: how much ground
        /// the town is short. 0 or less when the map still has room for the field.
        /// </summary>
        public static int GroundShortfall(Map.Map map, int fieldCellsWanted)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (fieldCellsWanted <= 0) return 0;
            ThingDef? crop = FarmingInitiative.CropFor(map);
            if (crop == null) return 0;
            int held = FarmingInitiative.FieldOf(map)?.CellCount ?? 0;
            int short_ = fieldCellsWanted - held;
            if (short_ <= 0) return 0;
            int[] ground = FarmingInitiative.SowableGround(map, crop);
            for (int k = 0; k < ground.Length && short_ > 0; k++)
            {
                IntVec3 cell = map.cellIndices.IndexToCell(ground[k]);
                if (!FarmingInitiative.CanSowIn(map, cell, crop)) continue;
                if (map.settlementCompound != null && map.settlementCompound.Reserves(CellRect.SingleCell(cell))) continue;
                short_--;
            }
            return short_;
        }

        /// <summary>Channels being dug at once for a town of <paramref name="citizens"/>.</summary>
        public static int ChannelsUnderwayAllowed(int citizens) =>
            IrrigationTuning.BaseChannelsUnderway + Math.Max(0, citizens) / IrrigationTuning.CitizensPerChannelUnderway;

        /// <summary>
        /// Lays out channel blueprints while the town is short of ground and fewer than
        /// <see cref="ChannelsUnderwayAllowed"/> are being dug: each beside open water or beside a channel already dug
        /// or planned, within <see cref="IrrigationTuning.MaxRun"/> of the water, on a cell the town can reach, off its
        /// fields, streets and plots, where it would water the most dry sand nothing yet waters; ties go to the cell
        /// nearest the food field. Returns how many it laid out.
        /// </summary>
        public static int Plan(Map.Map map, Settlement? settlement, int fieldCellsWanted)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            ThingDef channel = IrrigationDefOf.IrrigationChannel;
            if (!channel.IsResearchFinished) return 0;
            if (GroundShortfall(map, fieldCellsWanted) <= 0) return 0;

            var dug = new HashSet<int>();
            int underway = 0;
            IReadOnlyList<Thing> built = map.listerThings.ThingsOfDef(channel);
            for (int i = 0; i < built.Count; i++) dug.Add(map.cellIndices.CellToIndex(built[i].Position));
            foreach (Thing t in PlannedChannels(map))
            {
                dug.Add(map.cellIndices.CellToIndex(t.Position));
                underway++;
            }
            int citizens = settlement?.Citizens.Count ?? map.mapPawns.ColonistCount;
            int room = ChannelsUnderwayAllowed(citizens) - underway;
            if (room <= 0) return 0;

            ThingDef? blueprintDef = GenConstruct.BlueprintDefFor(channel);
            if (blueprintDef == null) return 0;

            var covered = new bool[map.cellIndices.NumGridCells];
            foreach (int i in dug) MarkReach(map, map.cellIndices.IndexToCell(i), covered);
            IntVec3? band = SettlementReach.BandCell(map);
            IntVec3 anchor = FarmingInitiative.FieldOf(map) is { CellCount: > 0 } field ? field.Cells[0]
                : band ?? new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);

            int placed = 0;
            while (placed < room)
            {
                if (!TryBestCell(map, dug, covered, band, anchor, out IntVec3 cell)) break;
                GenSpawn.Spawn(ThingMaker.MakeThing(blueprintDef), cell, map);
                dug.Add(map.cellIndices.CellToIndex(cell));
                MarkReach(map, cell, covered);
                placed++;
            }
            return placed;
        }

        /// <summary>The channel blueprints and frames standing on <paramref name="map"/>.</summary>
        public static IEnumerable<Thing> PlannedChannels(Map.Map map)
        {
            ThingDef channel = IrrigationDefOf.IrrigationChannel;
            IReadOnlyList<Thing> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint);
            for (int i = 0; i < blueprints.Count; i++)
            {
                if (blueprints[i] is Blueprint bp && ReferenceEquals(bp.EntityToBuild, channel)) yield return bp;
            }
            IReadOnlyList<Thing> frames = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame);
            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i] is Frame f && ReferenceEquals(f.EntityToBuild, channel)) yield return f;
            }
        }

        private static bool TryBestCell(Map.Map map, HashSet<int> dug, bool[] covered, IntVec3? band, IntVec3 anchor, out IntVec3 found)
        {
            IntVec3 best = IntVec3.Invalid;
            int bestGain = 0;
            int bestDist = int.MaxValue;
            Dictionary<int, int> runs = RunsFromWater(map, dug);
            var seen = new HashSet<int>();

            void Consider(IntVec3 c)
            {
                if (!GenGrid.InBounds(c, map)) return;
                int ci = map.cellIndices.CellToIndex(c);
                if (dug.Contains(ci) || !seen.Add(ci)) return;
                if (!CanDigAt(map, c, band)) return;
                int gain = Gain(map, c, covered);
                if (gain <= 0) return;
                int dist = (c - anchor).LengthHorizontalSquared;
                if (gain > bestGain || (gain == bestGain && (dist < bestDist
                    || (dist == bestDist && (c.x < best.x || (c.x == best.x && c.z < best.z))))))
                {
                    best = c;
                    bestGain = gain;
                    bestDist = dist;
                }
            }

            // On from a channel that already reaches the water, short of the run limit.
            var ends = new List<int>(runs.Keys);
            ends.Sort();
            foreach (int i in ends)
            {
                if (runs[i] >= IrrigationTuning.MaxRun) continue;
                IntVec3 c = map.cellIndices.IndexToCell(i);
                for (int k = 0; k < GenAdj.CardinalDirections.Length; k++) Consider(c + GenAdj.CardinalDirections[k]);
            }
            // A new channel beside open water.
            int n = map.cellIndices.NumGridCells;
            for (int i = 0; i < n; i++)
            {
                if (!map.terrainGrid.TerrainAt(i).IsWater) continue;
                IntVec3 w = map.cellIndices.IndexToCell(i);
                for (int k = 0; k < GenAdj.CardinalDirections.Length; k++) Consider(w + GenAdj.CardinalDirections[k]);
            }
            // A new channel beside a well or a pump (works lane).
            foreach (IntVec3 c in Building.WellWater.CellsBesideWells(map)) Consider(c);
            found = best;
            return bestGain > 0;
        }

        /// <summary>Whether a channel may be dug at <paramref name="cell"/>: dry ground that takes one, open to the
        /// sky, off every zone and the compound's streets and plots, and a cell the town can walk to.</summary>
        private static bool CanDigAt(Map.Map map, IntVec3 cell, IntVec3? band)
        {
            if (map.terrainGrid.TerrainAt(cell).IsWater) return false;
            if (map.zoneManager.ZoneAt(cell) != null) return false;
            if (map.roofGrid.Roofed(cell)) return false;
            if (map.settlementCompound != null && map.settlementCompound.Reserves(CellRect.SingleCell(cell))) return false;
            if (!GenConstruct.CanPlaceBlueprintAt(IrrigationDefOf.IrrigationChannel, cell, map, out _)) return false;
            return SettlementReach.CanReach(map, band, cell);
        }

        /// <summary>Dry ground a channel at <paramref name="cell"/> would water that no channel dug or planned waters,
        /// off the compound's streets and plots.</summary>
        private static int Gain(Map.Map map, IntVec3 cell, bool[] covered)
        {
            int gain = 0;
            foreach (IntVec3 c in GenRadial.RadialCellsAround(cell, IrrigationTuning.Reach, true))
            {
                if (c == cell || !GenGrid.InBounds(c, map)) continue;
                if (covered[map.cellIndices.CellToIndex(c)]) continue;
                if (!CanIrrigate(map, c)) continue;
                if (map.zoneManager.ZoneAt(c) != null) continue;
                if (map.settlementCompound != null && map.settlementCompound.Reserves(CellRect.SingleCell(c))) continue;
                gain++;
            }
            return gain;
        }

        // -------------------------------------------------------------------------------------------
        // What the town is told.
        // -------------------------------------------------------------------------------------------

        /// <summary>Counts for a status line: channels finished, of them clear, being dug, and cells of irrigated
        /// ground.</summary>
        public static (int channels, int clear, int underway, int irrigatedCells) Census(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            IReadOnlyList<Thing> built = map.listerThings.ThingsOfDef(IrrigationDefOf.IrrigationChannel);
            int clear = 0;
            for (int i = 0; i < built.Count; i++) if (IsClear(built[i])) clear++;
            int underway = 0;
            foreach (Thing _ in PlannedChannels(map)) underway++;
            int cells = 0;
            int n = map.cellIndices.NumGridCells;
            for (int i = 0; i < n; i++) if (ReferenceEquals(map.terrainGrid.TerrainAt(i), IrrigationDefOf.IrrigatedSand)) cells++;
            return (built.Count, clear, underway, cells);
        }

        private static int ChokedChannels(Map.Map map)
        {
            IReadOnlyList<Thing> built = map.listerThings.ThingsOfDef(IrrigationDefOf.IrrigationChannel);
            int choked = 0;
            for (int i = 0; i < built.Count; i++) if (!IsClear(built[i])) choked++;
            return choked;
        }

        private static string Cells(int n) => n + (n == 1 ? " cell" : " cells");

        private static void LetterWaterArrives(Map.Map map, Settlement settlement, int cells)
        {
            string text = "Water runs in the channels dug at " + settlement.name + ". " + Cells(cells)
                + " of sand beside them " + (cells == 1 ? "is" : "are") + " irrigated ground now, and the fields can be sown there."
                + " Silt settles in a channel every year; a channel nobody clears stops carrying water, and the ground it watered dries back to sand.";
            Find.LetterStack?.ReceiveLetter("Water reaches the fields: " + settlement.name, text, Letters.LetterDefOf.PositiveEvent);
        }

        private static void LetterGroundDries(Map.Map map, Settlement settlement, int cells)
        {
            int choked = ChokedChannels(map);
            string text = Cells(cells) + " of irrigated ground at " + settlement.name + " " + (cells == 1 ? "has" : "have")
                + " dried back to sand: no channel brings water to " + (cells == 1 ? "it" : "them") + " any more.";
            if (choked > 0)
            {
                text += " " + choked + (choked == 1 ? " channel is" : " channels are") + " choked with silt; clearing "
                    + (choked == 1 ? "it" : "them") + " brings the water back.";
            }
            Find.LetterStack?.ReceiveLetter("Irrigated ground dries out: " + settlement.name, text, Letters.LetterDefOf.NegativeEvent);
        }
    }
}
