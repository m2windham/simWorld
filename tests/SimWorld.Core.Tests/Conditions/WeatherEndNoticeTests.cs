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
    }
}
