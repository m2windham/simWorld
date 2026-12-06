using System.Globalization;
using System.Linq;

using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using SimWorld.World.Gen;
using SimWorld.World.Siting;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.World
{
    /// <summary>
    /// Backlog 76. The founding band is set down on deep soil (<see cref="FoundingGround.SoilFactor"/>). The first
    /// towns rose on floodplains, never in closed rainforest; before this every bench seed founded on a hill tile in
    /// tropical rainforest with no deep soil of its own, its timber, game and stone outscoring the farmland.
    /// </summary>
    public class FoundingSoilTests : ContentTestBase
    {
        public FoundingSoilTests(CoreContentFixture content) : base(content)
        {
        }

        [Fact]
        public void Soil_scales_a_founding_site_from_its_floor_share_to_full()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "founding-soil", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "FoundingSoil", 3, soloStart: true);
            WorldGrid grid = world.grid;
            int tile = Enumerable.Range(0, grid.TilesCount).First(i => !grid.Tiles[i].WaterCovered);

            float FactorWith(float soil)
            {
                grid.Tiles[tile].deposits.RemoveAll(d => d.def == DepositDefOf.ArableSoil);
                if (soil > 0f) grid.Tiles[tile].deposits.Add(new TileDeposit(DepositDefOf.ArableSoil, soil));
                return FoundingGround.SoilFactor(grid, tile);
            }

            Assert.Equal(FoundingGround.FoundingNoSoilShare, FactorWith(0f), 4);
            Assert.Equal(1f, FactorWith(FoundingGround.FoundingArableFloor), 4);
            Assert.Equal(1f, FactorWith(0.9f), 4);
            float half = FactorWith(FoundingGround.FoundingArableFloor / 2f);
            Assert.InRange(half, FoundingGround.FoundingNoSoilShare + 0.0001f, 0.9999f);
            Assert.True(FactorWith(FoundingGround.FoundingArableFloor * 0.75f) > half);
        }

        /// <summary>Seeds 7, 8 and 11 founded in tropical rainforest on hills with no deep soil at all before this.</summary>
        [Theory]
        [InlineData("7")]
        [InlineData("8")]
        [InlineData("11")]
        public void The_founding_seat_stands_on_deep_soil(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement home = game.CivilizationTarget.Seat!;
            Tile tile = Find.World!.grid.Tiles[home.tile];
            float soil = tile.DepositMagnitude(DepositDefOf.ArableSoil);

            Assert.True(soil > 0f,
                "seed " + seed + " founded on " + tile.biome?.defName + " " + tile.hilliness + " with deep soil "
                + soil.ToString("0.00", CultureInfo.InvariantCulture));
            Assert.True(FoundingGround.CanFarm(tile));
        }

        /// <summary>Soil steers only the game's own pick. A player who names a tile founds there, even on the
        /// rainforest hill seed 7 used to be given, where there is no deep soil at all.</summary>
        [Fact]
        public void A_start_tile_the_player_names_still_wins_over_the_soil()
        {
            const int RainforestHill = 324;
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "7", subdivisionOverride: 3, soloStart: true,
                startTile: RainforestHill, bandSize: 20);

            Assert.Equal(RainforestHill, game.CivilizationTarget.Seat!.tile);
            Assert.Equal(0f, Find.World!.grid.Tiles[RainforestHill].DepositMagnitude(DepositDefOf.ArableSoil));
        }
    }
}
