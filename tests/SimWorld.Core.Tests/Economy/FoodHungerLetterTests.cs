using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using FoodForecast = global::SimWorld.Economy.FoodForecast;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// The recovery and the close call say what the want cost (backlog 131). Hands-off seed 99 had sixteen people
    /// starving from day 311 and a close call on day 330 that the town "came through without going hungry"; builder 99
    /// had up to fifty-two starving and the same line. The letters read the hunger the town actually had.
    /// </summary>
    [Collection("GlobalDefs")]
    public class FoodHungerLetterTests : ContentTestBase
    {
        public FoodHungerLetterTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            NameUseChecker.Clear();
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static (Settlement Town, CoreMap Map) Town(int people = 5)
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            var town = new Settlement(WorldObjectDefOf.Settlement, 7, null, "Hollowmere", 0);
            for (int i = 0; i < people; i++) town.AddCitizen(new Pawn(DefDatabase<ThingDef>.GetNamed("Human"), "Eater" + i));
            return (town, map);
        }

        private static void SetDaysOfFood(Settlement town, CoreMap map, float days)
        {
            float burn = global::SimWorld.AI.HuntingInitiative.NutritionEatenPerDay(town, map);
            int want = (int)System.Math.Round(days * burn / Meal.ingestible!.nutrition);
            town.AddStore(Meal, want - town.StoreCountOf(Meal));
        }

        private static void Day(int day) => Find.TickManager.DebugSetTicksGame(day * GenDate.TicksPerDay);

        private static void Starve(Pawn p, float severity)
        {
            Hediff h = HediffMaker.MakeHediff(HediffDefOf.Malnutrition!, p);
            h.Severity = severity;
            p.health.AddHediff(h);
        }

        private static List<Letter> LettersStartingWith(string prefix) =>
            Find.LetterStack.LettersListForReading.Where(l => l.label.StartsWith(prefix, System.StringComparison.Ordinal)).ToList();

        /// <summary>Runs the store down to a close call, with <paramref name="hungry"/> of the town malnourished at the
        /// worst, then lifts it.</summary>
        private static void NearMissThenRecovery(Settlement town, CoreMap map, int hungry)
        {
            int d = 0;
            for (; d <= 9; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 11f - d);   // down to a day of food
                if (d == 9) for (int i = 0; i < hungry; i++) Starve(town.Citizens[i], 0.3f);
                FoodForecast.RunDay(town, map);
            }
            for (int k = 0; k < 8; k++, d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 40f);
                FoodForecast.RunDay(town, map);
            }
        }

        [Fact]
        public void A_town_whose_people_went_hungry_is_not_told_it_came_through_without_going_hungry()
        {
            (Settlement town, CoreMap map) = Town();
            NearMissThenRecovery(town, map, hungry: 3);

            Letter recovered = Assert.Single(LettersStartingWith("The stores will hold"));
            Assert.Contains("3 of our people went hungry", recovered.text, System.StringComparison.Ordinal);
            Assert.Contains("still weak with hunger", recovered.text, System.StringComparison.Ordinal);
            Assert.NotSame(LetterDefOf.PositiveEvent, recovered.def);

            var closeCall = Find.Storyteller.Chronicle.Where(e => e.incidentDefName.StartsWith("Close call:", System.StringComparison.Ordinal)).ToList();
            Assert.NotEmpty(closeCall);
            Assert.All(closeCall, e => Assert.DoesNotContain("without going hungry", e.incidentDefName, System.StringComparison.Ordinal));
            Assert.Contains(closeCall, e => e.incidentDefName.Contains("went hungry, but nobody starved"));
        }

        [Fact]
        public void A_town_nobody_in_which_went_hungry_still_hears_it_came_through_without_going_hungry()
        {
            (Settlement town, CoreMap map) = Town();
            NearMissThenRecovery(town, map, hungry: 0);

            Letter recovered = Assert.Single(LettersStartingWith("The stores will hold"));
            Assert.DoesNotContain("hungry", recovered.text, System.StringComparison.Ordinal);
            Assert.Same(LetterDefOf.PositiveEvent, recovered.def);
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Close call:", System.StringComparison.Ordinal)
                && e.incidentDefName.Contains("without going hungry"));
        }

        [Fact]
        public void A_want_that_killed_is_counted_in_lives_and_is_no_close_call()
        {
            Assert.Contains("cost the town 7 lives", FoodForecast.HungerCost(starved: 7, mostHungry: 30, hungryNow: 0), System.StringComparison.Ordinal);
            Assert.Contains("one life", FoodForecast.HungerCost(starved: 1, mostHungry: 1, hungryNow: 0), System.StringComparison.Ordinal);
            Assert.Equal("", FoodForecast.HungerCost(0, 0, 0));
            Assert.EndsWith("without going hungry.", FoodForecast.CloseCallText("Hollowmere", 0.5f, 0, 0), System.StringComparison.Ordinal);
            Assert.Contains("12 of our people went hungry, but nobody starved", FoodForecast.CloseCallText("Hollowmere", 0.5f, 0, 12), System.StringComparison.Ordinal);
        }

        [Fact]
        public void The_hungry_are_counted_off_the_malnourished_living()
        {
            (Settlement town, _) = Town(6);
            Assert.Equal(0, FoodForecast.Hungry(town));
            Starve(town.Citizens[0], 0.2f);
            Starve(town.Citizens[1], 0.6f);
            Assert.Equal(2, FoodForecast.Hungry(town));
        }

        [Fact]
        public void The_worst_hunger_of_a_watch_survives_a_save()
        {
            var entry = new global::SimWorld.Economy.FoodWatch.Entry { mostHungry = 9, hungerDeathsAtWarn = 3 };
            var loaded = Scribe.Load<global::SimWorld.Economy.FoodWatch.Entry>(Scribe.SaveToString(entry, "e"), "e");
            Assert.Equal(9, loaded.mostHungry);
            Assert.Equal(3, loaded.hungerDeathsAtWarn);
        }
    }
}
