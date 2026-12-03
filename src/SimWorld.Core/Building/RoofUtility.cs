using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// What stands in the way of a roof, and what a builder does about it (RimWorld: <c>RimWorld.RoofUtility</c>,
    /// its <c>FirstBlockingThing</c>, <c>CanHandleBlockingThing</c> and <c>HandleBlockingThingJob</c>, read from
    /// the 1.0 decompile and ported in main's #94). Backlog item 54.
    ///
    /// <para/><b>Why.</b> A tree that had grown inside a room before its walls went up was roofed straight over:
    /// the roof went on and the tree stood under it. Nobody roofs over a tree. RimWorld's builder fells it first,
    /// and that is what happens here: <see cref="WorkGiver_BuildRoof"/> hands back a cut job for the tree, and
    /// <see cref="JobDriver_BuildRoof"/> skips a cell still blocked.
    ///
    /// <para/><b>Not ported.</b> RimWorld's other blocker, an item standing on the cell (hauled away first), is
    /// not one here: an item lies on the floor and a roof goes over it, so the cell is not blocked for it.
    /// </summary>
    public static class RoofUtility
    {
        /// <summary>The first plant on <paramref name="cell"/> that a roof cannot go over
        /// (<see cref="PlantProperties.interferesWithRoof"/>), or null.</summary>
        public static Thing? FirstBlockingThing(IntVec3 cell, Map.Map map)
        {
            if (!GenGrid.InBounds(cell, map)) return null;
            IReadOnlyList<Thing> things = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < things.Count; i++)
            {
                Thing t = things[i];
                if (t.Spawned && t.def.plant != null && t.def.plant.interferesWithRoof) return t;
            }
            return null;
        }

        /// <summary>Whether <paramref name="worker"/> can clear <paramref name="blocker"/>: reach it and reserve
        /// it. No blocker is nothing to clear.</summary>
        public static bool CanHandleBlockingThing(Thing? blocker, Pawn worker)
        {
            if (blocker == null) return true;
            if (worker.Map == null) return false;
            return Reachability.CanReach(worker, blocker, PathEndMode.Touch)
                && worker.Map.reservationManager.CanReserve(worker, blocker);
        }

        /// <summary>The job that clears <paramref name="blocker"/>: felling it (RimWorld's <c>CutPlant</c>).</summary>
        public static Job HandleBlockingThingJob(Thing blocker) => new Job(PlantCuttingJobDefOf.CutPlant, blocker);
    }
}
