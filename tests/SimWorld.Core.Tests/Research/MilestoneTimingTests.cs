using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// Milestones and day numbers agree with what happened (backlog 132): "halfway" at 70 of 100, deaths "on day 199"
    /// that the player was told of on day 200, and wounds "taken in the earthquake of day 121" for the quake of day 122.
    /// </summary>
    [Collection("GlobalDefs")]
    public class MilestoneTimingTests : ContentTestBase
    {
        public MilestoneTimingTests(CoreContentFixture content) : base(content)
        {
        }

        private static EraCondition_Made Iron(int count) =>
            new EraCondition_Made { things = new List<ThingDef> { DefDatabase<ThingDef>.GetNamed("Steel") }, count = count, verb = "made" };

        private static string Half(int made, int of) =>
            EraGoalWatch.BeatLine(Iron(of), EraGoalWatch.BeatHalf, made, "Ashford", DefDatabase<EraDef>.GetNamed("SticksAndStones"));

        [Fact]
        public void The_halfway_beat_says_how_far_past_half_the_count_really_is()
        {
            Assert.StartsWith("Half the steel", Half(50, 100), System.StringComparison.Ordinal);
            Assert.StartsWith("More than half the steel", Half(70, 100), System.StringComparison.Ordinal);
            Assert.StartsWith("Nearly all the steel", Half(95, 100), System.StringComparison.Ordinal);
            Assert.Contains("70 of 100", Half(70, 100), System.StringComparison.Ordinal);
        }

        [Fact]
        public void The_words_climb_with_the_count_and_never_fall_back()
        {
            int Rank(string line) =>
                line.StartsWith("Nearly all", System.StringComparison.Ordinal) ? 2
                : line.StartsWith("More than half", System.StringComparison.Ordinal) ? 1 : 0;
            int last = 0;
            for (int made = 50; made < 100; made++)
            {
                int rank = Rank(Half(made, 100));
                Assert.True(rank >= last, made + " of 100");
                last = rank;
            }
            Assert.Equal(2, last);
        }

        [Fact]
        public void Days_are_counted_from_one_as_the_player_counts_them()
        {
            Assert.Equal(1, GameDay.Number(0));
            Assert.Equal(1, GameDay.Number(GenDate.TicksPerDay - 1));
            Assert.Equal(2, GameDay.Number(GenDate.TicksPerDay));
            Assert.Equal("122", GameDay.Of(121L * GenDate.TicksPerDay + GenDate.TicksPerHour * 5));
        }

        [Fact]
        public void A_letter_naming_a_day_names_the_same_day_the_chronicle_and_the_bench_log_do()
        {
            // A death on the 200th day (199 whole days passed) is "on day 200", the day the log prints it under.
            int tick = 199 * GenDate.TicksPerDay + 3 * GenDate.TicksPerHour;
            Assert.Equal("on day 200", global::SimWorld.Pawns.RememberedDead.WhenText(tick));
            Assert.Equal("day 200", global::SimWorld.Factions.BloodLedger.DayOf(tick));
        }
    }
}
