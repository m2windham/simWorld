using SimWorld.Defs;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// What a finished public building is fitted with beyond its benches (buildings lanes B4 to B7): a care building
    /// its ward beds, a hall its seats, a temple its altar. Named on the form by
    /// <see cref="BuildingPlanDef.fitOutWorkerClass"/> and called once a day for each finished building that is not
    /// coming down, after its benches (<see cref="CivicWorksInitiative"/>). The default fits nothing. A worker places
    /// blueprints for what is missing and returns how many it placed; it never draws from <c>Rand</c>.
    /// </summary>
    public class PlanFitOutWorker
    {
        public virtual int FitOut(Settlement settlement, Map.Map map, PublicBuilding building) => 0;

        /// <summary>
        /// Whether the empty bench spot of <paramref name="bench"/> in <paramref name="building"/> gets its bench now:
        /// <paramref name="nth"/> is how many spots of the same bench come before it in the plan (0 for the first).
        /// Asked only of a spot with no bench on it; a spot whose bench stands is kept whatever this says. A spot it
        /// turns down stays open floor and does not hold up the pulling down of the building this one replaces. The
        /// default holds every spot, so a form with no reason to leave one empty is fitted whole.
        /// </summary>
        public virtual bool HoldsBench(Settlement settlement, Map.Map map, PublicBuilding building, ThingDef bench, int nth) => true;
    }
}
