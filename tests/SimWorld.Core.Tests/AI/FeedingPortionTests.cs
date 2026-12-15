using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// A baby is fed a baby's portion (heatfix lane, <see cref="FeedingPortion"/>). A whole meal put fifteen times what
    /// a baby's stomach holds into it and threw the rest away; on the cold arc the babies ate a quarter to two fifths of
    /// all the town's food.
    /// </summary>
    [Collection("GlobalDefs")]
    public class FeedingPortionTests : ContentTestBase
    {
        public FeedingPortionTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static Faction Colony()
        {
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Colony", "F_Colony");
            Find.FactionManager.Add(f);
            return f;
        }

        private static Pawn SpawnCarer(CoreMap map, IntVec3 cell, Faction f)
        {
            Pawn p = NewHuman("Carer");
            p.faction = f;
            GenSpawn.Spawn(p, cell, map);
            p.needs.food!.CurLevel = p.needs.food.MaxLevel;
            if (p.needs.rest != null) p.needs.rest.CurLevel = 1f;
            if (p.needs.joy != null) p.needs.joy.CurLevel = 1f;
            return p;
        }

        private static Pawn SpawnHungryBaby(CoreMap map, IntVec3 cell, Faction f)
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: f);
            GenSpawn.Spawn(baby, cell, map);
            Find.TickManager.DoSingleTick();
            baby.needs.food!.CurLevelPercentage = 0.05f;
            return baby;
        }

        private static Thing SpawnFood(CoreMap map, IntVec3 cell, string def, int count)
        {
            Thing food = ThingMaker.MakeThing(Def(def));
            food.stackCount = count;
            GenSpawn.Spawn(food, cell, map);
            return food;
        }

        private static void FeedThroughThinkTree(Pawn carer, Pawn baby)
        {
            carer.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
            carer.jobs.TryFindAndStartJob();
            Assert.Equal(JobDefOf.FeedPatient, carer.jobs.curJob?.def);
            for (int i = 0; i < 2000 && carer.jobs.curJob?.def == JobDefOf.FeedPatient; i++) RunTicks(1, carer, baby);
        }

        [Fact]
        public void A_meal_does_not_fit_a_baby_and_fits_an_adult_and_a_unit_of_grain_fits_both()
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson);
            Pawn adult = NewHuman("Adult");

            Assert.False(FeedingPortion.FitsTheMouth(baby, Def("MealSimple")));
            Assert.True(FeedingPortion.FitsTheMouth(baby, Def("RawRice")));
            Assert.True(FeedingPortion.FitsTheMouth(adult, Def("MealSimple")));
            Assert.True(FeedingPortion.FitsTheMouth(adult, Def("RawRice")));
        }

        [Fact]
        public void A_baby_is_fed_from_the_grain_though_a_meal_lies_nearer_and_little_is_used()
        {
            CoreMap map = new CoreMap(24, 24, TerrainDefOf.Soil);
            Faction f = Colony();
            Pawn carer = SpawnCarer(map, new IntVec3(2, 0, 2), f);
            Pawn baby = SpawnHungryBaby(map, new IntVec3(6, 0, 6), f);
            Thing meal = SpawnFood(map, new IntVec3(3, 0, 3), "MealSimple", 5);
            Thing rice = SpawnFood(map, new IntVec3(18, 0, 18), "RawRice", 50);

            FeedThroughThinkTree(carer, baby);

            Assert.Equal(HungerCategory.Fed, baby.needs.food!.CurCategory);
            Assert.Equal(5, meal.stackCount);
            int unitsUsed = 50 - rice.stackCount;
            Assert.InRange(unitsUsed, 1, 50);
            // What was taken is about what the stomach holds, not a meal's worth: at most one unit over it.
            float taken = unitsUsed * Def("RawRice").ingestible!.nutrition;
            Assert.True(taken <= baby.needs.food.MaxLevel + Def("RawRice").ingestible!.nutrition,
                $"took {taken} nutrition for a stomach of {baby.needs.food.MaxLevel}");
            Assert.True(taken < Def("MealSimple").ingestible!.nutrition / 4f, $"took {taken}, a large share of a meal");
        }

        [Fact]
        public void A_baby_with_only_meals_to_hand_is_still_fed()
        {
            CoreMap map = new CoreMap(16, 16, TerrainDefOf.Soil);
            Faction f = Colony();
            Pawn carer = SpawnCarer(map, new IntVec3(2, 0, 2), f);
            Pawn baby = SpawnHungryBaby(map, new IntVec3(8, 0, 8), f);
            SpawnFood(map, new IntVec3(4, 0, 4), "MealSimple", 5);

            FeedThroughThinkTree(carer, baby);

            Assert.Equal(HungerCategory.Fed, baby.needs.food!.CurCategory);
        }

        [Fact]
        public void A_bedridden_adult_is_still_brought_the_meal_over_raw_grain()
        {
            CoreMap map = new CoreMap(24, 24, TerrainDefOf.Soil);
            Faction f = Colony();
            Pawn carer = SpawnCarer(map, new IntVec3(2, 0, 2), f);
            Pawn patient = NewHuman("Patient");
            patient.faction = f;
            GenSpawn.Spawn(patient, new IntVec3(6, 0, 6), map);
            Thing meal = SpawnFood(map, new IntVec3(18, 0, 18), "MealSimple", 5);
            SpawnFood(map, new IntVec3(3, 0, 3), "RawRice", 50);

            Assert.Same(meal, WorkGiver_FeedPatient.FindFoodFor(carer, patient));
        }
    }
}
