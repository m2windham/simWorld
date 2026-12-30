using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.Health
{
    /// <summary>
    /// The settlement's medical knowledge, read where care is decided: every <see cref="MedicalAdvanceDef"/> whose
    /// research is finished, combined (factors multiply, offsets add). Stateless: each question re-reads the
    /// research manager, so a project finished this tick counts at once and a save needs nothing of its own.
    ///
    /// <para/><b>Whose knowledge.</b> Research is the civilization's (<c>Sim.Find.ResearchManager</c>), and it is
    /// applied by whoever does the caring: a tend's quality and the dressing's antisepsis travel with the tend
    /// itself, so a captured raider tended by the town's doctor benefits and a raider bleeding on the field does
    /// not. Vaccination is the one advance that belongs to a body rather than a treatment, so it reaches the
    /// settlement's own people only (<see cref="PawnUtility.IsColonist"/>).
    /// </summary>
    public static class MedicalPractice
    {
        /// <summary>The highest ceiling knowledge may raise a tend to; a tend quality is a fraction.</summary>
        public const float MaxTendQuality = 1f;

        private static bool Known(MedicalAdvanceDef def) =>
            def.research != null && Sim.Find.ResearchManager.IsFinished(def.research);

        private static IReadOnlyList<MedicalAdvanceDef> Advances => DefDatabase<MedicalAdvanceDef>.AllDefsListForReading;

        /// <summary>Product of <see cref="MedicalAdvanceDef.tendedWoundInfectionFactor"/> over every known advance.</summary>
        public static float TendedWoundInfectionFactor()
        {
            float f = 1f;
            IReadOnlyList<MedicalAdvanceDef> all = Advances;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].tendedWoundInfectionFactor != 1f && Known(all[i])) f *= all[i].tendedWoundInfectionFactor;
            }
            return f;
        }

        /// <summary>
        /// How much a tend of a wound infection slows it, against RimWorld's own tend (backlog 65): before
        /// anything better than washing, draining and dressing is known, half
        /// (<see cref="HealthTuning.PreModernInfectionTreatmentFactor"/>); raised by each known
        /// <see cref="MedicalAdvanceDef.tendedInfectionTreatmentFactor"/>; never past RimWorld's 1. Before
        /// antiseptics the body had to win the race itself, and it often lost: this is what makes an infected
        /// wound a real killer in the early ages and a manageable one once carbolic is known.
        /// </summary>
        public static float InfectionTreatmentFactor()
        {
            float f = HealthTuning.PreModernInfectionTreatmentFactor;
            IReadOnlyList<MedicalAdvanceDef> all = Advances;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].tendedInfectionTreatmentFactor != 1f && Known(all[i])) f *= all[i].tendedInfectionTreatmentFactor;
            }
            return f > 1f ? 1f : f;
        }

        /// <summary>The factor a tend given now puts on <paramref name="def"/>'s tended severity change: the
        /// infection treatment line for a wound infection, 1 for everything else.</summary>
        public static float TendedSeverityFactor(HediffDef def) =>
            ReferenceEquals(def, HediffDefOf.WoundInfection) ? InfectionTreatmentFactor() : 1f;

        /// <summary>
        /// How often an outbreak of <paramref name="disease"/> strikes, against a civilization that knows nothing
        /// (backlog 21): the product of <see cref="MedicalAdvanceDef.outbreakChanceFactor"/> over every known
        /// advance that lists it. Prevention only: it never touches how ill a citizen who does catch it gets.
        /// Read by <see cref="Director.StorytellerComp_Disease"/> for both how often disease comes and which one.
        /// </summary>
        public static float OutbreakChanceFactor(HediffDef? disease)
        {
            if (disease == null) return 1f;
            float f = 1f;
            IReadOnlyList<MedicalAdvanceDef> all = Advances;
            for (int i = 0; i < all.Count; i++)
            {
                MedicalAdvanceDef a = all[i];
                if (a.outbreakChanceFactor != 1f && a.outbreakAgainst.Contains(disease) && Known(a)) f *= a.outbreakChanceFactor;
            }
            return f;
        }

        /// <summary>Product of <see cref="MedicalAdvanceDef.maternalDeathFactor"/> over every known advance
        /// (backlog 20). Read by <see cref="Pawns.ChildbirthRisk"/>.</summary>
        public static float MaternalDeathFactor()
        {
            float f = 1f;
            IReadOnlyList<MedicalAdvanceDef> all = Advances;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].maternalDeathFactor != 1f && Known(all[i])) f *= all[i].maternalDeathFactor;
            }
            return f;
        }

        /// <summary>Product of <see cref="MedicalAdvanceDef.stillbirthFactor"/> over every known advance
        /// (backlog 20). Read by <see cref="Pawns.ChildbirthRisk"/>.</summary>
        public static float StillbirthFactor()
        {
            float f = 1f;
            IReadOnlyList<MedicalAdvanceDef> all = Advances;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].stillbirthFactor != 1f && Known(all[i])) f *= all[i].stillbirthFactor;
            }
            return f;
        }

        /// <summary>Sum of <see cref="MedicalAdvanceDef.tendQualityOffset"/> over every known advance.</summary>
        public static float TendQualityOffset()
        {
            float o = 0f;
            IReadOnlyList<MedicalAdvanceDef> all = Advances;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].tendQualityOffset != 0f && Known(all[i])) o += all[i].tendQualityOffset;
            }
            return o;
        }

        /// <summary>Sum of <see cref="MedicalAdvanceDef.tendQualityMaxOffset"/> over every known advance.</summary>
        public static float TendQualityMaxOffset()
        {
            float o = 0f;
            IReadOnlyList<MedicalAdvanceDef> all = Advances;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].tendQualityMaxOffset != 0f && Known(all[i])) o += all[i].tendQualityMaxOffset;
            }
            return o;
        }

        /// <summary>A medicine's own ceiling (or the bare-handed one) raised by what the settlement knows, never past
        /// <see cref="MaxTendQuality"/> and never below the medicine's own.</summary>
        public static float RaisedTendQualityMax(float medicineQualityMax)
        {
            float raised = medicineQualityMax + TendQualityMaxOffset();
            if (raised > MaxTendQuality) raised = MaxTendQuality;
            return raised < medicineQualityMax ? medicineQualityMax : raised;
        }

        /// <summary>Product of <see cref="MedicalAdvanceDef.bonePermanentInjuryFactor"/> over every known advance.</summary>
        public static float BonePermanentInjuryFactor()
        {
            float f = 1f;
            IReadOnlyList<MedicalAdvanceDef> all = Advances;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].bonePermanentInjuryFactor != 1f && Known(all[i])) f *= all[i].bonePermanentInjuryFactor;
            }
            return f;
        }

        /// <summary>Product of <see cref="MedicalAdvanceDef.surgerySuccessFactor"/> over every known advance.</summary>
        public static float SurgerySuccessFactor()
        {
            float f = 1f;
            IReadOnlyList<MedicalAdvanceDef> all = Advances;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].surgerySuccessFactor != 1f && Known(all[i])) f *= all[i].surgerySuccessFactor;
            }
            return f;
        }

        /// <summary>Whether the settlement keeps its sick in a ward: any known advance gives a ward bed something.</summary>
        public static bool KeepsWards()
        {
            IReadOnlyList<MedicalAdvanceDef> all = Advances;
            for (int i = 0; i < all.Count; i++)
            {
                if ((all[i].wardTendQualityOffset != 0f || all[i].wardImmunityFactor != 1f) && Known(all[i])) return true;
            }
            return false;
        }

        /// <summary>A ward bed: a bed in no household's house. Only meaningful once <see cref="KeepsWards"/>.</summary>
        public static bool IsWardBed(Thing? bed) => bed != null && bed.Spawned && Building.DwellingUtility.DwellingOfBed(bed) == null;

        /// <summary>Sum of <see cref="MedicalAdvanceDef.wardTendQualityOffset"/> for a patient in a ward bed; 0 otherwise.</summary>
        public static float WardTendQualityOffset(Pawn? patient)
        {
            if (patient == null || !IsWardBed(patient.CurrentBed())) return 0f;
            float o = 0f;
            IReadOnlyList<MedicalAdvanceDef> all = Advances;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].wardTendQualityOffset != 0f && Known(all[i])) o += all[i].wardTendQualityOffset;
            }
            return o;
        }

        /// <summary>
        /// The factor knowledge puts on <paramref name="pawn"/>'s immunity gain against <paramref name="disease"/>
        /// while sick: antibiotics on a tended wound infection, vaccination against the diseases it covers (the
        /// settlement's own people only), and rest in a ward bed.
        /// </summary>
        public static float ImmunityGainFactor(Pawn pawn, HediffDef disease)
        {
            IReadOnlyList<MedicalAdvanceDef> all = Advances;
            if (all.Count == 0) return 1f;

            float f = 1f;
            bool? infectionTended = null;
            bool? colonist = null;
            bool? inWard = null;
            for (int i = 0; i < all.Count; i++)
            {
                MedicalAdvanceDef a = all[i];
                bool relevant = false;
                float factor = 1f;

                if (a.tendedInfectionImmunityFactor != 1f
                    && (ReferenceEquals(disease, HediffDefOf.WoundInfection) || a.antibioticAgainst.Contains(disease)))
                {
                    infectionTended ??= AnyTended(pawn, disease);
                    if (infectionTended.Value) { factor *= a.tendedInfectionImmunityFactor; relevant = true; }
                }
                if (a.vaccineImmunityFactor != 1f && a.vaccinatedAgainst.Contains(disease))
                {
                    colonist ??= PawnUtility.IsColonist(pawn);
                    if (colonist.Value) { factor *= a.vaccineImmunityFactor; relevant = true; }
                }
                if (a.wardImmunityFactor != 1f)
                {
                    inWard ??= IsWardBed(pawn.CurrentBed());
                    if (inWard.Value) { factor *= a.wardImmunityFactor; relevant = true; }
                }

                if (relevant && Known(a)) f *= factor;
            }
            return f;
        }

        private static bool AnyTended(Pawn pawn, HediffDef def)
        {
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (ReferenceEquals(hediffs[i].def, def) && hediffs[i].IsTended) return true;
            }
            return false;
        }
    }
}
