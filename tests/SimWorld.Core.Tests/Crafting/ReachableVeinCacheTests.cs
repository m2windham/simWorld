using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// <see cref="MaterialLadder.HasReachableVein"/> keeps its flood until something it is made of changes, not until
    /// the next tick (perf, lane perf-fix). Every question here is asked within one tick, so an answer that still
    /// follows the map proves the cache let go on the change itself: the building list, or which cells can be
    /// stood on.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ReachableVeinCacheTests : ContentTestBase
    {
        public ReachableVeinCacheTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef IronOre => Def("IronOre");

        private static void Replace(CoreMap map, IntVec3 c, string def)
        {
            map.edificeGrid[c]?.Destroy();
            GenSpawn.Spawn(ThingMaker.MakeThing(Def(def)), c, map);
        }

        [Fact]
        public void A_buried_vein_mined_out_or_found_again_in_the_same_tick_is_answered_from_the_map()
        {
            var map = new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);
            for (int z = 14; z < 26; z++)
            {
                for (int x = 14; x < 26; x++) GenSpawn.Spawn(ThingMaker.MakeThing(Def("Granite")), new IntVec3(x, 0, z), map);
            }
            var heart = new IntVec3(20, 0, 20);
            Assert.False(MaterialLadder.HasReachableVein(map, IronOre));

            Replace(map, heart, "MineableSteel");
            int tick = Find.TickManager.TicksGame;
            Assert.True(MaterialLadder.HasReachableVein(map, IronOre), "iron behind rock counts once the rock has a face");
            Assert.True(MaterialLadder.HasReachableVein(map, IronOre));

            Replace(map, heart, "Granite");
            Assert.False(MaterialLadder.HasReachableVein(map, IronOre), "the vein is gone and the answer must say so this tick");

            Replace(map, heart, "MineableSteel");
            Assert.True(MaterialLadder.HasReachableVein(map, IronOre));
            Assert.Equal(tick, Find.TickManager.TicksGame);
        }

        [Fact]
        public void A_vein_cut_off_by_water_or_opened_again_in_the_same_tick_is_answered_from_the_map()
        {
            var map = new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil);
            var vein = new IntVec3(10, 0, 10);
            GenSpawn.Spawn(ThingMaker.MakeThing(Def("MineableSteel")), vein, map);
            Assert.True(MaterialLadder.HasReachableVein(map, IronOre));

            // No building comes or goes: only the ground beside the vein stops being ground a miner can stand on.
            TerrainDef deep = DefDatabase<TerrainDef>.GetNamed("WaterDeep");
            foreach (IntVec3 offset in GenAdj.AdjacentCells) map.terrainGrid.SetTerrain(vein + offset, deep);
            Assert.False(MaterialLadder.HasReachableVein(map, IronOre), "no miner can stand beside the vein");

            map.terrainGrid.SetTerrain(vein + GenAdj.AdjacentCells[0], SimWorld.Map.TerrainDefOf.Soil);
            Assert.True(MaterialLadder.HasReachableVein(map, IronOre));
        }
    }
}
