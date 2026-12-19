using System.Collections.Generic;
using SimWorld.Health;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.AI
{
    /// <summary>
    /// Sends a clothed teenager or adult to keep a small child warm, when the child is in cold that harms it
    /// (<see cref="KeptCloseUtility"/>). Emergency work, so a sleeping parent gets up for it as a doctor gets up
    /// for the bleeding (<see cref="JobDriver_LayDown"/>).
    /// <para/>
    /// Kin first: a parent or someone of the child's household goes as soon as the child is in harmful cold. Anyone
    /// else goes only once the child already shows hypothermia, so the family has had its chance. One keeper to a
    /// child, because a second set of clothes is no warmer. A hungry keeper eats first, and the giver skips one who
    /// wears nothing warm, since holding a child naked adds no warmth here.
    /// <para/>
    /// Not a carry. The child stays where it lies, and <see cref="WorkGiver_RescueDowned"/> still takes it to a
    /// warmer bed when there is one, which ends the keeping. This is what is left when no warmer place exists.
    /// </summary>
    public sealed class WorkGiver_KeepChildWarm : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool ShouldSkip(Pawn pawn, bool forced = false) =>
            KeptCloseUtility.WornColdInsulation(pawn) <= 0f || Hungry(pawn);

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
            if (Hungry(pawn)) return false;
            float warmth = KeptCloseUtility.WornColdInsulation(pawn);
            if (warmth <= 0f) return false;
            if (!KeptCloseUtility.IsInHarmfulCold(ward, 0f)) return false;
            if (KeptCloseUtility.SomeoneElseKeeps(ward, pawn)) return false;
            // A parent asleep beside it in its bed already keeps it as warm as this keeper could.
            if (KeptCloseUtility.WarmthFromKeeper(ward) >= warmth) return false;
            if (!KeptCloseUtility.IsKin(pawn, ward)
                && !TemperatureInjuryUtility.HasTemperatureInjury(ward, TemperatureInjuryStage.Minor)) return false;
            return Reachability.CanReach(pawn, ward, PathEndMode);
        }

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            thing is Pawn ? new Job(KeptCloseDefOf.KeepChildWarm, thing) : null;

        /// <summary>
        /// Hungry or worse with food to go and eat: a keeper eats before it settles down with a child. A keeper with
        /// nothing to eat keeps the child warm hungry, as any parent in a famine would.
        /// <para/>
        /// Backlog 94 and 122: in the Dec 12 soak on seed 99 all three cold snaps that killed small children (12 on
        /// militarist day 300, 5 babies on hands-off day 416, 24 on trader day 534) struck towns whose stores were
        /// empty. Every adult was hungry, so every adult was skipped as a keeper, waiting to eat food that did not
        /// exist, while the children froze.
        /// </summary>
        private static bool Hungry(Pawn pawn) =>
            pawn.needs?.food != null && pawn.needs.food.CurCategory != HungerCategory.Fed
            && JobGiver_GetFood.BestFoodFor(pawn) != null;
    }

    /// <summary>
    /// Goes to the child (target A) and keeps it close for up to <see cref="HoldTicks"/>, sleeping beside it when
    /// tired or at night, then lets the think tree decide again. Ends early when the child is moved, dies or is
    /// out of harmful cold. Reserves nothing, so a rescuer can still carry the child to a warmer bed.
    /// </summary>
    public sealed class JobDriver_KeepChildWarm : JobDriver
    {
        /// <summary>One hour at a time, then the think tree decides again: a fire, a hungry stomach or a warmer
        /// bed may have come up in the meantime. This port's own figure, not sourced.</summary>
        public const int HoldTicks = 2500;

        /// <summary>How often the hold checks whether the child still needs it.</summary>
        private const int CheckIntervalTicks = 60;

        /// <summary>True while the keeper is at the child's side, holding it. A driver is rebuilt after a load and
        /// walks back to the child first, so this needs no saving.</summary>
        public bool Holding { get; private set; }

        public override IEnumerable<Toil> MakeNewToils()
        {
            Toil go = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            go.FailOn(NoLongerNeeded);
            yield return go;

            var hold = new Toil { defaultCompleteMode = ToilCompleteMode.Delay, defaultDuration = HoldTicks };
            hold.initAction = () =>
            {
                Holding = true;
                if (pawn.needs.rest != null) pawn.needs.rest.lastRestEffectiveness = 1f;
            };
            hold.tickAction = () =>
            {
                pawn.Asleep = WantsSleep(pawn);
                if (pawn.IsHashIntervalTick(CheckIntervalTicks) && NoLongerNeeded()) EndJobWith(JobCondition.Succeeded);
            };
            hold.FailOnDespawnedOrNull(TargetIndex.A);
            hold.FailOn(() => !(job.GetTarget(TargetIndex.A).Thing is Pawn ward)
                || (ward.Position - pawn.Position).LengthHorizontalSquared > 2);
            yield return hold;
        }

        /// <summary>The child is gone, no longer a ward, or out of harmful cold without anyone's help.</summary>
        private bool NoLongerNeeded() =>
            !(job.GetTarget(TargetIndex.A).Thing is Pawn ward) || !KeptCloseUtility.IsWard(ward)
            || !KeptCloseUtility.IsInHarmfulCold(ward, 0f);

        /// <summary>Asleep beside the child when tired, or at night until rested, as a parent sleeps with an infant.</summary>
        private static bool WantsSleep(Pawn pawn)
        {
            Need_Rest? rest = pawn.needs.rest;
            if (rest == null || rest.CurLevel >= 0.999f) return false;
            return rest.CurCategory != RestCategory.Rested || ThinkNode_ConditionalTired.IsSleepHour();
        }

        public override void Notify_Ending()
        {
            Holding = false;
            pawn.Asleep = false;
        }
    }
}
