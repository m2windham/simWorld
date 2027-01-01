using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>Tuning for public buildings. RimWorld has none to port, so these are the port's own figures, pinned by
    /// tests as behaviour rather than literals.</summary>
    public static class CivicTuning
    {
        /// <summary>One public building going up at a time per this many living townspeople, and at least one: a
        /// village raises its smithy, a city its smithy and its hospital together.</summary>
        public const int CitizensPerUnderway = 30;

        public static int MaxUnderway(int livingCitizens) => Math.Max(1, livingCitizens / CitizensPerUnderway);

        /// <summary>Open ground kept round a public building's site, in cells, so its door opens onto a street.</summary>
        public const int SiteMargin = 1;
    }

    /// <summary>
    /// The town raises, fits out and renews its public buildings (buildings lane B1 and B2, <c>simworld/backlog.md</c>
    /// items 138 and 139): once a day, inside the renewal pass and under its waits (nobody without a bed, food in
    /// store, no raiders on the map), it
    /// <list type="number">
    /// <item>notes the buildings whose every wall and door now stands;</item>
    /// <item>plans again any wall or door that is missing;</item>
    /// <item>fits each finished building with its benches, and moves the town's own bench of that kind inside,
    /// new before old, its bills carried across, so nothing stops working for a day;</item>
    /// <item>pulls down a building whose benches have all moved to the one that replaced it;</item>
    /// <item>renews a building whose form is behind what the town may raise now;</item>
    /// <item>and raises a new one of a family it has none of, once the town wants it (<see cref="PlanWantWorker"/>),
    /// knows how (research), is big enough (<see cref="BuildingPlanDef.minPopulation"/>) and holds the stone for it.</item>
    /// </list>
    /// <para/>
    /// <b>Real-world blueprint.</b> A smith in a hamlet worked at a forge under a lean-to; the village built him a
    /// roofed shop; the guild town a workshop with a master and journeymen; the steam town a works. Each stood where
    /// the one before had been outgrown, and the old shop came down once the fires were lit in the new one.
    /// <para/>
    /// Nothing here draws from <see cref="Rand"/>: buildings are taken in the order planned, families in
    /// <see cref="BuildingPlanDef.priority"/> order, sites by <see cref="TownSiting"/>'s pure search.
    /// </summary>
    public static class CivicWorksInitiative
    {
        private static List<BuildingPlanDef>? plans;

        /// <summary>Every form, by family then rung.</summary>
        public static IReadOnlyList<BuildingPlanDef> Plans
        {
            get
            {
                if (plans == null || plans.Count != DefDatabase<BuildingPlanDef>.DefCount)
                {
                    plans = new List<BuildingPlanDef>(DefDatabase<BuildingPlanDef>.AllDefsListForReading);
                    plans.Sort((a, b) =>
                    {
                        if (a.priority != b.priority) return a.priority.CompareTo(b.priority);
                        int f = string.CompareOrdinal(a.family, b.family);
                        if (f != 0) return f;
                        return a.rung != b.rung ? a.rung.CompareTo(b.rung) : string.CompareOrdinal(a.defName, b.defName);
                    });
                }
                return plans;
            }
        }

        /// <summary>The town's public buildings, or none without a compound.</summary>
        public static IReadOnlyList<PublicBuilding> On(Map.Map map) =>
            (IReadOnlyList<PublicBuilding>?)map.settlementCompound?.publicBuildings ?? Array.Empty<PublicBuilding>();

        /// <summary>The newest form of <paramref name="family"/> a town of <paramref name="livingCitizens"/> may raise:
        /// its research done and the town big enough. Null when none is.</summary>
        public static BuildingPlanDef? TargetForm(string family, int livingCitizens)
        {
            BuildingPlanDef? best = null;
            IReadOnlyList<BuildingPlanDef> all = Plans;
            for (int i = 0; i < all.Count; i++)
            {
                BuildingPlanDef d = all[i];
                if (d.family != family || !d.IsResearchFinished || livingCitizens < d.minPopulation) continue;
                if (best == null || d.rung > best.rung) best = d;
            }
            return best;
        }

        /// <summary>The daily pass, called from <see cref="RenewalInitiative.TickSettlement"/> when renewal is not
        /// waiting. Returns how many blueprints it placed.</summary>
        public static int Run(Settlement settlement, Map.Map map, bool mayStart = true)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            SettlementCompound? compound = map.settlementCompound;
            if (compound == null || DefDatabase<BuildingPlanDef>.DefCount == 0) return 0;
            compound.EnsurePublicBuildingIds();

            NoteCompletions(map, compound);
            int placed = 0;
            placed += Repair(map, compound);
            placed += FitOut(settlement, map, compound);
            Demolish(map, compound);
            if (!mayStart) return placed;

            int living = LivingCitizens(settlement);
            int budget = CivicTuning.MaxUnderway(living) - CountUnderway(compound);
            var seen = new HashSet<string>();
            IReadOnlyList<BuildingPlanDef> all = Plans;
            for (int i = 0; i < all.Count && budget > 0; i++)
            {
                string family = all[i].family;
                if (!seen.Add(family)) continue;
                BuildingPlanDef? target = TargetForm(family, living);
                if (target == null) continue;
                PublicBuilding? current = CurrentOf(compound, family);
                if (current == null)
                {
                    if (!target.WantWorker.Wants(settlement, map, target) || !Affordable(map, target)) continue;
                    PublicBuilding? raised = TryPlan(map, compound, target);
                    if (raised == null) continue;
                    placed += PlaceShell(map, raised);
                    budget--;
                }
                else if (current.def.rung < target.rung && current.replacedById == 0 && !current.isHeritage
                    && current.IsComplete && Affordable(map, target))
                {
                    PublicBuilding? renewed = TryPlan(map, compound, target);
                    if (renewed == null) continue;
                    renewed.replacesId = current.id;
                    current.replacedById = renewed.id;
                    placed += PlaceShell(map, renewed);
                    budget--;
                }
            }
            return placed;
        }

        /// <summary>The building of <paramref name="family"/> the town is using: the newest one not coming down.</summary>
        internal static PublicBuilding? CurrentOf(SettlementCompound compound, string family)
        {
            PublicBuilding? best = null;
            List<PublicBuilding> list = compound.publicBuildings;
            for (int i = 0; i < list.Count; i++)
            {
                PublicBuilding b = list[i];
                if (b.def.family != family || b.beingDemolished || b.replacesId != 0) continue;
                if (best == null || b.def.rung > best.def.rung) best = b;
            }
            return best;
        }

        private static int CountUnderway(SettlementCompound compound)
        {
            int n = 0;
            List<PublicBuilding> list = compound.publicBuildings;
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].IsComplete && !list[i].beingDemolished) n++;
            }
            return n;
        }

        private static void NoteCompletions(Map.Map map, SettlementCompound compound)
        {
            List<PublicBuilding> list = compound.publicBuildings;
            for (int i = 0; i < list.Count; i++)
            {
                PublicBuilding b = list[i];
                if (b.IsComplete || b.beingDemolished || !b.ShellStands(map)) continue;
                b.completedTick = Find.TickManager.TicksGame;
            }
        }

        private static int Repair(Map.Map map, SettlementCompound compound)
        {
            int placed = 0;
            List<PublicBuilding> list = compound.publicBuildings;
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].beingDemolished) placed += PlaceShell(map, list[i]);
            }
            return placed;
        }

        /// <summary>
        /// Puts each finished building's benches on their spots, then moves into each bench that stands there for the
        /// first time the bills of the town's own bench of that kind outside, and marks that old bench to come down.
        /// A spot whose bench had nothing to take over is adopted all the same, so a bench built later in the yard
        /// is never pulled in by it.
        /// </summary>
        private static int FitOut(Settlement settlement, Map.Map map, SettlementCompound compound)
        {
            int placed = 0;
            List<PublicBuilding> list = compound.publicBuildings;
            for (int i = 0; i < list.Count; i++)
            {
                PublicBuilding b = list[i];
                if (!b.IsComplete || b.beingDemolished) continue;
                var seen = new Dictionary<ThingDef, int>();
                foreach ((ThingDef bench, IntVec3 cell) in b.BenchSpots)
                {
                    int nth = seen.TryGetValue(bench, out int n) ? n : 0;
                    seen[bench] = nth + 1;
                    Thing? inside = BenchAt(map, bench, cell);
                    if (inside == null)
                    {
                        if (b.def.FitOutWorker.HoldsBench(settlement, map, b, bench, nth)
                            && TryPlace(map, bench, GenStuff.AffordableStuffFor(map, bench), cell, b.rot)) placed++;
                        continue;
                    }
                    if (b.adoptedSpots.Contains(cell)) continue;
                    b.adoptedSpots.Add(cell);
                    Thing? old = OutsideBench(settlement, map, compound, bench, inside);
                    if (old == null) continue;
                    CarryBills(old, inside);
                    MarkForDemolition(map, old);
                }
                placed += b.def.FitOutWorker.FitOut(settlement, map, b);
                if (b.replacesId != 0 && AllAdopted(settlement, map, b))
                {
                    PublicBuilding? older = compound.PublicBuildingById(b.replacesId);
                    if (older != null) older.beingDemolished = true;
                }
            }
            return placed;
        }

        /// <summary>Whether every bench spot of <paramref name="b"/> holds its bench and has taken over, a spot its
        /// fit-out leaves empty (<see cref="PlanFitOutWorker.HoldsBench"/>) aside.</summary>
        private static bool AllAdopted(Settlement settlement, Map.Map map, PublicBuilding b)
        {
            var seen = new Dictionary<ThingDef, int>();
            foreach ((ThingDef bench, IntVec3 cell) in b.BenchSpots)
            {
                int nth = seen.TryGetValue(bench, out int n) ? n : 0;
                seen[bench] = nth + 1;
                if (BenchAt(map, bench, cell) == null)
                {
                    if (b.def.FitOutWorker.HoldsBench(settlement, map, b, bench, nth)) return false;
                    continue;
                }
                if (!b.adoptedSpots.Contains(cell)) return false;
            }
            return true;
        }

        /// <summary>The town's own <paramref name="bench"/> standing anywhere but on a spot of a public building that
        /// is staying, oldest first, not already marked to come down: the one a new spot takes over.</summary>
        private static Thing? OutsideBench(Settlement settlement, Map.Map map, SettlementCompound compound, ThingDef bench, Thing except)
        {
            IReadOnlyList<Thing> things = map.listerThings.ThingsOfDef(bench);
            Thing? best = null;
            for (int i = 0; i < things.Count; i++)
            {
                Thing t = things[i];
                if (ReferenceEquals(t, except) || !t.Spawned || !settlement.IsOwnStructure(t)) continue;
                if (map.designationManager.DesignationOn(t, Designations.PlayerDesignationDefOf.Deconstruct) != null) continue;
                if (OnStayingSpot(compound, t)) continue;
                if (best == null || t.thingIDNumber < best.thingIDNumber) best = t;
            }
            return best;
        }

        private static bool OnStayingSpot(SettlementCompound compound, Thing t)
        {
            List<PublicBuilding> list = compound.publicBuildings;
            for (int i = 0; i < list.Count; i++)
            {
                PublicBuilding b = list[i];
                if (b.beingDemolished || b.replacedById != 0) continue;
                foreach ((ThingDef bench, IntVec3 cell) in b.BenchSpots)
                {
                    if (ReferenceEquals(bench, t.def) && cell == t.Position) return true;
                }
            }
            return false;
        }

        /// <summary>The bills of <paramref name="from"/> go to <paramref name="to"/>, in order: nobody here would set
        /// them again, as a bench renewed in place keeps its own (<see cref="Frame"/>).</summary>
        internal static void CarryBills(Thing from, Thing to)
        {
            if (!(from is ThingWithComps a) || !(to is ThingWithComps b)) return;
            CompBillGiver? oldBills = a.GetComp<CompBillGiver>();
            CompBillGiver? newBills = b.GetComp<CompBillGiver>();
            if (oldBills == null || newBills == null) return;
            var moving = new List<Bill>(oldBills.BillStack.Bills);
            for (int i = 0; i < moving.Count; i++)
            {
                oldBills.BillStack.Delete(moving[i]);
                newBills.BillStack.AddBill(moving[i]);
            }
        }

        private static void MarkForDemolition(Map.Map map, Thing thing)
        {
            if (map.designationManager.DesignationOn(thing, Designations.PlayerDesignationDefOf.Deconstruct) != null) return;
            map.designationManager.AddDesignation(new Designations.Designation(new LocalTargetInfo(thing), Designations.PlayerDesignationDefOf.Deconstruct));
        }

        /// <summary>Pulls down a building whose replacement has taken its benches: blueprints and frames on it are
        /// cancelled, its roof lifted, everything built on it marked to come down, and once nothing stands it is
        /// struck off, freeing its ground. The way a renewed house comes down (<see cref="DwellingPlanner"/>).</summary>
        private static void Demolish(Map.Map map, SettlementCompound compound)
        {
            List<PublicBuilding> list = compound.publicBuildings;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                PublicBuilding b = list[i];
                if (!b.beingDemolished) continue;
                bool standing = false;
                foreach (IntVec3 c in b.footprint.Cells)
                {
                    if (!GenGrid.InBounds(c, map)) continue;
                    if (map.roofGrid.RoofAt(c) is RoofDef roof && !roof.isNatural) map.roofGrid.SetRoof(c, null);
                    map.areaManager.BuildRoof[c] = false;
                    IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(c);
                    for (int t = here.Count - 1; t >= 0; t--)
                    {
                        Thing thing = here[t];
                        if (thing is Blueprint)
                        {
                            thing.Destroy(DestroyMode.Cancel);
                            continue;
                        }
                        if (thing is Frame frame)
                        {
                            frame.Cancel();
                            continue;
                        }
                        if (thing.def.category != ThingCategory.Building || thing.def.mineable) continue;
                        standing = true;
                        MarkForDemolition(map, thing);
                    }
                }
                if (standing) continue;
                list.RemoveAt(i);
                PublicBuilding? replacement = compound.PublicBuildingById(b.replacedById);
                if (replacement != null) replacement.replacesId = 0;
            }
        }

        /// <summary>A new building of <paramref name="def"/> on the open site nearest the town's door, facing it, with
        /// every wall and door placeable, its ground claimed home; null when the map has no such site.</summary>
        internal static PublicBuilding? TryPlan(Map.Map map, SettlementCompound compound, BuildingPlanDef def)
        {
            IntVec2 size = def.Size;
            IntVec3 origin = TownSiting.Origin(map);
            PublicBuilding? found = null;
            bool ok = TownSiting.TryFindRect(map, size, origin, CivicTuning.SiteMargin, null, rect =>
            {
                bool turned = size.x != size.z && rect.width != size.x;
                Rot4 rot = TownSiting.Facing(rect, origin, turned);
                var probe = new PublicBuilding(def, rect, rot);
                if (!CanPlaceShell(map, probe)) return false;
                found = probe;
                return true;
            }, out TownSiting.Site _);
            if (!ok || found == null) return null;
            TownSiting.ClaimHome(map, found.footprint);
            compound.publicBuildings.Add(found);
            compound.EnsurePublicBuildingIds();
            return found;
        }

        private static bool CanPlaceShell(Map.Map map, PublicBuilding b)
        {
            foreach ((PlanPartKind kind, IntVec3 cell, Rot4 rot) in b.Shell)
            {
                (ThingDef def, ThingDef? _) = PartDef(map, b, kind);
                if (!GenConstruct.CanPlaceBlueprintAt(def, cell, map, out _, rot)) return false;
            }
            return true;
        }

        internal static int PlaceShell(Map.Map map, PublicBuilding b)
        {
            int placed = 0;
            foreach ((PlanPartKind kind, IntVec3 cell, Rot4 rot) in b.Shell)
            {
                DwellingPartKind asHouse = kind == PlanPartKind.Door ? DwellingPartKind.Door : DwellingPartKind.Wall;
                if (Dwelling.IsBuilt(map, asHouse, cell)) continue;
                (ThingDef def, ThingDef? stuff) = PartDef(map, b, kind);
                if (TryPlace(map, def, stuff, cell, rot)) placed++;
            }
            return placed;
        }

        /// <summary>What a wall or door of <paramref name="b"/> is built as: the plan's wall or the era's, in its
        /// default stuff (a plain wall stays timber until the town builds stone, as a house's does); a door in what the
        /// town can afford.</summary>
        internal static (ThingDef Def, ThingDef? Stuff) PartDef(Map.Map map, PublicBuilding b, PlanPartKind kind)
        {
            if (kind == PlanPartKind.Door) return (CompoundThingDefOf.Door, GenStuff.AffordableStuffFor(map, CompoundThingDefOf.Door));
            return (b.def.wallDef ?? StoneWallMaterials.PreferredWallDef(map), null);
        }

        /// <summary>Places a blueprint of <paramref name="def"/> on <paramref name="cell"/> unless something is already
        /// planned there or it cannot go there. For fit-out workers too.</summary>
        internal static bool TryPlace(Map.Map map, ThingDef def, ThingDef? stuff, IntVec3 cell, Rot4 rot)
        {
            if (DwellingPlanner.SiteAt(map, cell)) return false;
            if (!GenConstruct.CanPlaceBlueprintAt(def, cell, map, out _, rot)) return false;
            ThingDef? blueprintDef = GenConstruct.BlueprintDefFor(def);
            if (blueprintDef == null) return false;
            var blueprint = (Blueprint)ThingMaker.MakeThing(blueprintDef);
            blueprint.stuffToUse = stuff;
            GenSpawn.Spawn(blueprint, cell, map, rot);
            return true;
        }

        private static Thing? BenchAt(Map.Map map, ThingDef bench, IntVec3 cell)
        {
            if (!GenGrid.InBounds(cell, map)) return null;
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < here.Count; i++)
            {
                if (ReferenceEquals(here[i].def, bench) && here[i].Position == cell) return here[i];
            }
            return null;
        }

        /// <summary>
        /// Whether the stock holds the building's walls and doors with <see cref="RenewalTuning.MaterialReserve"/> to
        /// spare over what other sites claim, wood excepted (a builder fells a tree for it), as a renewed house is
        /// priced (<see cref="RenewalInitiative.Affordable"/>).
        /// </summary>
        public static bool Affordable(Map.Map map, BuildingPlanDef def)
        {
            var cost = new Dictionary<ThingDef, int>();
            var probe = new PublicBuilding(def, new CellRect(0, 0, def.Size.x, def.Size.z), Rot4.North);
            foreach ((PlanPartKind kind, IntVec3 _, Rot4 _) in probe.Shell)
            {
                (ThingDef partDef, ThingDef? stuff) = PartDef(map, probe, kind);
                if (partDef.MadeFromStuff) stuff = GenStuff.DefaultStuffFor(partDef) ?? stuff;
                List<ThingDefCountClass> list = partDef.CostListAdjusted(stuff);
                for (int i = 0; i < list.Count; i++)
                {
                    cost[list[i].thingDef] = (cost.TryGetValue(list[i].thingDef, out int c) ? c : 0) + list[i].count;
                }
            }
            foreach (KeyValuePair<ThingDef, int> kv in cost)
            {
                if (ReferenceEquals(kv.Key, StuffDefOf.WoodLog)) continue;
                if (MaterialLadder.Spare(map, kv.Key) < (int)Math.Ceiling(kv.Value * RenewalTuning.MaterialReserve)) return false;
            }
            return true;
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
