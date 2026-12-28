using System.Collections.Generic;

using SimWorld.Health;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.AI
{
    /// <summary>
    /// Sends a teenager or adult to cool a small child with wet cloths when the heat harms it (<see cref="ChildCooling"/>).
    /// Emergency work, so a sleeping parent gets up for it, as for a child in the cold
    /// (<see cref="WorkGiver_KeepChildWarm"/>), whose rules this keeps: kin go as soon as the heat harms the child,
    /// anyone else once it already shows heatstroke; one grown-up to a child; a hungry one eats first when there is
    /// food. An exhausted one is not sent, so the work passes to somebody rested.
    /// <para/>
    /// Not a carry. <see cref="WorkGiver_RescueDowned"/> and <see cref="BabySafetyUtility"/> still take the child to a
    /// cooler bed when there is one, which ends the cooling; this is what is left when every bed is as hot.
    /// </summary>
    public sealed class WorkGiver_CoolChild : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool ShouldSkip(Pawn pawn, bool forced = false) => Hungry(pawn) || Exhausted(pawn);

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (KeptCloseUtility.IsWard(pawns[i])) yield return pawns[i];
            }
        }

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            if (!(thing is Pawn ward) || !KeptCloseUtility.IsWard(ward) || !KeptCloseUtility.CanKeep(pawn, ward)) return false;
            if (Hungry(pawn) || Exhausted(pawn)) return false;
            if (!ChildCooling.IsInHarmfulHeat(ward)) return false;
            if (ChildCooling.SomeoneElseCools(ward, pawn)) return false;
            if (!KeptCloseUtility.IsKin(pawn, ward)
                && !TemperatureInjuryUtility.HasTemperatureInjury(ward, TemperatureInjuryStage.Minor)) return false;
            return Reachability.CanReach(pawn, ward, PathEndMode);
        }

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            thing is Pawn ? new Job(ChildCoolingDefOf.CoolChild, thing) : null;

        /// <summary>Hungry or worse with food to go and eat (as <see cref="WorkGiver_KeepChildWarm"/>).</summary>
        private static bool Hungry(Pawn pawn) =>
            pawn.needs?.food != null && pawn.needs.food.CurCategory != HungerCategory.Fed
            && JobGiver_GetFood.BestFoodFor(pawn) != null;

        /// <summary>Too tired to sit up with a child: somebody else takes a turn.</summary>
        private static bool Exhausted(Pawn pawn) =>
            pawn.needs?.rest != null && pawn.needs.rest.CurCategory == RestCategory.Exhausted;
    }

    /// <summary>
    /// Goes to the child (target A) and keeps it wet and fanned for up to <see cref="HoldTicks"/>, awake, then lets the
    /// think tree decide again. Ends early when the child is moved, dies or is out of harmful heat. Reserves nothing,
    /// so a rescuer can still carry the child to a cooler bed.
    /// </summary>
    public sealed class JobDriver_CoolChild : JobDriver
    {
        /// <summary>One hour at a time, as keeping a child warm (<see cref="JobDriver_KeepChildWarm.HoldTicks"/>).</summary>
        public const int HoldTicks = JobDriver_KeepChildWarm.HoldTicks;

        private const int CheckIntervalTicks = 60;

        /// <summary>True while the grown-up is at the child's side. A driver is rebuilt after a load and walks back
        /// to the child first, so this needs no saving.</summary>
        public bool Cooling { get; private set; }

        public override IEnumerable<Toil> MakeNewToils()
        {
            Toil go = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            go.FailOn(NoLongerNeeded);
            yield return go;

            var cool = new Toil { defaultCompleteMode = ToilCompleteMode.Delay, defaultDuration = HoldTicks };
            cool.initAction = () =>
            {
                Cooling = true;
                pawn.Asleep = false;
            };
            cool.tickAction = () =>
            {
                if (pawn.IsHashIntervalTick(CheckIntervalTicks) && NoLongerNeeded()) EndJobWith(JobCondition.Succeeded);
            };
            cool.FailOnDespawnedOrNull(TargetIndex.A);
            cool.FailOn(() => !(job.GetTarget(TargetIndex.A).Thing is Pawn ward)
                || (ward.Position - pawn.Position).LengthHorizontalSquared > 2);
            yield return cool;
        }

        private bool NoLongerNeeded() =>
            !(job.GetTarget(TargetIndex.A).Thing is Pawn ward) || !KeptCloseUtility.IsWard(ward)
            || !ChildCooling.IsInHarmfulHeat(ward);

        public override void Notify_Ending()
        {
            Cooling = false;
        }
    }
}
