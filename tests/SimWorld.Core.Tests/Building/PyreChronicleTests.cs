using System.Linq;

using SimWorld.Building;
using SimWorld.Director;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// One pyre line a day (round 6 blind review, chaotic seeds 99 and 101: "the body of a stranger was burned on a
    /// pyre" three times on one day, 24 to 31 times a run): a second pyre the same day adds its dead to the day's line.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PyreChronicleTests : ContentTestBase
    {
        public PyreChronicleTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
        }

        private static string[] PyreLines() => Find.Storyteller.Chronicle
            .Select(e => e.incidentDefName ?? "").Where(l => l.StartsWith(PyreTuning.ChroniclePrefix)).ToArray();

        [Fact]
        public void Pyres_on_one_day_share_a_line_and_the_next_day_starts_its_own()
        {
            Find.TickManager.DebugSetTicksGame(5 * GenDate.TicksPerDay + 100);
            Building_Pyre.Chronicle(1);
            Find.TickManager.DebugSetTicksGame(5 * GenDate.TicksPerDay + 900);
            Building_Pyre.Chronicle(1);
            Building_Pyre.Chronicle(2);
            Assert.Equal(new[] { "Pyre: the bodies of 4 strangers were burned on a pyre." }, PyreLines());

            Find.TickManager.DebugSetTicksGame(6 * GenDate.TicksPerDay + 100);
            Building_Pyre.Chronicle(1);
            Assert.Equal(2, PyreLines().Length);
            Assert.Equal("Pyre: the body of a stranger was burned on a pyre.", PyreLines()[1]);
        }
    }
}
