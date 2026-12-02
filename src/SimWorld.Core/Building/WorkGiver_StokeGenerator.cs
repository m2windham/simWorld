using System.Collections.Generic;
using SimWorld.AI;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Building
{
    /// <summary>
    /// Stokes a generator that has burned low, running or on standby, ahead of routine work: the stoker's job. Any burner
    /// kept topped up while switched off (<see cref="CompProperties_Refuelable.refuelWhileSwitchedOff"/>, the wood-fired
    /// generator) is a target once its tank is down to the refuel line (<see cref="CompRefuelable.ShouldAutoRefuelNow"/>).
    /// The job and its checks are <see cref="WorkGiver_Refuel"/>'s (<see cref="RefuelWorkGiverUtility"/>).
    /// <para/>
    /// <b>Why not leave it to <see cref="WorkGiver_Refuel"/>.</b> That one is RimWorld's and sits in Hauling, which here
    /// comes after research, growing and crafting for a citizen with every work type at one priority, so it is all but
    /// never reached (<see cref="WorkGiver_RefuelLitAndEmpty"/>'s doc measured the same for hearths). That giver catches a
    /// fire only once it is out. A generator that goes dark puts every heater on its net out at once, so it is stoked
    /// before it runs dry, the way a boiler house keeps a stoker on shift. In the Dec 1 600-day games the town's
    /// generators sat at 16 of 225 fuel with 300 logs on the map and 63 blackouts by day 540.
    /// </summary>
    public sealed class WorkGiver_StokeGenerator : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial))
            {
                if (IsLowStandbyBurner(t)) yield return t;
            }
        }

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            IsLowStandbyBurner(thing) && RefuelWorkGiverUtility.CanRefuel(pawn, thing, forced);

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            RefuelWorkGiverUtility.RefuelJob(pawn, thing);

        private static bool IsLowStandbyBurner(Thing t) =>
            t is ThingWithComps twc && twc.GetComp<CompRefuelable>() is CompRefuelable tank
            && tank.Props.refuelWhileSwitchedOff && tank.ShouldAutoRefuelNow;
    }
}
