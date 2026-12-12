using SimWorld.Defs;
using SimWorld.MindState;
using SimWorld.Pawns;
using SimWorld.Tests.Content;
using SimWorld.Thoughts;

using Xunit;

namespace SimWorld.Tests.MindState
{
    /// <summary>
    /// A mood break's letter names what is weighing on the person, worst first, so a player reading the tenth
    /// break of a season can see what they are doing to their people (<see cref="MoodBreakReason"/>).
    /// </summary>
    public class MoodBreakReasonTests : ContentTestBase
    {
        public MoodBreakReasonTests(CoreContentFixture content) : base(content) { }

        private static void Gain(Pawn p, string thought) =>
            p.needs.mood!.thoughts.memories.TryGainMemory(DefDatabase<ThoughtDef>.GetNamed(thought));

        [Fact]
        public void The_letter_names_the_heaviest_thoughts_and_not_the_good_ones()
        {
            Pawn p = NewHuman("Tobin");
            Gain(p, "AteRawFood");
            Gain(p, "SleptOnGround");
            Gain(p, "AteFineMeal");

            string reason = MoodBreakReason.For(p);

            // The named thoughts are the reason; the fixed opener every break letter repeated is gone.
            Assert.StartsWith(MoodBreakReason.Weighing, reason);
            Assert.DoesNotContain(MoodBreakReason.Opening, reason);
            Assert.Contains("Ate it raw", reason);
            Assert.Contains("Slept on bare earth", reason);
            Assert.DoesNotContain("hearty", reason);
            // Worst first.
            Assert.True(reason.IndexOf("Ate it raw", System.StringComparison.Ordinal)
                        < reason.IndexOf("Slept on bare earth", System.StringComparison.Ordinal));
        }

        [Fact]
        public void No_more_than_two_are_named()
        {
            Pawn p = NewHuman("Tobin");
            Gain(p, "AteRawFood");
            Gain(p, "SleptOnGround");
            Gain(p, "Insulted");
            Gain(p, "AteWithoutTable");

            string reason = MoodBreakReason.For(p);
            string named = reason.Substring(reason.IndexOf(':') + 1);
            Assert.Equal(MoodBreakReason.Named - 1, named.Split(',').Length - 1);
        }

        [Fact]
        public void With_nothing_weighing_the_letter_says_only_what_it_always_said()
        {
            Pawn p = NewHuman("Tobin");
            Gain(p, "AteFineMeal");
            Assert.Equal(MoodBreakReason.Opening, MoodBreakReason.For(p));
        }
    }
}
