using System;
using System.Collections.Generic;

using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// Central redevelopment (buildings lane B8, <c>docs/design/dense-homes.md</c> §7 item 1): a crowded town that knows
    /// a denser form pulls down old detached houses near its door and puts up a block of homes on their plots, and their
    /// households move into it.
    /// <para/>
    /// <b>The problem it solves.</b> <see cref="DenseHomes.TryPlanBlock"/> lays a block only on free plots, and a crowded
    /// town has none near its door by definition, so its denser homes went up at the edge, past the walk. Real towns did
    /// the opposite. As building ground near the market grew dear, two or three small old houses were pulled down and a
    /// terrace or tenement built across their lots, and their families lived in it: Georgian and Victorian London
    /// rebuilt its old cottages as terraces, Edinburgh's old town its houses as lands of flats, Rome its domus as
    /// insulae. RimWorld has nothing to port here: its player draws every wall.
    /// <para/>
    /// <b>The site.</b> A run of the street's neighbouring plots (three for every form: 21 cells, the plots and the two
    /// alleys between them) within <see cref="DenseHomes.WalkCells"/> of the town's door, where everything the block
    /// would stand on is either open ground or an old detached house the town may pull down (<see cref="MayComeDown"/>):
    /// finished, not heritage, not already being renewed, and of an older form than the block. A house of the block's
    /// own age is what the town was still building then, and no real town pulled that down. At least
    /// <see cref="MinHouses"/> come down: redevelopment is rebuilding, not building on a free plot. Every household of
    /// those houses gets a unit with a bed for each of its members; a block of four on three houses' lots leaves one
    /// unit over, and that one houses the next household, as <see cref="DwellingPlanner.Plan"/>'s houses do. Of the
    /// sites that fit, the nearest the door wins.
    /// <para/>
    /// <b>Staged, so only one household has to lodge.</b> Every unit of a block laid across three plots stands on one or
    /// two of the old houses, so nothing can go up until something comes down, and at least one household must lodge in
    /// the dormitory meanwhile. But only one need: the rest keep their old house until their unit stands, as renewal
    /// keeps a household in its old house until its new one is whole (<see cref="DwellingPlanner.Renew"/>). One
    /// household lodges and its house comes down; the unit on that ground rises and the next household moves into it;
    /// its old house comes down and the units on that ground rise; and so on along the row. That is how speculative
    /// builders did raise a terrace, a few houses at a time. The plan (<see cref="PlanMoves"/>) picks which household
    /// lodges and which unit each household moves into so that no unit waits on a house whose household waits on that
    /// unit; a vacant house on the site comes down at once, and then nobody need lodge at all.
    /// <para/>
    /// <b>Built on what is there.</b> A household that lodges is moved to its unit at once and its old house pulled down,
    /// as <see cref="DwellingPlanner.RenewInPlace"/> does; a household that stays is linked to its unit as
    /// <see cref="DwellingPlanner.Renew"/> links one, and <see cref="DwellingUtility.AssignHomes"/> moves it when the unit
    /// is whole and only then marks its old house to come down. A unit is planned only once no old house stands on its
    /// ground or across its door (<see cref="WaitsForSite"/>), so it never stands on a house someone lives in. Old houses
    /// come down through <see cref="DwellingPlanner.Demolish"/> as any renewed house does. Nothing new is saved: every
    /// step is read off the houses' own links.
    /// <para/>
    /// <b>When.</b> Inside the daily renewal pass, under its waits: never while anybody lacks a bed, the stores are
    /// short of food or hostiles are on the map (<see cref="RenewalInitiative.WaitReason"/>); only while the stock holds
    /// the whole block's cost with the reserve (<see cref="RenewalInitiative.Affordable(Map.Map, IReadOnlyList{DwellingDef})"/>);
    /// only while the dormitory has a bed for every member of the household that lodges
    /// (<see cref="RenewalInitiative.CanLodge(Settlement, Map.Map, int)"/>); and one at a time (<see cref="UnderWay"/>).
    /// <para/>
    /// Nothing here draws from <see cref="Rand"/>: sites and plans are tried in a fixed order.
    /// </summary>
    public static class DenseRedevelopment
    {
        /// <summary>The fewest old houses a redevelopment pulls down: the "two or three small houses" a real terrace
        /// replaced. Fewer, and it is a block on free ground with a house in the way.</summary>
        public const int MinHouses = 2;

        /// <summary>A redevelopment as planned: the block's units, the old houses it takes, and for each house with a
        /// household the unit it moves into and whether it lodges meanwhile.</summary>
        public sealed class Site
        {
            public HomeBlockDef form = null!;

            /// <summary>The block's units, not yet recorded.</summary>
            public List<Dwelling> units = new List<Dwelling>();

            /// <summary>Every old house the block stands on or across the door of, in the order the town planned them.</summary>
            public List<Dwelling> houses = new List<Dwelling>();

            /// <summary>Per entry of <see cref="houses"/>: the index of the unit its household moves into, or -1 for a
            /// house nobody lives in.</summary>
            public List<int> unitOf = new List<int>();

            /// <summary>Per entry of <see cref="houses"/>: whether its household lodges in the dormitory while its unit
            /// goes up (true), or keeps the house until the unit stands (false).</summary>
            public List<bool> lodges = new List<bool>();

            /// <summary>How many people lodge in the dormitory while the block goes up.</summary>
            public int lodgers;

            /// <summary>The walk from the town's door to the block's nearest street door.</summary>
            public int walk;
        }

        /// <summary>
        /// Whether a redevelopment is under way: a detached house is being replaced by a unit of a block, which only this
        /// does (a block on free ground replaces nothing, a row house renewed is itself a unit). It ends when the last
        /// old house is struck off; the block still going up then holds <see cref="DwellingTuning.MaxUnderway"/> as any
        /// new block does.
        /// </summary>
        public static bool UnderWay(Map.Map map)
        {
            SettlementCompound? compound = map.settlementCompound;
            if (compound == null) return false;
            List<Dwelling> all = compound.dwellings;
            for (int i = 0; i < all.Count; i++)
            {
                Dwelling d = all[i];
                if (d.blockId != 0 || d.replacedById == 0) continue;
                if (compound.DwellingById(d.replacedById)?.blockId is int block && block != 0) return true;
            }
            return false;
        }

        /// <summary>
        /// Whether unit <paramref name="unit"/> of a block still waits for an old house on its site to come down: a
        /// detached house stands on its ground or has a door front inside it. A block on free ground never waits, and a
        /// unit that has once stood whole never does, so repair is never held up.
        /// </summary>
        public static bool WaitsForSite(Map.Map map, Dwelling unit)
        {
            if (unit.blockId == 0 || unit.completedTick != Building.UnknownBuiltTick) return false;
            IReadOnlyList<Dwelling> all = DwellingUtility.DwellingsOn(map);
            for (int i = 0; i < all.Count; i++)
            {
                Dwelling d = all[i];
                if (d.blockId != 0 || ReferenceEquals(d, unit)) continue;
                if (Blocks(d, unit.footprint)) return true;
            }
            return false;
        }

        /// <summary>Whether house <paramref name="d"/> stands in the way of building on <paramref name="rect"/>: it
        /// stands on it, or the ground outside one of its doors lies in it.</summary>
        private static bool Blocks(Dwelling d, CellRect rect)
        {
            if (!d.footprint.ClipInsideRect(rect).IsEmpty) return true;
            if (d.footprint.ExpandedBy(1).ClipInsideRect(rect).IsEmpty) return false;
            foreach (IntVec3 front in DwellingDoorway.DoorFronts(d))
            {
                if (rect.Contains(front)) return true;
            }
            return false;
        }

        /// <summary>
        /// One pass: starts a redevelopment when every condition in the class summary holds, and returns the first old
        /// house it set out to replace, or null. Called from <see cref="RenewalInitiative.TryRenewOne"/>.
        /// </summary>
        public static Dwelling? TryStart(Settlement settlement, Map.Map map)
        {
            SettlementCompound? compound = map.settlementCompound;
            if (compound == null) return null;
            if (RenewalInitiative.WaitReason(settlement, map) != null) return null;
            int living = LivingCitizens(settlement);
            HomeBlockDef? form = DenseHomes.FormToBuild(living);
            if (form == null) return null;
            DwellingDef? detached = DwellingMaterials.PlanToRaise(map);
            if (detached != null && !DenseHomes.Crowded(map, compound, detached)) return null;
            compound.EnsureDwellingIds();
            if (UnderWay(map)) return null;
            int renewing = 0;
            for (int i = 0; i < compound.dwellings.Count; i++)
            {
                if (compound.dwellings[i].replacedById != 0) renewing++;
            }
            if (renewing >= RenewalTuning.MaxUnderway(living)) return null;
            if (DwellingUtility.CountUnderway(map) >= DwellingTuning.MaxUnderway) return null;
            if (!RenewalInitiative.Affordable(map, form.units)) return null;

            Site? site = FindSite(settlement, map, compound, form);
            if (site == null) return null;
            // The old quarter (era-progression §7.6): before a form's last houses go, its oldest is kept. If that is
            // one of this site's, the site is given up for the pass; the next looks again without it.
            for (int i = 0; i < site.houses.Count; i++)
            {
                Dwelling? exemplar = RenewalInitiative.ExemplarToKeep(map, site.houses[i]);
                if (exemplar == null) continue;
                RenewalInitiative.MarkHeritage(map, exemplar);
                if (site.houses.Contains(exemplar)) return null;
            }
            Start(settlement, map, compound, site);
            return site.houses[0];
        }

        /// <summary>
        /// The redevelopment site nearest the town's door for <paramref name="form"/>, with its plan of moves, or null.
        /// See the class summary for what a site must be. The plots are read as <see cref="DenseHomes.TryFindSite"/>
        /// reads them: the first street's and every opened back street's, grouped by row.
        /// </summary>
        public static Site? FindSite(Settlement settlement, Map.Map map, SettlementCompound compound, HomeBlockDef form)
        {
            Area home = map.areaManager.Home;
            Area? within = home.TrueCount > 0 ? home : null;
            IntVec3? band = SettlementReach.BandCell(map);
            IntVec2 plotSize = DwellingUtility.PlotSize;
            IntVec2 size = form.Size;
            if (size.z > plotSize.z || form.units.Count == 0) return null;
            int step = plotSize.x + 1;
            int plotsNeeded = (size.x + 1 + step - 1) / step;
            SortedDictionary<int, int> households = DwellingUtility.Households(settlement);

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

            Site? best = null;
            for (int r = 0; r < rows.Count; r++)
            {
                var byX = new List<CellRect>(rows[r].Plots);
                byX.Sort((a, b) => a.minX.CompareTo(b.minX));
                for (int i = 0; i + plotsNeeded <= byX.Count; i++)
                {
                    if (byX[i + plotsNeeded - 1].minX != byX[i].minX + (plotsNeeded - 1) * step) continue;
                    var run = new CellRect(byX[i].minX, byX[i].minZ, plotsNeeded * step - 1, plotSize.z);
                    Site? site = TrySiteOn(map, compound, form, run, rows[r].Rot, within, band, rows[r].Street > 0, households);
                    if (site == null || site.walk > DenseHomes.WalkCells) continue;
                    if (best != null && (site.walk > best.walk || (site.walk == best.walk && site.lodgers >= best.lodgers))) continue;
                    // Nobody is put out to sleep on the ground for it: the dormitory holds whoever lodges.
                    if (!RenewalInitiative.CanLodge(settlement, map, site.lodgers)) continue;
                    // Nearest first; then the fewer people put out to lodge; then the order the plots are offered in.
                    best = site;
                }
            }
            return best;
        }

        /// <summary>The site of <paramref name="form"/> laid at the west end of <paramref name="run"/> at its street
        /// edge, as <see cref="DenseHomes.TryFindSite"/> lays a block, or null where it does not fit.</summary>
        private static Site? TrySiteOn(Map.Map map, SettlementCompound compound, HomeBlockDef form, CellRect run, Rot4 rot,
            Area? within, IntVec3? band, bool backStreet, SortedDictionary<int, int> households)
        {
            IntVec2 size = form.Size;
            CellRect rect = rot == Rot4.South
                ? new CellRect(run.minX, run.maxZ - size.z + 1, size.x, size.z)
                : new CellRect(run.minX, run.minZ, size.x, size.z);
            if (backStreet && DwellingPlanner.OnAZone(map, run)) return null;

            // What the block would take: every house standing on it or across its door must be one the town may pull down.
            var houses = new List<Dwelling>();
            List<Dwelling> all = compound.dwellings;
            for (int i = 0; i < all.Count; i++)
            {
                Dwelling d = all[i];
                if (!Blocks(d, rect)) continue;
                if (!MayComeDown(map, d, form) || run.ClipInsideRect(d.footprint) != d.footprint) return null;
                houses.Add(d);
            }
            if (houses.Count < MinHouses) return null;
            IReadOnlyList<PublicBuilding> publics = CivicWorksInitiative.On(map);
            for (int i = 0; i < publics.Count; i++)
            {
                if (!rect.ClipInsideRect(publics[i].Grounds).IsEmpty) return null;
            }
            // A neighbour's doorstep stays clear.
            for (int i = 0; i < all.Count; i++)
            {
                if (houses.Contains(all[i])) continue;
                foreach (IntVec3 front in DwellingDoorway.DoorFronts(all[i]))
                {
                    if (rect.Contains(front)) return null;
                }
            }
            // The rest of the ground is open, walkable home ground the band can reach, as a house's plot must be.
            foreach (IntVec3 c in rect.Cells)
            {
                if (!GenGrid.InBounds(c, map)) return null;
                if (OnAny(houses, c)) continue; // cleared before anything is planned on it
                if (!map.pathGrid.Walkable(c) || (within != null && !within[c]) || map.edificeGrid[c] != null) return null;
                if (!SettlementReach.CanReach(map, band, c)) return null;
            }

            List<Dwelling> units = DenseHomes.UnitsOn(form, rect, rot);
            for (int u = 0; u < units.Count; u++)
            {
                if (!OpensOntoOpenGround(map, units[u], houses)) return null;
            }

            var site = new Site { form = form, units = units, houses = houses, walk = DenseHomes.Walk(compound, units) };
            return PlanMoves(site, households) ? site : null;
        }

        /// <summary>
        /// Whether <paramref name="d"/> is an old house a redevelopment for <paramref name="form"/> may pull down: a
        /// detached house, finished, not heritage, not being renewed or replacing another, and of an older form than the
        /// block (a lower rung). Lived in or standing empty.
        /// </summary>
        public static bool MayComeDown(Map.Map map, Dwelling d, HomeBlockDef form)
        {
            if (d.blockId != 0 || d.isHeritage || d.beingDemolished || d.replacedById != 0 || d.replacesId != 0) return false;
            if (d.def.rung >= form.rung) return false;
            return d.IsComplete(map);
        }

        private static bool OnAny(List<Dwelling> houses, IntVec3 c)
        {
            for (int i = 0; i < houses.Count; i++)
            {
                if (houses[i].footprint.Contains(c)) return true;
            }
            return false;
        }

        /// <summary><see cref="DwellingDoorway.OpensOntoOpenGround"/> with every house of the site counted as clear.</summary>
        private static bool OpensOntoOpenGround(Map.Map map, Dwelling unit, List<Dwelling> clearing)
        {
            IReadOnlyList<Dwelling> others = DwellingUtility.DwellingsOn(map);
            bool anyFront = false;
            foreach (IntVec3 front in DwellingDoorway.DoorFronts(unit))
            {
                anyFront = true;
                if (!GenGrid.InBounds(front, map)) continue;
                bool clears = OnAny(clearing, front);
                if (!clears && (!map.pathGrid.Walkable(front) || map.edificeGrid[front] != null)) continue;
                bool under = false;
                for (int i = 0; i < others.Count && !under; i++)
                {
                    under = !clearing.Contains(others[i]) && others[i].footprint.Contains(front);
                }
                if (!under) return true;
            }
            return !anyFront;
        }

        /// <summary>
        /// Fills in <paramref name="site"/>'s plan: the unit each household moves into and which households lodge, or
        /// false when no plan houses every household. Every household needs a unit with a bed for each of its members.
        /// A household that stays in its old house meanwhile needs a unit not standing on its own house, and no chain of
        /// staying households may each wait on the next one's house (each unit waits for every old house in its way,
        /// <see cref="WaitsForSite"/>, and a staying household's house comes down only once its unit stands). Of the
        /// plans that work, the fewest lodgers win, then the fewest households lodging, then the first found: households
        /// in the order they were housed, units west to east as drawn.
        /// </summary>
        public static bool PlanMoves(Site site, SortedDictionary<int, int> households)
        {
            var occupied = new List<int>(); // indexes into site.houses with a household to rehouse
            site.unitOf.Clear();
            site.lodges.Clear();
            for (int h = 0; h < site.houses.Count; h++)
            {
                site.unitOf.Add(-1);
                site.lodges.Add(false);
                if (households.ContainsKey(site.houses[h].householdId)) occupied.Add(h);
            }
            int n = occupied.Count, unitCount = site.units.Count;
            if (n > unitCount) return false;

            var blocks = new bool[site.houses.Count, unitCount];
            for (int h = 0; h < site.houses.Count; h++)
            {
                for (int u = 0; u < unitCount; u++) blocks[h, u] = Blocks(site.houses[h], site.units[u].footprint);
            }

            int[]? bestUnits = null;
            int bestMask = 0, bestPeople = int.MaxValue, bestCount = int.MaxValue;
            var chosen = new int[n];
            var used = new bool[unitCount];
            void Assign(int k)
            {
                if (k < n)
                {
                    int members = households[site.houses[occupied[k]].householdId];
                    for (int u = 0; u < unitCount; u++)
                    {
                        if (used[u] || site.units[u].def.BedCount < members) continue;
                        used[u] = true;
                        chosen[k] = u;
                        Assign(k + 1);
                        used[u] = false;
                    }
                    return;
                }
                // Every way of choosing who lodges, fewest first.
                for (int mask = 0; mask < 1 << n; mask++)
                {
                    int count = 0, people = 0;
                    for (int j = 0; j < n; j++)
                    {
                        if ((mask & (1 << j)) == 0) continue;
                        count++;
                        people += households[site.houses[occupied[j]].householdId];
                    }
                    if (people > bestPeople || (people == bestPeople && count >= bestCount)) continue;
                    if (!Acyclic(mask)) continue;
                    bestUnits = (int[])chosen.Clone();
                    bestMask = mask;
                    bestPeople = people;
                    bestCount = count;
                }
            }
            // A staying household's unit must not stand on its own house, and the staying households must not wait on
            // each other in a ring: a staying house comes down only after its household's unit stands.
            bool Acyclic(int mask)
            {
                var state = new int[n]; // 0 unvisited, 1 on the path, 2 done
                bool Visit(int j)
                {
                    if (state[j] == 1) return false;
                    if (state[j] == 2) return true;
                    state[j] = 1;
                    for (int o = 0; o < n; o++)
                    {
                        if ((mask & (1 << o)) != 0) continue; // a lodger's house comes down at once
                        if (blocks[occupied[o], chosen[j]] && !Visit(o)) return false;
                    }
                    state[j] = 2;
                    return true;
                }
                for (int j = 0; j < n; j++)
                {
                    if ((mask & (1 << j)) == 0 && !Visit(j)) return false;
                }
                return true;
            }
            Assign(0);
            if (bestUnits == null) return false;

            site.lodgers = bestPeople;
            for (int j = 0; j < n; j++)
            {
                site.unitOf[occupied[j]] = bestUnits[j];
                site.lodges[occupied[j]] = (bestMask & (1 << j)) != 0;
            }
            return true;
        }

        /// <summary>Records the block and sets every household on its way: see the class summary.</summary>
        private static void Start(Settlement settlement, Map.Map map, SettlementCompound compound, Site site)
        {
            SortedDictionary<int, int> households = DwellingUtility.Households(settlement);
            var spokenFor = new bool[site.units.Count];
            for (int i = 0; i < site.units.Count; i++) compound.dwellings.Add(site.units[i]);
            DenseHomes.NameBlock(compound, site.units);
            for (int h = 0; h < site.houses.Count; h++)
            {
                Dwelling old = site.houses[h];
                int u = site.unitOf[h];
                if (u < 0)
                {
                    // Nobody lives here: it comes down at once.
                    old.householdId = Pawn_RelationsTracker.None;
                    old.beingDemolished = true;
                    continue;
                }
                Dwelling unit = site.units[u];
                spokenFor[u] = true;
                unit.bedsRequired = households[old.householdId] + DwellingTuning.SpareBeds;
                unit.replacesId = old.id;
                old.replacedById = unit.id;
                if (!site.lodges[h]) continue; // stays until its unit stands (DwellingUtility.AssignHomes moves it)
                unit.householdId = old.householdId;
                old.householdId = Pawn_RelationsTracker.None;
                old.beingDemolished = true;
            }
            // The units left over are for the next households to form, as a house the planner raises is.
            List<int> waiting = HouseholdsWaiting(map, households, site);
            int next = 0;
            for (int u = 0; u < site.units.Count; u++)
            {
                if (spokenFor[u]) continue;
                if (next < waiting.Count) site.units[u].bedsRequired = households[waiting[next]] + DwellingTuning.SpareBeds;
                next++;
            }
            for (int u = 0; u < site.units.Count; u++) DwellingPlanner.PlaceMissingParts(map, site.units[u], households);

            string label = site.form.label ?? site.form.defName;
            string count = site.houses.Count == 2 ? "two" : site.houses.Count == 3 ? "three" : site.houses.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string article = label.Length > 0 && "aeiou".IndexOf(char.ToLowerInvariant(label[0])) >= 0 ? "an " : "a ";
            Find.Storyteller?.RecordChronicle("The town pulls down " + count + " old houses near its centre to build " + article + label + " in their place.");
        }

        /// <summary>The households with no house of their own, by id, past those a vacant house already standing or going
        /// up is for (as <see cref="DwellingPlanner.Plan"/> counts them), leaving out the site's own.</summary>
        private static List<int> HouseholdsWaiting(Map.Map map, SortedDictionary<int, int> households, Site site)
        {
            var housed = new HashSet<int>();
            int unassigned = 0;
            IReadOnlyList<Dwelling> dwellings = DwellingUtility.DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                Dwelling d = dwellings[i];
                if (site.units.Contains(d)) continue;
                if (d.householdId != Pawn_RelationsTracker.None) housed.Add(d.householdId);
                else if (!d.beingDemolished && d.replacesId == 0 && d.replacedById == 0) unassigned++;
            }
            for (int i = 0; i < site.units.Count; i++)
            {
                if (site.units[i].householdId != Pawn_RelationsTracker.None) housed.Add(site.units[i].householdId);
            }
            var waiting = new List<int>();
            foreach (int household in households.Keys)
            {
                if (!housed.Contains(household)) waiting.Add(household);
            }
            return waiting.GetRange(Math.Min(unassigned, waiting.Count), waiting.Count - Math.Min(unassigned, waiting.Count));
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
    }
}
