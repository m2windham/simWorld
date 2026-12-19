using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using FoodForecast = global::SimWorld.Economy.FoodForecast;
using FoodForecastTuning = global::SimWorld.Economy.FoodForecastTuning;
using FoodWatch = global::SimWorld.Economy.FoodWatch;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// The hungry gap seen coming (<see cref="FoodForecast"/>): a store falling faster than the harvest can
    /// refill it is announced once, in numbers, with the levers named; a store that holds is never announced;
    /// and a town that was warned is told when the danger has passed. Pinned as behaviour (which letter, once,
    /// and when), never as the tuning's literals.
    /// </summary>
    [Collection("GlobalDefs")]
    public class FoodForecastTests : ContentTestBase
    {
        public FoodForecastTests(CoreContentFixture content) : base(content)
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

        /// <summary>Sets the ledger to <paramref name="days"/> of the town's food, in plain meals.</summary>
        private static void SetDaysOfFood(Settlement town, CoreMap map, float days)
        {
            float burn = HuntingInitiative.NutritionEatenPerDay(town, map);
            int want = (int)System.Math.Round(days * burn / Meal.ingestible!.nutrition);
            town.AddStore(Meal, want - town.StoreCountOf(Meal));
        }

        private static void Day(int day) => Find.TickManager.DebugSetTicksGame(day * GenDate.TicksPerDay);

        private static List<Letter> LettersStartingWith(string prefix) =>
            Find.LetterStack.LettersListForReading.Where(l => l.label.StartsWith(prefix, System.StringComparison.Ordinal)).ToList();

        [Fact]
        public void A_store_falling_short_of_the_harvest_is_announced_once_with_the_numbers_and_the_levers()
        {
            (Settlement town, CoreMap map) = Town();
            // Twelve days of food, eaten down a day's worth a day: nothing comes in.
            for (int d = 0; d <= 8; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 12f - d);
                FoodForecast.RunDay(town, map);
            }

            List<Letter> warnings = LettersStartingWith("Food will run short");
            Assert.Single(warnings);
            string text = warnings[0].text;
            Assert.Contains("Hollowmere", text);
            Assert.Contains("5 mouths", text);
            Assert.Contains("days of food", text);
            Assert.Contains(" off.", text); // the days until the crop
            Assert.Contains("What can be done", text);
            Assert.Contains("caravan", text);
        }

        [Fact]
        public void A_store_that_is_rising_or_holding_is_never_announced()
        {
            (Settlement town, CoreMap map) = Town();
            for (int d = 0; d <= 12; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 4f + d * 0.5f); // little in hand, but filling
                FoodForecast.RunDay(town, map);
            }
            Assert.Empty(LettersStartingWith("Food will run short"));
            Assert.Empty(LettersStartingWith("Stores nearly empty"));
        }

        [Fact]
        public void A_fall_the_harvest_will_outrun_is_not_announced()
        {
            (Settlement town, CoreMap map) = Town();
            // Sixty days of food falling a day a day lasts far past a crop sown today.
            for (int d = 0; d <= 8; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 60f - d);
                FoodForecast.RunDay(town, map);
            }
            Assert.Empty(Find.LetterStack.LettersListForReading);
        }

        [Fact]
        public void A_warned_town_is_told_when_the_stores_hold_again_and_a_near_miss_is_kept_as_a_close_call()
        {
            (Settlement town, CoreMap map) = Town();
            int d = 0;
            for (; d <= 8; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 12f - d);
                FoodForecast.RunDay(town, map);
            }
            Assert.Single(LettersStartingWith("Food will run short"));

            // A caravan's grain, say: the stores jump and stay up.
            for (int k = 0; k < 8; k++, d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 40f);
                FoodForecast.RunDay(town, map);
            }

            List<Letter> recovered = LettersStartingWith("The stores will hold");
            Assert.Single(recovered);
            Assert.StartsWith("Recovery:", recovered[0].text);
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Close call:", System.StringComparison.Ordinal));
        }

        [Fact]
        public void A_store_nearly_empty_and_still_falling_is_always_announced()
        {
            (Settlement town, CoreMap map) = Town();
            // Short the whole way down, so the first letter comes early; the nearly-empty one still follows.
            for (int d = 0; d <= 10; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, System.Math.Max(0.5f, 9f - d));
                FoodForecast.RunDay(town, map);
            }
            Assert.NotEmpty(LettersStartingWith("Food will run short"));
            Assert.NotEmpty(LettersStartingWith("Stores nearly empty"));
        }

        [Fact]
        public void The_watch_survives_a_save_and_load_with_the_game()
        {
            (Settlement town, CoreMap map) = Town();
            for (int d = 0; d <= 8; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 12f - d);
                FoodForecast.RunDay(town, map);
            }
            FoodWatch.Entry before = FoodWatch.Current.For(town.tile);
            Assert.True(before.warned);

            string xml = Scribe.SaveToString(Find.God, "god");
            GodManager loaded = Scribe.Load<GodManager>(xml, "god", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Find.God = loaded;

            FoodWatch.Entry after = FoodWatch.Current.For(town.tile);
            Assert.NotSame(before, after);
            Assert.True(after.warned);
            Assert.Equal(before.lastWarnTick, after.lastWarnTick);
            Assert.Equal(before.readings, after.readings);
            Assert.Equal(before.lowestDaysOfFood, after.lowestDaysOfFood);
        }

        [Fact]
        public void A_town_living_hand_to_mouth_is_told_once_though_its_stores_are_not_falling()
        {
            (Settlement town, CoreMap map) = Town();
            for (int d = 0; d <= 20; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 0.5f); // flat, and under a day
                FoodForecast.RunDay(town, map);
            }

            List<Letter> warnings = LettersStartingWith("Stores nearly empty");
            Assert.Single(warnings);
            Assert.Contains("all but empty", warnings[0].text);
            Assert.DoesNotContain("run dry in", warnings[0].text);
        }
    
        /// <summary>
        /// Handsoff-99 day 543: three days of food, falling slowly enough to last about 18 days, with the crop four
        /// days off. The letter opened "The stores will not last to the harvest" and then gave the numbers that said
        /// they would. A nearly empty store is still announced, but its first sentence agrees with its trend.
        /// </summary>
        [Fact]
        public void A_nearly_empty_store_that_reaches_the_harvest_is_not_told_it_will_not()
        {
            const float burn = 10f;
            var r = new FoodForecast.Reading(stock: 2.8f * burn, burnPerDay: burn, fallPerDay: burn / 6f, daysToHarvest: 4f, hasTrend: true, stockThen: 4f * burn);
            Assert.True(r.Short, "a store under the critical floor was not announced");
            Assert.False(r.RunsDryFirst);
            string opening = FoodForecast.Opening(r, followUp: false, lastDaysLeft: float.PositiveInfinity);
            Assert.DoesNotContain("will not last", opening);
            Assert.Contains("should reach the harvest", opening);

            var dry = new FoodForecast.Reading(stock: 3f * burn, burnPerDay: burn, fallPerDay: burn, daysToHarvest: 10f, hasTrend: true, stockThen: 8f * burn);
            Assert.True(dry.RunsDryFirst);
            Assert.Contains("will not last", FoodForecast.Opening(dry, followUp: false, lastDaysLeft: float.PositiveInfinity));
        }

        /// <summary>A follow-up says the stores fall faster only when they run dry sooner than the last letter said.</summary>
        [Fact]
        public void A_follow_up_says_faster_only_when_the_stores_run_dry_sooner()
        {
            const float burn = 10f;
            var r = new FoodForecast.Reading(stock: 4f * burn, burnPerDay: burn, fallPerDay: burn / 2f, daysToHarvest: 12f, hasTrend: true, stockThen: 6.5f * burn);
            Assert.Equal(8f, r.DaysLeft, 3);
            Assert.DoesNotContain("faster", FoodForecast.Opening(r, followUp: true, lastDaysLeft: 6f));
            Assert.Contains("faster", FoodForecast.Opening(r, followUp: true, lastDaysLeft: 12f));
        }

        /// <summary>
        /// Handsoff-99 day 480: "They stand at 4 days of food, at the rate they are falling they last about 530 days."
        /// A store falling by a hundredth of a day's eating a day held about level; its trend is not turned into a
        /// date, in the recovery or in a warning.
        /// </summary>
        [Fact]
        public void A_store_that_is_barely_falling_is_not_given_a_date()
        {
            (Settlement town, CoreMap map) = Town(people: 30);
            int d = 0;
            // Down to six days, not four: a recovery is lettered only once the stores clearly hold (backlog 116).
            for (; d <= 8; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 14f - d);
                FoodForecast.RunDay(town, map);
            }
            Assert.Single(LettersStartingWith("Food will run short"));

            // Then the hunters and foragers bring in nearly all the town eats: the stores slip a little each day.
            for (int k = 0; k < 15; k++, d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 6f - 0.03f * k);
                FoodForecast.RunDay(town, map);
            }

            Letter recovered = Assert.Single(LettersStartingWith("The stores will hold"));
            Assert.DoesNotContain("last about", recovered.text);
            Assert.DoesNotContain("more than a year", recovered.text);
            Assert.Contains("all but stopped falling", recovered.text);

            var level = new FoodForecast.Reading(stock: 2f, burnPerDay: 1f, fallPerDay: 0.01f, daysToHarvest: 4f, hasTrend: true, stockThen: 2.05f);
            Assert.True(level.BarelyFalling);
            Assert.DoesNotContain("run dry", FoodForecast.Opening(level, followUp: false, lastDaysLeft: float.PositiveInfinity));
        }
    }
}
