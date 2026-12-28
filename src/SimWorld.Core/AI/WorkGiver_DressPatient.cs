using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.AI
{
    /// <summary>
    /// Brings a sound piece of clothing to a downed citizen whose own is worn out, and dresses them (backlog item 48).
    /// Doctor work, below rescue: carers already feed and tend the bedridden, and this is the same kind of care.
    ///
    /// <para/><b>Why.</b> <see cref="JobGiver_OptimizeApparel"/> has each citizen walk to a spare and change, which a
    /// downed citizen cannot do. In 600-day runs the only ragged clothes left in a town were on one person: a
    /// six-year-old paralysed by a gunshot to the spine, who wore the same shirt and trousers to rags over six months
    /// while sound ones lay in the stores. Families and carers have always dressed the bedridden, so somebody does
    /// here.
    ///
    /// <para/><b>RimWorld</b> has no such job: its colonists in bed keep what they had on, and the player can strip
    /// and re-dress them by hand. This port has no player at that scale, so the carer does it. Scored with RimWorld's
    /// own <see cref="JobGiver_OptimizeApparel.ApparelScoreGain"/> as the patient would weigh it, so a carer brings
    /// exactly what the patient would have walked to fetch for themselves.
    /// </summary>
    public sealed class WorkGiver_DressPatient : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++) yield return pawns[i];
        }

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            if (!(thing is Pawn patient) || !NeedsDressing(pawn, patient)) return false;
            if (FindClothesFor(pawn, patient) == null) return false;
            if (!Reachability.CanReach(pawn, patient, PathEndMode)) return false;
            return pawn.Map!.reservationManager.CanReserve(pawn, patient);
        }

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            if (!(thing is Pawn patient)) return null;
            ThingWithComps? clothes = FindClothesFor(pawn, patient);
            return clothes != null ? new Job(DressPatientJobDefOf.DressPatient, patient, clothes) : null;
        }

        /// <summary>A downed humanlike of the carer's own faction (never a prisoner: their keepers are wardens,
        /// not family) wearing at least one piece worn past <see cref="ApparelWear.WornFraction"/>.</summary>
        public static bool NeedsDressing(Pawn carer, Pawn patient)
        {
            if (ReferenceEquals(patient, carer) || !patient.RaceProps.Humanlike || patient.apparel == null) return false;
            if (patient.Dead || !patient.Downed || !patient.Spawned || patient.Map != carer.Map) return false;
            if (carer.faction == null || !ReferenceEquals(patient.faction, carer.faction)) return false;
            if (CaptureUtility.FindHostFaction(patient) != null) return false;
            IReadOnlyList<ThingWithComps> worn = patient.apparel.WornApparel;
            for (int i = 0; i < worn.Count; i++)
            {
                if (ApparelWear.IsWorn(worn[i])) return true;
            }
            return false;
        }

        /// <summary>The sound, unclaimed, reachable spare that would do the patient the most good, if any piece is
        /// worth the change by <see cref="JobGiver_OptimizeApparel.ApparelScoreGain"/>. Only a piece that replaces
        /// something worn: a carer swaps out rags, they do not add a coat the patient never asked for.</summary>
        public static ThingWithComps? FindClothesFor(Pawn carer, Pawn patient)
        {
            Map.Map? map = carer.Map;
            if (map == null) return null;
            ThingWithComps? best = null;
            float bestGain = JobGiver_OptimizeApparel.MinScoreGainToCare;
            IReadOnlyList<Thing> items = map.listerThings.ThingsInGroup(ThingRequestGroup.Item);
            for (int i = 0; i < items.Count; i++)
            {
                if (!(items[i] is ThingWithComps spare) || !spare.def.IsApparel || !spare.Spawned) continue;
                if (ApparelWear.IsWorn(spare) || !ReplacesWorn(patient, spare)) continue;
                float gain = JobGiver_OptimizeApparel.ApparelScoreGain(patient, spare);
                if (gain < bestGain) continue;
                if (!map.reservationManager.CanReserve(carer, spare)) continue;
                if (!Reachability.CanReach(carer, spare, PathEndMode.ClosestTouch)) continue;
                best = spare;
                bestGain = gain;
            }
            return best;
        }

        private static bool ReplacesWorn(Pawn patient, ThingWithComps spare)
        {
            IReadOnlyList<ThingWithComps> worn = patient.apparel.WornApparel;
            for (int i = 0; i < worn.Count; i++)
            {
                ApparelProperties? props = worn[i].def.apparel;
                if (props != null && props.ConflictsWith(spare.def.apparel!) && ApparelWear.IsWorn(worn[i])) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Fetches the clothes (target B), carries them to the patient (target A), takes a while helping them change
    /// (<see cref="DressDurationTicks"/>), then dresses them. Worn-out pieces taken off are cut up for rags, as
    /// <see cref="JobDriver_Wear"/> does; anything sound comes off onto the floor beside them.
    /// </summary>
    public sealed class JobDriver_DressPatient : JobDriver
    {
        /// <summary>Five times a pawn's own <see cref="JobDriver_Wear.WearDurationTicks"/>: dressing somebody who
        /// cannot move means lifting and turning them. This port's own figure; tests pin "takes time, ends dressed".</summary>
        public const int DressDurationTicks = JobDriver_Wear.WearDurationTicks * 5;

        public override bool TryMakePreToilReservations() =>
            pawn.Map != null
            && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A))
            && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.B));

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Reserve.Reserve(TargetIndex.A);
            yield return Toils_Reserve.Reserve(TargetIndex.B);

            Toil gotoClothes = Toils_Haul.GotoThingToCarry(TargetIndex.B, PathEndMode.ClosestTouch);
            gotoClothes.FailOn(PatientNoLongerNeedsIt);
            yield return gotoClothes;
            yield return Toils_Haul.StartCarryThing(TargetIndex.B, _ => 1);

            Toil gotoPatient = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            gotoPatient.FailOn(PatientNoLongerNeedsIt);
            yield return gotoPatient;

            Toil dress = Toils_General.Wait(DressDurationTicks);
            dress.FailOn(PatientNoLongerNeedsIt);
            yield return dress;

            yield return Toils_General.Do(() =>
            {
                if (PatientNoLongerNeedsIt() || !(job.GetTarget(TargetIndex.A).Thing is Pawn patient)) return;
                if (!Toils_Haul.IsCarryingTarget(pawn, job, TargetIndex.B)) return;
                Map.Map map = patient.Map!;
                // Put down beside the patient and lifted straight onto them: the carry tracker gives the piece back
                // only by setting it down, and a piece of clothing never merges into a stack on that cell.
                if (!pawn.carryTracker.TryDropCarriedThing(patient.Position, out Thing? dropped)) return;
                if (!(dropped is ThingWithComps clothes) || !clothes.Spawned) return;
                clothes.DeSpawn();
                JobDriver_Wear.DropConflicting(patient, clothes, map);
                patient.apparel.Wear(clothes);
            });
        }

        private bool PatientNoLongerNeedsIt() =>
            !(job.GetTarget(TargetIndex.A).Thing is Pawn patient)
            || (!WorkGiver_DressPatient.NeedsDressing(pawn, patient) && !WorkGiver_DressBaby.NeedsWrapping(pawn, patient));
    }

    /// <summary>The dress-a-patient job. Its own class (CLAUDE.md); bound from <c>JobDefs_DressPatient.xml</c>.</summary>
    [DefOf]
    public static class DressPatientJobDefOf
    {
        public static JobDef DressPatient = null!;
    }
}
