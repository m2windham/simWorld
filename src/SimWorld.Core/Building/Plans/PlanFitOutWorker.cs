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
    }
}
