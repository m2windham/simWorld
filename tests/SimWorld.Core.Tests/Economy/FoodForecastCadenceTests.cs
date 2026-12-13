using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.God;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using FoodForecast = global::SimWorld.Economy.FoodForecast;
using FoodForecastTuning = global::SimWorld.Economy.FoodForecastTuning;
using FoodWatch = global::SimWorld.Economy.FoodWatch;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// Backlog 116: the stores letters are told on change, not on a timer. Every seed-99 run had "Stores nearly
    /// empty" every three days for 300 days, and "N days before the rice comes in" for forty days while the stores
    /// sat at 0. A steward reports when the want starts, when it gets materially worse, when it truly ends, and a
    /// standing want only at long intervals; a town that eats its field as it is cut is told so once. Real danger
    /// is never held back: a drop to under a day and the start of starving are told the day they happen.
    /// </summary>
    [Collection("GlobalDefs")]
    public class FoodForecastCadenceTests : ContentTestBase
    {
        public FoodForecastCadenceTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            NameUseChecker.Clear();
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private (Settlement Town, CoreMap Map) Town(int people = 5)
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            var town = new Settlement(WorldObjectDefOf.Settlement, 7, null, "Hollowmere", 0);
            for (int i = 0; i < people; i++) town.AddCitizen(NewHuman("Eater" + i));
            return (town, map);
        }

        private static void SetDaysOfFood(Settlement town, CoreMap map, float days)
        {
            float burn = HuntingInitiative.NutritionEatenPerDay(town, map);
            int want = (int)System.Math.Round(days * burn / Meal.ingestible!.nutrition);
            town.AddStore(Meal, want - town.StoreCountOf(Meal));
        }

        private static void Day(int day) => Find.TickManager.DebugSetTicksGame(day * GenDate.TicksPerDay);

        private static List<Letter> Labelled(string prefix) =>
            Find.LetterStack.LettersListForReading.Where(l => l.label.StartsWith(prefix, System.StringComparison.Ordinal)).ToList();

        private static int StoresLetters() =>
            Labelled("Stores nearly empty").Count + Labelled("Food will run short").Count + Labelled("Living hand to mouth").Count;

        /// <summary>The seed-99 shape: two or three days of food, slipping and topping up by turns, for half a year.</summary>
        [Fact]
        public void A_town_hovering_near_empty_is_not_told_the_same_thing_every_few_days()
        {
            (Settlement town, CoreMap map) = Town();
            float[] cycle = { 2.9f, 2.6f, 2.3f, 2.0f, 1.7f, 2.4f };
            const int days = 180;
            for (int d = 0; d <= days; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, cycle[d % cycle.Length]);
                FoodForecast.RunDay(town, map);
            }

            int letters = StoresLetters();
            Assert.True(letters >= 2, "a want that lasts half a year is told more than once (" + letters + ")");
            Assert.True(letters <= days / (int)FoodForecastTuning.QuietDays + 3,
                letters + " stores letters in " + days + " days of the same want");
        }

        [Fact]
        public void A_drop_to_under_a_day_is_told_the_day_it_happens()
        {
            (Settlement town, CoreMap map) = Town();
            int d = 0;
            for (; d <= 12; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, System.Math.Max(2.5f, 8f - d));
                FoodForecast.RunDay(town, map);
            }
            int before = StoresLetters();
            Assert.True(before >= 1);

            Day(d);
            SetDaysOfFood(town, map, 0.4f);
            FoodForecast.RunDay(town, map);
            Assert.Equal(before + 1, StoresLetters());
        }

        /// <summary>Handsoff-99 days 33 to 67: "will hold" at 3 or 4 days of food, then "nearly empty" the next day,
        /// four times over. A climb back to a few days is not a recovery worth a letter, and a dip no worse than the
        /// last warning is not a new one; a real recovery still is.</summary>
        [Fact]
        public void A_store_that_dips_and_recovers_by_turns_is_told_once_and_a_real_recovery_still_is()
        {
            (Settlement town, CoreMap map) = Town();
            int d = 0;
            void Run(float days)
            {
                Day(d++);
                SetDaysOfFood(town, map, days);
                FoodForecast.RunDay(town, map);
            }

            for (int k = 0; k <= 7; k++) Run(System.Math.Max(2.4f, 4.2f - 0.3f * k));
            int told = StoresLetters();
            Assert.True(told >= 1);

            for (int round = 0; round < 3; round++)
            {
                for (int k = 0; k < 7; k++) Run(4f);
                for (int k = 0; k <= 7; k++) Run(System.Math.Max(2.4f, 4.2f - 0.3f * k));
            }
            Assert.Empty(Labelled("The stores will hold"));
            // Forty-five days of the same want: at most the one reminder a standing want gets after QuietDays.
            Assert.InRange(StoresLetters(), told, told + 1);

            for (int k = 0; k < 8; k++) Run(40f);
            Assert.Single(Labelled("The stores will hold"));
        }

        /// <summary>Handsoff-99 days 377 to 424: "5 days before the rice comes in" for forty days while each stalk
        /// was eaten as it was cut. Once the promised harvest has come and gone, the town is told plainly, once,
        /// that its field is too small for it, and the rolling date is not repeated.</summary>
        [Fact]
        public void A_town_eating_its_field_as_it_is_cut_is_told_once_that_the_field_is_too_small()
        {
            (Settlement town, CoreMap map) = Town();
            ThingDef crop = FarmingInitiative.CropFor(map)!;
            Assert.NotNull(crop);
            // A crop in the ground that never seems to ripen: nothing ticks the map, so the forecast stays put.
            for (int x = 5; x <= 7; x++)
            {
                var plant = (Plant)GenSpawn.Spawn(ThingMaker.MakeThing(crop), new IntVec3(x, 0, 5), map);
                plant.Growth = 0.1f;
            }

            float promised = -1f;
            for (int d = 0; d <= 90; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 0.5f);
                FoodForecast.Reading r = FoodForecast.RunDay(town, map);
                if (promised < 0f && r.Short) promised = r.DaysToHarvest;
            }
            Assert.True(promised > 0f && promised < 60f, "the forecast promised a harvest (" + promised + " days)");

            Letter told = Assert.Single(Labelled("Living hand to mouth"));
            Assert.Contains("too small for 5 mouths", told.text);
            Assert.DoesNotContain(" off.", told.text);

            // Nothing after it promises the date again.
            int at = Find.LetterStack.LettersListForReading.ToList().IndexOf(told);
            foreach (Letter later in Find.LetterStack.LettersListForReading.Skip(at + 1).Where(l => l.label.StartsWith("Stores nearly empty", System.StringComparison.Ordinal)))
            {
                Assert.DoesNotContain(" off.", later.text);
            }
            Assert.True(StoresLetters() <= 90 / (int)FoodForecastTuning.QuietDays + 3, StoresLetters() + " stores letters in 90 days");
        }

        [Fact]
        public void The_start_of_starving_is_told_at_once_and_again_only_when_it_spreads()
        {
            (Settlement town, CoreMap map) = Town(people: 8);
            List<Pawn> people = town.Citizens.ToList();
            int d = 0;
            void Run()
            {
                Day(d++);
                SetDaysOfFood(town, map, 0.3f);
                FoodForecast.RunDay(town, map);
            }

            for (int k = 0; k < 6; k++) Run();
            Assert.Empty(Labelled("Starving"));

            people[0].needs!.food!.CurLevel = 0f;
            Run();
            Letter first = Assert.Single(Labelled("Starving"));
            Assert.Contains("1 of its people is", first.text);

            for (int k = 0; k < 5; k++)
            {
                people[0].needs!.food!.CurLevel = 0f;
                Run();
            }
            Assert.Single(Labelled("Starving"));

            for (int i = 0; i < 5; i++) people[i].needs!.food!.CurLevel = 0f;
            Run();
            List<Letter> starving = Labelled("Starving");
            Assert.Equal(2, starving.Count);
            Assert.Contains("5 of its 8 people are", starving[1].text);
            Assert.Contains("up from 1", starving[1].text);
        }

        [Fact]
        public void The_cadence_survives_a_save_and_load()
        {
            (Settlement town, CoreMap map) = Town();
            for (int d = 0; d <= 8; d++)
            {
                Day(d);
                SetDaysOfFood(town, map, 12f - d);
                FoodForecast.RunDay(town, map);
            }
            FoodWatch.Entry before = FoodWatch.Current.For(town.tile);
            before.handToMouthToldTick = 4 * GenDate.TicksPerDay;
            before.lastRecoveryLetterTick = 2 * GenDate.TicksPerDay;
            before.harvestDueTick = 20 * GenDate.TicksPerDay;
            before.starvingTold = 3;
            before.fedDays = 2;
            Assert.True(before.warnedDaysOfFood < float.MaxValue);

            string xml = Scribe.SaveToString(Find.God, "god");
            GodManager loaded = Scribe.Load<GodManager>(xml, "god", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Find.God = loaded;

            FoodWatch.Entry after = FoodWatch.Current.For(town.tile);
            Assert.NotSame(before, after);
            Assert.Equal(before.warnedDaysOfFood, after.warnedDaysOfFood);
            Assert.Equal(before.warnedRunsDry, after.warnedRunsDry);
            Assert.Equal(before.handToMouthToldTick, after.handToMouthToldTick);
            Assert.Equal(before.lastRecoveryLetterTick, after.lastRecoveryLetterTick);
            Assert.Equal(before.harvestDueTick, after.harvestDueTick);
            Assert.Equal(before.starvingTold, after.starvingTold);
            Assert.Equal(before.fedDays, after.fedDays);
        }
    }
}
