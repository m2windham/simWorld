using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// A met beat while other asks of the age stay open says one of its asks is met. "A smithy stands at
    /// Bramblemarsh: the Bronze age's ask is met. Still asked: 50 bronze cast" read as a contradiction in the
    /// round 4 blind review (trader seed 99, day 168).
    /// </summary>
    [Collection("GlobalDefs")]
    public class EraAskWordingTests : ContentTestBase
    {
        public EraAskWordingTests(CoreContentFixture content) : base(content)
        {
        }

        [Fact]
        public void One_met_ask_of_several_is_named_as_one_of_them()
        {
            EraDef era = DefDatabase<EraDef>.GetNamed("SticksAndStones");
            string line = EraGoalWatch.BeatLine(new EraCondition_FoodStores { days = 10f }, EraGoalWatch.BeatMet, 12f, "Bramblemarsh", era);
            Assert.Contains("'s ask is met.", line);

            string one = EraGoalWatch.OneOfItsAsks(line, era);
            Assert.Contains("one of the ", one);
            Assert.Contains("'s asks is met.", one);
            Assert.DoesNotContain("'s ask is met.", one);
            Assert.StartsWith("Bramblemarsh has 10 days of food in store", one);
        }

        [Fact]
        public void A_line_that_does_not_claim_the_age_is_left_as_it_is()
        {
            EraDef era = DefDatabase<EraDef>.GetNamed("SticksAndStones");
            const string line = "An ask of the age is met at Bramblemarsh.";
            Assert.Equal(line, EraGoalWatch.OneOfItsAsks(line, era));
        }
    }
}
