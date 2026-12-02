using SimWorld.Pawns;
using SimWorld.Social;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Social
{
    /// <summary>
    /// Backlog item 24: the instruments can count the town's quarrels (<see cref="SocialTally"/>). The tally is
    /// process-wide and other tests may quarrel at the same time, so each is pinned as at least the one given here.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SocialTallyTests : ContentTestBase
    {
        public SocialTallyTests(CoreContentFixture content) : base(content)
        {
        }

        [Fact]
        public void An_insult_and_a_slight_are_counted_when_given()
        {
            Pawn a = NewHuman("A"), b = NewHuman("B");
            long insults = SocialTally.Insults, slights = SocialTally.Slights;
            InteractionDefOf.Insult.Worker.Interacted(a, b);
            Assert.True(SocialTally.Insults >= insults + 1);
            InteractionDefOf.Slight.Worker.Interacted(a, b);
            Assert.True(SocialTally.Slights >= slights + 1);
        }
    }
}
