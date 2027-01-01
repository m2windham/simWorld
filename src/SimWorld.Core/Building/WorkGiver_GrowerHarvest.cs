using System.Collections.Generic;
using SimWorld.AI;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Building
{
    /// <summary>
    /// Harvests every reachable, unreserved, harvestable-now <see cref="Plant"/> standing in a growing zone
    /// (RimWorld: <c>RimWorld.WorkGiver_GrowerHarvest</c>, which walks the growing zones' cells). Thing-scanning,
    /// like <c>WorkGiver_Miner</c>.
    ///
    /// <para/><b>Fields only; the wild is <see cref="WorkGiver_ForageWild"/>'s.</b> This giver used to take every
    /// harvestable plant on the map, so wild food could be gathered with nobody to designate it. Harvest ranks
    /// above sowing in the Growing list, so a map of ripe berry bushes kept every grower foraging before a field
    /// was sown: under Break the sod a whole band picked berries while its new fields stood bare (third playtest).
    /// RimWorld's grower harvests the zone and a player's harvest designation brings in the wild; here the wild
    /// half is its own giver, ranked below sowing, so a field is sown before the band goes foraging.
    ///
    /// <para/><b>Ripe, unless the town would go hungry before it ripens.</b> RimWorld's grower harvests a plant
    /// only once it is fully grown (<c>LifeStage == Mature</c>). A crop is harvestable sooner, from 65% growth at
    /// part of the yield (rimworldwiki.com/wiki/Plants), but only by a player who designates the harvest, and a
    /// player does that when the larder runs out before the crop ripens. There is no player, so the settlement
    /// makes that call: a sown food crop past its <see cref="Defs.PlantProperties.harvestMinGrowth"/> is harvest
    /// work only while the larder is low and the town would run out before the field ripens, and then only the
    /// ripest plants that bridge the gap (<see cref="GreenHarvest"/>). Wild food keeps the plain larder rule
    /// (<see cref="HuntingInitiative.ShortOfFood(Map.Map)"/>, the figure that sends hunters out).
    /// </summary>
    public sealed class WorkGiver_GrowerHarvest : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            // Only what MayBeHarvestWork keeps: the first, side-effect-free tests HasJobOnThing runs, so dropping
            // the rest here leaves the survivors in the same relative order and the scan takes the same plant.
            // RimWorld's grower walks only its zones' cells; this one offered every plant on the map, and measured,
            // sorted and refused nearly all of them on every job search (tools/bench --suite tickcost). It walks the
            // plants that yield anything, Plant's own order without the scrub: nothing else is HarvestableNow.
            // Of those, only the ones standing in a field (HarvestablePlantIndex, in the same order), so the walk no
            // longer passes every tree on the map to find them (backlog 120, late-game cost).
            foreach (Plant plant in HarvestablePlantIndex.InFields(map))
            {
                if (MayBeHarvestWork(plant)) yield return plant;
            }
        }

        /// <summary>A spawned plant harvestable now in a growing zone, fully grown or one
        /// <see cref="EarlyHarvestWanted"/> could still want. Stops short of that method's food figure, which is
        /// read once a tick and so must be read when, and only when, the scan reaches such a plant.</summary>
        private static bool MayBeHarvestWork(Plant plant)
        {
            if (!plant.Spawned || !plant.HarvestableNow) return false;
            // Only what stands in a field. A wild tree is WorkGiver_ConstructChopWood's, wild food is foraged.
            if (!(plant.Map!.zoneManager.ZoneAt(plant.Position) is Zone_Growing)) return false;
            return plant.FullyGrown || MayBeWantedEarly(plant);
        }

        /// <summary>The part of <see cref="EarlyHarvestWanted"/> that reads only the plant: false only where that
        /// method is false whatever the food figure says.</summary>
        internal static bool MayBeWantedEarly(Plant plant) =>
            plant.def.plant!.IsTree || (plant.def.plant.harvestedThingDef?.IsNutritionGivingIngestible ?? false);

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            if (!(thing is Plant plant) || !MayBeHarvestWork(plant)) return false;
            if (!plant.FullyGrown && !EarlyHarvestWanted(plant)) return false;
            if (!Reachability.CanReach(pawn, plant, PathEndMode)) return false;
            return pawn.Map!.reservationManager.CanReserve(pawn, plant);
        }

        /// <summary>
        /// Whether a harvestable but not yet ripe <paramref name="plant"/> should be taken now: it bears food
        /// and its settlement is short of it. A tree standing in some other field (felled early for wood, as
        /// before) is not held back; a tree sown in a farm of its own is a crop, and waits to be grown
        /// (<see cref="SownInItsOwnField"/>). See the class doc.
        /// </summary>
        public static bool EarlyHarvestWanted(Plant plant)
        {
            if (plant == null) throw new System.ArgumentNullException(nameof(plant));
            if (plant.def.plant!.IsTree) return !SownInItsOwnField(plant);
            if (!(plant.def.plant.harvestedThingDef?.IsNutritionGivingIngestible ?? false)) return false;
            // A sown crop is cut green only to bridge the gap to its harvest, the ripest first (GreenHarvest);
            // wild food is foraged on the larder rule alone.
            if (GreenHarvest.IsFieldFood(plant)) return GreenHarvest.Wanted(plant);
            return ShortOfFoodThisTick(plant.Map!);
        }

        /// <summary>Whether <paramref name="plant"/> stands in a growing zone sown with its own kind: a crop of that
        /// field, not a plant in its way. A tree farm's trees are felled by its growers when grown, as RimWorld's grower
        /// takes a crop, rather than at the first growth that yields wood (<c>Farming.CropDemandWorker_Wood</c>).</summary>
        public static bool SownInItsOwnField(Plant plant) =>
            plant.Map?.zoneManager.ZoneAt(plant.Position) is Zone_Growing field && ReferenceEquals(field.plantDefToGrow, plant.def);

        private static Map.Map? memoMap;
        private static int memoTick = -1;
        private static bool memoShort;

        /// <summary>
        /// <see cref="HuntingInitiative.ShortOfFood(Map.Map)"/>, read once per map per tick. A job search asks
        /// this of every unripe plant in a field, and a field is a thousand cells; the figure walks the map's
        /// items and the ledger, and cannot change between two plants of the same search.
        /// </summary>
        private static bool ShortOfFoodThisTick(Map.Map map)
        {
            int tick = Find.TickManager.TicksGame;
            if (!ReferenceEquals(map, memoMap) || tick != memoTick)
            {
                memoShort = HuntingInitiative.ShortOfFood(map);
                memoMap = map;
                memoTick = tick;
            }
            return memoShort;
        }

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            new Job(BuildingJobDefOf.Harvest, thing);
    }
}
