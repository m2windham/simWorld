using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Letters
{
    /// <summary>
    /// A road robbery is not a raid met (round 5 blind review, rusher seed 101 and trader seed 99: the dispatches said
    /// "1 raid met" and "6 raids came" for outlaws who robbed the carts and never came at the town).
    /// </summary>
    [Collection("GlobalDefs")]
    public class SeasonDispatchRobberyTests : ContentTestBase
    {
        public SeasonDispatchRobberyTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
        }

        private static Storyteller Teller => Find.Storyteller;

        [Fact]
        public void A_robbery_on_the_road_is_not_counted_as_a_raid_and_a_raid_still_is()
        {
            Teller.seasonDispatch.SeasonTick(null);
            // A robbery fires the raid incident too: its chronicle line, then the firing.
            Teller.RecordChronicle(OutlawRoads.ChroniclePrefix + "a band of 4 robbed the carts coming into Bramblemarsh.");
            Teller.RecordChronicle("RaidEnemy");
            // A real raid.
            Teller.RecordChronicle("RaidEnemy");
            Teller.RecordChronicle("Wanderer: Hollowell joins Bramblemarsh.");

            int quadrum = SeasonDispatch.QuadrumIndex(Find.TickManager.TicksAbs, 0f);
            Find.TickManager.DebugSetTicksGame((quadrum + 1) * GenDate.TicksPerQuadrum - Find.TickManager.GameStartAbsTick + 1);
            Teller.seasonDispatch.SeasonTick(null);

            Letter dispatch = Assert.Single(Find.LetterStack.LettersListForReading, l => l.def == CalendarLetterDefOf.SeasonDispatch);
            Assert.Contains("1 raid met", dispatch.text);
            Assert.DoesNotContain("2 raids", dispatch.text);
        }
    }
}
