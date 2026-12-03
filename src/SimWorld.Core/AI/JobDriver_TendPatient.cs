using System;
using System.Collections.Generic;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// Walks to a patient and tends their most urgent hediff, carrying medicine there first when
    /// <see cref="WorkGiver_Tend"/> found any (RimWorld: a trim of <c>RimWorld.JobDriver_TendPatient</c> —
    /// RimWorld's own driver carries medicine through <c>Pawn_InventoryTracker</c> and can loop back for more
    /// mid-visit; this port has no general inventory, so target B is carried in the doctor's hands through
    /// <see cref="Toils_Haul"/>, as every haul is, and one unit is spent per visit rather than RimWorld's
    /// variable <c>Medicine.GetMedicineCountToFullyHeal</c> amount). Medicine the tend did not spend — the
    /// patient had nothing left to treat, died, or the doctor was pulled away — is put down at the doctor's
    /// feet when the job ends, for a hauler to take back to stock; a save taken mid-carry keeps it in hand.
    /// It used to sit in a field of this driver, so a tend that found nothing to treat, or a save on the way,
    /// lost the unit. Quality itself comes from
    /// <see cref="TendUtility.CalculateBaseTendQuality"/> — doctor skill, medicine potency and the patient's
    /// own bed, all folded in exactly once, at the moment the tend actually lands.
    /// </summary>
    public sealed class JobDriver_TendPatient : JobDriver
    {
        /// <summary>Not RimWorld-sourced; a short, arbitrary interaction beat, matching <see cref="JobDriver_Warden_Feed"/>'s own.</summary>
        public const int TendDurationTicks = 200;

        /// <summary>Units of medicine one tend spends, whatever the stack size or the patient's actual wounds
        /// call for — this port's own flat simplification (see this class's own doc).</summary>
        public const int MedicinePerTend = 1;

        /// <summary>How many doctors may each claim <see cref="MedicinePerTend"/> from one stack of medicine at once
        /// (RimWorld's <c>JobDriver_TendPatient</c> reserves its medicine count with ten claimants, as recalled
        /// from the decompile, not checked from here). It used to claim the whole stack, so after a raid one
        /// doctor walking to the pile left every other doctor to tend without medicine while it sat in store.</summary>
        public const int MedicineMaxClaimants = 10;

        /// <summary>Medicine experience for tending a humanlike patient, and an animal (RimWorld:
        /// <c>Toils_Tend.FinalizeTend</c>, 500 and 175 as recalled from the decompile, not checked from here).
        /// Without it a doctor never got better at doctoring, and a settlement that hands its tending to its
        /// healers (<see cref="HealerUtility"/>) could not grow them.</summary>
        public const float TendXpHumanlike = 500f;

        /// <inheritdoc cref="TendXpHumanlike"/>
        public const float TendXpAnimal = 175f;

        /// <summary>The share of <see cref="TendXpHumanlike"/> a tend without medicine teaches. RimWorld scales tend
        /// experience by the medicine used and gives less with none; its exact factors were not sourced here, so
        /// this is the port's own half, pinned by a test only as "less than with medicine".</summary>
        public const float NoMedicineXpFactor = 0.5f;

        /// <summary>The Medicine experience one landed tend of <paramref name="patient"/> teaches.</summary>
        public static float TendXp(Pawn patient, bool withMedicine) =>
            (patient.RaceProps.Humanlike ? TendXpHumanlike : TendXpAnimal) * (withMedicine ? 1f : NoMedicineXpFactor);

        public override bool TryMakePreToilReservations()
        {
            if (pawn.Map == null) return false;
            if (!pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A))) return false;
            LocalTargetInfo medicineTarget = job.GetTarget(TargetIndex.B);
            if (medicineTarget.HasThing && !pawn.Map.reservationManager.CanReserve(pawn, medicineTarget, MedicineMaxClaimants, MedicinePerTend)) return false;
            return true;
        }

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Reserve.Reserve(TargetIndex.A);

            bool hasMedicine = job.GetTarget(TargetIndex.B).HasThing;
            if (hasMedicine)
            {
                yield return Toils_Reserve.Reserve(TargetIndex.B, MedicineMaxClaimants, MedicinePerTend);

                yield return Toils_Haul.GotoThingToCarry(TargetIndex.B, PathEndMode.ClosestTouch);
                yield return Toils_Haul.StartCarryThing(TargetIndex.B, medicine => Math.Min(medicine.stackCount, MedicinePerTend));
            }

            Toil gotoPatient = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            gotoPatient.FailOnDespawnedOrNull(TargetIndex.A);
            yield return gotoPatient;

            Toil tend = Toils_General.Wait(TendDurationTicks);
            tend.FailOnDespawnedOrNull(TargetIndex.A);
            yield return tend;

            yield return Toils_General.Do(() =>
            {
                if (!(job.GetTarget(TargetIndex.A).Thing is Pawn patient) || patient.Destroyed || !patient.Spawned || patient.Dead) return;
                // What is in hand is the medicine this job picked up, and only that: TendUtility spends it when
                // the tend lands, and anything it does not spend is put down when this job ends.
                Thing? medicine = Toils_Haul.IsCarryingTarget(pawn, job, TargetIndex.B) ? pawn.carryTracker.CarriedThing : null;
                bool withMedicine = medicine != null;
                if (TendUtility.DoTendWithMedicine(pawn, patient, medicine).Count > 0)
                {
                    pawn.skills?.Learn(Work.SkillDefOf.Medicine, TendXp(patient, withMedicine));
                }
            });
        }
    }
}
