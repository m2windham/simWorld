using System;
using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>The power content <see cref="SettlementPower"/> builds, bound by defName (its own class, CLAUDE.md).</summary>
    [DefOf]
    public static class PowerThingDefOf
    {
        public static ThingDef PowerConduit = null!;
        public static ThingDef WoodFiredGenerator = null!;
        public static ThingDef WindTurbine = null!;
        public static ThingDef Battery = null!;
        public static ThingDef Heater = null!;
    }

    /// <summary>
    /// The settlement builds and runs a power grid (power lane; Industrial, Information and Exotic eras). RimWorld's
    /// player, once Electricity is done, puts a wood-fired generator down, runs conduit to each room that wants a
    /// heater, keeps the generator fed with logs, adds generators as the load grows, and later builds wind turbines and
    /// batteries so the fire is needed less. The settlement is that player.
    /// <para/>
    /// <b>What it builds, in order, one project at a time.</b> Nothing new is placed while any power blueprint or frame
    /// stands unbuilt, so the town's steel goes to one thing and finishes it. First a generator in the work yard
    /// (<see cref="SettlementCompound.WorkYard"/>), beside the benches, or, where no yard ground can be wired to the
    /// works it is for, beside that works (<see cref="PlaceBesideGrid"/>). Then any powered workshop that stands unwired (the
    /// electric smelter) is wired. Then each finished, lived-in house that has ever needed its hearth gets a heater on
    /// the floor nearest the hearth spot, with conduit run to it along the shortest line from the grid (conduit goes under
    /// walls and doors, as RimWorld's does). Before each heater the wood-fired capacity is checked against every heater
    /// running at full draw at once: if it would not carry one more, a generator comes first. Wood stays the backup that
    /// carries the whole load, because a whole-net brownout (<see cref="PowerNet.PowerNetTick"/>) puts every heater out at
    /// once. Once PowerGrids is done (Information) the town adds wind turbines until their rated output covers the same
    /// load, and a battery beside each.
    /// <para/>
    /// <b>How it runs it.</b> A heater is switched on while its household would want its hearth built (the season's mean
    /// below its comfort, or somebody at home cold: <see cref="SettlementClimate"/>'s reading), and off otherwise, so a
    /// summer grid draws nothing. A heater that is off waits for its net to make the power before it is switched on, the engine
    /// started for it first, so a cold engine never browns the net out. A works (the electric smelter, raised by <see cref="Electrification"/> the season the
    /// town learns Electricity) asks for power while it has a bill to work, and its first generator is laid out the
    /// moment the works is planned: the town electrifies for its works, as real towns did, and heat comes after. Each pass the generators on a net are switched so that, with the wind blowing now, they
    /// would carry every switched-on heater at full draw: a still night puts the fires on, a gale lets them go out. A
    /// generator switched on is refuelled by the haulers (<see cref="WorkGiver_Refuel"/>); one switched off burns nothing
    /// (wiki). When the logs run out, or a generator burns down, the heaters go dark and the hearths, which stay, light
    /// again (<see cref="HeatsHouse"/>, read by <see cref="SettlementClimate"/>).
    /// <para/>
    /// <b>What the arc changes.</b> RimWorld gives the turbine with Electricity; here it waits for PowerGrids, so the
    /// industrial town lives off fuel and the grid that leans on the weather is the next age's. Chemfuel, geothermal and
    /// solar generators and anything for the Exotic era are not built: their content (chemfuel, steam geysers, a sky light
    /// level, a fusion plant) does not exist in this port.
    /// <para/>
    /// Stateless: everything it decides is read off the map each pass. Nothing here draws from <c>Rand</c>.
    /// </summary>
    public static class SettlementPower
    {
        /// <summary>How far a conduit run may reach from the grid to a new heater or plant. Unsourced: past this a
        /// house is on another street and waits. Pinned by a test on a reachable house, not on this number.</summary>
        public const int MaxRunCells = 60;

        /// <summary>Builds and switches the grid on <paramref name="map"/>; returns how many blueprints it placed.</summary>
        public static int Tick(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (!PowerThingDefOf.WoodFiredGenerator.IsResearchFinished || map.settlementCompound == null) return 0;
            ClimateOutlook outlook = SettlementClimate.Outlook(map);
            Dictionary<PowerNet, float> waiting = SwitchHeaters(settlement, map, outlook);
            SwitchGenerators(map, waiting);
            return Build(settlement, map, outlook);
        }

        // -------------------------------------------------------------------------------------------------
        // Reading the grid.
        // -------------------------------------------------------------------------------------------------

        /// <summary>Whether a powered heater warms <paramref name="dwelling"/> now: one stands on its floor, switched on,
        /// and its net is not browned out. The hearth's fallback reads this.</summary>
        public static bool HeatsHouse(Map.Map map, Dwelling dwelling) => HeaterOf(map, dwelling) is Thing h && HeaterPowered(h);

        private static bool HeaterPowered(Thing heater) => (heater as ThingWithComps)?.GetComp<CompPowerTrader>() is CompPowerTrader p && p.PowerOn;

        /// <summary>The heater standing (built) on <paramref name="dwelling"/>'s floor, if any.</summary>
        public static Thing? HeaterOf(Map.Map map, Dwelling dwelling)
        {
            IReadOnlyList<Thing> heaters = map.listerThings.ThingsOfDef(PowerThingDefOf.Heater);
            for (int i = 0; i < heaters.Count; i++)
            {
                if (heaters[i].Spawned && dwelling.InteriorContains(heaters[i].Position)) return heaters[i];
            }
            return null;
        }

        private static bool HasHeaterOrSite(Map.Map map, Dwelling dwelling)
        {
            if (HeaterOf(map, dwelling) != null) return true;
            foreach (IntVec3 c in dwelling.Interior)
            {
                if (SiteOf(map, c, PowerThingDefOf.Heater)) return true;
            }
            return false;
        }

        private static bool SiteOf(Map.Map map, IntVec3 c, ThingDef def)
        {
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(c);
            for (int i = 0; i < here.Count; i++)
            {
                if ((here[i] is Blueprint || here[i] is Frame) && ReferenceEquals(here[i].def.entityToBuild, def)) return true;
            }
            return false;
        }

        private static bool IsPowerDef(ThingDef? def) =>
            def != null && def.comps != null && def.comps.Exists(c => c is CompProperties_Power);

        /// <summary>Whether a power blueprint or frame stands unbuilt on the map: the project the town is still on.</summary>
        private static bool AnyPowerSite(Map.Map map)
        {
            foreach (ThingRequestGroup group in new[] { ThingRequestGroup.Blueprint, ThingRequestGroup.BuildingFrame })
            {
                IReadOnlyList<Thing> sites = map.listerThings.ThingsInGroup(group);
                for (int i = 0; i < sites.Count; i++)
                {
                    // A works going up (the electric smelter) is the load, not the grid's own project: its
                    // generator is laid out beside it rather than after it.
                    ThingDef? def = sites[i].def.entityToBuild;
                    if (IsPowerDef(def) && !PoweredBench.IsPoweredWorks(def)) return true;
                }
            }
            return false;
        }

        private static int CountBuiltOrPlanned(Map.Map map, ThingDef def) => SettlementWorksInitiative.CountBuiltOrPlanned(map, def);

        /// <summary>Watts every consumer on the map, built or planned, would draw at full power: each heater at its full
        /// rating, every other consumer at its own. What the fuelled capacity has to carry.</summary>
        public static float PeakDemand(Map.Map map, int extraHeaters = 0)
        {
            float total = (CountBuiltOrPlanned(map, PowerThingDefOf.Heater) + extraHeaters) * HeaterWatts;
            IReadOnlyList<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < buildings.Count; i++)
            {
                if (buildings[i].def == PowerThingDefOf.Heater) continue;
                if ((buildings[i] as ThingWithComps)?.GetComp<CompPowerTrader>() is CompPowerTrader t && !t.IsProducer) total += t.BasePowerConsumption;
            }
            return total;
        }

        private static float HeaterWatts => RatedWatts(PowerThingDefOf.Heater);

        private static float RatedWatts(ThingDef def)
        {
            if (def.comps == null) return 0f;
            foreach (CompProperties c in def.comps)
            {
                if (c is CompProperties_PowerTrader t) return Math.Abs(t.basePowerConsumption);
            }
            return 0f;
        }

        // -------------------------------------------------------------------------------------------------
        // Switching.
        // -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Each heater on while its household would want its hearth (season or somebody cold), off otherwise; but a
        /// heater that is off is switched on only once its net is making the power to carry it (backlog 18). Whoever
        /// needs power starts the engine first and puts the load on after: a stove switched on to a cold engine puts
        /// the whole net into brownout (<see cref="PowerNet.PowerNetTick"/>), every other heater on it with it, until a
        /// hauler has walked over and lit the generator. On the 900-day arcs that was 18 to 191 blackouts a run, an hour
        /// or so each, nearly all with plenty of logs in the yard. A heater kept waiting is counted toward the generators
        /// its net is to run (<see cref="SwitchGenerators"/>), so its engine is lit for it, and its house keeps its
        /// hearth meanwhile (<see cref="HeatsHouse"/>). Switching off is at once. Returns the watts waiting on each net.
        /// </summary>
        private static Dictionary<PowerNet, float> SwitchHeaters(Settlement settlement, Map.Map map, ClimateOutlook outlook)
        {
            var waiting = new Dictionary<PowerNet, float>();
            IReadOnlyList<Dwelling> dwellings = DwellingUtility.DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                Dwelling d = dwellings[i];
                if (!(HeaterOf(map, d) is ThingWithComps heater) || heater.GetComp<CompFlickable>() is not CompFlickable flick) continue;
                bool wanted = d.householdId != Pawn_RelationsTracker.None && !d.beingDemolished
                    && SettlementClimate.TryComfortOf(settlement, d.householdId, out FloatRange comfy)
                    && (outlook.DailyMean < comfy.min || SettlementClimate.SomeoneHomeIsCold(settlement, map, d, lit: false));
                if (wanted && !flick.WantSwitchOn && heater.GetComp<CompPowerTrader>()?.powerNet is PowerNet net)
                {
                    float watts = HeaterWatts;
                    waiting.TryGetValue(net, out float already);
                    if (Spare(net) - already < watts)
                    {
                        waiting[net] = already + watts;
                        continue;
                    }
                }
                if (flick.WantSwitchOn != wanted) flick.SetWantSwitchOn(wanted);
            }
            return waiting;
        }

        /// <summary>Watts <paramref name="net"/> makes now (<see cref="PowerNet.Generation"/>, a switched-on plant that
        /// is fuelled or turning) beyond every consumer switched on, or about to be, at its full draw.</summary>
        private static float Spare(PowerNet net)
        {
            float spare = net.Generation();
            foreach (CompPowerTrader t in net.Traders())
            {
                if (!t.IsProducer && WantsPower(t.parent)) spare -= t.BasePowerConsumption;
            }
            return spare;
        }

        /// <summary>
        /// On each net, as many wood-fired generators switched on as would carry every switched-on consumer at full draw
        /// with the wind as it blows now, and a battery's charge to ride the gap while a hauler walks to flick one on. The
        /// ones kept on are those on already, then those with the most fuel, so a cold generator is not lit to sit beside
        /// a warm one. The heaters <see cref="SwitchHeaters"/> keeps waiting for power count toward the load
        /// (<paramref name="waiting"/>), so their engine is started before they are.
        /// </summary>
        private static void SwitchGenerators(Map.Map map, Dictionary<PowerNet, float> waiting)
        {
            IReadOnlyList<PowerNet> nets = map.powerNetManager.Nets;
            for (int n = 0; n < nets.Count; n++)
            {
                PowerNet net = nets[n];
                var fired = new List<CompPowerTrader>();
                float wind = 0f, need = 0f;
                foreach (CompPowerTrader t in net.Traders())
                {
                    if (t.parent.def == PowerThingDefOf.WoodFiredGenerator) fired.Add(t);
                    else if (t.IsProducer) wind += Math.Max(0f, t.DesiredPowerOutput);
                    else if (WantsPower(t.parent)) need += t.BasePowerConsumption;
                }
                if (fired.Count == 0) continue;
                if (waiting.TryGetValue(net, out float queued)) need += queued;
                int wanted = need - wind <= 0f ? 0 : Math.Min(fired.Count, (int)Math.Ceiling((need - wind) / RatedWatts(PowerThingDefOf.WoodFiredGenerator)));
                fired.Sort((a, b) =>
                {
                    int on = WantsOn(b.parent).CompareTo(WantsOn(a.parent));
                    if (on != 0) return on;
                    int fuel = FuelOf(b.parent).CompareTo(FuelOf(a.parent));
                    return fuel != 0 ? fuel : a.parent.thingIDNumber.CompareTo(b.parent.thingIDNumber);
                });
                for (int i = 0; i < fired.Count; i++)
                {
                    CompFlickable? flick = fired[i].parent.GetComp<CompFlickable>();
                    bool on = i < wanted;
                    if (flick != null && flick.WantSwitchOn != on) flick.SetWantSwitchOn(on);
                }
            }
        }

        /// <summary>Whether a consumer is asking for power now: a works (the electric smelter) while it has a bill to work
        /// (<see cref="PoweredBench.HasWork"/>), so the boiler is not stoked for a smelter with nothing to smelt; any
        /// other consumer while it is switched on.</summary>
        private static bool WantsPower(Thing t) => PoweredBench.IsPoweredWorks(t.def) ? PoweredBench.HasWork(t) : WantsOn(t);

        private static bool WantsOn(Thing t) => (t as ThingWithComps)?.GetComp<CompFlickable>()?.WantSwitchOn ?? true;

        private static float FuelOf(Thing t) => (t as ThingWithComps)?.GetComp<CompRefuelable>()?.Fuel ?? 0f;

        // -------------------------------------------------------------------------------------------------
        // Building.
        // -------------------------------------------------------------------------------------------------

        private static int Build(Settlement settlement, Map.Map map, ClimateOutlook outlook)
        {
            if (AnyPowerSite(map)) return 0;
            List<Dwelling> wanting = HousesWantingHeaters(settlement, map, outlook);
            List<Thing> unwired = UnwiredConsumers(map);
            int fired = CountBuiltOrPlanned(map, PowerThingDefOf.WoodFiredGenerator);
            if (fired == 0)
            {
                if (wanting.Count == 0 && unwired.Count == 0 && !WorksPlanned(map)) return 0;
                return PlacePlant(map, PowerThingDefOf.WoodFiredGenerator);
            }
            float capacity = fired * RatedWatts(PowerThingDefOf.WoodFiredGenerator);
            if (PeakDemand(map) > capacity) return PlacePlant(map, PowerThingDefOf.WoodFiredGenerator);
            if (unwired.Count > 0)
            {
                int run = PlaceRun(map, unwired[0].Position);
                if (run > 0) return run;
            }
            for (int i = 0; i < wanting.Count; i++)
            {
                if (PeakDemand(map, extraHeaters: 1) > capacity) return PlacePlant(map, PowerThingDefOf.WoodFiredGenerator);
                int placed = PlaceHeater(map, wanting[i]);
                if (placed > 0) return placed;
            }
            if (!PowerThingDefOf.WindTurbine.IsResearchFinished) return 0;
            float peak = PeakDemand(map);
            if (peak <= 0f) return 0;
            int turbines = CountBuiltOrPlanned(map, PowerThingDefOf.WindTurbine);
            if (turbines * RatedWatts(PowerThingDefOf.WindTurbine) < peak) return PlacePlant(map, PowerThingDefOf.WindTurbine);
            if (CountBuiltOrPlanned(map, PowerThingDefOf.Battery) < turbines) return PlacePlant(map, PowerThingDefOf.Battery);
            return 0;
        }

        /// <summary>Whether a works that runs on power (the electric smelter) stands as a blueprint or frame: the town has
        /// decided to electrify, and its first generator goes up beside it.</summary>
        private static bool WorksPlanned(Map.Map map)
        {
            foreach (ThingRequestGroup group in new[] { ThingRequestGroup.Blueprint, ThingRequestGroup.BuildingFrame })
            {
                IReadOnlyList<Thing> sites = map.listerThings.ThingsInGroup(group);
                for (int i = 0; i < sites.Count; i++)
                {
                    if (sites[i].Spawned && PoweredBench.IsPoweredWorks(sites[i].def.entityToBuild)) return true;
                }
            }
            return false;
        }

        /// <summary>Finished, lived-in houses with a hearth spot and no heater, whose hearth has been built (they have
        /// needed heat) or that want heat this season, in planning order.</summary>
        private static List<Dwelling> HousesWantingHeaters(Settlement settlement, Map.Map map, ClimateOutlook outlook)
        {
            var result = new List<Dwelling>();
            IReadOnlyList<Dwelling> dwellings = DwellingUtility.DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                Dwelling d = dwellings[i];
                if (d.householdId == Pawn_RelationsTracker.None || d.beingDemolished || !d.IsComplete(map)) continue;
                bool hearthBuilt = false, hasSpot = false;
                foreach (IntVec3 spot in d.Spots(DwellingPartKind.HearthSpot))
                {
                    hasSpot = true;
                    IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(spot);
                    for (int t = 0; t < here.Count; t++)
                    {
                        if (ReferenceEquals(here[t].def, ShelterThingDefOf.Campfire)) hearthBuilt = true;
                    }
                }
                if (!hasSpot || HasHeaterOrSite(map, d)) continue;
                bool coldSeason = SettlementClimate.TryComfortOf(settlement, d.householdId, out FloatRange comfy) && outlook.DailyMean < comfy.min;
                if (hearthBuilt || coldSeason) result.Add(d);
            }
            return result;
        }

        /// <summary>Built consumers on a net with no plant: the workshops the grid has not reached (the electric smelter, a
        /// cooler), and a heater cut off when a house its conduit ran through came down for renewal.</summary>
        private static List<Thing> UnwiredConsumers(Map.Map map)
        {
            var result = new List<Thing>();
            IReadOnlyList<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < buildings.Count; i++)
            {
                Thing b = buildings[i];
                if (!b.Spawned) continue;
                if ((b as ThingWithComps)?.GetComp<CompPowerTrader>() is not CompPowerTrader t || t.IsProducer || t.BasePowerConsumption <= 0f) continue;
                if (t.powerNet != null && HasPlant(t.powerNet)) continue;
                result.Add(b);
            }
            return result;
        }

        private static bool HasPlant(PowerNet net)
        {
            foreach (CompPowerTrader t in net.Traders())
            {
                if (t.IsProducer) return true;
            }
            return false;
        }

        /// <summary>
        /// A heater on the floor of <paramref name="dwelling"/> nearest its hearth spot (not the cell just inside a door),
        /// and the conduit run to it. Nothing is placed if the run cannot be found.
        /// </summary>
        private static int PlaceHeater(Map.Map map, Dwelling dwelling)
        {
            IntVec3 hearth = default;
            foreach (IntVec3 spot in dwelling.Spots(DwellingPartKind.HearthSpot))
            {
                hearth = spot;
                break;
            }
            var doors = new HashSet<IntVec3>(dwelling.Spots(DwellingPartKind.Door));
            IntVec3? best = null;
            int bestDist = int.MaxValue;
            foreach (IntVec3 c in dwelling.Spots(DwellingPartKind.Floor))
            {
                if (NextToAny(c, doors) || map.thingGrid.ThingsListAt(c).Count > 0) continue;
                if (!GenConstruct.CanPlaceBlueprintAt(PowerThingDefOf.Heater, c, map, out _)) continue;
                int dist = (c - hearth).LengthHorizontalSquared;
                if (dist >= bestDist) continue;
                best = c;
                bestDist = dist;
            }
            if (best == null) return 0;
            List<IntVec3>? run = FindRun(map, best.Value);
            if (run == null) return 0;
            int placed = PlaceConduits(map, run);
            Spawn(map, PowerThingDefOf.Heater, best.Value);
            return placed + 1;
        }

        private static bool NextToAny(IntVec3 c, HashSet<IntVec3> cells)
        {
            foreach (IntVec3 n in GenAdj.CellsAdjacentCardinal(c))
            {
                if (cells.Contains(n)) return true;
            }
            return false;
        }

        /// <summary>A plant or battery on a free cell of the work yard, nearest the grid, with conduit run to it; the first
        /// generator anywhere in the yard. Off the street and off every work site.</summary>
        private static int PlacePlant(Map.Map map, ThingDef def)
        {
            SettlementCompound compound = map.settlementCompound!;
            HashSet<IntVec3> grid = GridCells(map);
            var reserved = new HashSet<IntVec3>();
            foreach (SettlementCompound.WorkSite site in Enum.GetValues(typeof(SettlementCompound.WorkSite)))
            {
                foreach (IntVec3 c in compound.WorkSiteCells(site)) reserved.Add(c);
            }
            CellRect yard = compound.WorkYard;
            IntVec3? best = null;
            List<IntVec3>? bestRun = null;
            for (int x = yard.maxX; x >= yard.minX; x--)
            {
                for (int dz = 2; dz <= yard.Height; dz++)
                {
                    foreach (int z in new[] { compound.StreetZ + dz, compound.StreetZ - dz })
                    {
                        var c = new IntVec3(x, 0, z);
                        if (!yard.Contains(c) || reserved.Contains(c) || NextToAny(c, reserved)) continue;
                        if (!Free(map, def, c)) continue;
                        List<IntVec3>? run = grid.Count == 0 ? new List<IntVec3>() : FindRun(map, c);
                        if (run == null) continue;
                        if (best == null || run.Count < bestRun!.Count)
                        {
                            best = c;
                            bestRun = run;
                            if (run.Count == 0) goto found;
                        }
                    }
                }
            }
            found:
            if (best == null) return PlaceBesideGrid(map, def, grid);
            int placed = PlaceConduits(map, bestRun!);
            Spawn(map, def, best.Value);
            return placed + 1;
        }

        /// <summary>How far from a works, or a plant already standing, a plant may go up when the work yard has no ground
        /// a run can join to the grid. Unsourced: a mill's own engine house stood against the mill. Pinned by a test on a
        /// works raised beyond the yard's reach, not on this number.</summary>
        public const int BesideRadius = 6;

        /// <summary>
        /// Where the work yard has no ground within a run of the grid (backlog 42's seed 102: the electric smelter went up
        /// beside a smithy across the map, past <see cref="MaxRunCells"/> from the yard, and the town waited 300 days in
        /// the dark for a generator it never placed), the plant goes up beside a works or plant the grid already holds,
        /// on the nearest free ground the compound does not keep. Real works did the same: a mill or a foundry built where
        /// its ore or water was had its engine house against its own wall, not a mile off by the town square.
        /// </summary>
        private static int PlaceBesideGrid(Map.Map map, ThingDef def, HashSet<IntVec3> grid)
        {
            if (grid.Count == 0) return 0;
            var anchors = new List<IntVec3>();
            foreach (IntVec3 g in grid)
            {
                if (!OnlyConduitAt(map, g)) anchors.Add(g);
            }
            var candidates = new List<(int dist, IntVec3 cell)>();
            var seen = new HashSet<IntVec3>();
            foreach (IntVec3 anchor in anchors)
            {
                foreach (IntVec3 c in CellRect.CenteredOn(anchor, BesideRadius).ClipInsideMap(map).Cells)
                {
                    if (grid.Contains(c) || !seen.Add(c)) continue;
                    if (SettlementCompound.Refuses(map, def, c) || !Free(map, def, c)) continue;
                    candidates.Add(((c - anchor).LengthHorizontalSquared, c));
                }
            }
            candidates.Sort((a, b) =>
            {
                if (a.dist != b.dist) return a.dist.CompareTo(b.dist);
                if (a.cell.x != b.cell.x) return a.cell.x.CompareTo(b.cell.x);
                return a.cell.z.CompareTo(b.cell.z);
            });
            for (int i = 0; i < candidates.Count; i++)
            {
                List<IntVec3>? run = FindRun(map, candidates[i].cell);
                if (run == null) continue;
                int placed = PlaceConduits(map, run);
                Spawn(map, def, candidates[i].cell);
                return placed + 1;
            }
            return 0;
        }

        /// <summary>Whether every power building, blueprint or frame at <paramref name="c"/> is conduit.</summary>
        private static bool OnlyConduitAt(Map.Map map, IntVec3 c)
        {
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(c);
            for (int i = 0; i < here.Count; i++)
            {
                ThingDef? def = here[i] is Blueprint || here[i] is Frame ? here[i].def.entityToBuild : here[i].def;
                if (IsPowerDef(def) && !ReferenceEquals(def, PowerThingDefOf.PowerConduit)) return false;
            }
            return true;
        }

        /// <summary>Conduit from the grid to beside <paramref name="target"/>, for a consumer that already stands.</summary>
        private static int PlaceRun(Map.Map map, IntVec3 target)
        {
            List<IntVec3>? run = FindRun(map, target);
            return run == null || run.Count == 0 ? 0 : PlaceConduits(map, run);
        }

        private static bool Free(Map.Map map, ThingDef def, IntVec3 c) =>
            GenGrid.InBounds(c, map) && map.thingGrid.ThingsListAt(c).Count == 0 && map.zoneManager.ZoneAt(c) == null
            && GenConstruct.CanPlaceBlueprintAt(def, c, map, out _);

        /// <summary>Every cell holding a power building, or its blueprint or frame: the grid as built and planned.</summary>
        private static HashSet<IntVec3> GridCells(Map.Map map)
        {
            var cells = new HashSet<IntVec3>();
            foreach (ThingRequestGroup group in new[] { ThingRequestGroup.BuildingArtificial, ThingRequestGroup.Blueprint, ThingRequestGroup.BuildingFrame })
            {
                IReadOnlyList<Thing> things = map.listerThings.ThingsInGroup(group);
                for (int i = 0; i < things.Count; i++)
                {
                    ThingDef? def = group == ThingRequestGroup.BuildingArtificial ? things[i].def : things[i].def.entityToBuild;
                    if (IsPowerDef(def) && things[i].Spawned) cells.Add(things[i].Position);
                }
            }
            return cells;
        }

        /// <summary>
        /// The cells a conduit run needs to join <paramref name="target"/> to the grid: empty when it is beside the grid
        /// already, null when no run within <see cref="MaxRunCells"/> exists. A breadth-first search outward from the target
        /// over cells a conduit may be planned on, so the run is as short, and as cheap in steel, as any.
        /// </summary>
        public static List<IntVec3>? FindRun(Map.Map map, IntVec3 target)
        {
            HashSet<IntVec3> grid = GridCells(map);
            grid.Remove(target);
            if (grid.Count == 0) return null;
            // Not through another household's house: renewal pulls a house down whole, conduit under its walls with it,
            // and every heater beyond would be cut off.
            var others = new List<CellRect>();
            IReadOnlyList<Dwelling> dwellings = DwellingUtility.DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                if (!dwellings[i].footprint.Contains(target)) others.Add(dwellings[i].footprint);
            }
            var parent = new Dictionary<IntVec3, IntVec3>();
            var depth = new Dictionary<IntVec3, int> { [target] = 0 };
            var open = new Queue<IntVec3>();
            open.Enqueue(target);
            while (open.Count > 0)
            {
                IntVec3 c = open.Dequeue();
                foreach (IntVec3 n in GenAdj.CellsAdjacentCardinal(c))
                {
                    if (!GenGrid.InBounds(n, map) || depth.ContainsKey(n)) continue;
                    if (grid.Contains(n))
                    {
                        var run = new List<IntVec3>();
                        for (IntVec3 p = c; p != target; p = parent[p]) run.Add(p);
                        return run;
                    }
                    if (depth[c] >= MaxRunCells || others.Exists(r => r.Contains(n))) continue;
                    if (!GenConstruct.CanPlaceBlueprintAt(PowerThingDefOf.PowerConduit, n, map, out _)) continue;
                    depth[n] = depth[c] + 1;
                    parent[n] = c;
                    open.Enqueue(n);
                }
            }
            return null;
        }

        private static int PlaceConduits(Map.Map map, List<IntVec3> run)
        {
            for (int i = 0; i < run.Count; i++) Spawn(map, PowerThingDefOf.PowerConduit, run[i]);
            return run.Count;
        }

        private static void Spawn(Map.Map map, ThingDef def, IntVec3 cell)
        {
            ThingDef? blueprint = GenConstruct.BlueprintDefFor(def);
            if (blueprint == null) return;
            GenSpawn.Spawn(ThingMaker.MakeThing(blueprint), cell, map, Rot4.North);
        }
    }
}
