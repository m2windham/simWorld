using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Building
{
    /// <summary>
    /// Burying one of the settlement's own: carry the body to the grave dug for it, lay it in, and shovel the earth
    /// back (RimWorld: <c>JobDriver_BuryCorpse</c>'s place, which RimWorld 1.0 folds into
    /// <c>JobDriver_HaulToContainer</c> with the grave as the container). The carrying half is
    /// <see cref="JobDriver_HaulToContainer"/>'s, toil for toil; the filling half is this port's, because a body laid
    /// in an open pit is not yet buried, and a real burial ends with somebody shovelling the earth back in.
    /// <para/>
    /// Issued by <see cref="WorkGiver_HaulCorpses"/> whenever the best place for a body is a grave, so every burial
    /// goes through it. If the bearer is called away between laying the body in and filling the grave,
    /// <see cref="WorkGiver_FillGrave"/> sends somebody to finish.
    /// </summary>
    public sealed class JobDriver_BuryCorpse : JobDriver
    {
        public override bool TryMakePreToilReservations()
        {
            if (pawn.Map == null) return false;
            return pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A))
                && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.B));
        }

        private Building_Grave? Grave => job.GetTarget(TargetIndex.B).Thing as Building_Grave;

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Reserve.Reserve(TargetIndex.A);
            yield return Toils_Reserve.Reserve(TargetIndex.B);

            yield return Toils_Haul.GotoThingToCarry(TargetIndex.A, PathEndMode.ClosestTouch);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A, thing => thing.stackCount);

            Toil carry = Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.Touch);
            carry.FailOn(() => !Toils_Haul.IsCarryingTarget(pawn, job, TargetIndex.A));
            carry.FailOn(() =>
            {
                Building_Grave? grave = Grave;
                Thing? carried = pawn.carryTracker.CarriedThing;
                return grave == null || grave.Destroyed || carried == null || !grave.Accepts(carried);
            });
            yield return carry;

            yield return Toils_General.Do(() =>
            {
                Building_Grave? grave = Grave;
                if (grave == null || !grave.TryAcceptCarried(pawn.carryTracker)) EndJobWith(JobCondition.Incompletable);
            });

            Toil fill = Toils_General.Wait(BurialTuning.FillGraveTicks);
            fill.FailOn(() => Grave == null || Grave.Destroyed || !Grave.HasCorpse);
            yield return fill;

            yield return Toils_General.Do(() => Grave?.FillIn());
        }
    }

    /// <summary>Finishes a burial somebody left half done: a grave with a body laid in it and the earth not yet back.</summary>
    public sealed class JobDriver_FillGrave : JobDriver
    {
        public override bool TryMakePreToilReservations() =>
            pawn.Map != null && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A));

        private Building_Grave? Grave => job.GetTarget(TargetIndex.A).Thing as Building_Grave;

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Reserve.Reserve(TargetIndex.A);

            Toil go = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            go.FailOn(NothingToFill);
            yield return go;

            Toil fill = Toils_General.Wait(BurialTuning.FillGraveTicks);
            fill.FailOn(NothingToFill);
            yield return fill;

            yield return Toils_General.Do(() => Grave?.FillIn());
        }

        private bool NothingToFill() => Grave == null || Grave.Destroyed || !WorkGiver_FillGrave.NeedsFilling(Grave);
    }

    /// <summary>Sends a citizen to fill in a grave that holds a body and stands open. Hauling work, beside carrying
    /// the dead in (<c>HaulCorpses</c>), since it is the end of the same burial.</summary>
    public sealed class WorkGiver_FillGrave : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool ShouldSkip(Pawn pawn, bool forced = false) => pawn.Map == null;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            IReadOnlyList<Thing> graves = map.listerThings.ThingsOfDef(GraveDefOf.Grave);
            for (int i = 0; i < graves.Count; i++) yield return graves[i];
        }

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            if (!(thing is Building_Grave grave) || !NeedsFilling(grave)) return false;
            if (!Reachability.CanReach(pawn, grave, PathEndMode)) return false;
            return pawn.Map!.reservationManager.CanReserve(pawn, grave);
        }

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            thing is Building_Grave ? new Job(BurialJobDefOf.FillGrave, thing) : null;

        /// <summary>A standing grave with a body in it and the earth not yet back over it.</summary>
        public static bool NeedsFilling(Building_Grave grave) => grave.Spawned && !grave.Destroyed && grave.HasCorpse && !grave.IsFilled;
    }

    /// <summary>Figures for burying the dead; SimWorld's own, pinned by tests as behaviour.</summary>
    public static class BurialTuning
    {
        /// <summary>Shovelling the earth back into a grave: an hour. About two cubic metres of loose earth back into a
        /// grave dug for one, at the two or so cubic metres an hour a person moves loose soil (digging it out was the
        /// grave's construction). This port's own figure.</summary>
        public const int FillGraveTicks = GenDate.TicksPerHour;
    }

    /// <summary>The burial jobs. Their own class (CLAUDE.md); bound from <c>JobDefs_Burial.xml</c>.</summary>
    [DefOf]
    public static class BurialJobDefOf
    {
        public static JobDef BuryCorpse = null!;
        public static JobDef FillGrave = null!;
        public static JobDef LightPyre = null!;
    }
}
