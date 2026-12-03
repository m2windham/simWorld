using System.Linq;
using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Health
{
    /// <summary>
    /// How the wounded are looked after (backlog item 45). On seed 2025 the bedridden were fed a mouthful at a
    /// time and spent much of their recovery hungry, and a researcher with seventeen open burns walked back to
    /// the bench rather than lie down where a healer would find them. A carer brings a proper meal and stays
    /// until it is eaten; someone hurt waits in bed until they are dressed.
    /// </summary>
    public class PatientCareTests : ContentTestBase
    {
        public PatientCareTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static CoreMap NewMap(int size) => new CoreMap(size, size, TerrainDefOf.Soil);

        private static Faction Colony()
        {
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Colony", "F_Colony");
            Find.FactionManager.Add(f);
            return f;
        }

        private static Pawn SpawnHuman(CoreMap map, IntVec3 cell, Faction f, string name)
        {
            Pawn p = NewHuman(name);
            p.faction = f;
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static Thing SpawnFood(CoreMap map, IntVec3 cell, string defName, int count)
        {
            Thing food = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(defName));
            food.stackCount = count;
            GenSpawn.Spawn(food, cell, map);
            return food;
        }

        private static void Bruise(Pawn p) =>
            DamageDefOf.Blunt.Worker.Apply(new DamageInfo(DamageDefOf.Blunt, 3f, hitPart: p.RaceProps.body!.GetPartByLabel("left foot")), p);

        [Fact]
        public void A_patient_fed_raw_food_is_fed_a_meals_worth_not_a_mouthful()
        {
            CoreMap map = NewMap(8);
            Faction f = Colony();
            Pawn carer = SpawnHuman(map, new IntVec3(0, 0, 0), f, "Carer");
            Pawn patient = SpawnHuman(map, new IntVec3(5, 0, 5), f, "Patient");
            patient.health.ForceDowned = true;
            patient.needs.food!.CurLevelPercentage = 0.1f;
            Thing potatoes = SpawnFood(map, new IntVec3(1, 0, 1), "RawPotatoes", 40);

            Job? job = new WorkGiver_FeedPatient().JobOnThing(carer, patient);
            Assert.NotNull(job);
            carer.jobs.StartJob(job!);
            for (int i = 0; i < 1000 && carer.jobs.curJob?.def == JobDefOf.FeedPatient; i++) RunTicks(1, carer);

            Assert.True(potatoes.stackCount < 40 - 1, "only one unit went in");
            Assert.Equal(HungerCategory.Fed, patient.needs.food.CurCategory);
        }

        [Fact]
        public void A_carer_brings_a_cooked_meal_over_raw_food_lying_closer()
        {
            CoreMap map = NewMap(12);
            Faction f = Colony();
            Pawn carer = SpawnHuman(map, new IntVec3(0, 0, 0), f, "Carer");
            Pawn patient = SpawnHuman(map, new IntVec3(6, 0, 6), f, "Patient");
            patient.health.ForceDowned = true;
            patient.needs.food!.CurLevelPercentage = 0.1f;
            SpawnFood(map, new IntVec3(1, 0, 1), "RawPotatoes", 40);
            Thing meal = SpawnFood(map, new IntVec3(10, 0, 10), "MealSimple", 2);

            Job? job = new WorkGiver_FeedPatient().JobOnThing(carer, patient);
            Assert.NotNull(job);
            Assert.Same(meal, job!.GetTarget(TargetIndex.A).Thing);
        }

        [Fact]
        public void A_patient_with_a_wound_still_undressed_does_not_get_up_for_routine_work()
        {
            CoreMap map = NewMap(8);
            Faction f = Colony();
            Pawn hurt = SpawnHuman(map, new IntVec3(1, 0, 1), f, "Hurt");
            Pawn other = SpawnHuman(map, new IntVec3(5, 0, 5), f, "Other");
            Bruise(hurt);
            Bruise(other);
            Assert.True(PatientRestUtility.WantsBed(hurt, emergency: true));

            // The hurt citizen is the only one standing who can doctor, so tending the other is routine work
            // they would take; their own undressed wound keeps them in bed.
            Assert.Null(PatientRestUtility.JobWorthGettingUpFor(hurt));

            foreach (Hediff h in hurt.health.hediffSet.hediffs.OfType<Hediff_Injury>().ToList()) h.Tended(0.5f, 1f);
            Assert.False(PatientRestUtility.WantsBed(hurt, emergency: true));
            Assert.Equal(JobDefOf.TendPatient, PatientRestUtility.JobWorthGettingUpFor(hurt)?.def);
        }

        [Fact]
        public void With_nobody_standing_who_could_dress_the_wound_waiting_in_bed_is_not_asked()
        {
            CoreMap map = NewMap(8);
            Faction f = Colony();
            Pawn hurt = SpawnHuman(map, new IntVec3(1, 0, 1), f, "Hurt");
            Bruise(hurt);
            Assert.False(PatientRestUtility.SomeoneCouldTend(hurt));

            Pawn healer = SpawnHuman(map, new IntVec3(5, 0, 5), f, "Healer");
            Assert.True(PatientRestUtility.SomeoneCouldTend(hurt));
            healer.health.ForceDowned = true;
            Assert.False(PatientRestUtility.SomeoneCouldTend(hurt));
        }

        [Fact]
        public void A_hungry_patient_with_an_undressed_wound_still_gets_up_to_eat()
        {
            CoreMap map = NewMap(8);
            Faction f = Colony();
            Pawn hurt = SpawnHuman(map, new IntVec3(1, 0, 1), f, "Hurt");
            Bruise(hurt);
            hurt.needs.food!.CurLevelPercentage = 0.1f;
            SpawnFood(map, new IntVec3(4, 0, 4), "MealSimple", 1);

            Assert.Equal(JobDefOf.Ingest, PatientRestUtility.JobWorthGettingUpFor(hurt)?.def);
        }
    }
}
