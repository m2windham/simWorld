using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Visiting parties are spaced apart: two parties two days apart, both talking through the same idea, read as
    /// one letter sent twice in the round 4 blind review (builder seed 99, days 81 and 83).
    /// </summary>
    public class VisitorSpacingTests : ContentTestBase
    {
        public VisitorSpacingTests(CoreContentFixture content) : base(content)
        {
        }

        [Fact]
        public void A_second_party_of_visitors_does_not_follow_within_a_few_days()
        {
            IncidentDef visitors = DefDatabase<IncidentDef>.GetNamed("VisitorGroup");
            Assert.InRange(visitors.minRefireDays, 4f, 15f);
        }
    }
}
