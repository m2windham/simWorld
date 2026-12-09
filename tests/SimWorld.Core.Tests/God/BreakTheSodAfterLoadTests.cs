using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// Host note (backlog 11): straight after a save was loaded, Break the sod's line read a bare "In force."
    /// until the simulation ticked, and only then grew its account of the fields. The first snapshot after a load
    /// is the one the player reads to remember where they were, so it has to say the same as the last one before
    /// the save.
    /// </summary>
    [Collection("GlobalDefs")]
    public class BreakTheSodAfterLoadTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public BreakTheSodAfterLoadTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            NameUseChecker.Clear();
        }

        private static string SodReason() =>
            GodViewSnapshot.Capture().Edicts.Single(e => e.DefName == "BreakTheSod").Reason;

        [Fact]
        public void The_first_snapshot_after_a_load_gives_the_fields_account_without_a_tick()
        {
            string seed = "sod-after-load";
            Game game = Game.NewGame(DefDatabase<ScenarioDef>.GetNamed("AgrarianVillage").scenario, seed,
                subdivisionOverride: 3, soloStart: true, startTile: WrittenOnSite.Of(seed), bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.IssueEdict("BreakTheSod").Outcome);
            for (int i = 0; i < GenDate.TicksPerHour; i++) Find.TickManager.DoSingleTick();

            string before = SodReason();
            output.WriteLine("before the save: " + before);
            Assert.StartsWith("In force", before);
            Assert.NotEqual("In force.", before);

            string xml = Scribe.SaveToString(game, "game");
            NameUseChecker.Clear();
            Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            string after = SodReason();
            output.WriteLine("after the load, no tick: " + after);
            Assert.Equal(before, after);
        }
    }
}
