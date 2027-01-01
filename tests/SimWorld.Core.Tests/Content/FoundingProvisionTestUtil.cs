using System.Linq;
using SimWorld.Economy;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Tests.Content
{
    /// <summary>
    /// The player's band opens its packs at founding (<see cref="SettlementSubsistence.ProvisionAtFounding"/>), so a
    /// new game's stores already hold its trail food. Tests written when that food arrived later, and which set the
    /// town's food themselves (a lean town, a food crisis, a band living off the hunt), take it out again here so
    /// they test the food they put in.
    /// </summary>
    public static class FoundingProvisionTestUtil
    {
        public static void TakeOut(Settlement settlement)
        {
            global::SimWorld.Defs.ThingDef? ration = SettlementLarder.ProvisionDef();
            if (ration == null) return;
            settlement.SetStoreCount(ration, 0);
            global::SimWorld.Map.Map? map = settlement.InteriorMap;
            if (map == null) return;
            foreach (Thing t in map.listerThings.ThingsInGroup(global::SimWorld.Map.ThingRequestGroup.Item).Where(t => t.def == ration).ToList()) t.Destroy();
        }
    }
}
