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
    /// Berry bushes and scrub come back where they were stripped, whatever stands behind the rock (RimWorld:
    /// <c>WildPlantSpawner.SaturatedAt</c>, which judges every wild plant by the cell's neighbourhood). The trees got
    /// this first (<see cref="TreeRegrowthReachTests"/>); the bushes still stopped at the whole map's count, so wild
    /// food could gather in hollows nobody can walk to while the town's own ground stayed bare. These pin the trend
    /// and the band, not a count.
    /// </summary>
    public class WildPlantRegrowthReachTests : ContentTestBase
    {
        public WildPlantRegrowthReachTests(CoreContentFixture content) : base(content)
        {
        }

        private const int Size = 60;
        private const int WallX = 10;

        private static (CoreMap map, Tile tile) ForestMap(string seed)
        {
            var world = new global::SimWorld.World.World(
                new WorldInfo { name = "Test", seedString = seed, seed = 11, subdivisionLevel = 2 },
                WorldGrid.Generate(2));
            Find.World = world;
            Tile tile = world.grid.Tiles[5];
            tile.biome = DefDatabase<BiomeDef>.GetNamed("TemperateForest");
            return (new CoreMap(Size, Size, TerrainDefOf.Soil) { tile = 5 }, tile);
        }

        private static int Desired(string plant, CoreMap map, Tile tile) => plant == "Plant_Berry"
            ? WildPlantSpawner.DesiredWildFoodPlantCount(map, tile)
            : WildPlantSpawner.DesiredWildPlantCount(map, tile);

        private static int Count(CoreMap map, ThingDef def, System.Func<IntVec3, bool> where) =>
            map.listerThings.ThingsOfDef(def).Count(t => where(t.Position));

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

        [Theory]
        [InlineData("Plant_Berry")]
        [InlineData("WildPlant")]
        public void Stripped_open_ground_regrows_though_a_walled_off_hollow_holds_more_than_the_whole_map_supports(string plant)
        {
            (CoreMap map, Tile tile) = ForestMap("bush-hollow-" + plant);
            ThingDef def = DefDatabase<ThingDef>.GetNamed(plant);
            int desired = Desired(plant, map, tile);
            Assert.True(desired > 0);

            for (int z = 0; z < Size; z++) GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Limestone")), new IntVec3(WallX, 0, z), map);
            for (int x = 0; x < WallX; x++)
            {
                for (int z = 0; z < Size; z++) GenSpawn.Spawn(ThingMaker.MakeThing(def), new IntVec3(x, 0, z), map);
            }
            int hollow = Count(map, def, c => c.x < WallX);
            Assert.True(hollow > desired, $"The hollow should hold more than the map's {desired}; it holds {hollow}.");
            Assert.False(map.reachability.CanReachCells(new IntVec3(0, 0, 0), new IntVec3(Size - 1, 0, 0)), "The rock should wall the hollow off.");

            RunSpawnerTicks(RegrowWindowTicks, map);

            int open = Count(map, def, c => c.x > WallX);
            Assert.True(open >= desired / 3, $"The open ground, stripped bare, brought back only {open} of {plant} in a regrow window (map supports {desired}).");
        }

        [Theory]
        [InlineData("Plant_Berry")]
        [InlineData("WildPlant")]
        public void Judged_by_neighbourhood_a_stripped_map_still_regrows_only_to_about_its_density(string plant)
        {
            (CoreMap map, Tile tile) = ForestMap("bush-ceiling-" + plant);
            ThingDef def = DefDatabase<ThingDef>.GetNamed(plant);
            int desired = Desired(plant, map, tile);

            RunSpawnerTicks(RegrowWindowTicks * 3, map);

            Assert.InRange(Count(map, def, _ => true), desired * 3 / 4, desired * 3 / 2);
        }
    }
}
