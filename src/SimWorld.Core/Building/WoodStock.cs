using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// <b>How much wood a settlement keeps</b>, and how much it holds: the stock target the woodcutters fell toward
    /// (<see cref="WorkGiver_ConstructChopWood.WoodShortfall(Map.Map, ThingDef, Settlement)"/>), and stop at.
    ///
    /// <para/><b>The defect this closes.</b> The Dec 1 600-day games piled wood without end: seed 2025 held 3.5k logs
    /// at day 60 and 62k at day 600, about 100 a day, never stopping. That pile was most of the town's wealth, which
    /// is what raid size reads, so it drew raids twice the size of the other seeds' and fell from 31 people to 19.
    /// Measured by where every log came from (a probe on seed 2025, to day 150): 15,029 logs felled by the woodcutters,
    /// 12,924 of them banked into the ledger; clearing building sites, demolition and failed frames gave a few hundred.
    /// The felling asked only whether the map's loose wood covered the lit fires, while banking took every loose log
    /// into the ledger at any moment no fire was lit (a hearth answers the household's comfort, so that is often), and
    /// the ledger never gave fuel back. So each time the fires relit, the map was bare, and the same wood was felled
    /// again while the last lot sat in the ledger.
    ///
    /// <para/><b>What a real town does.</b> A village cuts what it burns and builds with, and a season's reserve beside
    /// that, then the woodcutters go to other work. The woodpile is counted as one pile wherever it lies: in the yard,
    /// by the hearth or in the storehouse. Now that the ledger feeds the fires (<see cref="Economy.SettlementFuelStock"/>)
    /// as it already fed the sites (<see cref="Economy.SettlementBuildStock"/>), every log in it is wood the town has,
    /// and <see cref="Held"/> counts it all.
    ///
    /// <para/><b>The target</b> (<see cref="Target"/>) is three terms, each a want the town can name:
    /// <list type="bullet">
    /// <item><description>What its blueprints and frames still lack.</description></item>
    /// <item><description>What its lit fires lack, and a spare tank each to lie ready
    /// (<see cref="WorkGiver_ConstructChopWood.FuelWanted"/>, unchanged).</description></item>
    /// <item><description><see cref="ReserveDays"/> of what every fire switched on burns a day (<see cref="DailyBurn"/>):
    /// the season's woodpile, cut once the fires are stoked (<see cref="AnyFireWantsStoking"/>).</description></item>
    /// </list>
    /// A town with nothing to build and no fire lit has a target of nothing, so its forest stands, as before.
    ///
    /// <para/><b>Recorded choices.</b> The reserve is a season of today's burn: RimWorld's player has no such rule (the
    /// player decides), so this is the port's own figure, a season because a household stacks its firewood a season
    /// ahead and a RimWorld season is <see cref="GenDate.DaysPerQuadrum"/> days. Read from the fires lit now, not every
    /// fire built: a house has a hearth for winter and a cooler for summer, and counting both at once would stock for
    /// two seasons that never overlap. Pinned by tests as "felling stops at the target, and the ledger's wood counts
    /// toward it", never as a literal.
    ///
    /// <para/>Nothing here draws from <see cref="Rand"/>.
    /// </summary>
    public static class WoodStock
    {
        /// <summary>Days of the lit fires' burn kept in reserve: one season. The port's own figure; see the class
        /// doc.</summary>
        public const float ReserveDays = GenDate.DaysPerQuadrum;

        /// <summary>How much <paramref name="wood"/> the settlement on <paramref name="map"/> wants to hold: its sites'
        /// lack, its lit fires' want, and a season of their burn. Zero when it builds nothing and burns nothing.</summary>
        public static int Target(Map.Map map, ThingDef wood)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (wood == null) throw new ArgumentNullException(nameof(wood));
            int target = SitesLack(map, wood) + WorkGiver_ConstructChopWood.FuelWanted(map, wood);
            if (!AnyFireWantsStoking(map, wood)) target += (int)Math.Ceiling(DailyBurn(map, wood) * ReserveDays);
            return target;
        }

        /// <summary>
        /// Whether a fire on <paramref name="map"/> that burns <paramref name="wood"/> and is switched on, or asked to be,
        /// has burned down to its refuel trigger (<see cref="CompRefuelable.ShouldAutoRefuelNow"/>'s fuel test, also while
        /// its flick is still pending). While one has, the
        /// season's reserve waits: the fire is stoked from the woodpile before anyone goes out to cut more. Felling ranks
        /// above hauling, so a reserve counted then sent the town's only hands to the forest while a cold baby's hearth
        /// stood empty beside a pile of logs (WarmthTests' damaged house). What the fire itself lacks is still counted
        /// (<see cref="WorkGiver_ConstructChopWood.FuelWanted"/>), so a fire with no wood anywhere is still felled for.
        /// </summary>
        public static bool AnyFireWantsStoking(Map.Map map, ThingDef wood)
        {
            IReadOnlyList<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < buildings.Count; i++)
            {
                if (!(buildings[i] is ThingWithComps building) || !building.Spawned) continue;
                CompRefuelable? tank = building.GetComp<CompRefuelable>();
                if (tank == null || !tank.Props.fuelFilter.Allows(wood)) continue;
                CompFlickable? flick = building.GetComp<CompFlickable>();
                if (flick != null && !flick.SwitchIsOn && !flick.WantSwitchOn) continue;
                // The tank's own trigger, read without its flick-pending guard: a hearth the thermostat has just asked
                // to light is waiting on its flick, and it is the very fire to stoke first.
                if (tank.TargetFuelLevel > 0f && !tank.IsFull && tank.FuelPercentOfTarget <= tank.Props.autoRefuelPercent) return true;
            }
            return false;
        }

        /// <summary>
        /// The <paramref name="wood"/> the settlement has or has coming: every loose stack on the map, every stack a pawn
        /// carries, the expected yield of every tree being felled or harvested for it right now, and, when the map has an
        /// owner, all of that owner's ledger (<paramref name="settlement"/>).
        /// <para/>
        /// Loose stacks count wherever they lie, reachable or not and whoever has reserved them, as the felling always
        /// counted them: a stack nobody can reach is rare enough on a settlement's own map that pretending it is not
        /// there costs a tree at worst.
        /// </summary>
        public static int Held(Map.Map map, ThingDef wood, Settlement? settlement)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (wood == null) throw new ArgumentNullException(nameof(wood));
            int held = settlement?.StoreCountOf(wood) ?? 0;
            IReadOnlyList<Thing> stacks = map.listerThings.ThingsOfDef(wood);
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].Spawned) held += stacks[i].stackCount;
            }
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawns;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                Thing? carried = p.carryTracker?.CarriedThing;
                if (carried != null && carried.def == wood) held += carried.stackCount;

                Job? job = p.jobs?.curJob;
                if (job == null || (job.def != PlantCuttingJobDefOf.CutPlant && job.def != BuildingJobDefOf.Harvest)) continue;
                if (job.targetA.Thing is Plant felled && felled.Spawned && felled.def.plant?.harvestedThingDef == wood)
                {
                    held += ExpectedYield(felled);
                }
            }
            return held;
        }

        /// <summary>
        /// <paramref name="wood"/> burned a day by every fire on <paramref name="map"/> that is switched on or asked to be
        /// and burns it, at its full rate. A fire that burns only while used (<see cref="CompProperties_Refuelable.consumeFuelOnlyWhenUsed"/>)
        /// is left out: its burn follows the work done at it, not the day.
        /// </summary>
        public static float DailyBurn(Map.Map map, ThingDef wood)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            float burn = 0f;
            IReadOnlyList<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < buildings.Count; i++)
            {
                if (!(buildings[i] is ThingWithComps building) || !building.Spawned) continue;
                CompRefuelable? tank = building.GetComp<CompRefuelable>();
                if (tank == null || tank.Props.consumeFuelOnlyWhenUsed || !tank.Props.fuelFilter.Allows(wood)) continue;
                CompFlickable? flick = building.GetComp<CompFlickable>();
                if (flick != null && !flick.SwitchIsOn && !flick.WantSwitchOn) continue;
                burn += tank.Props.fuelConsumptionRate;
            }
            return burn;
        }

        /// <summary>What every <see cref="Blueprint"/> on <paramref name="map"/> costs and every <see cref="Frame"/>
        /// still lacks of <paramref name="wood"/>.</summary>
        public static int SitesLack(Map.Map map, ThingDef wood)
        {
            int needed = 0;
            IReadOnlyList<Thing> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint);
            for (int i = 0; i < blueprints.Count; i++)
            {
                if (blueprints[i] is Blueprint bp) needed += bp.ThingCountNeeded(wood);
            }
            IReadOnlyList<Thing> frames = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame);
            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i] is Frame f) needed += f.MaterialStillNeeded(wood);
            }
            return needed;
        }

        /// <summary>What <see cref="Plant.Harvest"/> will drop for <paramref name="plant"/> at its current
        /// growth, before that method's random rounding.</summary>
        internal static int ExpectedYield(Plant plant)
        {
            PlantProperties props = plant.def.plant!;
            return (int)(props.harvestYield * plant.Growth);
        }
    }
}
