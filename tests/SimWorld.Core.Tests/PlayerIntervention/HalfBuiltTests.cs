using System.Linq;

using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.PlayerIntervention
{
    /// <summary>The player changing their mind about something already going up.</summary>
    [Collection("GlobalDefs")]
    public class HalfBuiltTests : ContentTestBase
    {
        public HalfBuiltTests(CoreContentFixture content) : base(content)
        {
        }

        /// <summary>
        /// Cancelling is for plans; a frame with materials in it is left standing on purpose. But the answer used
        /// to be "Nothing is marked there." over a half-built wall: false, and to the player a click that went
        /// nowhere. It is now a refusal that says why.
        /// </summary>
        [Fact]
        public void Cancelling_a_half_built_wall_says_why_it_stays()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "half-built-wall", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement home = game.CivilizationTarget.Seat!;
            GodCommands.OpenSettlement(home.tile);
            CoreMap map = home.InteriorMap!;
            Pawn someone = home.Citizens.First(p => p.Spawned);
            IntVec3 site = Enumerable.Range(4, 30)
                .SelectMany(r => GenRadial.RadialCellsAround(someone.Position, r, true))
                .First(c => MapCommands.PlaceBlueprint("Wall", c).Outcome == MapCommandOutcome.Done);
            var blueprint = map.thingGrid.ThingsListAt(site).OfType<global::SimWorld.Building.Blueprint>().Single();
            global::SimWorld.Building.Frame frame = blueprint.ReplaceWithFrame();

            MapCommandResult result = MapCommands.CancelDesignation(site);

            Assert.Equal(MapCommandOutcome.Refused, result.Outcome);
            Assert.Contains("being built", result.Reason);
            Assert.True(frame.Spawned);
        }
    }
}
