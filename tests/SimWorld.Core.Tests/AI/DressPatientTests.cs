using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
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
    /// Backlog item 48: a downed citizen in worn-out clothes is dressed by a carer (<see cref="WorkGiver_DressPatient"/>),
    /// because they cannot walk to a spare themselves. Measured before: the only rags left in a 600-day town were on a
    /// paralysed child, for six months, beside sound spares. Asserted as "takes a while, ends dressed", never as the
    /// literal duration.
    /// </summary>
    public class DressPatientTests : ContentTestBase
    {
        public DressPatientTests(CoreContentFixture content) : base(content)
        {
            Ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
        }

        private Faction Ours { get; }

        private static WorkGiver_DressPatient Giver =>
            (WorkGiver_DressPatient)DefDatabase<WorkGiverDef>.GetNamed("DoctorDressPatients").Worker;

        private static CoreMap NewMap() => new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = 20f };

        private static ThingWithComps Shirt(float condition)
        {
            var shirt = (ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Apparel_Shirt"),
                DefDatabase<ThingDef>.GetNamed("Cloth"));
            shirt.HitPoints = (int)System.Math.Round(shirt.MaxHitPoints * condition);
            return shirt;
        }

        private Pawn Patient(CoreMap map, float shirtCondition, out ThingWithComps rag)
        {
            Pawn patient = NewHuman("Patient");
            patient.faction = Ours;
            rag = Shirt(shirtCondition);
            patient.apparel.Wear(rag);
            GenSpawn.Spawn(patient, new IntVec3(15, 0, 15), map);
            patient.health.ForceDowned = true;
            return patient;
        }

        private Pawn Carer(CoreMap map)
        {
            Pawn carer = NewHuman("Carer");
            carer.faction = Ours;
            GenSpawn.Spawn(carer, new IntVec3(2, 0, 2), map);
            return carer;
        }

        private static ThingWithComps Spare(CoreMap map, float condition)
        {
            ThingWithComps shirt = Shirt(condition);
            GenSpawn.Spawn(shirt, new IntVec3(8, 0, 2), map);
            return shirt;
        }

        [Fact]
        public void A_carer_brings_a_sound_shirt_to_a_downed_citizen_in_rags_and_dresses_them()
        {
            CoreMap map = NewMap();
            Pawn patient = Patient(map, 0.1f, out ThingWithComps rag);
            ThingWithComps spare = Spare(map, 1f);
            Pawn carer = Carer(map);

            Assert.True(Giver.HasJobOnThing(carer, patient));
            Job job = Giver.JobOnThing(carer, patient)!;
            Assert.Same(DressPatientJobDefOf.DressPatient, job.def);
            Assert.Same(spare, job.GetTarget(TargetIndex.B).Thing);
            carer.jobs!.StartJob(job);

            for (int i = 0; i < 4000 && !patient.apparel.WornApparel.Contains(spare); i++)
            {
                RunTicks(1, carer);
                if (i == JobDriver_DressPatient.DressDurationTicks / 2) Assert.Contains(rag, patient.apparel.WornApparel);
            }

            Assert.Contains(spare, patient.apparel.WornApparel);
            Assert.DoesNotContain(rag, patient.apparel.WornApparel);
            Assert.True(rag.Destroyed, "A worn-out shirt taken off is cut up for rags.");
            Assert.Null(carer.carryTracker.CarriedThing);
            Assert.False(Giver.HasJobOnThing(carer, patient), "Dressed: no more work.");
        }

        [Fact]
        public void Nobody_is_dressed_who_can_walk_is_well_dressed_or_would_only_get_another_rag()
        {
            CoreMap map = NewMap();
            Pawn carer = Carer(map);

            Pawn standing = NewHuman("Standing");
            standing.faction = Ours;
            standing.apparel.Wear(Shirt(0.1f));
            GenSpawn.Spawn(standing, new IntVec3(10, 0, 10), map);

            Pawn welldressed = Patient(map, 0.9f, out _);
            ThingWithComps worn = Spare(map, 0.3f);

            Assert.False(Giver.HasJobOnThing(carer, standing), "Somebody on their feet changes for themselves.");
            Assert.False(Giver.HasJobOnThing(carer, welldressed), "Sound clothes need no changing.");

            Pawn ragged = Patient(map, 0.1f, out _);
            Assert.False(Giver.HasJobOnThing(carer, ragged), "The only spare is worn too: not worth the trouble.");
            Assert.Null(WorkGiver_DressPatient.FindClothesFor(carer, ragged));
            Assert.True(worn.Spawned);
        }

        [Fact]
        public void A_patient_who_gets_up_ends_the_job_and_the_shirt_is_put_down_not_lost()
        {
            CoreMap map = NewMap();
            Pawn patient = Patient(map, 0.1f, out _);
            ThingWithComps spare = Spare(map, 1f);
            Pawn carer = Carer(map);
            carer.jobs!.StartJob(Giver.JobOnThing(carer, patient)!);

            for (int i = 0; i < 2000 && carer.carryTracker.CarriedThing == null; i++) RunTicks(1, carer);
            Assert.Same(spare, carer.carryTracker.CarriedThing);

            patient.health.ForceDowned = false;
            RunTicks(5, carer);

            Assert.NotSame(DressPatientJobDefOf.DressPatient, carer.jobs.curJob?.def);
            Assert.False(spare.Destroyed);
            Assert.True(spare.Spawned, "Set down where the carer stood.");
            Assert.DoesNotContain(spare, patient.apparel.WornApparel);
        }

        [Fact]
        public void A_carer_carrying_clothes_to_a_patient_round_trips_through_Scribe()
        {
            CoreMap map = NewMap();
            Pawn patient = Patient(map, 0.1f, out _);
            ThingWithComps spare = Spare(map, 1f);
            Pawn carer = Carer(map);
            carer.jobs!.StartJob(Giver.JobOnThing(carer, patient)!);
            for (int i = 0; i < 2000 && carer.carryTracker.CarriedThing == null; i++) RunTicks(1, carer);
            Assert.Same(spare, carer.carryTracker.CarriedThing);

            string xml = Scribe.SaveToString(map, "map");
            Pawn.ResetThingIdCounter();
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);

            // A map saved on its own has no world to hold the faction, so only that reference goes unresolved.
            Assert.All(errors, e => Assert.Contains("'F_Ours'", e));
            Pawn loadedCarer = Assert.Single(loaded.mapPawns.AllPawns, p => p.Position == carer.Position);
            Pawn loadedPatient = Assert.Single(loaded.mapPawns.AllPawns, p => p.Position == patient.Position);
            Assert.Same(DressPatientJobDefOf.DressPatient, loadedCarer.jobs!.curJob!.def);
            Assert.Same(loadedPatient, loadedCarer.jobs.curJob.GetTarget(TargetIndex.A).Thing);
            Assert.NotNull(loadedCarer.carryTracker.CarriedThing);
            Assert.Equal(spare.def, loadedCarer.carryTracker.CarriedThing!.def);
            Assert.Same(loadedCarer.carryTracker.CarriedThing, loadedCarer.jobs.curJob.GetTarget(TargetIndex.B).Thing);
        }
    }
}
