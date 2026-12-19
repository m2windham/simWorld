using System.Collections.Generic;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// Carries a meal's worth of food to a downed prisoner or patient and feeds them directly (RimWorld: a trim of
    /// <c>RimWorld.JobDriver_FeedPatient</c> — this driver does not carry through
    /// <see cref="SimWorld.Pawns.Pawn_CarryTracker"/>, so "carrying" is modelled abstractly: the pawn visits the
    /// food, then the prisoner, and the food's stack simply drops at the end rather than visibly following the
    /// pawn in between). Target A is the food, target B the prisoner.
    /// </summary>
    public sealed class JobDriver_Warden_Feed : JobDriver
    {
        /// <summary>Not RimWorld-sourced; a short, arbitrary interaction beat, matching <see cref="JobDriver_Ingest"/>'s own.</summary>
        public const int FeedDurationTicks = 200;

        public override bool TryMakePreToilReservations()
        {
            if (pawn.Map == null) return false;
            return pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A))
                && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.B));
        }

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Reserve.Reserve(TargetIndex.A);
            yield return Toils_Reserve.Reserve(TargetIndex.B);

            Toil gotoFood = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            gotoFood.FailOnDespawnedOrNull(TargetIndex.B);
            yield return gotoFood;

            Toil gotoPrisoner = Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            gotoPrisoner.FailOnDespawnedOrNull(TargetIndex.A);
            yield return gotoPrisoner;

            Toil feed = Toils_General.Wait(FeedDurationTicks);
            feed.FailOnDespawnedOrNull(TargetIndex.A);
            feed.FailOnDespawnedOrNull(TargetIndex.B);
            yield return feed;

            yield return Toils_General.Do(() =>
            {
                Thing? food = job.GetTarget(TargetIndex.A).Thing;
                if (!(job.GetTarget(TargetIndex.B).Thing is Pawn prisoner) || prisoner.Destroyed || !prisoner.Spawned) return;
                if (food == null || food.Destroyed) return;
                // A whole meal's worth, not one unit (backlog item 45). One unit of raw food is 0.05
                // nutrition, so a bedridden patient fed one at a time got a mouthful a visit and spent much of
                // their recovery hungry; the self-feeding driver had the same fault and the same fix
                // (FoodUtility.WillIngestStackCountOf, RimWorld's own count).
                int count = SimWorld.Crafting.FoodUtility.WillIngestStackCountOf(prisoner, food.def);
                if (count > food.stackCount) count = food.stackCount;
                // A baby given a meal takes a baby's share and the rest stays beside it as leftovers (FeedingPortion).
                FeedingPortion.EatServing(prisoner, food.def, count, prisoner.Map, prisoner.Position);
                food.stackCount -= count;
                if (food.stackCount <= 0) food.Destroy();
            });
        }
    }
}
