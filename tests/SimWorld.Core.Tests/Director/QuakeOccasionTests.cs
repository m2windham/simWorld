using SimWorld.Director;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The dead of a quake are put down to that quake, not the last one: the storyteller writes an incident's line
    /// only once its worker returns, so a death inside the firing found the earlier quake's line (round 6 review,
    /// rusher seed 101, day 588: "Three of your people have died of the earthquake of day 336").
    /// </summary>
    public class QuakeOccasionTests : ContentTestBase
    {
        public QuakeOccasionTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
        }

        [Fact]
        public void A_death_inside_a_quake_names_today_s_quake_and_a_later_death_names_the_one_that_caused_it()
        {
            Pawn p = NewHuman("Felix");
            Find.TickManager.DebugSetTicksGame(10 * GenDate.TicksPerDay);
            Find.Storyteller.RecordChronicle("Earthquake");
            int earlier = GameDay.Number(Find.TickManager.TicksGame);

            Find.TickManager.DebugSetTicksGame(50 * GenDate.TicksPerDay);
            int today = GameDay.Number(Find.TickManager.TicksGame);
            using (WoundProvenance.During("Earthquake"))
            {
                Assert.Equal("the earthquake of day " + today, Eulogy.OccasionPhrase("Earthquake", p, null));
            }

            // Outside the firing, a wound from the earlier quake still names the earlier quake.
            Assert.Equal("the earthquake of day " + earlier, Eulogy.OccasionPhrase("Earthquake", p, null));
        }
    }
}
