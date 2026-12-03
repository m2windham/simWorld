using System;
using System.Collections.Generic;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// Carries one item stack to a stockpile cell and merges or drops it there (RimWorld:
    /// <c>RimWorld.JobDriver_HaulToCell</c>). Target A is the item — and, once picked up, the Thing in the
    /// hauler's hands — target B the destination cell.
    /// <para/>
    /// <b>Carried in the hands, through <see cref="Toils_Haul"/>.</b> Pickup puts the load in the pawn's
    /// <see cref="Pawns.Pawn_CarryTracker"/> (<see cref="Toils_Haul.StartCarryThing"/>): the whole stack travels
    /// as the very Thing it is, and part of a stack is split off into a Thing of its own. So whatever ends the
    /// job before delivery — the hauler downed, killed, drafted, called to something more urgent — the load is
    /// put down at the hauler's feet by <see cref="Pawn_JobTracker.EndCurrentJob"/>, a save taken mid-carry
    /// keeps it in the hauler's hands, and wood on its way to the pile counts as wood the settlement has
    /// (<see cref="Building.WoodStock.Held"/> reads the hands). This driver used to keep its own off-map field,
    /// and a split-off count lived only as a number on the job: an interrupted partial haul deleted it.
    /// <para/>
    /// Delivery (<see cref="Toils_Haul.TryPlaceCarriedThing"/>) merges onto a stack already on the cell up to
    /// its stack limit and no further — that stack may have grown while the hauler walked — and anything that
    /// did not fit stays in hand, to be put down at the hauler's feet when the job ends.
    /// </summary>
    public sealed class JobDriver_HaulToCell : JobDriver
    {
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

            yield return Toils_Haul.GotoThingToCarry(TargetIndex.A, PathEndMode.ClosestTouch);

            // As much as the destination can take right now, read at pickup rather than when the job was given:
            // a stack that has grown since leaves less room, and no room ends the job with nothing picked up.
            yield return Toils_Haul.StartCarryThing(TargetIndex.A, thing =>
                Math.Min(thing.stackCount, HaulAIUtility.CapacityAt(pawn.Map!, job.GetTarget(TargetIndex.B).Cell, thing.def)));

            Toil carryToCell = Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);
            carryToCell.FailOn(() => !Toils_Haul.IsCarryingTarget(pawn, job, TargetIndex.A));
            yield return carryToCell;

            yield return Toils_General.Do(() =>
            {
                if (!Toils_Haul.IsCarryingTarget(pawn, job, TargetIndex.A))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                Toils_Haul.TryPlaceCarriedThing(pawn, job.GetTarget(TargetIndex.B).Cell);
            });
        }
    }
}
