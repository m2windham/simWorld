using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Map
{
    /// <summary>
    /// <see cref="MapCommands.SetBuildRoofArea"/> and <see cref="MapCommands.SetNoRoofArea"/> (RimWorld:
    /// <c>Designator_AreaBuildRoof</c>/<c>Designator_AreaNoRoof</c>; backlog item 54, from main's #94).
    /// </summary>
    [Collection("GlobalDefs")]
    public class MapCommandsRoofsTests : ContentTestBase
    {
        public MapCommandsRoofsTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static CoreMap OpenedMap(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
            return settlement.InteriorMap!;
        }

        private static IntVec3 OpenCell(CoreMap map)
        {
            foreach (IntVec3 c in map.AllCells)
            {
                if (!map.roofGrid.Roofed(c) && !map.areaManager.BuildRoof[c] && !map.areaManager.NoRoof[c]) return c;
            }
            throw new InvalidOperationException("No open cell.");
        }

        [Fact]
        public void Painting_one_roof_area_takes_the_cells_out_of_the_other()
        {
            CoreMap map = OpenedMap("roof-areas-exclusive");
            IntVec3 cell = OpenCell(map);

            Assert.Equal(MapCommandOutcome.Done, MapCommands.SetBuildRoofArea(new[] { cell }, true).Outcome);
            Assert.True(map.areaManager.BuildRoof[cell]);

            Assert.Equal(MapCommandOutcome.Done, MapCommands.SetNoRoofArea(new[] { cell }, true).Outcome);
            Assert.True(map.areaManager.NoRoof[cell]);
            Assert.False(map.areaManager.BuildRoof[cell]);

            Assert.Equal(MapCommandOutcome.Done, MapCommands.SetBuildRoofArea(new[] { cell }, true).Outcome);
            Assert.False(map.areaManager.NoRoof[cell]);

            Assert.Equal(MapCommandOutcome.Done, MapCommands.SetBuildRoofArea(new[] { cell }, false).Outcome);
            Assert.False(map.areaManager.BuildRoof[cell]);
        }

        [Fact]
        public void A_thick_rock_roof_cannot_be_painted_open_and_nothing_in_the_batch_changes()
        {
            CoreMap map = OpenedMap("roof-areas-thick");
            IntVec3 open = OpenCell(map);
            map.areaManager.BuildRoof[open] = true;
            IntVec3 rock = OpenCell(map);
            map.roofGrid.SetRoof(rock, RoofDefOf.RoofRockThick);

            MapCommandResult result = MapCommands.SetNoRoofArea(new[] { open, rock }, true);

            Assert.Equal(MapCommandOutcome.Refused, result.Outcome);
            Assert.False(map.areaManager.NoRoof[open]);
            Assert.True(map.areaManager.BuildRoof[open], "A refused batch leaves everything as it was.");
            Assert.False(map.areaManager.NoRoof[rock]);
        }

        [Fact]
        public void Off_the_map_is_refused_and_the_levers_show_both_areas()
        {
            CoreMap map = OpenedMap("roof-areas-levers");
            Assert.Equal(MapCommandOutcome.OffMap, MapCommands.SetNoRoofArea(new[] { new IntVec3(-1, 0, -1) }, true).Outcome);

            IntVec3 cell = OpenCell(map);
            MapCommands.SetNoRoofArea(new[] { cell }, true);

            SettlementLevers levers = MapViewSnapshot.CaptureLevers(map);
            Assert.True(levers.NoRoof.Contains(cell.x, cell.z));
            Assert.Equal(map.areaManager.NoRoof.TrueCount, levers.NoRoof.TrueCount);
            Assert.Equal(map.areaManager.BuildRoof.TrueCount, levers.BuildRoof.TrueCount);
        }
    }
}
