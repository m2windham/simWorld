using SimWorld.Defs;
using SimWorld.MindState;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.MindState
{
    /// <summary>
    /// The "gave up" break says what it does. Its letter once read "is walking out of it" while the person wandered
    /// and came back, and was seen working and marrying after (round 4, militarist seed 99, Fable, days 260 and 300).
    /// Nothing in this port takes a citizen out of the town on this break, so the letter promises a return within the
    /// state's own longest span. If a real departure lands, this test is where its letter changes.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WalkingOffLetterTests : ContentTestBase
    {
        public WalkingOffLetterTests(CoreContentFixture content) : base(content)
        {
        }

        [Fact]
        public void The_letter_promises_a_return_within_the_states_longest_span()
        {
            MentalStateDef def = DefDatabase<MentalStateDef>.GetNamed("GiveUpExit");
            Assert.Equal(typeof(MentalState), def.stateClass);
            Assert.DoesNotContain("walking out", def.beginLetter!);
            Assert.Contains("be back", def.beginLetter!);
            Assert.True(def.maxTicksBeforeRecovery <= 2 * GenDate.TicksPerDay, "the letter says a day or two at most");
            Assert.Equal(def.label, DefDatabase<MentalBreakDef>.GetNamed("GiveUpExit").label);
        }
    }
}
