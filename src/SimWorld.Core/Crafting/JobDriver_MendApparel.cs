using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Crafting
{
    /// <summary>
    /// Mends a worn piece the pawn has on (backlog item 34, <see cref="Mending"/>): walks to the material stack
    /// (target B), picks up the job's count, walks to the bench that makes the piece (target A), works the mend,
    /// then spends the material and makes the piece whole a quality step lower. The piece is chosen when the work
    /// starts (<see cref="Mending.PieceToMend"/>), not carried on the job, so a job rebuilt after a load needs no
    /// reference to something worn. Interrupted, the material in hand is put down by the job tracker like any
    /// other carry, never lost. Work goes at the pace the bench's own recipe for the piece is worked at
    /// (<see cref="JobDriver_DoBill.WorkSpeedFor"/>), and teaches its skill as a bill does.
    /// </summary>
    public sealed class JobDriver_MendApparel : JobDriver
    {
        /// <summary>Skill xp per tick of mending; a bill's rate is not sourced either, the test asserts only
        /// that mending is work done at the bench.</summary>
        public const float MendXpPerTick = 0.05f;

        private float workDone;

        public override bool TryMakePreToilReservations()
        {
            Map.Map? map = pawn.Map;
            return map != null && map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A))
                && map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.B));
        }

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Reserve.Reserve(TargetIndex.A);
            yield return Toils_Reserve.Reserve(TargetIndex.B);
            yield return Toils_Haul.GotoThingToCarry(TargetIndex.B, PathEndMode.ClosestTouch);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B, _ => job.count);

            Toil gotoBench = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            gotoBench.FailOn(() => pawn.carryTracker.CarriedThing == null);
            yield return gotoBench;

            ThingWithComps? piece = null;
            RecipeDef? recipe = null;
            float workNeeded = 0f;
            var work = new Toil { defaultCompleteMode = ToilCompleteMode.Never };
            work.FailOnDespawnedOrNull(TargetIndex.A);
            work.FailOn(() => work.Job.GetTarget(TargetIndex.A).Thing is Thing bench && !PoweredBench.UsableNow(bench));
            work.initAction = () =>
            {
                workDone = 0f;
                Thing bench = work.Job.GetTarget(TargetIndex.A).Thing!;
                Thing? carried = pawn.carryTracker.CarriedThing;
                piece = carried == null ? null : Mending.PieceToMend(pawn, bench, carried.def);
                recipe = piece == null ? null : Mending.RecipeFor(bench, piece.def);
                // What was carried is spent whole. A day's wear on the walk can add a unit to the count; the patch
                // is not refused for it.
                if (piece == null || recipe == null)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                workNeeded = Mending.WorkAmount(piece, recipe);
            };
            work.tickAction = () =>
            {
                if (piece == null || recipe == null) return;
                if (!pawn.apparel.IsWorn(piece) || pawn.carryTracker.CarriedThing == null)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                if (recipe.workSkill != null) pawn.skills?.GetSkill(recipe.workSkill)?.Learn(MendXpPerTick);
                workDone += JobDriver_DoBill.BaseWorkPerTick * JobDriver_DoBill.WorkSpeedFor(pawn, recipe);
                if (workDone < workNeeded) return;

                pawn.carryTracker.DestroyCarriedThing();
                Mending.Mend(piece);
                work.actor.ReadyForNextToil();
            };
            yield return work;
        }
    }
}
