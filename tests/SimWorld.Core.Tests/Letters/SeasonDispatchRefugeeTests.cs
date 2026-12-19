using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Letters
{
    /// <summary>
    /// Refugees taken in count as newcomers in the season's dispatch and the year's count (round 4 blind review,
    /// militarist seed 101 day 170: "1 newcomer settled" while 3 refugees had been taken in the day before, and the
    /// year's own sum did not add up to its head count).
    /// </summary>
    [Collection("GlobalDefs")]
    public class SeasonDispatchRefugeeTests : ContentTestBase
    {
        public SeasonDispatchRefugeeTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
        }

        private static Storyteller Teller => Find.Storyteller;

        [Fact]
        public void Refugees_taken_in_are_counted_as_newcomers()
        {
            Teller.seasonDispatch.SeasonTick(null);
            Teller.RecordChronicle("Wanderer: Hollowell joins Bramblemarsh.");
            Teller.RecordChronicle(global::SimWorld.Quests.QuestPart_Refugees.ChroniclePrefix + "3 taken in at Bramblemarsh.");
            Teller.RecordChronicle(global::SimWorld.Quests.QuestPart_Refugees.ChroniclePrefix + "4 turned away from Bramblemarsh.");

            int quadrum = SeasonDispatch.QuadrumIndex(Find.TickManager.TicksAbs, 0f);
            Find.TickManager.DebugSetTicksGame((quadrum + 1) * GenDate.TicksPerQuadrum - Find.TickManager.GameStartAbsTick + 1);
            Teller.seasonDispatch.SeasonTick(null);

            Letter dispatch = Assert.Single(Find.LetterStack.LettersListForReading, l => l.def == CalendarLetterDefOf.SeasonDispatch);
            Assert.StartsWith("4 newcomers settled.", dispatch.text);
        }

        [Theory]
        [InlineData("Refugees: 3 taken in at Windcombe.", 3)]
        [InlineData("Refugees: 12 taken in at the camp.", 12)]
        [InlineData("Refugees: 4 turned away from Windcombe.", 0)]
        [InlineData("Refugees: ", 0)]
        public void A_refugee_line_settles_only_those_taken_in(string line, int settled)
        {
            Assert.Equal(settled, SeasonDispatch.RefugeesTakenIn(line));
        }
    }
}
