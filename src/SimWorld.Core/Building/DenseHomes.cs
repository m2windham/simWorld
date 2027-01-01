using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// Denser homes (buildings lane B8, <c>docs/design/dense-homes.md</c>): when a town has built over the ground near
    /// its door, it stops spreading one detached house at a time and builds several homes together, wall to wall
    /// (<see cref="HomeBlockDef"/>).
    /// <para/>
    /// <b>Real-life analogue.</b> Towns did not get denser because the calendar turned; they got denser where building
    /// ground within a walk of the centre ran out. A market town with open land kept its detached houses into every
    /// age, and the same age packed a crowded city with terraces and tenements. So the age opens a denser form
    /// (research) and crowding decides whether the town uses it (<see cref="Crowded"/>).
    /// <para/>
    /// <b>The mechanism.</b> A block is a group of ordinary <see cref="Dwelling"/>s, one per household, each with its
    /// own room, door and beds, laid so that neighbours share the column of wall between them
    /// (<see cref="Dwelling.blockId"/>). Everything that reads a house (home assignment, furnishing, heating, the
    /// room model, repair) reads a unit as the house it is. The one place sharing changes an answer is pulling a house
    /// down: a wall shared with a neighbour that still stands is the neighbour's too, and stays
    /// (<see cref="SharedWithStanding"/>). Repair needs nothing: a lost shared wall is a missing part of both houses,
    /// and the first to plan it back leaves a blueprint the second sees.
    /// <para/>
    /// The sim stays one level (no upstairs to path through); how many floors the host draws is
    /// <see cref="DwellingDef.storeys"/>. Nothing here draws from <see cref="Sim.Rand"/>.
    /// </summary>
    public static class DenseHomes
    {
        /// <summary>
        /// How far from the town's door (<see cref="SettlementCompound.DoorCell"/>) a free plot still counts as near,
        /// in cells walked along the street grid (the sum of the distances along and across it) to the plot's door.
        /// <para/>
        /// Not sourced; game scale, like the public buildings' 20/40/80 town sizes. The street's plots are eight cells
        /// apart (a plot and its alley), so 24 takes in the first two plots each way on both sides of the first
        /// street and the middle plots of the nearest back streets: twelve or so houses, the households of a town of
        /// about forty, the market-town step. A real walking town's edge was a short walk from its market; past it,
        /// towns built up and together rather than out. Pinned by behaviour in <c>DenseHomesTests</c>.
        /// </summary>
        public const int WalkCells = 24;

        private static List<HomeBlockDef>? forms;

        /// <summary>Every dense form, highest rung first, then the one for the larger town, then by name.</summary>
        public static IReadOnlyList<HomeBlockDef> Forms
        {
            get
            {
                if (forms == null || forms.Count != DefDatabase<HomeBlockDef>.DefCount)
                {
                    forms = new List<HomeBlockDef>(DefDatabase<HomeBlockDef>.AllDefsListForReading);
                    forms.Sort((a, b) => a.rung != b.rung ? b.rung.CompareTo(a.rung)
                        : a.minPopulation != b.minPopulation ? b.minPopulation.CompareTo(a.minPopulation)
                        : string.CompareOrdinal(a.defName, b.defName));
                }
                return forms;
            }
        }

        /// <summary>Whether <paramref name="def"/> has a door in its front row: the household's own door onto the street.</summary>
        public static bool HasStreetDoor(DwellingDef def)
        {
            IntVec2 size = def.Size;
            for (int x = 0; x < size.x; x++)
            {
                if (def.PartAt(x, 0) == DwellingPartKind.Door) return true;
            }
            return false;
        }

        /// <summary>The form a town of <paramref name="living"/> people builds when crowded: the highest rung it knows
        /// and is large enough for, or null.</summary>
        public static HomeBlockDef? FormToBuild(int living)
        {
            IReadOnlyList<HomeBlockDef> all = Forms;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].IsResearchFinished && living >= all[i].minPopulation) return all[i];
            }
            return null;
        }

        /// <summary>The walk from the town's door to <paramref name="d"/>'s nearest street door, or
        /// <see cref="int.MaxValue"/> for a house with none (a flat, reached through its block's door).</summary>
        public static int Walk(SettlementCompound compound, Dwelling d)
        {
            IntVec3 door = compound.DoorCell;
            int best = int.MaxValue;
            foreach (IntVec3 front in DwellingDoorway.DoorFronts(d))
            {
                best = Math.Min(best, Math.Abs(front.x - door.x) + Math.Abs(front.z - door.z));
            }
            return best;
        }

        /// <summary>The walk to the nearest street door of any of <paramref name="units"/>.</summary>
        public static int Walk(SettlementCompound compound, IReadOnlyList<Dwelling> units)
        {
            int best = int.MaxValue;
            for (int i = 0; i < units.Count; i++) best = Math.Min(best, Walk(compound, units[i]));
            return best;
        }

        /// <summary>
        /// Whether no plot within <see cref="WalkCells"/> of the town's door could take a house of
        /// <paramref name="def"/>: every one is built on, blocked, or off the map. The plots asked are the first
        /// street's and every back street's the town has opened, held to the home area as the planner holds them
        /// (<see cref="DwellingPlanner.TryFindPlot"/>), and the next back street on each side, which the town could
        /// still open (<see cref="DwellingPlanner.TryOpenStreet"/>): open ground near the door it has not claimed
        /// yet is still open ground, and a town with some builds out, not up.
        /// </summary>
        public static bool Crowded(Map.Map map, SettlementCompound compound, DwellingDef def)
        {
            foreach (Dwelling candidate in DetachedCandidates(map, compound, def))
            {
                if (Walk(compound, candidate) <= WalkCells) return false;
            }
            return true;
        }

        private static IEnumerable<Dwelling> DetachedCandidates(Map.Map map, SettlementCompound compound, DwellingDef def)
        {
            Area home = map.areaManager.Home;
            Area? within = home.TrueCount > 0 ? home : null;
            IntVec3? band = SettlementReach.BandCell(map);
            IntVec3 door = compound.DoorCell;
            foreach ((CellRect plot, Rot4 rot) in compound.DwellingPlots(int.MaxValue, map.Size))
            {
                if (Near(plot, door) && TryHouse(map, plot, rot, def, within, band, false) is Dwelling d) yield return d;
            }
            int streets = compound.openedStreets + 2;
            for (int street = 1; street <= streets; street++)
            {
                Area? bound = street <= compound.openedStreets ? within : null;
                foreach ((CellRect plot, Rot4 rot) in compound.BackStreetPlots(street, map.Size))
                {
                    if (Near(plot, door) && TryHouse(map, plot, rot, def, bound, band, true) is Dwelling d) yield return d;
                }
            }
        }

        /// <summary>Whether any of <paramref name="plot"/> could be within the walk: a cheap bound before the plot is
        /// tried, since a door lies on or beside its plot.</summary>
        private static bool Near(CellRect plot, IntVec3 door)
        {
            int dx = door.x < plot.minX ? plot.minX - door.x : door.x > plot.maxX ? door.x - plot.maxX : 0;
            int dz = door.z < plot.minZ ? plot.minZ - door.z : door.z > plot.maxZ ? door.z - plot.maxZ : 0;
            return dx + dz <= WalkCells + 1;
        }

        /// <summary>A house of <paramref name="def"/> on <paramref name="plot"/>, as the planner would take it, or null.</summary>
        private static Dwelling? TryHouse(Map.Map map, CellRect plot, Rot4 rot, DwellingDef def, Area? within, IntVec3? band, bool backStreet)
        {
            CellRect footprint = DwellingPlanner.FootprintOn(plot, rot, def.Size);
            if (DwellingPlanner.Overlaps(map, footprint) || DwellingDoorway.CoversADoorway(map, footprint)) return null;
            if (!DwellingPlanner.Open(map, footprint, within, band)) return null;
            if (backStreet && DwellingPlanner.OnAZone(map, plot)) return null;
            var d = new Dwelling(def, footprint, rot);
            return DwellingPlanner.CanPlaceAll(map, d) && DwellingDoorway.OpensOntoOpenGround(map, d) ? d : null;
        }

        /// <summary>
        /// The block a crowded town builds next, its units not yet recorded, or null: the town is not crowded
        /// (<see cref="Crowded"/>, asked of <see cref="DwellingMaterials.PlanToRaise"/>'s plan), knows no dense form
        /// it is large enough for (<see cref="FormToBuild"/>), or has no run of free plots to lay one on
        /// (<see cref="TryFindSite"/>). Then the planner builds a detached house as it always has.
        /// </summary>
        public static List<Dwelling>? TryPlanBlock(Settlement settlement, Map.Map map, SettlementCompound compound)
        {
            HomeBlockDef? form = FormToBuild(LivingCitizens(settlement));
            if (form == null) return null;
            DwellingDef? detached = DwellingMaterials.PlanToRaise(map);
            if (detached != null && !Crowded(map, compound, detached)) return null;
            return TryFindSite(map, compound, form);
        }

        private static int LivingCitizens(Settlement settlement)
        {
            int n = 0;
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                if (!citizens[i].Dead) n++;
            }
            return n;
        }

        /// <summary>
        /// The units of <paramref name="form"/> laid on the run of free plots nearest the town's door, or null. A
        /// block is wider than a plot, so it takes several neighbouring plots of one row and the alleys between them,
        /// as real terraces were built across what had been separate lots. The run must be open, walkable home ground
        /// the band can reach, as a house's plot is (<see cref="DwellingPlanner.TryFindPlot"/>), on the first street
        /// or a back street the town has opened, and a back-street run must stay off every zone. Nearest means the
        /// shortest walk to the block's street door; the order plots are offered in breaks a tie.
        /// </summary>
        public static List<Dwelling>? TryFindSite(Map.Map map, SettlementCompound compound, HomeBlockDef form)
        {
            Area home = map.areaManager.Home;
            Area? within = home.TrueCount > 0 ? home : null;
            IntVec3? band = SettlementReach.BandCell(map);
            IntVec2 plotSize = DwellingUtility.PlotSize;
            IntVec2 size = form.Size;
            if (size.z > plotSize.z) return null;
            int step = plotSize.x + 1;
            int plotsNeeded = (size.x + 1 + step - 1) / step;

            // Every plot, keyed by its row (the street it is on, its side), in the order the town fills them.
            var rows = new List<(int Street, int MinZ, Rot4 Rot, List<CellRect> Plots)>();
            void Add(int street, CellRect plot, Rot4 rot)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i].Street == street && rows[i].MinZ == plot.minZ && rows[i].Rot == rot)
                    {
                        rows[i].Plots.Add(plot);
                        return;
                    }
                }
                rows.Add((street, plot.minZ, rot, new List<CellRect> { plot }));
            }
            foreach ((CellRect plot, Rot4 rot) in compound.DwellingPlots(int.MaxValue, map.Size)) Add(0, plot, rot);
            for (int street = 1; street <= compound.openedStreets; street++)
            {
                foreach ((CellRect plot, Rot4 rot) in compound.BackStreetPlots(street, map.Size)) Add(street, plot, rot);
            }

            List<Dwelling>? best = null;
            int bestWalk = int.MaxValue;
            for (int r = 0; r < rows.Count; r++)
            {
                List<CellRect> plots = rows[r].Plots;
                var byX = new List<CellRect>(plots);
                byX.Sort((a, b) => a.minX.CompareTo(b.minX));
                for (int i = 0; i + plotsNeeded <= byX.Count; i++)
                {
                    if (byX[i + plotsNeeded - 1].minX != byX[i].minX + (plotsNeeded - 1) * step) continue;
                    CellRect run = new CellRect(byX[i].minX, byX[i].minZ, plotsNeeded * step - 1, plotSize.z);
                    List<Dwelling>? units = TryBlockOn(map, form, run, rows[r].Rot, within, band, rows[r].Street > 0);
                    if (units == null) continue;
                    int walk = Walk(compound, units);
                    if (walk < bestWalk)
                    {
                        best = units;
                        bestWalk = walk;
                    }
                }
            }
            return best;
        }

        /// <summary>The units of <paramref name="form"/> laid at the west end of <paramref name="run"/>, at its street
        /// edge, or null where any cell is not open, the block would overlap a house or a public building or stand on
        /// a neighbour's doorstep, a part cannot be planned, or its street door would open onto a wall.</summary>
        private static List<Dwelling>? TryBlockOn(Map.Map map, HomeBlockDef form, CellRect run, Rot4 rot, Area? within, IntVec3? band, bool backStreet)
        {
            IntVec2 size = form.Size;
            CellRect rect = rot == Rot4.South
                ? new CellRect(run.minX, run.maxZ - size.z + 1, size.x, size.z)
                : new CellRect(run.minX, run.minZ, size.x, size.z);
            if (DwellingPlanner.Overlaps(map, rect) || DwellingDoorway.CoversADoorway(map, rect)) return null;
            if (!DwellingPlanner.Open(map, rect, within, band)) return null;
            if (backStreet && DwellingPlanner.OnAZone(map, run)) return null;
            List<Dwelling> units = UnitsOn(form, rect, rot);
            for (int i = 0; i < units.Count; i++)
            {
                if (!DwellingPlanner.CanPlaceAll(map, units[i]) || !DwellingDoorway.OpensOntoOpenGround(map, units[i])) return null;
            }
            return units;
        }

        /// <summary>
        /// The units of <paramref name="form"/> on <paramref name="rect"/> turned <paramref name="rot"/>, neighbours
        /// sharing a column. Turned South a unit's own plan is mirrored (<see cref="Dwelling.CellAt"/>), so the units
        /// are laid east to west instead, which keeps each shared column where both plans drew it.
        /// </summary>
        public static List<Dwelling> UnitsOn(HomeBlockDef form, CellRect rect, Rot4 rot)
        {
            var units = new List<Dwelling>(form.units.Count);
            for (int i = 0; i < form.units.Count; i++)
            {
                DwellingDef unit = form.units[i];
                IntVec2 size = unit.Size;
                int offset = form.UnitOffset(i);
                int minX = rot == Rot4.South ? rect.maxX - offset - size.x + 1 : rect.minX + offset;
                units.Add(new Dwelling(unit, new CellRect(minX, rect.minZ, size.x, size.z), rot));
            }
            return units;
        }

        /// <summary>Gives the block's units their ids and names the block by its first unit's.</summary>
        internal static void NameBlock(SettlementCompound compound, IReadOnlyList<Dwelling> units)
        {
            compound.EnsureDwellingIds();
            if (units.Count == 0) return;
            int id = units[0].id;
            for (int i = 0; i < units.Count; i++) units[i].blockId = id;
        }

        /// <summary>
        /// Whether <paramref name="cell"/> of <paramref name="d"/>, which is coming down, is also ground of another
        /// house that still stands (not itself coming down, and not the house built to replace <paramref name="d"/>
        /// on its own plot): a side wall two units of a block share. Only block units ever share a cell, so for any
        /// other house this is false.
        /// </summary>
        public static bool SharedWithStanding(Map.Map map, SettlementCompound compound, Dwelling d, IntVec3 cell)
        {
            if (d.blockId == 0) return false;
            List<Dwelling> all = compound.dwellings;
            for (int i = 0; i < all.Count; i++)
            {
                Dwelling other = all[i];
                if (ReferenceEquals(other, d) || other.beingDemolished) continue;
                if (other.id != 0 && other.id == d.replacedById) continue;
                if (other.footprint.Contains(cell)) return true;
            }
            return false;
        }

        /// <summary>
        /// The unit a row house (<paramref name="d"/>, a unit with its own street door) is rebuilt as when it is
        /// renewed, or null: the plan of the highest-rung row form the town knows whose unit is the same size and
        /// newer. A row house is rebuilt on its own plot between its neighbours' walls, as a house in a real terrace
        /// or on a medieval burgage plot was, so only a plan of the same footprint fits. A flat behind a shared
        /// entrance is never renewed alone: null.
        /// </summary>
        public static DwellingDef? RowRenewalFor(Dwelling d)
        {
            if (d.blockId == 0 || !HasStreetDoor(d.def)) return null;
            IReadOnlyList<HomeBlockDef> all = Forms;
            for (int i = 0; i < all.Count; i++)
            {
                HomeBlockDef form = all[i];
                if (!form.IsResearchFinished || form.SharedEntrance || form.units.Count == 0) continue;
                DwellingDef unit = form.units[0];
                if (unit.rung <= d.def.rung || unit.Size != d.def.Size) continue;
                bool uniform = true;
                for (int u = 1; u < form.units.Count; u++) uniform &= ReferenceEquals(form.units[u], unit);
                if (uniform) return unit;
            }
            return null;
        }

        /// <summary>
        /// Rebuilds row house <paramref name="old"/> on its own ground as <paramref name="unit"/>: the household
        /// lodges in the dormitory meanwhile, the old house is pulled down except the walls it shares with its
        /// neighbours (<see cref="SharedWithStanding"/>), and the new one rises between them, the household's from
        /// the start, as <see cref="DwellingPlanner.RenewInPlace"/> does for a detached house. Returns the new house,
        /// or null when <paramref name="old"/> is not a row house that may be renewed.
        /// </summary>
        public static Dwelling? RenewRowInPlace(Map.Map map, Dwelling old, DwellingDef unit, int bedsRequired = Dwelling.AllBeds)
        {
            SettlementCompound? compound = map.settlementCompound;
            if (compound == null || old.blockId == 0 || old.replacedById != 0 || old.beingDemolished || old.isHeritage) return null;
            if (unit.Size != old.def.Size || !HasStreetDoor(unit)) return null;
            var replacement = new Dwelling(unit, old.footprint, old.rot) { bedsRequired = bedsRequired, blockId = old.blockId };
            compound.dwellings.Add(replacement);
            compound.EnsureDwellingIds();
            replacement.replacesId = old.id;
            old.replacedById = replacement.id;
            replacement.householdId = old.householdId;
            old.householdId = Pawn_RelationsTracker.None;
            old.beingDemolished = true;
            return replacement;
        }
    }
}
