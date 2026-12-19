using System.Linq;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Trees come back where they were felled, whatever stands behind the rock (RimWorld:
    /// <c>WildPlantSpawner.SaturatedAt</c>, which judges a cell's neighbourhood, not the whole map).
    ///
    /// <para/>Seed 101 of the 20-citizen arc ran out of wood from day 450 with 500 trees standing: 488 of them in
    /// hollows the mountain walls off. Regrowth stopped at the map's tree count wherever the trees stood, citizens
    /// fell only those they can reach, and new trees land anywhere, so year by year the count gathered behind the
    /// rock until the map was "full" and the town's own ground was bare. These pin the trend and the band, not a
    /// count.
    /// </summary>
    public class TreeRegrowthReachTests : ContentTestBase
    {
        public TreeRegrowthReachTests(CoreContentFixture content) : base(content)
        {
        }

        private const int Size = 60;
        private const int WallX = 10;

        /// <summary>A plain soil map on a temperate-forest tile with timber, made current so the spawner finds
        /// its tile the way a running game does.</summary>
        private static (CoreMap map, int desired) ForestMap(string seed)
        {
            var world = new global::SimWorld.World.World(
                new WorldInfo { name = "Test", seedString = seed, seed = 11, subdivisionLevel = 2 },
                WorldGrid.Generate(2));
            Find.World = world;
            Tile tile = world.grid.Tiles[5];
            tile.biome = DefDatabase<BiomeDef>.GetNamed("TemperateForest");
            tile.deposits.Add(new TileDeposit(DepositDefOf.Timber, 0.4f));

            var map = new CoreMap(Size, Size, TerrainDefOf.Soil) { tile = 5 };
            return (map, WildPlantSpawner.DesiredTreeCount(map, tile));
        }

        private static int Trees(CoreMap map, System.Func<IntVec3, bool> where) =>
            TreeSpecies.All.Sum(d => map.listerThings.ThingsOfDef(d).Count(t => where(t.Position)));

        private static void RunSpawnerTicks(int ticks, CoreMap map)
        {
            int start = Find.TickManager.TicksGame;
            for (int t = 1; t <= ticks; t++)
            {
                Find.TickManager.DebugSetTicksGame(start + t);
                WildPlantSpawner.WildPlantSpawnerTick(map);
            }
        }

        private static int RegrowWindowTicks => (int)(DefDatabase<BiomeDef>.GetNamed("TemperateForest").wildPlantRegrowDays * GenDate.TicksPerDay);

        [Fact]
        public void A_felled_stand_regrows_though_more_than_the_maps_trees_fill_a_hollow_the_rock_walls_off()
        {
            (CoreMap map, int desired) = ForestMap("reach-hollow");
            Assert.True(desired > 0);

            // A rock wall from edge to edge, and behind it a hollow holding more trees than the whole map supports.
            for (int z = 0; z < Size; z++) GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Limestone")), new IntVec3(WallX, 0, z), map);
            for (int x = 0; x < WallX; x++)
            {
                for (int z = 0; z < Size; z++)
                {
                    if ((x + z) % 3 == 0) GenSpawn.Spawn(ThingMaker.MakeThing(TreeDefOf.Plant_TreePoplar), new IntVec3(x, 0, z), map);
                }
            }
            int hollow = Trees(map, c => c.x < WallX);
            Assert.True(hollow > desired, $"The hollow should hold more than the map's {desired} trees; it holds {hollow}.");
            Assert.False(map.reachability.CanReachCells(new IntVec3(0, 0, 0), new IntVec3(Size - 1, 0, 0)), "The rock should wall the hollow off.");

            RunSpawnerTicks(RegrowWindowTicks, map);

            int open = Trees(map, c => c.x > WallX);
            int besideTheRock = Trees(map, c => c.x > WallX && c.x <= WallX + 10);
            Assert.True(open >= desired / 3, $"The open ground, felled bare, brought back only {open} trees in a regrow window (map supports {desired}).");
            // Right beside the rock too: the hollow's trees are not this ground's neighbours, because nobody can walk to them.
            Assert.True(besideTheRock >= 4, $"Only {besideTheRock} trees came back within ten cells of the rock wall.");
        }

        [Fact]
        public void Judged_by_neighbourhood_a_felled_map_still_regrows_only_to_about_the_density_its_tile_supports()
        {
            (CoreMap map, int desired) = ForestMap("reach-ceiling");

            RunSpawnerTicks(RegrowWindowTicks * 3, map);

            int trees = Trees(map, _ => true);
            Assert.InRange(trees, desired * 3 / 4, desired * 3 / 2);
        }
    }
}
