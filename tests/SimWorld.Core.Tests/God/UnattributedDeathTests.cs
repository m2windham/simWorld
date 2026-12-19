using SimWorld.Director;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// The toll's "who took them" list accounts for every death (release verify, Dec 18: the toll read three dead and
    /// its hover named one, the earthquake). <see cref="LossSummary.UnattributedDeaths"/> is the rest: deaths no outside
    /// event is blamed for.
    /// </summary>
    [Collection("GlobalDefs")]
    public class UnattributedDeathTests : ContentTestBase
    {
        public UnattributedDeathTests(CoreContentFixture content) : base(content)
        {
        }

        [Fact]
        public void Every_death_is_either_laid_at_a_source_or_counted_as_unattributed()
        {
            DeathLedger deaths = Find.Storyteller.deaths;
            deaths.Record(DeathCause.Injury);
            deaths.RecordAttributed("Earthquake");
            deaths.Record(DeathCause.Age);
            deaths.Record(DeathCause.Starvation);

            LossSummary losses = GodViewSnapshot.Capture().Losses;

            Assert.Equal(3, losses.TotalDeaths);
            int attributed = 0;
            foreach (DeathSourceLine line in losses.DeathsBySource) attributed += line.Count;
            Assert.Equal(losses.TotalDeaths, attributed + losses.UnattributedDeaths);
            Assert.Equal(2, losses.UnattributedDeaths);
        }

        [Fact]
        public void A_toll_with_nobody_dead_has_nothing_unattributed()
        {
            Assert.Equal(0, GodViewSnapshot.Capture().Losses.UnattributedDeaths);
        }
    }
}
