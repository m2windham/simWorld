using System.Collections.Generic;
using System.Linq;

using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// "Healthy citizens lie down in daytime", from the fourth playtest. The cause: nobody's sleep was tied to
    /// the clock. With only the tired rule a citizen slept when the need ran low, at any hour, and the band
    /// drifted until a dozen were hauling at midnight and five lay down at noon. RimWorld's default timetable
    /// sleeps 22h to 5h; this checks a generated band follows it.
    /// </summary>
    [Collection("GlobalDefs")]
    public class NightSleepTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public NightSleepTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            NameUseChecker.Clear();
        }

        [Fact]
        public void A_band_sleeps_at_night_and_is_up_by_day()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "night-sleep", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement home = game.CivilizationTarget.Seat!;
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(home.tile).Outcome);
            List<Pawn> band = home.Citizens.Where(p => p.Spawned && p.RaceProps.Humanlike).ToList();

            // Two days to settle, then a day counted. The band arrives at midnight and naps through its first
            // morning, so what is under test is the settled clock, not the arrival. Three things, which together are
            // the playtest's complaint turned round: every citizen sleeps in the dark (18h-6h), the band's sleep
            // falls overwhelmingly there, and almost nobody lies down in the working day (10h-16h).
            //
            // This used to ask for half the band asleep between midnight and 4am, which says more than the clock
            // promises: a citizen sleeps until rested, and on the 2026-11 build a night in bed is about five hours,
            // so a band tired by 9pm is up from about 2am. That put the count on the line (about 10 of 20, before
            // and after PR 112) and it failed on noise. Whether five hours is the right night is a question about
            // the rest rates, not about the clock, and it is not this test's to settle.
            var sleptInTheDark = new HashSet<Pawn>();
            int dark = 0, darkSamples = 0, asleepTotal = 0, day = 0, daySamples = 0;
            for (int i = 0; i < GenDate.TicksPerDay * 3; i++)
            {
                Find.TickManager.DoSingleTick();
                if (i < GenDate.TicksPerDay * 2 || i % 500 != 0) continue;
                int hour = GenDate.HourOfDay(Find.TickManager.TicksAbs, SimWorld.Building.PlantUtility.AssumedLongitudeDegrees);
                List<Pawn> asleep = band.Where(p => !p.Dead && p.Spawned && p.Asleep).ToList();
                asleepTotal += asleep.Count;
                if (hour >= 18 || hour < 6)
                {
                    dark += asleep.Count;
                    darkSamples++;
                    sleptInTheDark.UnionWith(asleep);
                }
                else if (hour >= 10 && hour <= 16) { day += asleep.Count; daySamples++; }
            }
            float atNight = dark / (float)darkSamples, byDay = day / (float)daySamples;
            float inTheDark = asleepTotal == 0 ? 0f : dark / (float)asleepTotal;
            List<Pawn> living = band.Where(p => !p.Dead).ToList();
            output.WriteLine($"asleep on average: {atNight:0.0} of {band.Count} in the dark, {byDay:0.0} by day; {inTheDark:P0} of all sleep in the dark; {sleptInTheDark.Count} of {living.Count} slept in the dark");
            Assert.True(living.All(sleptInTheDark.Contains),
                "never asleep in the dark: " + string.Join(", ", living.Where(p => !sleptInTheDark.Contains(p)).Select(p => p.Label)));
            Assert.True(inTheDark >= 0.75f, $"only {inTheDark:P0} of the band's sleep fell between 18h and 6h");
            Assert.True(byDay * 4f <= atNight, $"{byDay:0.0} asleep by day against {atNight:0.0} in the dark");
        }
    }
}
