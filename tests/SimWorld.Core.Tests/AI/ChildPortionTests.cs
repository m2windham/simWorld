using System.Collections.Generic;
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
using Xunit.Abstractions;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// A child eats a child's portion and the rest of the meal stays as leftovers (kidfood lane,
    /// <see cref="FeedingPortion.EatServing"/>). Before it, a six-year-old with plain meals to hand ate about 3.6
    /// nutrition a day against the 1.1 it burns, a whole meal into a stomach that holds 0.35, the rest thrown away.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ChildPortionTests : ContentTestBase
    {
        private const int TicksPerDay = 60000;

        private readonly ITestOutputHelper output;

        public ChildPortionTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            Find.FactionManager = new FactionManager();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static float NutritionOnMap(CoreMap map)
        {
            float sum = 0f;
            IReadOnlyList<Thing> items = map.listerThings.ThingsInGroup(ThingRequestGroup.Item);
            for (int i = 0; i < items.Count; i++)
            {
                Thing t = items[i];
                if (t.def.IsNutritionGivingIngestible) sum += t.def.ingestible!.nutrition * t.stackCount;
            }
            return sum;
        }

        private static int LeftoversOnMap(CoreMap map)
        {
            int n = 0;
            IReadOnlyList<Thing> items = map.listerThings.ThingsOfDef(FeedingPortionDefOf.Leftovers);
            for (int i = 0; i < items.Count; i++) n += items[i].stackCount;
            return n;
        }

        private static Pawn Eater(CoreMap map, float age, IntVec3 cell, float foodPercentage)
        {
            Pawn p = NewHuman("Eater");
            p.ageTracker.DebugSetAge(age);
            GenSpawn.Spawn(p, cell, map);
            p.needs.food!.CurLevelPercentage = foodPercentage;
            return p;
        }

        private static Thing SpawnFood(CoreMap map, IntVec3 cell, string def, int count)
        {
            Thing food = ThingMaker.MakeThing(Def(def));
            food.stackCount = count;
            GenSpawn.Spawn(food, cell, map);
            return food;
        }

        /// <summary>Nutrition taken off the map per day by one eater left alone with a pile of food for some days.</summary>
        private (float eatenPerDay, Pawn eater) EatForDays(float age, string food, int count, int days)
        {
            CoreMap map = new CoreMap(16, 16, TerrainDefOf.Soil);
            Pawn p = Eater(map, age, new IntVec3(4, 0, 4), 0.5f);
            SpawnFood(map, new IntVec3(8, 0, 8), food, count);
            float before = NutritionOnMap(map);
            RunTicks(days * TicksPerDay, p);
            float perDay = (before - NutritionOnMap(map)) / days;
            output.WriteLine($"age {age} {food}: eaten/day {perDay:F2}, stomach {p.needs.food!.MaxLevel:F2}, burn/day when fed {1.6f * p.HungerRate:F2}");
            return (perDay, p);
        }

        [Fact]
        public void A_meal_fits_neither_a_child_nor_a_teenager_and_fits_an_adult()
        {
            Pawn child = NewHuman("Child");
            child.ageTracker.DebugSetAge(6f);
            Pawn teen = NewHuman("Teen");
            teen.ageTracker.DebugSetAge(15f);
            Pawn adult = NewHuman("Adult");
            adult.ageTracker.DebugSetAge(30f);

            Assert.False(FeedingPortion.FitsTheMouth(child, Def("MealSimple")));
            Assert.False(FeedingPortion.FitsTheMouth(teen, Def("MealSimple")));
            Assert.True(FeedingPortion.FitsTheMouth(adult, Def("MealSimple")));
            Assert.True(FeedingPortion.FitsTheMouth(child, FeedingPortionDefOf.Leftovers));
        }

        [Fact]
        public void A_child_living_on_meals_eats_about_what_it_burns_not_three_times_it()
        {
            (float perDay, Pawn child) = EatForDays(6f, "MealSimple", 40, 4);
            float burnWhenFed = 1.6f * child.HungerRate;

            // A band, not a number: no more than it burns at the fed rate with a little slack for the stomach it
            // starts and ends with, and well above nothing. The defect was 3.6 against 1.1.
            Assert.InRange(perDay, 0.5f * burnWhenFed, 1.25f * burnWhenFed);
            Assert.NotEqual(HungerCategory.Starving, child.needs.food!.CurCategory);
        }

        [Theory]
        [InlineData(6f)]
        [InlineData(15f)]
        public void A_child_given_a_meal_eats_its_fill_and_the_rest_stays_as_leftovers(float age)
        {
            CoreMap map = new CoreMap(12, 12, TerrainDefOf.Soil);
            var cell = new IntVec3(3, 0, 3);
            Pawn child = Eater(map, age, cell, 0.2f);
            Thing meal = SpawnFood(map, cell, "MealSimple", 1);
            float before = child.needs.food!.CurLevel;
            float onMapBefore = NutritionOnMap(map);

            child.jobs.StartJob(new Job(JobDefOf.Ingest, meal));
            RunTicks(JobDriver_Ingest.IngestDurationTicks + 10, child);

            float gained = child.needs.food.CurLevel - before;
            float unit = FeedingPortionDefOf.Leftovers.ingestible!.nutrition;
            Assert.Equal(HungerCategory.Fed, child.needs.food.CurCategory);
            Assert.True(meal.Destroyed);
            Assert.True(LeftoversOnMap(map) > 0, "nothing of the meal was left");
            // Nothing thrown away beyond one leftovers unit: what left the map went into the child.
            float taken = onMapBefore - NutritionOnMap(map);
            Assert.InRange(taken - gained, -0.001f, unit + 0.01f); // one unit of overshoot, plus what the chew burned
        }

        [Fact]
        public void A_hungry_child_goes_to_the_leftovers_before_it_opens_a_fresh_meal()
        {
            CoreMap map = new CoreMap(24, 24, TerrainDefOf.Soil);
            Pawn child = Eater(map, 6f, new IntVec3(2, 0, 2), 0.2f);
            SpawnFood(map, new IntVec3(4, 0, 4), "MealSimple", 5);
            Thing leftovers = SpawnFood(map, new IntVec3(14, 0, 14), "Leftovers", 20);

            Assert.Same(leftovers, JobGiver_GetFood.BestFoodFor(child));
        }

        [Fact]
        public void A_hungry_child_still_takes_a_meal_over_raw_grain()
        {
            CoreMap map = new CoreMap(24, 24, TerrainDefOf.Soil);
            Pawn child = Eater(map, 6f, new IntVec3(2, 0, 2), 0.2f);
            Thing meal = SpawnFood(map, new IntVec3(10, 0, 10), "MealSimple", 5);
            SpawnFood(map, new IntVec3(3, 0, 3), "RawRice", 50);

            Assert.Same(meal, JobGiver_GetFood.BestFoodFor(child));
        }

        [Fact]
        public void An_adult_eats_the_meal_whole_and_leaves_nothing()
        {
            CoreMap map = new CoreMap(12, 12, TerrainDefOf.Soil);
            var cell = new IntVec3(3, 0, 3);
            Pawn adult = Eater(map, 30f, cell, 0.2f);
            Thing meal = SpawnFood(map, cell, "MealSimple", 1);
            float before = adult.needs.food!.CurLevel;

            adult.jobs.StartJob(new Job(JobDefOf.Ingest, meal));
            RunTicks(JobDriver_Ingest.IngestDurationTicks + 10, adult);

            Assert.True(meal.Destroyed);
            Assert.Equal(0, LeftoversOnMap(map));
            Assert.True(adult.needs.food.CurLevel - before > 0.7f, "an adult did not get the meal's worth");
        }

        [Fact]
        public void An_adult_goes_to_the_nearer_food_as_before()
        {
            CoreMap map = new CoreMap(24, 24, TerrainDefOf.Soil);
            Pawn adult = Eater(map, 30f, new IntVec3(2, 0, 2), 0.2f);
            Thing meal = SpawnFood(map, new IntVec3(4, 0, 4), "MealSimple", 5);
            SpawnFood(map, new IntVec3(14, 0, 14), "Leftovers", 20);

            Assert.Same(meal, JobGiver_GetFood.BestFoodFor(adult));
        }

        [Fact]
        public void A_baby_fed_a_meal_by_a_carer_leaves_the_rest_as_leftovers()
        {
            CoreMap map = new CoreMap(16, 16, TerrainDefOf.Soil);
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Colony", "F_Colony");
            Find.FactionManager.Add(f);
            Pawn carer = NewHuman("Carer");
            carer.faction = f;
            GenSpawn.Spawn(carer, new IntVec3(2, 0, 2), map);
            carer.needs.food!.CurLevel = carer.needs.food.MaxLevel;
            if (carer.needs.rest != null) carer.needs.rest.CurLevel = 1f;
            if (carer.needs.joy != null) carer.needs.joy.CurLevel = 1f;
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: f);
            GenSpawn.Spawn(baby, new IntVec3(8, 0, 8), map);
            Find.TickManager.DoSingleTick();
            baby.needs.food!.CurLevelPercentage = 0.05f;
            SpawnFood(map, new IntVec3(4, 0, 4), "MealSimple", 1);

            carer.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
            carer.jobs.TryFindAndStartJob();
            Assert.Equal(JobDefOf.FeedPatient, carer.jobs.curJob?.def);
            for (int i = 0; i < 2000 && carer.jobs.curJob?.def == JobDefOf.FeedPatient; i++) RunTicks(1, carer, baby);

            Assert.Equal(HungerCategory.Fed, baby.needs.food.CurCategory);
            Assert.True(LeftoversOnMap(map) * FeedingPortionDefOf.Leftovers.ingestible!.nutrition > 0.7f,
                "most of the meal should be left for the next feeding");
        }
    }
}
