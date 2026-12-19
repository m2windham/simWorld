using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Offices;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Offices
{
    /// <summary>
    /// Lane L4 (stories blueprint C): an accession names the one it follows, as a list of incumbents does
    /// ("after Grimshaw's death"), and nobody in a breakdown or walking away is seated.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SuccessionLineTests : ContentTestBase
    {
        public SuccessionLineTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static Settlement OpenedSettlement(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
            return settlement;
        }

        private static List<string> Accessions() =>
            Find.Storyteller.Chronicle.Select(e => e.incidentDefName).Where(l => l.StartsWith("Accession:")).ToList();

        [Fact]
        public void A_successor_after_a_death_is_said_to_follow_the_dead()
        {
            Settlement settlement = OpenedSettlement("succession-line");
            OfficeManager.Reconcile(settlement);
            OfficeDef steward = DefDatabase<OfficeDef>.GetNamed("Steward");
            Pawn holder = OfficeManager.HolderIn(steward, settlement)!;
            Assert.NotNull(holder);
            // The first holder follows nobody.
            Assert.DoesNotContain(" after ", Accessions().First(l => l.Contains(holder.Label)));

            holder.health.Kill(null, null);
            OfficeManager.Reconcile(settlement);
            OfficeManager.Reconcile(settlement);

            Pawn? successor = OfficeManager.HolderIn(steward, settlement);
            Assert.NotNull(successor);
            string line = Accessions().Last();
            Assert.Contains(successor!.Label, line);
            Assert.EndsWith(" after " + holder.Label + "'s death.", line);
        }
    }
}
