using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// Backlog 67: a healer opens and cleans out an infection the patient's body is losing to
    /// (<see cref="WorkGiver_ExciseInfection"/>). Measured before: every infection after a raid was dressed within the
    /// hour and still climbed to its extreme stage, and nobody ever operated, though the recipe shipped. Asserted as
    /// the rule (which infections, which healers, not twice in a day) and as "the operation happens and does what the
    /// recipe does", never as odds.
    /// </summary>
    public class ExciseInfectionTests : ContentTestBase
    {
        public ExciseInfectionTests(CoreContentFixture content) : base(content)
        {
            Ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
        }

        private Faction Ours { get; }

        private static WorkGiver_ExciseInfection Giver =>
            (WorkGiver_ExciseInfection)DefDatabase<WorkGiverDef>.GetNamed("DoctorExciseInfection").Worker;

        private static CoreMap NewMap() => new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = 20f };

        private static BodyPartRecord Part(Pawn p, string label) => p.RaceProps.body!.GetPartByLabel(label)!;

        private static int MinSkill => ExciseInfectionRecipeDefOf.ExciseInfection.skillRequirements![0].minLevel;

        private Pawn Healer(CoreMap map, int medicine, string name = "Healer", int x = 2)
        {
            Pawn healer = NewHuman(name);
            healer.faction = Ours;
            healer.skills!.GetSkill(SimWorld.Work.SkillDefOf.Medicine)!.Level = medicine;
            GenSpawn.Spawn(healer, new IntVec3(x, 0, 2), map);
            return healer;
        }

        /// <summary>A downed citizen with a day-old cut on the left leg and an infection there at
        /// <paramref name="severity"/>, against <paramref name="immunity"/>.</summary>
        private Pawn Patient(CoreMap map, float severity, float immunity, out Hediff infection)
        {
            Pawn patient = NewHuman("Patient");
            patient.faction = Ours;
            GenSpawn.Spawn(patient, new IntVec3(15, 0, 15), map);
            patient.health.ForceDowned = true;
            BodyPartRecord leg = Part(patient, "left leg");
            DamageDef cut = DefDatabase<DamageDef>.GetNamed("Cut");
            cut.Worker.Apply(new DamageInfo(cut, 4f, hitPart: leg), patient);
            foreach (Hediff h in patient.health.hediffSet.hediffs) h.ageTicks = GenDate.TicksPerDay;
            infection = patient.health.AddHediff(HediffDefOf.WoundInfection, leg);
            infection.Severity = severity;
            patient.health.immunity.EnsureRecord(HediffDefOf.WoundInfection).immunity = immunity;
            return patient;
        }

        // ---- which infections ----

        [Fact]
        public void An_infection_past_its_first_stage_and_ahead_of_immunity_is_one_to_cut_out()
        {
            CoreMap map = NewMap();
            Pawn patient = Patient(map, 0.5f, 0.2f, out Hediff infection);
            Assert.Same(infection, WorkGiver_ExciseInfection.InfectionToExcise(patient));
        }

        [Fact]
        public void An_infection_the_body_is_winning_or_still_minor_is_left_to_dressing()
        {
            CoreMap map = NewMap();
            Pawn winning = Patient(map, 0.5f, 0.7f, out _);
            Assert.Null(WorkGiver_ExciseInfection.InfectionToExcise(winning));

            Pawn minor = Patient(map, 0.2f, 0.05f, out _);
            Assert.Null(WorkGiver_ExciseInfection.InfectionToExcise(minor));

            Pawn beaten = Patient(map, 0.9f, 1f, out _);
            Assert.Null(WorkGiver_ExciseInfection.InfectionToExcise(beaten));
        }

        [Fact]
        public void A_part_cut_within_half_a_day_is_not_opened_again_until_it_has_passed()
        {
            CoreMap map = NewMap();
            Pawn patient = Patient(map, 0.5f, 0.2f, out Hediff infection);
            DamageDef cut = DefDatabase<DamageDef>.GetNamed("SurgicalCut");
            cut.Worker.Apply(new DamageInfo(cut, 3f, hitPart: infection.Part), patient);

            Assert.Null(WorkGiver_ExciseInfection.InfectionToExcise(patient));

            foreach (Hediff h in patient.health.hediffSet.hediffs)
                if (h is Hediff_Injury) h.ageTicks = WorkGiver_ExciseInfection.ReopenAfterTicks;
            Assert.Same(infection, WorkGiver_ExciseInfection.InfectionToExcise(patient));
        }

        // ---- which healers ----

        [Fact]
        public void Only_a_healer_with_the_recipes_skill_operates_and_only_on_a_patient_lying_down()
        {
            CoreMap map = NewMap();
            Pawn patient = Patient(map, 0.5f, 0.2f, out _);

            Pawn novice = Healer(map, MinSkill - 1, "Novice", 2);
            Assert.False(Giver.HasJobOnThing(novice, patient), "below the recipe's skill nobody cuts");

            Pawn healer = Healer(map, MinSkill + 4, "Healer", 4);
            Assert.True(Giver.HasJobOnThing(healer, patient));

            patient.health.ForceDowned = false;
            Assert.False(Giver.HasJobOnThing(healer, patient), "a patient on their feet is not operated on where they stand");
        }

        [Fact]
        public void Among_able_hands_the_settlements_healers_operate_not_everyone()
        {
            CoreMap map = NewMap();
            Pawn patient = Patient(map, 0.5f, 0.2f, out _);
            Pawn best = Healer(map, MinSkill + 6, "Best", 2);
            // Enough citizens that the settlement keeps one healer, and the second-best is not it.
            Pawn second = Healer(map, MinSkill + 1, "Second", 3);
            for (int i = 0; i < 4; i++) Healer(map, 0, "Hand" + i, 5 + i);

            Assert.True(Giver.HasJobOnThing(best, patient));
            Assert.False(Giver.HasJobOnThing(second, patient));
            Assert.True(Giver.HasJobOnThing(second, patient, forced: true), "an order overrides the settlement's choice");
        }

        // ---- the operation ----

        [Fact]
        public void The_healer_operates_and_the_recipe_either_removes_the_infection_or_cuts_the_part()
        {
            CoreMap map = NewMap();
            Pawn patient = Patient(map, 0.5f, 0.2f, out Hediff infection);
            BodyPartRecord leg = infection.Part!;
            Pawn healer = Healer(map, 20);
            int injuriesBefore = CountInjuries(patient, leg);

            Job job = Giver.JobOnThing(healer, patient)!;
            Assert.Same(ExciseInfectionJobDefOf.ExciseInfection, job.def);
            healer.jobs!.StartJob(job);
            int work = (int)ExciseInfectionRecipeDefOf.ExciseInfection.WorkAmountTotal();
            for (int i = 0; i < work + 1000 && healer.jobs.curJob?.def == ExciseInfectionJobDefOf.ExciseInfection; i++)
            {
                RunTicks(1, healer);
                if (i == work / 2) Assert.Contains(infection, patient.health.hediffSet.hediffs);
            }

            bool removed = !patient.health.hediffSet.hediffs.Contains(infection);
            bool cut = CountInjuries(patient, leg) > injuriesBefore || patient.health.hediffSet.PartIsMissing(leg) || patient.Dead;
            Assert.True(removed ^ cut, "the operation happened once and did exactly one of its two things");
            Assert.False(Giver.HasJobOnThing(healer, patient), "either way there is nothing to do again today");
        }

        [Fact]
        public void A_patient_whose_body_turns_the_infection_before_the_healer_arrives_is_not_operated_on()
        {
            CoreMap map = NewMap();
            Pawn patient = Patient(map, 0.5f, 0.2f, out Hediff infection);
            Pawn healer = Healer(map, 20);
            healer.jobs!.StartJob(Giver.JobOnThing(healer, patient)!);
            RunTicks(5, healer);

            patient.health.immunity.EnsureRecord(HediffDefOf.WoundInfection).immunity = 0.9f;
            RunTicks(5, healer);

            Assert.NotSame(ExciseInfectionJobDefOf.ExciseInfection, healer.jobs.curJob?.def);
            Assert.Contains(infection, patient.health.hediffSet.hediffs);
        }

        [Fact]
        public void A_healer_partway_through_the_operation_round_trips_through_Scribe()
        {
            CoreMap map = NewMap();
            Pawn patient = Patient(map, 0.5f, 0.2f, out Hediff infection);
            Pawn healer = Healer(map, 20);
            healer.jobs!.StartJob(Giver.JobOnThing(healer, patient)!);
            for (int i = 0; i < 2000 && healer.Position.DistanceToSquared(patient.Position) > 2; i++) RunTicks(1, healer);
            RunTicks(100, healer);
            Assert.Same(ExciseInfectionJobDefOf.ExciseInfection, healer.jobs.curJob?.def);

            float severity = infection.Severity;
            float immunity = patient.health.immunity.GetImmunity(HediffDefOf.WoundInfection);
            string xml = Scribe.SaveToString(map, "map");
            Pawn.ResetThingIdCounter();
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);

            // A map saved on its own has no world to hold the faction, so only that reference goes unresolved.
            Assert.All(errors, e => Assert.Contains("'F_Ours'", e));
            Pawn loadedHealer = Assert.Single(loaded.mapPawns.AllPawns, p => p.Position == healer.Position);
            Pawn loadedPatient = Assert.Single(loaded.mapPawns.AllPawns, p => p.Position == patient.Position);
            Assert.Same(ExciseInfectionJobDefOf.ExciseInfection, loadedHealer.jobs!.curJob!.def);
            Assert.Same(loadedPatient, loadedHealer.jobs.curJob.GetTarget(TargetIndex.A).Thing);
            Hediff loadedInfection = Assert.Single(loadedPatient.health.hediffSet.hediffs, h => h.def == HediffDefOf.WoundInfection);
            Assert.Equal(severity, loadedInfection.Severity, 4);
            Assert.Equal(immunity, loadedPatient.health.immunity.GetImmunity(HediffDefOf.WoundInfection), 4);
        }

        private static int CountInjuries(Pawn p, BodyPartRecord part)
        {
            int n = 0;
            foreach (Hediff h in p.health.hediffSet.hediffs)
                if (h is Hediff_Injury && ReferenceEquals(h.Part, part)) n++;
            return n;
        }
    }
}
