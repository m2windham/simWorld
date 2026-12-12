using SimWorld.Defs;
using SimWorld.Conditions;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Conditions
{
    /// <summary>
    /// A spell of weather that ends says what it cost, or goes into the season's dispatch (lane L1, Boredom
    /// C2): the Dec 11 logs had 18 "the heat wave has passed" letters in one run, none saying what it cost.
    /// </summary>
    public class WeatherEndNoticeTests : ContentTestBase
    {
        public WeatherEndNoticeTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.LetterStack = new LetterStack();
        }

        private static float DaysOfFood(int people, float days) =>
            people * SimWorld.Needs.Need_Food.BaseFoodFallPerTick * GenDate.TicksPerDay * days;

        [Fact]
        public void A_real_cost_is_said_in_days_of_food_for_the_people_there_are()
        {
            string? sentence = GameCondition.CostSentence(DaysOfFood(20, 4f), 20);
            Assert.NotNull(sentence);
            Assert.Contains("4 days of food", sentence);
            Assert.Contains("20 people", sentence);
        }

        [Fact]
        public void A_cost_too_small_to_notice_or_nobody_to_feed_is_no_letter()
        {
            Assert.Null(GameCondition.CostSentence(DaysOfFood(20, 0.1f), 20));
            Assert.Null(GameCondition.CostSentence(DaysOfFood(20, 4f), 0));
            Assert.Null(GameCondition.CostSentence(0f, 20));
        }

        [Fact]
        public void A_spell_counts_only_what_was_denied_after_it_began()
        {
            var world = new CoreWorld();
            Find.World = world;
            Find.Storyteller.resourceImpact.RecordNutritionDenied("Drought", 10f);

            var drought = (GameCondition_Drought)GameConditionMaker.MakeCondition(DroughtGameConditionDefOf.Drought, GenDate.TicksPerDay);
            world.gameConditionManager.RegisterCondition(drought);
            Find.Storyteller.resourceImpact.RecordNutritionDenied("Drought", 5f);

            Assert.Equal(5f, drought.NutritionDeniedSinceStart, 3);
        }

        [Fact]
        public void A_drought_that_cost_nothing_ends_in_the_dispatch_not_a_letter()
        {
            var world = new CoreWorld();
            Find.World = world;
            var drought = (GameCondition_Drought)GameConditionMaker.MakeCondition(DroughtGameConditionDefOf.Drought, GenDate.TicksPerDay * 3);
            world.gameConditionManager.RegisterCondition(drought);

            Find.TickManager.DebugSetTicksGame(drought.startTick + drought.duration + 1);
            world.gameConditionManager.GameConditionManagerTick();

            Assert.Empty(Find.LetterStack.LettersListForReading);
            string line = Assert.Single(Find.Storyteller.seasonDispatch.Weather);
            Assert.StartsWith("a drought of 3", line);
        }

        [Fact]
        public void The_baseline_survives_a_save()
        {
            var world = new CoreWorld();
            Find.World = world;
            Find.Storyteller.resourceImpact.RecordNutritionDenied("Drought", 7f);
            var drought = (GameCondition_Drought)GameConditionMaker.MakeCondition(DroughtGameConditionDefOf.Drought, GenDate.TicksPerDay);
            world.gameConditionManager.RegisterCondition(drought);

            GameCondition loaded = Scribe.Load<GameCondition_Drought>(Scribe.SaveToString(drought, "c"), "c");
            Assert.Equal(7f, loaded.nutritionDeniedAtStart, 3);
        }
    
        private static GameCondition StartSpell(CoreWorld world, string defName, float days)
        {
            GameCondition c = GameConditionMaker.MakeCondition(DefDatabase<GameConditionDef>.GetNamed(defName), (int)(days * GenDate.TicksPerDay));
            world.gameConditionManager.RegisterCondition(c);
            return c;
        }

        private static void Died(string hediff, int n)
        {
            for (int i = 0; i < n; i++)
            {
                Find.Storyteller.deaths.Record(SimWorld.Pawns.DeathCause.Exposure);
                Find.Storyteller.deaths.RecordDiedOf(hediff);
            }
        }

        private static void EndSpell(CoreWorld world, GameCondition c)
        {
            Find.TickManager.DebugSetTicksGame(c.startTick + c.duration + 1);
            world.gameConditionManager.GameConditionManagerTick();
        }

        /// <summary>
        /// Handsoff-99: five babies froze on day 236, the day after a cold snap began, and the winter dispatch said the
        /// cold snap "passed without lasting harm". A spell of cold that killed ends in a letter that counts its dead,
        /// and the dispatch carries it with them; only deaths of the cold, and only those since it began, are its.
        /// </summary>
        [Fact]
        public void A_cold_snap_that_killed_says_how_many_died_of_the_cold_and_the_dispatch_does_not_call_it_harmless()
        {
            var world = new CoreWorld();
            Find.World = world;
            Died("Hypothermia", 2); // an earlier winter's dead are not this spell's
            GameCondition snap = StartSpell(world, "ColdSnap", 3f);
            Died("Hypothermia", 5);
            Died("Heatstroke", 1);   // not the cold's
            Died("BloodLoss", 1);
            Assert.Equal(5, snap.HarmDeathsSinceStart);

            EndSpell(world, snap);

            Letter over = Assert.Single(Find.LetterStack.LettersListForReading);
            Assert.Equal("Cold snap over", over.label);
            Assert.Contains("5 of our people died of the cold in it.", over.text, System.StringComparison.Ordinal);
            Assert.Empty(Find.Storyteller.seasonDispatch.Weather);
            string line = Assert.Single(Find.Storyteller.seasonDispatch.DeadlyWeather);
            Assert.Contains("a cold snap of 3 days, in which 5 of our people died of the cold", line, System.StringComparison.Ordinal);

            string? text = global::SimWorld.Letters.SeasonDispatch.DispatchText(new string[0], Find.Storyteller.seasonDispatch.Weather,
                default, Find.Storyteller.seasonDispatch.DeadlyWeather);
            Assert.NotNull(text);
            Assert.Contains("5 of our people died of the cold", text!, System.StringComparison.Ordinal);
            Assert.DoesNotContain("without lasting harm", text!, System.StringComparison.Ordinal);
        }

        [Fact]
        public void A_heat_wave_counts_its_heatstroke_and_harmless_weather_beside_it_is_still_told_as_harmless()
        {
            var world = new CoreWorld();
            Find.World = world;
            GameCondition wave = StartSpell(world, "HeatWave", 2f);
            Died("Heatstroke", 1);
            Died("Hypothermia", 3);
            EndSpell(world, wave);

            Assert.Contains("one of our people died of the heat", Assert.Single(Find.Storyteller.seasonDispatch.DeadlyWeather), System.StringComparison.Ordinal);
            Find.Storyteller.seasonDispatch.NoteWeather("a dry thunderstorm");
            string? text = global::SimWorld.Letters.SeasonDispatch.DispatchText(new string[0], Find.Storyteller.seasonDispatch.Weather,
                default, Find.Storyteller.seasonDispatch.DeadlyWeather);
            Assert.Contains("one of our people died of the heat", text!, System.StringComparison.Ordinal);
            Assert.Contains("It also brought a dry thunderstorm, which passed without lasting harm.", text!, System.StringComparison.Ordinal);
        }

        [Fact]
        public void A_cold_snap_nobody_died_in_still_goes_quietly_into_the_dispatch()
        {
            var world = new CoreWorld();
            Find.World = world;
            GameCondition snap = StartSpell(world, "ColdSnap", 2f);
            Died("BloodLoss", 2);
            EndSpell(world, snap);
            Assert.Empty(Find.LetterStack.LettersListForReading);
            Assert.Empty(Find.Storyteller.seasonDispatch.DeadlyWeather);
            Assert.StartsWith("a cold snap of 2", Assert.Single(Find.Storyteller.seasonDispatch.Weather), System.StringComparison.Ordinal);
        }

        [Fact]
        public void The_dead_baseline_and_the_ledgers_count_by_hediff_survive_a_save()
        {
            var world = new CoreWorld();
            Find.World = world;
            Died("Hypothermia", 4);
            GameCondition snap = StartSpell(world, "ColdSnap", 2f);
            GameCondition loaded = Scribe.Load<GameCondition_TemperatureOffset>(Scribe.SaveToString(snap, "c"), "c");
            Assert.Equal(4, loaded.harmDeathsAtStart);

            var ledger = Scribe.Load<global::SimWorld.Director.DeathLedger>(Scribe.SaveToString(Find.Storyteller.deaths, "d"), "d");
            Assert.Equal(4, ledger.DiedOf("Hypothermia"));
            Assert.Equal(0, ledger.DiedOf("Heatstroke"));
            Assert.Equal(4, ledger.Total);
        }
    }
}
