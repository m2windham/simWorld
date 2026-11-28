using System.Collections.Generic;
using SimWorld.AI;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Building
{
    /// <summary>
    /// Refuels, ahead of routine work, a device the settlement has switched on that has nothing left to burn: a hearth
    /// the thermostat lit for somebody cold, with an empty tank (warmth lane). It is the RimWorld player's "prioritize
    /// refueling" order for the fire a baby is freezing beside. The job and its checks are <see cref="WorkGiver_Refuel"/>'s
    /// (<see cref="RefuelWorkGiverUtility"/>). Only the target set is narrower and the work type earlier: BasicWorker, beside
    /// <c>Flick</c>, the switch-flicking the same thermostat already orders.
    /// <para/>
    /// <b>Why.</b> Every citizen has every work type at the same priority, so work goes in natural order, and Hauling,
    /// where RimWorld keeps <c>Refuel</c> (priority 60, read in the 1.0 content), comes after research, growing,
    /// cutting and crafting. With sowing and research always on offer nobody hauled fuel. In a test, an empty hearth
    /// lit for a baby in a damaged house's sealed room stood empty for twelve hours with wood a few cells away. In the
    /// 600-day 40/201 arc on integ-r15, hearths stood lit and empty beside freezing babies, with 221 wood on the map.
    /// A device switched off is left to <see cref="WorkGiver_Refuel"/>. So is one with any fuel left: this is for the
    /// fire that has gone out, not for topping up.
    /// </summary>
    public sealed class WorkGiver_RefuelLitAndEmpty : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial))
            {
                if (t is ThingWithComps twc && twc.GetComp<CompRefuelable>() is CompRefuelable tank && !tank.HasFuel
                    && FlickUtility.WantsToBeOn(t)) yield return t;
            }
        }

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            (thing as ThingWithComps)?.GetComp<CompRefuelable>() is CompRefuelable tank && !tank.HasFuel
            && FlickUtility.WantsToBeOn(thing) && RefuelWorkGiverUtility.CanRefuel(pawn, thing, forced);

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            RefuelWorkGiverUtility.RefuelJob(pawn, thing);
    }
}
