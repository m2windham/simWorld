using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.AI
{
    /// <summary>
    /// The healer opens and cleans out an infection the body is losing to (backlog 67: tending after a raid).
    ///
    /// <para/><b>What was wrong.</b> Measured on four 600-day runs, the care that follows a raid is already quick
    /// and in the right hands: every wound was dressed before its infection check (median an hour), by the best
    /// healer standing, with herbal medicine always in stock, and an infected patient lay in bed four hours in five
    /// and was dressed nine hours in ten. What nobody ever did was the one thing a healer of any age does when a
    /// dressed wound festers anyway: open it, let the pus out and cut away what is dead. Every infection climbed to
    /// its extreme stage and was left to the race between the body and the rot, and about four in ten lost it.
    /// The recipe for it (<c>ExciseInfection</c>) had shipped since the surgery module, with no job that performed it.
    ///
    /// <para/><b>The rule, from history.</b> "Where there is pus, let it out" is in the Hippocratic Corpus and the
    /// practice is older; Egyptian, Roman and medieval surgeons lanced and debrided festering wounds as a matter of
    /// course, and it is still the first line for an abscess. They did it once the wound was plainly going wrong
    /// (spreading redness, fever), not on every wound. So: when an infection on a part has passed its first stage
    /// and is outrunning the patient's immunity, a healer skilled enough for the recipe operates where the patient
    /// lies. Doctor work, above routine tending and below an emergency.
    /// <list type="bullet">
    /// <item><b>Who.</b> A healer of the settlement (<see cref="HealerUtility"/>) meeting the recipe's own skill
    /// requirement. A band whose best hand is a novice has nobody who will cut, as in life.</item>
    /// <item><b>When.</b> The infection's severity is past its first stage and above the patient's immunity to it:
    /// with both climbing steadily from nothing, that is the case the body is set to lose.</item>
    /// <item><b>How often.</b> Not into a part cut in the last <see cref="ReopenAfterTicks"/>: a botched attempt
    /// leaves a wound of its own (<see cref="Recipe_Surgery"/>), and nobody reopens a fresh incision the same day.
    /// Tomorrow they may try again.</item>
    /// <item><b>Where.</b> The patient lies down for it: in bed, or downed where they are.</item>
    /// </list>
    /// The odds are the recipe's (<see cref="Recipe_Surgery.SuccessChance"/>): the surgeon's skill, the era's
    /// surgical knowledge (<see cref="MedicalPractice.SurgerySuccessFactor"/>) and the room's cleanliness. A failure
    /// cuts the patient and can, rarely, kill them; cutting into a dying man was never safe.
    ///
    /// <para/><b>Across the eras.</b> The rule is the same in every age; what changes is how often it works. A Stone
    /// Age healer at Medicine 4 succeeds about two times in five, a trained Classical surgeon better, and once
    /// antisepsis and antibiotics arrive fewer infections ever reach the point where this is needed.
    ///
    /// <para/><b>RimWorld</b> leaves surgery to the player's bills; nobody queues one here, so the settlement's
    /// healers decide, as <see cref="HealerUtility"/> already decides who tends.
    /// </summary>
    public sealed class WorkGiver_ExciseInfection : WorkGiver_Scanner
    {
        /// <summary>A day: a part cut within it (by a raider, a fall, or a failed attempt) is not opened again until it
        /// has passed. Half a day until the wound infection's course was stretched to a week (lane L4); at that it
        /// would have allowed nine or ten attempts on one leg, each failure a fresh cut. A festering wound was
        /// opened again on a later day, not twice a day. This port's own figure; tests pin "not the same hour, yes
        /// once the wait has passed".</summary>
        public const int ReopenAfterTicks = GenDate.TicksPerDay;

        /// <summary>Medicine experience for an operation: twice a tend, for an hour's careful work.</summary>
        public const float SurgeryXp = JobDriver_TendPatient.TendXpHumanlike * 2f;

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
            if (!(thing is Pawn patient) || ReferenceEquals(patient, pawn)) return false;
            if (!CanOperate(pawn, patient, forced)) return false;
            if (InfectionToExcise(patient) == null) return false;
            if (!Reachability.CanReach(pawn, patient, PathEndMode)) return false;
            return pawn.Map!.reservationManager.CanReserve(pawn, patient);
        }

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            thing is Pawn patient ? new Job(ExciseInfectionJobDefOf.ExciseInfection, patient) : null;

        /// <summary>Whether <paramref name="surgeon"/> may operate on <paramref name="patient"/>: the patient is
        /// theirs to care for and lying down, and the surgeon is one of the settlement's healers (unless ordered)
        /// with the skill the recipe asks.</summary>
        public static bool CanOperate(Pawn surgeon, Pawn patient, bool forced = false)
        {
            if (patient.Dead || !patient.Spawned || patient.Map != surgeon.Map) return false;
            if (patient.Map!.medicalCare == MedicalCareCategory.NoCare) return false;
            if (!DoctorUtility.IsCaredForBy(surgeon, patient)) return false;
            if (!patient.Downed && !patient.InBed()) return false;
            RecipeDef recipe = ExciseInfectionRecipeDefOf.ExciseInfection;
            if (!recipe.PawnSatisfiesSkillRequirements(surgeon)) return false;
            return forced || HealerUtility.IsHealer(surgeon, patient);
        }

        /// <summary>
        /// The infection on <paramref name="patient"/> that should be cut out now, if any: one the recipe removes,
        /// on a part, past its first stage, not yet beaten, outrunning the patient's immunity, on a part not cut
        /// within <see cref="ReopenAfterTicks"/>. The worst first when there are several.
        /// </summary>
        public static Hediff? InfectionToExcise(Pawn patient)
        {
            HediffDef? target = ExciseInfectionRecipeDefOf.ExciseInfection.removesHediff;
            if (target == null) return null;
            Hediff? worst = null;
            List<Hediff> hediffs = patient.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff h = hediffs[i];
                if (h.def != target || h.Part == null || h.CurStageIndex < 1) continue;
                float immunity = patient.health.immunity.GetImmunity(h.def);
                if (immunity >= 1f || h.Severity <= immunity) continue;
                if (CutRecently(patient, h.Part)) continue;
                if (worst == null || h.Severity > worst.Severity) worst = h;
            }
            return worst;
        }

        /// <summary>Whether <paramref name="part"/> carries an injury younger than <see cref="ReopenAfterTicks"/>.</summary>
        public static bool CutRecently(Pawn patient, BodyPartRecord part)
        {
            List<Hediff> hediffs = patient.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is Hediff_Injury && ReferenceEquals(hediffs[i].Part, part) && hediffs[i].ageTicks < ReopenAfterTicks)
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Walks to the patient (target A), works the recipe's <see cref="RecipeDef.workAmount"/> in ticks (about an
    /// hour), then performs <c>ExciseInfection</c> on the infected part: the recipe's own worker rolls the odds and
    /// either removes the infection or cuts the patient (<see cref="Recipe_Surgery"/>).
    /// </summary>
    public sealed class JobDriver_ExciseInfection : JobDriver
    {
        public override bool TryMakePreToilReservations() =>
            pawn.Map != null && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A));

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Reserve.Reserve(TargetIndex.A);

            Toil gotoPatient = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            gotoPatient.FailOn(NoLongerNeeded);
            yield return gotoPatient;

            Toil operate = Toils_General.Wait((int)ExciseInfectionRecipeDefOf.ExciseInfection.WorkAmountTotal());
            operate.FailOn(NoLongerNeeded);
            yield return operate;

            yield return Toils_General.Do(() =>
            {
                if (!(job.GetTarget(TargetIndex.A).Thing is Pawn patient) || NoLongerNeeded()) return;
                Hediff? infection = WorkGiver_ExciseInfection.InfectionToExcise(patient);
                if (infection?.Part == null) return;
                ExciseInfectionRecipeDefOf.ExciseInfection.Worker.ApplyOnPawn(patient, infection.Part, pawn, null);
                pawn.skills?.Learn(SkillDefOf.Medicine, WorkGiver_ExciseInfection.SurgeryXp);
            });
        }

        private bool NoLongerNeeded()
        {
            if (!(job.GetTarget(TargetIndex.A).Thing is Pawn patient)) return true;
            if (!WorkGiver_ExciseInfection.CanOperate(pawn, patient, forced: true)) return true;
            return WorkGiver_ExciseInfection.InfectionToExcise(patient) == null;
        }
    }

    /// <summary>The operate-on-an-infection job. Its own class (CLAUDE.md); bound from <c>JobDefs_ExciseInfection.xml</c>.</summary>
    [DefOf]
    public static class ExciseInfectionJobDefOf
    {
        public static JobDef ExciseInfection = null!;
    }

    /// <summary>The surgery that job performs, from <c>Recipes_Surgery.xml</c>.</summary>
    [DefOf]
    public static class ExciseInfectionRecipeDefOf
    {
        public static RecipeDef ExciseInfection = null!;
    }
}
