using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>The bedding a pit house's people lie on (<see cref="HideBedding"/>).</summary>
    [DefOf]
    public static class BeddingDefOf
    {
        public static ThingDef Leather_Plain = null!;
    }

    /// <summary>
    /// <b>A pit house's beds are hides on its earthen bench.</b> The people of real pit houses (Mesolithic and
    /// Jōmon pit dwellings, the Plateau's winter pit houses, the earth lodges of the plains) slept on a bench of
    /// earth left standing, or banked, along the inside of the wall, under hides and furs; steppe peoples with no
    /// timber at all slept on the same. Nobody waited for a log to lay a bed. So a bed in an earth-banked house
    /// (<see cref="ThingDef.earthBanked"/>: <c>House_Meso</c>, <c>House_Neo</c>) is planned in hides when the town
    /// holds a bed's worth, and a bed there already waiting on a stuff the town does not hold is planned again in
    /// hides when it holds them (<see cref="SettlementConstructionInitiative.ReplanStalledSites"/>). The bench itself
    /// is the earth the house is dug into and costs only the labour of the bed's own work.
    ///
    /// <para/><b>Why</b> (STALL lane). On the builder and trader playstyles' seed 99, a nearly treeless map, the first
    /// age stalled on "half the people under their own roof" at 8% by day 180: every pit house's banks were dug and its
    /// door hung, and its beds stood as blueprints for logs for the rest of the run (wood on the map 0, trees 5,
    /// 600 logs wanted by the town's sites). A blueprint never changes its stuff, and the stalled-site re-plan's
    /// answer for a bed was wood again, the only stuff it could be made of that a builder could, in principle, fell.
    ///
    /// <para/><b>Not free, and not first everywhere.</b> Hides cost what a bed costs (<c>costStuffCount</c> 8) and come
    /// only from butchered game, so a town that has not hunted still waits for wood. Every other bed, the dormitory's
    /// and an above-ground house's, is chosen as before (<see cref="GenStuff.AffordableStuffFor(Map.Map, ThingDef)"/>):
    /// wood when logs lie on hand, else whatever stuff a bed can be made of that lies on hand, which now includes loose
    /// hides as it always included steel and cut stone; hides banked in the ledger are not reached for there. So a
    /// wooded map keeps building its beds in wood, and a pit house takes the hides the town holds instead of logs.
    /// No draw.
    /// </summary>
    public static class HideBedding
    {
        /// <summary>Whether <paramref name="dwelling"/> is dug into the earth, its walls earth banks.</summary>
        public static bool IsEarthBanked(Dwelling dwelling) => dwelling.def.wallDef?.earthBanked == true;

        /// <summary>The stuff a bed in <paramref name="dwelling"/> is planned in now: hides in an earth-banked house
        /// while the town holds a bed's worth, else <see cref="GenStuff.AffordableStuffFor(Map.Map, ThingDef)"/>.</summary>
        public static ThingDef? BedStuffFor(Map.Map map, Dwelling dwelling)
        {
            ThingDef bed = ConstructionThingDefOf.Bed;
            if (IsEarthBanked(dwelling) && Holds(map, bed, BeddingDefOf.Leather_Plain)) return BeddingDefOf.Leather_Plain;
            return GenStuff.AffordableStuffFor(map, bed);
        }

        /// <summary>
        /// For a stalled site (<see cref="SettlementConstructionInitiative.ReplanStalledSites"/>): hides, when
        /// <paramref name="site"/> is a bed in an earth-banked house that is not already hides and the town holds a
        /// bed's worth; otherwise null, and the re-plan chooses as it does for anything else.
        /// </summary>
        public static ThingDef? StuffForStalledBed(Map.Map map, Thing site, ThingDef entity, ThingDef? stuff)
        {
            if (!ReferenceEquals(entity, ConstructionThingDefOf.Bed)) return null;
            ThingDef hides = BeddingDefOf.Leather_Plain;
            if (ReferenceEquals(stuff, hides)) return null;
            Dwelling? dwelling = DwellingUtility.DwellingAt(map, site.Position);
            if (dwelling == null || !IsEarthBanked(dwelling)) return null;
            return Holds(map, entity, hides) ? hides : null;
        }

        /// <summary>
        /// Whether the town holds a whole <paramref name="def"/>'s worth of <paramref name="stuff"/> that no
        /// blueprint or frame already waits for: loose on the map where the band can reach it, carried, or in the
        /// ledger, which issues to a site what it lacks (<see cref="Economy.SettlementBuildStock"/>). Hides rest
        /// banked once they are stored, so a reading of the map alone never saw them.
        /// </summary>
        public static bool Holds(Map.Map map, ThingDef def, ThingDef stuff)
        {
            if (!GenStuff.CanMake(stuff, def)) return false;
            int need = def.CostListCountFor(stuff, stuff);
            if (need <= 0) return false;

            IntVec3? band = SettlementReach.BandCell(map);
            int have = AI.HuntingInitiative.SettlementFor(map)?.StoreCountOf(stuff) ?? 0;
            IReadOnlyList<Thing> stacks = map.listerThings.ThingsOfDef(stuff);
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].Spawned && SettlementReach.CanReach(map, band, stacks[i].Position)) have += stacks[i].stackCount;
            }
            IReadOnlyList<Pawns.Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Thing? carried = pawns[i].carryTracker?.CarriedThing;
                if (carried != null && ReferenceEquals(carried.def, stuff)) have += carried.stackCount;
            }
            if (have < need) return false;

            IReadOnlyList<Thing> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint);
            for (int i = 0; i < blueprints.Count; i++)
            {
                if (blueprints[i] is Blueprint bp) have -= bp.ThingCountNeeded(stuff);
            }
            IReadOnlyList<Thing> frames = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame);
            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i] is Frame frame) have -= frame.MaterialStillNeeded(stuff);
            }
            return have >= need;
        }
    }
}
