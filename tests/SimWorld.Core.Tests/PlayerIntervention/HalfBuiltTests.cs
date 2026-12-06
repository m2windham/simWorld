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
        /// A half-built wall is stacked material, and a builder can always stop and take it back. Cancelling one
        /// was refused, and a frame is not a building so it could not be deconstructed either: the player had no
        /// way to stop a build once started, and what had been delivered to it was locked in for good. Cancelling
        /// now stops the build and drops every delivered unit back on the ground; only the work is lost.
        /// </summary>
        [Fact]
        public void Cancelling_a_half_built_wall_stops_it_and_gives_back_what_was_delivered()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "half-built-wall", subdivisionOverride: 3, soloStart: true, startTile: global::SimWorld.Tests.Content.WrittenOnSite.Of("half-built-wall"), bandSize: 20);
            Settlement home = game.CivilizationTarget.Seat!;
            GodCommands.OpenSettlement(home.tile);
            CoreMap map = home.InteriorMap!;
            Pawn someone = home.Citizens.First(p => p.Spawned);
            IntVec3 site = Enumerable.Range(4, 30)
                .SelectMany(r => GenRadial.RadialCellsAround(someone.Position, r, true))
                .First(c => MapCommands.PlaceBlueprint("Wall", c).Outcome == MapCommandOutcome.Done);
            var blueprint = map.thingGrid.ThingsListAt(site).OfType<global::SimWorld.Building.Blueprint>().Single();
            global::SimWorld.Building.Frame frame = blueprint.ReplaceWithFrame();
            ThingDef material = frame.TotalMaterialCost().First().thingDef;
            frame.AddMaterial(material, 3);
            int before = CountOnMap(map, material);

            MapCommandResult result = MapCommands.CancelDesignation(site);

            Assert.Equal(MapCommandOutcome.Done, result.Outcome);
            Assert.False(frame.Spawned, "the half-built wall is still standing");
            Assert.Equal(before + 3, CountOnMap(map, material));
            Assert.Empty(SimInvariants.Check(map, home));
        }

        private static int CountOnMap(CoreMap map, ThingDef def) =>
            map.listerThings.AllThings.Where(t => t.def == def).Sum(t => t.stackCount);
    }
}
