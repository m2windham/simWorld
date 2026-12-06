using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using SimWorld.World.Gen;
using SimWorld.World.Siting;

using Xunit;

namespace SimWorld.Tests.World
{
    /// <summary>
    /// A newcomer people settles where the land feeds it (backlog 71, <see cref="SubsistenceGround"/>). Before, the
    /// site picker read soil and game while the harvest read the biome, and on solo seed 99 a tribe of 38 founded a
    /// village on desert and starved to one survivor, who went on trading for the rest of the run.
    /// </summary>
    [Collection("GlobalDefs")]
    public class NewcomerGroundTests : ContentTestBase
    {
        public NewcomerGroundTests(CoreContentFixture content) : base(content)
        {
        }

        private static readonly string[] Seeds = { "lone-a", "lone-b", "lone-c", "lone-d", "lone-e", "lone-f" };

        private static BiomeDef Biome(string name) => DefDatabase<BiomeDef>.GetNamed(name);

        private static FactionDef Farmers => DefDatabase<FactionDef>.GetNamed("TribalCivilization");

        private static SiteWeightDef Weights => SiteWeightDef.ForEra(Find.ResearchManager.CurrentEra)!;

        [Fact]
        public void Desert_and_ice_cannot_feed_a_village_and_forest_tundra_and_shrubland_can()
        {
            foreach (string barren in new[] { "Desert", "ExtremeDesert", "IceSheet" })
            {
                Assert.True(SubsistenceGround.HarvestPerMouth(Biome(barren)) < 1f, barren + " fed its people");
                Assert.False(SubsistenceGround.Feeds(Biome(barren)));
            }
            foreach (string living in new[] { "TropicalRainforest", "TemperateForest", "BorealForest", "Tundra", "AridShrubland" })
            {
                Assert.True(SubsistenceGround.Feeds(Biome(living)), living + " did not feed its people");
            }
            Assert.Equal(0f, SubsistenceGround.HarvestPerMouth(null));
        }

        /// <summary>
        /// The site a newcomer would have chosen is turned to desert, keeping its soil and game, so the scorer rates it
        /// as highly as before: the newcomer now goes elsewhere, and onto land that feeds it.
        /// </summary>
        [Fact]
        public void A_newcomer_passes_over_the_best_scored_site_when_its_land_is_desert()
        {
            BiomeDef desert = Biome("Desert");
            int moved = 0;
            foreach (string seed in Seeds)
            {
                Find.TickManager = new TickManager();
                global::SimWorld.World.World world = LoneTown(seed);
                Assert.True(EmergenceManager.TryPickNewcomerSite(world, Farmers, world.worldObjects, Weights, out int first));
                Assert.True(SubsistenceGround.Feeds(world.grid.Tiles[first].biome));

                world.grid.Tiles[first].biome = desert;
                Assert.True(SiteScorer.Score(world.grid, first, Weights) > 0f, seed + ": the desert site no longer scored");

                if (!EmergenceManager.TryPickNewcomerSite(world, Farmers, world.worldObjects, Weights, out int second)) continue;
                Assert.NotEqual(first, second);
                Assert.True(SubsistenceGround.Feeds(world.grid.Tiles[second].biome), seed + ": settled on land that cannot feed it");
                moved++;
            }
            Assert.True(moved >= Seeds.Length - 1, "a newcomer found other land on only " + moved + " of " + Seeds.Length + " seeds");
        }

        [Fact]
        public void Where_no_land_feeds_a_village_no_newcomer_settles()
        {
            Find.TickManager = new TickManager();
            global::SimWorld.World.World world = LoneTown("lone-a");
            BiomeDef desert = Biome("Desert");
            int home = world.Settlements.Single().tile;
            for (int i = 0; i < world.grid.TilesCount; i++)
            {
                Tile t = world.grid.Tiles[i];
                if (i != home && !t.WaterCovered && t.biome != null && t.biome.canBuildBase) t.biome = desert;
            }

            Assert.False(EmergenceManager.TryPickNewcomerSite(world, Farmers, world.worldObjects, Weights, out _));
        }

        [Fact]
        public void Every_newcomer_across_seeds_settles_on_land_that_feeds_it()
        {
            var kinds = new List<FactionDef> { Farmers };
            kinds.AddRange(DefDatabase<FactionDef>.AllDefsListForReading.Where(d => d.permanentEnemy && d.canMakeRandomly).Take(1));
            foreach (string seed in Seeds)
            {
                foreach (FactionDef def in kinds)
                {
                    Find.TickManager = new TickManager();
                    global::SimWorld.World.World world = LoneTown(seed);
                    if (!EmergenceManager.TryPickNewcomerSite(world, def, world.worldObjects, Weights, out int site)) continue;
                    Assert.True(SubsistenceGround.Feeds(world.grid.Tiles[site].biome),
                        seed + ": " + def.defName + " settled on " + world.grid.Tiles[site].biome?.defName);
                }
            }
        }

        private static global::SimWorld.World.World LoneTown(string seed)
        {
            global::SimWorld.World.World world = WorldGenerator.GenerateWorld(seed, 0.3f, OverallRainfall.Normal, OverallTemperature.Normal, OverallPopulation.Normal, "Test", 3, soloStart: true);
            Faction player = world.factions.First();
            var rand = new RandomStream(GenText.StableStringHash(seed + "-player-settlement"));
            int tile = world.grid.Tiles
                .Select((t, i) => (tile: t, index: i))
                .First(x => !x.tile.WaterCovered && x.tile.biome != null && x.tile.biome.canBuildBase).index;
            SettlementFounder.FoundColony(world, tile, player, SettlementTuning.EstablishedColonyPopulationRange.min, rand, recordChronicle: false);
            return world;
        }
    }
}
