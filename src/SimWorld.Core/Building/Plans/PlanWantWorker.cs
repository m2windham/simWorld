using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// Whether a town wants a public building of a form it does not have (<see cref="CivicWorksInitiative"/>). The
    /// default answer is the work families' (buildings lane B1): a building is wanted once everything it would hold
    /// already stands in the town. A town raises a smith's workshop round the forge it already works at, not before it
    /// has one. Later families name their own reasons (a ward that held a patient, traders who came) in subclasses,
    /// read from state the sim already keeps.
    /// </summary>
    public class PlanWantWorker
    {
        /// <summary>Whether <paramref name="settlement"/> wants a <paramref name="def"/> now. The gates every form
        /// shares (research, town size, cost, the budget) are the initiative's, not this.</summary>
        public virtual bool Wants(Settlement settlement, Map.Map map, BuildingPlanDef def)
        {
            for (int i = 0; i < def.benches.Count; i++)
            {
                if (!Stands(settlement, map, def.benches[i])) return false;
            }
            return true;
        }

        /// <summary>Whether a finished <paramref name="bench"/> of the settlement's own stands on the map.</summary>
        protected static bool Stands(Settlement settlement, Map.Map map, ThingDef bench)
        {
            IReadOnlyList<Thing> things = map.listerThings.ThingsOfDef(bench);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i].Spawned && settlement.IsOwnStructure(things[i])) return true;
            }
            return false;
        }
    }
}
