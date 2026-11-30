using System;
using System.Collections.Generic;
using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Building
{
    /// <summary>
    /// Fells a tree for wood the settlement's own building sites are waiting on, and clears a tree standing on
    /// one (translation of RimWorld's Chop Wood designation; see below).
    /// <para/>
    /// <b>The defect this closes.</b> <see cref="SettlementConstructionInitiative"/> places a bed blueprint
    /// for every citizen, and every one of them waited forever: a bed costs wood, and nothing a settlement did
    /// could ever produce any. Measured on the storyteller bench's populated world, seed 777 had no wood on its
    /// map, 25 bed blueprints on day 1 and 25 on day 30, none ever framed; seed 12345 had 52 wood of ruin loot,
    /// which built one bed and part-framed two storage huts and one other building on day 1 (three failed bed
    /// frames lost another twelve to half refunds), after which nothing more was framed for the rest of the
    /// run. Placement was never the failing half.
    /// <para/>
    /// <b>What RimWorld does, and what this translates.</b> Wood comes from trees
    /// (<c>MapGen.GenStep_Trees</c> now places them), felled by a <c>PlantCutting</c> worker through the
    /// player's Chop Wood designation. There is no designation layer here and no player placing blueprints
    /// either: <see cref="SettlementConstructionInitiative"/> is the settlement deciding what to build, and
    /// this is the same settlement deciding which trees to fell for it. The designation is replaced by the
    /// reason a player would have had for it, the one <see cref="WorkGiver_PlantsCut"/> already takes for the
    /// designations it translated: <b>the building sites on this map need more wood than is on its way to
    /// them</b>, and since the exposure lane, the lit hearths need more than they hold (<see cref="FuelWanted"/>). See
    /// <see cref="WoodShortfall"/>. With no shortfall it fells nothing, so a settlement with
    /// nothing to build leaves its forest standing.
    /// <para/>
    /// <b>Why under Construction and not PlantCutting.</b> RimWorld's chop is <c>PlantCutting</c> work
    /// (natural priority 650), below <c>Mining</c> (700). When this was written <see cref="AI.WorkGiver_Miner"/>
    /// had no designations and mined every reachable rock on the map, so with the same default priorities a
    /// citizen who could mine never ran out of mining and never reached a <c>PlantCutting</c> giver. It now
    /// mines only what <see cref="AI.MiningInitiative"/> designates, but the fell stays where it is. The fell
    /// is therefore the builder's, just below delivering materials, which is also where RimWorld itself cuts
    /// a plant for construction: <c>GenConstruct.HandleBlockingThingJob</c> hands a builder a <c>CutPlant</c>
    /// job for a plant blocking a site, and refuses a pawn who cannot do plant cutting, as
    /// <see cref="ShouldSkip"/> does here. That same rule is this giver's second reason: <b>a tree standing on
    /// a blueprint or frame is felled</b> whether or not wood is short, since a tree is pass-through-only and a
    /// bed finished over one could not be slept in.
    /// <para/>
    /// <b>Bounded, not a clear-cut.</b> <see cref="WoodShortfall"/> counts a tree already being felled at its
    /// expected yield, so the number of citizens felling at once is what the sites need, not everybody.
    /// </summary>
    public sealed class WorkGiver_ConstructChopWood : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        /// <summary>A pawn who cannot cut plants never fells a tree, the check RimWorld's
        /// <c>HandleBlockingThingJob</c> makes before handing a builder a cut. Also skips while the player has
        /// switched the settlement's own plant cutting off ("only chop what I mark",
        /// <see cref="Designations.DesignationManager.SettlementInitiativeOn"/>): felling for wood is that
        /// initiative's translation of RimWorld's Chop Wood designation.</summary>
        public override bool ShouldSkip(Pawn pawn, bool forced = false) =>
            pawn.Map == null || pawn.WorkTypeIsDisabled(WorkTypeDefOf.PlantCutting)
            || !pawn.Map.designationManager.SettlementInitiativeOn(Designations.PlayerDesignationDefOf.CutPlant);

        /// <summary>
        /// Every tree on a building site, and every tree ready to fell whose wood the sites are short of. The
        /// demand is read here, once per scan, rather than per candidate in <see cref="HasJobOnThing"/>: it
        /// walks every site and every stack of the material, and the scan would otherwise pay that for every
        /// tree it considered.
        /// <para/>
        /// Mostly the sites have their wood, and then only a tree on a site is offered. So the demand is read first,
        /// for every kind of wood the map's trees give, and while none is short the trees are looked for on the sites
        /// themselves: none, or one, is the whole answer, and only two or more send the scan down the tree list for
        /// its order. Walking every tree for nothing was a sixteenth of a Bronze-age town's tick (perf, tick-cost
        /// lane).
        /// </summary>
        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) return Array.Empty<Thing>();

            Dictionary<ThingDef, int>? shortfall = TreeWoodShortfalls(map, out bool anyShort);
            if (!anyShort)
            {
                switch (TreesOnSites(map, out Plant? sole))
                {
                    case 0: return Array.Empty<Thing>();
                    case 1: return new Thing[] { sole! };
                }
            }
            return EveryTreeToFell(map, shortfall);
        }

        /// <summary><see cref="WoodShortfall"/> for what every kind of tree standing on the map gives, and whether
        /// any is short. Null when no tree there gives anything.</summary>
        private static Dictionary<ThingDef, int>? TreeWoodShortfalls(Map.Map map, out bool anyShort)
        {
            anyShort = false;
            Dictionary<ThingDef, int>? shortfall = null;
            foreach (ThingDef def in map.listerThings.DefsEverListed)
            {
                if (def.category != ThingCategory.Plant || def.plant == null || !def.plant.IsTree) continue;
                ThingDef? wood = def.plant.harvestedThingDef;
                if (wood == null || map.listerThings.ThingsOfDef(def).Count == 0) continue;
                shortfall ??= new Dictionary<ThingDef, int>();
                if (!shortfall.TryGetValue(wood, out int missing))
                {
                    missing = WoodShortfall(map, wood);
                    shortfall[wood] = missing;
                }
                if (missing > 0) anyShort = true;
            }
            return shortfall;
        }

        /// <summary>How many distinct trees of the plant list stand on a site (<see cref="StandsOnASite"/>), counted
        /// no further than two, found from the footprint of every blueprint and frame and the compound's interior.
        /// <paramref name="sole"/> is the one, when there is exactly one.</summary>
        private static int TreesOnSites(Map.Map map, out Plant? sole)
        {
            sole = null;
            if (!CountUnderSites(map, map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint), ref sole)) return 2;
            if (!CountUnderSites(map, map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame), ref sole)) return 2;
            if (map.settlementCompound != null && !CountIn(map, map.settlementCompound.Interior, ref sole)) return 2;
            return sole == null ? 0 : 1;
        }

        private static bool CountUnderSites(Map.Map map, IReadOnlyList<Thing> sites, ref Plant? sole)
        {
            for (int s = 0; s < sites.Count; s++)
            {
                if (!CountIn(map, sites[s].OccupiedRect(), ref sole)) return false;
            }
            return true;
        }

        /// <summary>Notes each tree of the plant list in <paramref name="rect"/> standing on a site; false once a
        /// second, different one turns up.</summary>
        private static bool CountIn(Map.Map map, CellRect rect, ref Plant? sole)
        {
            for (int z = rect.minZ; z <= rect.maxZ; z++)
            {
                for (int x = rect.minX; x <= rect.maxX; x++)
                {
                    var cell = new IntVec3(x, 0, z);
                    if (!GenGrid.InBounds(cell, map)) continue;
                    IReadOnlyList<Thing> things = map.thingGrid.ThingsListAt(cell);
                    for (int i = 0; i < things.Count; i++)
                    {
                        if (!(things[i] is Plant plant) || plant.def.category != ThingCategory.Plant || !plant.Spawned) continue;
                        if (plant.def.plant == null || !plant.def.plant.IsTree || !StandsOnASite(plant, map)) continue;
                        if (sole == null) sole = plant;
                        else if (!ReferenceEquals(sole, plant)) return false;
                    }
                }
            }
            return true;
        }

        private static IEnumerable<Thing> EveryTreeToFell(Map.Map map, Dictionary<ThingDef, int>? shortfall)
        {
            // Every tree is a HarvestablePlant, in Plant's own order: the felling scan walks no grass (perf, tick-cost
            // lane).
            IReadOnlyList<Thing> plants = map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant);
            for (int i = 0; i < plants.Count; i++)
            {
                if (!(plants[i] is Plant plant) || !plant.Spawned) continue;
                PlantProperties? props = plant.def.plant;
                if (props == null || !props.IsTree) continue;

                if (StandsOnASite(plant, map))
                {
                    yield return plant;
                    continue;
                }
                if (!plant.HarvestableNow || props.harvestedThingDef == null) continue;
                // A tree farm's trees are its growers' to fell when grown (WorkGiver_GrowerHarvest.SownInItsOwnField).
                if (WorkGiver_GrowerHarvest.SownInItsOwnField(plant)) continue;

                shortfall ??= new Dictionary<ThingDef, int>();
                if (!shortfall.TryGetValue(props.harvestedThingDef, out int missing))
                {
                    missing = WoodShortfall(map, props.harvestedThingDef);
                    shortfall[props.harvestedThingDef] = missing;
                }
                if (missing > 0) yield return plant;
            }
        }

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            if (!(thing is Plant plant) || !plant.Spawned || plant.def.plant == null || !plant.def.plant.IsTree) return false;
            if (!plant.HarvestableNow && !StandsOnASite(plant, plant.Map!)) return false;
            if (!pawn.Map!.reservationManager.CanReserve(pawn, plant)) return false;
            return Reachability.CanReach(pawn, plant, PathEndMode);
        }

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            new Job(PlantCuttingJobDefOf.CutPlant, thing);

        /// <summary>
        /// The <paramref name="material"/> this map's lit fires want: for every refuelable building that is on or
        /// asked to be (<see cref="CompFlickable"/>) and burns it, what its tank lacks and one full tank besides, to
        /// lie in the stockpile for the next refuel. A hearth is a building site that never finishes: RimWorld's
        /// player chops wood for the campfires as well as the walls, and without this the settlement felled trees
        /// only for construction, so every hearth of the exposure arcs burned its first tank and stood lit and
        /// empty through the winter. The spare tank is this port's number, not RimWorld's; BabyShelterTests pins
        /// what it is for, a hearth kept burning through a winter.
        /// </summary>
        public static int FuelWanted(Map.Map map, ThingDef material)
        {
            float wanted = 0f;
            IReadOnlyList<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < buildings.Count; i++)
            {
                var building = buildings[i] as ThingWithComps;
                CompRefuelable? refuelable = building?.GetComp<CompRefuelable>();
                if (refuelable == null || !refuelable.Props.fuelFilter.Allows(material)) continue;
                CompFlickable? flick = building!.GetComp<CompFlickable>();
                if (flick != null && !flick.SwitchIsOn && !flick.WantSwitchOn) continue;
                wanted += refuelable.TargetFuelLevel - refuelable.Fuel + refuelable.TargetFuelLevel;
            }
            return (int)Math.Ceiling(wanted);
        }

        /// <summary>
        /// How much more <paramref name="material"/> this map's building sites need than is already on its way
        /// to them: what every <see cref="Blueprint"/> costs and every <see cref="Frame"/> still lacks, less
        /// every loose stack on the map, every stack a pawn is carrying, and the expected yield of every plant
        /// being felled or harvested for it right now. Zero or less means felling another tree would only
        /// leave wood lying about.
        /// <para/>
        /// Loose stacks count wherever they lie, reachable or not and whoever has reserved them: a stack a
        /// hauler has reserved is on its way to a site already, and a stack nobody can reach is rare enough on
        /// a settlement's own map that pretending it is not there costs a tree at worst.
        /// <para/>
        /// <b>And what the ledger will issue.</b> Wood the map's settlement holds in its ledger is on its way to
        /// the sites too: <see cref="Economy.SettlementBuildStock"/> issues it onto the map for exactly what the
        /// blueprints and frames still lack. Counted only up to that, never toward a hearth, which the ledger does
        /// not feed. Before this the two answered the same site twice: a site the ledger was about to supply was
        /// felled for as well. This does not by itself keep the ledger's wood small; on the metal lane's arc run
        /// (seed 20/101, threats on) its pile also grows from trees felled by other work and from what
        /// deconstruction and failed construction hand back, and it stayed in the thousands with this in place.
        /// </summary>
        public static int WoodShortfall(Map.Map map, ThingDef material) =>
            WoodShortfall(map, material, HuntingInitiative.SettlementFor(map));

        /// <summary><see cref="WoodShortfall(Map.Map, ThingDef)"/> for a map whose owning settlement is
        /// <paramref name="settlement"/> (null: none, so no ledger to count).</summary>
        public static int WoodShortfall(Map.Map map, ThingDef material, World.Settlement? settlement)
        {
            int needed = 0;
            IReadOnlyList<Thing> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint);
            for (int i = 0; i < blueprints.Count; i++)
            {
                if (blueprints[i] is Blueprint bp) needed += bp.ThingCountNeeded(material);
            }
            IReadOnlyList<Thing> frames = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame);
            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i] is Frame f) needed += f.MaterialStillNeeded(material);
            }
            int forSites = needed;
            needed += FuelWanted(map, material);
            if (needed <= 0) return 0;

            int onItsWay = 0;
            IReadOnlyList<Thing> stacks = map.listerThings.ThingsOfDef(material);
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].Spawned) onItsWay += stacks[i].stackCount;
            }
            // What the ledger will issue: the sites' lack beyond what lies on the map, as SettlementBuildStock
            // reckons it, and no more than it holds.
            if (settlement != null && forSites > onItsWay) onItsWay += Math.Min(settlement.StoreCountOf(material), forSites - onItsWay);
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawns;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                Thing? carried = p.carryTracker?.CarriedThing;
                if (carried != null && carried.def == material) onItsWay += carried.stackCount;

                Job? job = p.jobs?.curJob;
                if (job == null || (job.def != PlantCuttingJobDefOf.CutPlant && job.def != BuildingJobDefOf.Harvest)) continue;
                if (job.targetA.Thing is Plant felled && felled.Spawned && felled.def.plant?.harvestedThingDef == material)
                {
                    onItsWay += ExpectedYield(felled);
                }
            }
            return needed - onItsWay;
        }

        /// <summary>What <see cref="Plant.Harvest"/> will drop for <paramref name="plant"/> at its current
        /// growth, before that method's random rounding.</summary>
        private static int ExpectedYield(Plant plant)
        {
            PlantProperties props = plant.def.plant!;
            return (int)(props.harvestYield * plant.Growth);
        }

        /// <summary>The tree shares its cell with a <see cref="Blueprint"/> or a <see cref="Frame"/> — the
        /// same test <see cref="WorkGiver_PlantsCut"/> uses for a plant blocking construction — or stands inside
        /// the ring of the map's <see cref="SettlementCompound"/>. That ground is the dormitory: a RimWorld
        /// player cuts the trees inside the walls they raise, and the host's capture showed a finished ring with
        /// a copse growing in it.</summary>
        private static bool StandsOnASite(Plant plant, Map.Map map) =>
            map.thingGrid.CellContains(plant.Position, ThingCategory.Blueprint) ||
            map.thingGrid.CellContains(plant.Position, ThingCategory.Frame) ||
            (map.settlementCompound != null && map.settlementCompound.Interior.Contains(plant.Position));
    }
}
