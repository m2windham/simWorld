using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Weather;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using HarvestReckoning = global::SimWorld.Economy.HarvestReckoning;
using HarvestReckoningLetter = global::SimWorld.Economy.HarvestReckoningLetter;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// The autumn harvest reckoning (<see cref="HarvestReckoning"/>): once a year, when the fields stop, ample barns
    /// are one line of news, barns that reach the next crop with little over are one line too, and barns that will
    /// run dry before it are a letter offering only the edicts the town could issue right now. Answering issues the
    /// edict, before and after a save. Pinned as behaviour, never as day counts.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HarvestReckoningTests : ContentTestBase
    {
        public HarvestReckoningTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            NameUseChecker.Clear();
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static (Settlement Town, CoreMap Map) Town()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            var town = new Settlement(WorldObjectDefOf.Settlement, 9, null, "Barleycombe", 0);
            for (int i = 0; i < 5; i++) town.AddCitizen(new Pawn(DefDatabase<ThingDef>.GetNamed("Human"), "Reaper" + i));
            return (town, map);
        }

        private static void Stock(Settlement town, CoreMap map, float days)
        {
            float burn = HuntingInitiative.NutritionEatenPerDay(town, map);
            town.AddStore(Meal, (int)System.Math.Round(days * burn / Meal.ingestible!.nutrition) - town.StoreCountOf(Meal));
        }

        /// <summary>Days from tomorrow to the next crop, as the reckoning reads it, on this test's ground.</summary>
        private static float Winter(CoreMap map)
        {
            ThingDef crop = FarmingInitiative.CropFor(map)!;
            return HarvestCalendar.DaysToHarvestAfterNextGap(null, crop, HarvestCalendar.FieldFertility(map, crop),
                Find.TickManager.TicksAbs + GenDate.TicksPerDay);
        }

        private static List<Letter> Short() =>
            Find.LetterStack.LettersListForReading.Where(l => l.label.StartsWith("Short harvest", System.StringComparison.Ordinal)).ToList();

        private static bool Chronicled(string prefix) =>
            Find.Storyteller.Chronicle.Any(e => e.incidentDefName.StartsWith(prefix, System.StringComparison.Ordinal));

        [Fact]
        public void There_is_one_reckoning_day_a_year_and_it_falls_as_the_fields_stop()
        {
            var steppe = new MapClimate { averageTemperature = 4f, latitude = 55f };
            foreach (MapClimate? climate in new[] { null, steppe })
            {
                var days = new List<int>();
                for (int d = 0; d < GenDate.DaysPerYear; d++)
                {
                    if (HarvestReckoning.IsReckoningDay(climate, (long)d * GenDate.TicksPerDay)) days.Add(d);
                }
                Assert.Single(days);
                if (climate == null) continue;
                int today = HarvestCalendar.TwelfthAt((long)days[0] * GenDate.TicksPerDay);
                int tomorrow = HarvestCalendar.TwelfthAt((long)(days[0] + 1) * GenDate.TicksPerDay);
                Assert.True(HarvestCalendar.GrowsIn(climate, today));
                Assert.False(HarvestCalendar.GrowsIn(climate, tomorrow));
            }
        }

        [Fact]
        public void Ample_barns_are_one_line_of_news_and_no_letter()
        {
            (Settlement town, CoreMap map) = Town();
            Stock(town, map, Winter(map) + FarmingTuning.LeanMonthDays + 10f);

            Assert.Null(HarvestReckoning.Reckon(town, map, null));
            Assert.Empty(Find.LetterStack.LettersListForReading);
            Assert.True(Chronicled("Harvest home: the barns at Barleycombe"));
        }

        [Fact]
        public void Barns_that_reach_the_next_crop_with_little_over_are_news_not_a_question()
        {
            (Settlement town, CoreMap map) = Town();
            Stock(town, map, Winter(map) + FarmingTuning.LeanMonthDays / 2f);

            Assert.Null(HarvestReckoning.Reckon(town, map, null));
            Assert.Empty(Find.LetterStack.LettersListForReading);
            Assert.True(Chronicled("Harvest home, a thin one"));
        }

        [Fact]
        public void Barns_that_run_dry_before_the_next_crop_ask_with_only_edicts_the_town_can_issue()
        {
            (Settlement town, CoreMap map) = Town();
            Stock(town, map, Winter(map) / 3f);

            HarvestReckoningLetter? letter = HarvestReckoning.Reckon(town, map, null) as HarvestReckoningLetter;
            Assert.NotNull(letter);
            Assert.Single(Short());
            Assert.Contains("Barleycombe", letter!.text);
            Assert.Contains("run dry", letter.text);

            Assert.Equal(letter.choices.Count, letter.Edicts.Count);
            Assert.Equal("", letter.Edicts[letter.Edicts.Count - 1]); // leaving things be is always on offer
            for (int i = 0; i < letter.Edicts.Count - 1; i++)
            {
                Assert.True(Find.God.CanActivate(DefDatabase<EdictDef>.GetNamed(letter.Edicts[i])), letter.Edicts[i]);
            }
            foreach (string name in new[] { "LeanRations", "HuntersMandate", "HarvestFeast" })
            {
                bool offered = letter.Edicts.Contains(name);
                Assert.Equal(Find.God.CanActivate(DefDatabase<EdictDef>.GetNamed(name)), offered);
            }
        }

        [Fact]
        public void Answering_issues_the_edict_even_after_a_save_and_load()
        {
            (Settlement town, CoreMap map) = Town();
            Stock(town, map, Winter(map) / 3f);
            HarvestReckoningLetter letter = (HarvestReckoningLetter)HarvestReckoning.Reckon(town, map, null)!;
            int pick = letter.Edicts.ToList().FindIndex(e => e.Length > 0);
            Assert.True(pick >= 0, "the default era offers at least one edict");
            EdictDef edict = DefDatabase<EdictDef>.GetNamed(letter.Edicts[pick]);

            // Saved the way a game saves it: inside the letter stack, which writes each letter's class.
            string xml = Scribe.SaveToString(Find.LetterStack, "letters");
            LetterStack loaded = Scribe.Load<LetterStack>(xml, "letters", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            var back = Assert.IsType<HarvestReckoningLetter>(Assert.Single(loaded.LettersListForReading));
            Assert.Equal(letter.Edicts, back.Edicts);
            Assert.Equal(letter.choices.Select(c => c.label), back.choices.Select(c => c.label));
            Assert.All(back.choices.Where((c, i) => back.Edicts[i].Length > 0), c => Assert.NotNull(c.action));

            Find.LetterStack = loaded;
            GodCommandResult result = GodCommands.ResolveLetterChoice(back.letterID, pick);
            Assert.True(result.Changed, result.Reason);
            Assert.True(Find.God.IsIssued(edict) || Find.God.IsActive(edict), edict.defName);
        }

        [Fact]
        public void The_reckoning_is_held_once_a_year()
        {
            (Settlement town, CoreMap map) = Town();
            Stock(town, map, 1f);
            int held = 0;
            for (int d = 0; d < 2 * GenDate.DaysPerYear; d++)
            {
                Find.TickManager.DebugSetTicksGame(d * GenDate.TicksPerDay);
                if (HarvestReckoning.RunDay(town, map)) held++;
            }
            Assert.Equal(2, held);
        }

        [Fact]
        public void A_recovery_on_the_day_of_a_short_harvest_goes_to_the_chronicle_not_the_letters()
        {
            (Settlement town, CoreMap map) = Town();
            var watch = global::SimWorld.Economy.FoodWatch.Current.For(town.tile);
            // Warned earlier; the stores have since held for days, so today would bring the recovery letter.
            watch.warned = true;
            watch.lastWarnTick = 0; // the warning letter went out
            watch.safeDays = global::SimWorld.Economy.FoodForecastTuning.RecoveryDays;
            Stock(town, map, Winter(map) * 0.75f); // short of the winter, but past the line a recovery is told at (backlog 116)
            for (int d = 0; d <= global::SimWorld.Economy.FoodForecastTuning.TrendDays; d++) watch.readings.Add(town.StoreCountOf(Meal) * Meal.ingestible!.nutrition);

            Assert.NotNull(HarvestReckoning.Reckon(town, map, null));
            global::SimWorld.Economy.FoodForecast.RunDay(town, map);

            Assert.Single(Short());
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label.StartsWith("The stores will hold", System.StringComparison.Ordinal));
            Assert.True(Chronicled("Recovery: the stores at Barleycombe"));
            Assert.False(watch.warned);
        }
    }
}
