using SimWorld.Conditions;
using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Conditions
{
    /// <summary>
    /// Backlog 128: the season's dispatch says weather "passed without lasting harm" only when something counted its
    /// harm. A dry thunderstorm's fires are tallied by nothing, so it is named and nothing is claimed for it
    /// (handsoff-99 day 90: "a dry thunderstorm, and it passed without lasting harm" in the dispatch of the day a raid
    /// wounded seven).
    /// </summary>
    public class StormDispatchTests : ContentTestBase
    {
        public StormDispatchTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.LetterStack = new LetterStack();
        }

        private static void RunOut(CoreWorld world, string defName, float days)
        {
            GameCondition c = GameConditionMaker.MakeCondition(DefDatabase<GameConditionDef>.GetNamed(defName), (int)(days * GenDate.TicksPerDay));
            world.gameConditionManager.RegisterCondition(c);
            Find.TickManager.DebugSetTicksGame(c.startTick + c.duration + 1);
            world.gameConditionManager.GameConditionManagerTick();
        }

        [Fact]
        public void A_dry_thunderstorm_is_named_in_the_dispatch_and_never_said_to_have_done_no_harm()
        {
            var world = new CoreWorld();
            Find.World = world;
            RunOut(world, "Flashstorm", 0.08f);

            Assert.Empty(Find.Storyteller.seasonDispatch.Weather);
            string line = Assert.Single(Find.Storyteller.seasonDispatch.WeatherSeen);
            Assert.StartsWith("a dry thunderstorm", line, System.StringComparison.Ordinal);

            SeasonDispatch d = Find.Storyteller.seasonDispatch;
            string text = SeasonDispatch.DispatchText(new string[0], d.Weather, default, d.DeadlyWeather, null, null, d.WeatherSeen)!;
            Assert.Contains("The weather brought a dry thunderstorm.", text, System.StringComparison.Ordinal);
            Assert.DoesNotContain("without lasting harm", text, System.StringComparison.Ordinal);
        }

        [Fact]
        public void Beside_counted_harmless_weather_the_storm_is_still_only_named()
        {
            var world = new CoreWorld();
            Find.World = world;
            RunOut(world, "ColdSnap", 2f);
            RunOut(world, "Flashstorm", 0.08f);

            SeasonDispatch d = Find.Storyteller.seasonDispatch;
            string text = SeasonDispatch.DispatchText(new string[0], d.Weather, default, d.DeadlyWeather, null, null, d.WeatherSeen)!;
            Assert.Contains("and it passed without lasting harm.", text, System.StringComparison.Ordinal);
            Assert.Contains("There was also a dry thunderstorm.", text, System.StringComparison.Ordinal);
            Assert.DoesNotContain("thunderstorm, and it passed", text, System.StringComparison.Ordinal);
        }

        [Fact]
        public void Uncounted_weather_survives_a_save()
        {
            var dispatch = new SeasonDispatch();
            dispatch.NoteWeatherSeen("a dry thunderstorm");
            string xml = Scribe.SaveToString(dispatch, "dispatch");
            SeasonDispatch loaded = Scribe.Load<SeasonDispatch>(xml, "dispatch");
            Assert.Equal("a dry thunderstorm", Assert.Single(loaded.WeatherSeen));

            SeasonDispatch fromOld = Scribe.Load<SeasonDispatch>(xml.Replace("weatherSeen", "somethingElse"), "dispatch");
            Assert.Empty(fromOld.WeatherSeen);
        }
    }
}
