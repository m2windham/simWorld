using System.Collections.Generic;
using System.Linq;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Farming;
using SimWorld.MapGen;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;
using SimWorld.World.Gen;
using Xunit;
using CoreMap = SimWorld.Map.Map;
using IntVec3 = SimWorld.Map.IntVec3;
using TerrainDefOf = SimWorld.Map.TerrainDefOf;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Which tree grows where (<see cref="TreeSpecies"/>). Before, every map grew poplars and nothing else, from the
    /// taiga to the rainforest, so every world looked alike and a northern town planted the same woodlot as one on
    /// the equator. These pin what life says: each land grows its own trees, in groves, willows on the banks; a felled
    /// wood grows back as the same land's trees; a town plants the fast timber native to its climate; and the wood
    /// a map holds is still the Timber deposit's, whatever species carry it.
    /// </summary>
    public class TreeSpeciesTests : ContentTestBase
    {
        public TreeSpeciesTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static BiomeDef Biome(string name) => DefDatabase<BiomeDef>.GetNamed(name);

        private static CropDemandDef TreesForWood => DefDatabase<CropDemandDef>.GetNamed("TreesForWood");

        private static List<Thing> AllTrees(CoreMap map) => TreeSpecies.All.SelectMany(d => map.listerThings.ThingsOfDef(d)).ToList();

        private static HashSet<string> SpeciesOn(CoreMap map) => new HashSet<string>(AllTrees(map).Select(t => t.def.defName));

        private static (CoreMap map, Tile tile) GeneratedMapOn(string seed, string biome, float timber = 0.6f, int size = 80)
        {
            var world = new global::SimWorld.World.World(
                new WorldInfo { name = "Test", seedString = seed, seed = 11, subdivisionLevel = 2 },
                WorldGrid.Generate(2));
            Find.World = world;
            Tile tile = world.grid.Tiles[5];
            tile.biome = Biome(biome);
            tile.hilliness = Hilliness.Flat;
            tile.elevation = 100f;
            tile.rainfall = 1200f;
            tile.deposits.Add(new TileDeposit(DepositDefOf.Timber, timber));
            CoreMap map = MapGenerator.GenerateMap(tile, 5, seed, new global::SimWorld.Map.IntVec2(size, size));
            return (map, tile);
        }

        /// <summary>A plain soil map on a world tile of <paramref name="biome"/>, current, so the spawner and the tree
        /// farm find its land as a running game does.</summary>
        private static (CoreMap map, Tile tile) SoilMapOn(string biome, int size = 60, float timber = 0.4f)
        {
            var world = new global::SimWorld.World.World(
                new WorldInfo { name = "Test", seedString = "tree-species-" + biome, seed = 11, subdivisionLevel = 2 },
                WorldGrid.Generate(2));
            Find.World = world;
            Tile tile = world.grid.Tiles[5];
            tile.biome = Biome(biome);
            tile.deposits.Add(new TileDeposit(DepositDefOf.Timber, timber));
            return (new CoreMap(size, size, TerrainDefOf.Soil) { tile = 5 }, tile);
        }

        // ---- content ----

        [Fact]
        public void Every_tree_is_wood_a_woodcutter_can_fell_and_every_land_a_tree_can_root_in_names_its_own()
        {
            Assert.Empty(Content.Result.Errors);
            IReadOnlyList<ThingDef> trees = TreeSpecies.All;
            Assert.True(trees.Count >= 12, "Every biome's own trees should be content, not the poplar alone.");
            foreach (ThingDef tree in trees)
            {
                Assert.True(tree.plant!.IsTree);
                Assert.Same(Def("WoodLog"), tree.plant.harvestedThingDef);
                Assert.True(tree.plant.harvestYield > 0 && tree.plant.growDays > 0f, tree.defName);
                Assert.True(tree.plant.SowableInGround, tree.defName + " should be sowable in a tree farm.");
                Assert.True(tree.plant.interferesWithRoof, tree.defName);
                Assert.Equal(Traversability.PassThroughOnly, tree.passability);
                Assert.NotEmpty(tree.plant.wildBiomes!);
                Assert.Equal(tree.label, tree.label!.ToLowerInvariant());
            }

            // Every land biome with ground a tree can root in grows at least one; the ice sheet grows none.
            foreach (string land in new[] { "Tundra", "BorealForest", "ColdBog", "TemperateForest", "TemperateSwamp",
                         "TropicalRainforest", "TropicalSwamp", "AridShrubland", "Desert", "ExtremeDesert" })
            {
                Assert.NotEmpty(TreeSpecies.WildIn(Biome(land)));
            }
            Assert.Empty(TreeSpecies.WildIn(Biome("IceSheet")));
        }

        [Fact]
        public void Pioneers_grow_fast_and_light_and_hardwoods_slow_and_heavy_as_in_a_real_wood()
        {
            float Days(string d) => Def(d).plant!.growDays;
            int Wood(string d) => Def(d).plant!.harvestYield;

            // A pioneer that takes cleared ground outgrows the climax tree of the same land.
            Assert.True(Days("Plant_TreeBirch") < Days("Plant_TreeSpruce"));
            Assert.True(Days("Plant_TreePoplar") < Days("Plant_TreeOak"));
            Assert.True(Days("Plant_TreeCecropia") < Days("Plant_TreeTeak"));
            Assert.True(Days("Plant_TreeWillow") < Days("Plant_TreeMaple"));
            // Bamboo, a grass, is the fastest of all; the dragon tree, famously slow, the slowest.
            Assert.Equal("Plant_TreeBamboo", TreeSpecies.All.OrderBy(t => t.plant!.growDays).First().defName);
            Assert.Equal("Plant_TreeDrago", TreeSpecies.All.OrderBy(t => t.plant!.growDays).Last().defName);
            // A big hardwood gives more wood than a pioneer; a small twisted olive or a bamboo cane least.
            Assert.True(Wood("Plant_TreeOak") > Wood("Plant_TreeBirch"));
            Assert.True(Wood("Plant_TreeTeak") > Wood("Plant_TreeCecropia"));
            Assert.True(Wood("Plant_TreeOlive") < Wood("Plant_TreeAcacia"));
            Assert.Equal("Plant_TreeBamboo", TreeSpecies.All.OrderBy(t => t.plant!.harvestYield).First().defName);
        }

        // ---- generation: each land its own trees ----

        [Fact]
        public void A_temperate_a_northern_a_dry_and_a_tropical_map_each_grow_their_own_mix_of_trees()
        {
            HashSet<string> temperate = SpeciesOn(GeneratedMapOn("species-temperate", "TemperateForest").map);
            HashSet<string> boreal = SpeciesOn(GeneratedMapOn("species-boreal", "BorealForest").map);
            HashSet<string> dry = SpeciesOn(GeneratedMapOn("species-dry", "AridShrubland").map);
            HashSet<string> tropical = SpeciesOn(GeneratedMapOn("species-tropical", "TropicalRainforest").map);

            foreach (HashSet<string> set in new[] { temperate, boreal, dry, tropical })
            {
                Assert.True(set.Count >= 3, "A forest is a mix of trees, not one: " + string.Join(", ", set));
            }
            Assert.Contains("Plant_TreeOak", temperate);
            Assert.Contains("Plant_TreeSpruce", boreal);
            Assert.Contains("Plant_TreeAcacia", dry);
            Assert.Contains("Plant_TreeCecropia", tropical);
            // And none grows where it never would: no palm in the taiga, no spruce in dry warm hills, no birch in
            // the rainforest, no teak in a temperate wood.
            Assert.DoesNotContain("Plant_TreePalm", boreal);
            Assert.DoesNotContain("Plant_TreeSpruce", dry);
            Assert.DoesNotContain("Plant_TreeBirch", tropical);
            Assert.DoesNotContain("Plant_TreeTeak", temperate);

            // Each map's trees are its own biome's.
            (CoreMap map, Tile tile) = GeneratedMapOn("species-native", "BorealForest");
            Assert.All(AllTrees(map), t => Assert.True(t.def.plant!.WildCommonalityIn(tile.biome) > 0f, t.def.defName));
        }

        [Fact]
        public void The_species_do_not_change_how_many_trees_a_map_carries()
        {
            // The Timber deposit says how much wood; the biome only says which trees carry it.
            (CoreMap map, Tile tile) = GeneratedMapOn("species-count", "TemperateForest");
            int target = WildPlantSpawner.DesiredTreeCount(map, tile);
            Assert.InRange(AllTrees(map).Count, target * 9 / 10, target);
        }

        [Fact]
        public void Trees_grow_in_stands_of_their_own_kind_rather_than_an_even_mix()
        {
            (CoreMap map, _) = GeneratedMapOn("species-stands", "TemperateForest", timber: 0.9f, size: 120);
            List<Thing> trees = AllTrees(map);
            Assert.True(trees.Count > 200);

            // Share of trees whose nearest neighbouring tree is the same species, against the share an even mix of
            // the same species would give (the sum of each species' share squared).
            int same = 0;
            foreach (Thing t in trees)
            {
                Thing nearest = trees.Where(o => o != t).OrderBy(o => (o.Position - t.Position).LengthHorizontalSquared).First();
                if (nearest.def == t.def) same++;
            }
            float observed = (float)same / trees.Count;
            float evenMix = trees.GroupBy(t => t.def).Sum(g => (float)g.Count() / trees.Count * ((float)g.Count() / trees.Count));
            Assert.True(observed > evenMix * 1.2f, $"Neighbours should share a species more often than chance: {observed:F2} vs {evenMix:F2}.");
        }

        [Theory]
        [InlineData("TemperateForest", 2f)] // rare in the wood, common on its streams
        [InlineData("TemperateSwamp", 1.5f)] // the swamp's commonest tree already, and still more so at the water
        public void Willows_line_the_banks(string land, float factor)
        {
            (CoreMap map, _) = SoilMapOn(land);
            for (int x = 0; x < 3; x++)
            {
                for (int z = 0; z < 60; z++) map.terrainGrid.SetTerrain(new IntVec3(x, 0, z), TerrainDefOf.WaterShallow);
            }
            BiomeDef biome = Biome(land);
            ThingDef willow = Def("Plant_TreeWillow");

            float ShareOfWillows(int minX, int maxX)
            {
                int willows = 0, all = 0;
                for (int x = minX; x <= maxX; x++)
                {
                    for (int z = 0; z < 60; z++)
                    {
                        float roll = RandomStream.ValueSeeded(x * 1000 + z);
                        if (TreeSpecies.PickWild(map, biome, new IntVec3(x, 0, z), roll) == willow) willows++;
                        all++;
                    }
                }
                return (float)willows / all;
            }

            float bank = ShareOfWillows(3, 5);
            float away = ShareOfWillows(30, 59);
            Assert.True(TreeSpecies.BesideWater(map, new IntVec3(5, 0, 30)));
            Assert.False(TreeSpecies.BesideWater(map, new IntVec3(30, 0, 30)));
            Assert.True(bank > away * factor, $"Willows on the bank {bank:F2}, away from it {away:F2}.");
        }

        [Fact]
        public void The_same_seed_grows_the_same_trees_in_the_same_cells()
        {
            CoreMap a = GeneratedMapOn("species-determinism", "AridShrubland").map;
            CoreMap b = GeneratedMapOn("species-determinism", "AridShrubland").map;
            static List<string> Layout(CoreMap m) =>
                AllTrees(m).Select(t => t.Position.x + "," + t.Position.z + ":" + t.def.defName).OrderBy(s => s, System.StringComparer.Ordinal).ToList();
            Assert.Equal(Layout(a), Layout(b));
        }

        // ---- regrowth: a felled wood grows back as the land's own trees ----

        [Fact]
        public void A_cleared_boreal_map_regrows_its_own_mix_counted_together_toward_one_target()
        {
            (CoreMap map, Tile tile) = SoilMapOn("BorealForest");
            int desired = WildPlantSpawner.DesiredTreeCount(map, tile);
            Assert.True(desired > 0);

            int window = (int)(Biome("BorealForest").wildPlantRegrowDays * GenDate.TicksPerDay);
            int start = Find.TickManager.TicksGame;
            for (int t = 1; t <= window * 2; t++)
            {
                Find.TickManager.DebugSetTicksGame(start + t);
                WildPlantSpawner.WildPlantSpawnerTick(map);
            }

            List<Thing> trees = AllTrees(map);
            Assert.True(trees.Count > desired / 2, $"A cleared map regrows its forest: {trees.Count} of {desired}.");
            Assert.True(trees.Count <= desired + 1, $"All species count toward the one target, not one target each: {trees.Count} of {desired}.");
            Assert.All(trees, t => Assert.True(t.def.plant!.WildCommonalityIn(tile.biome) > 0f, t.def.defName));
            Assert.True(trees.Select(t => t.def).Distinct().Count() >= 2, "Regrowth brings back a mix, not one species.");
        }

        // ---- the tree farm: the land's own fast timber ----

        [Fact]
        public void A_town_plants_the_fastest_common_timber_of_its_own_land()
        {
            foreach (string land in new[] { "Tundra", "BorealForest", "ColdBog", "TemperateForest", "TemperateSwamp",
                         "TropicalRainforest", "TropicalSwamp", "AridShrubland", "Desert", "ExtremeDesert" })
            {
                BiomeDef biome = Biome(land);
                ThingDef? pick = TreeSpecies.BestToPlant(biome);
                Assert.NotNull(pick);
                Assert.True(pick!.plant!.WildCommonalityIn(biome) > 0f, land + ": a town plants a tree that grows on its land.");
                float rate = pick.plant.harvestYield / pick.plant.growDays;
                float commonest = TreeSpecies.WildIn(biome).Max(t => t.plant!.WildCommonalityIn(biome));
                foreach (ThingDef other in TreeSpecies.WildIn(biome))
                {
                    if (other.plant!.WildCommonalityIn(biome) < commonest * TreeSpecies.CommonShareToPlant) continue;
                    Assert.True(other.plant.harvestYield / other.plant.growDays <= rate, land + ": " + other.defName + " grows wood faster than " + pick.defName);
                }
            }

            // What foresters actually plant: a conifer in the north, an acacia in dry warm country, never a palm in the taiga.
            Assert.Contains(TreeSpecies.BestToPlant(Biome("BorealForest"))!.defName, new[] { "Plant_TreePine", "Plant_TreeSpruce" });
            Assert.Equal("Plant_TreeAcacia", TreeSpecies.BestToPlant(Biome("AridShrubland"))!.defName);
            Assert.Null(TreeSpecies.BestToPlant(Biome("IceSheet")));
        }

        [Fact]
        public void A_northern_town_short_of_wood_zones_a_farm_of_its_own_land_s_tree_and_a_map_on_no_tile_plants_poplar()
        {
            (CoreMap map, _) = SoilMapOn("BorealForest", timber: 0f);
            Settlement town = TownOn(map);

            ThingDef crop = TreesForWood.CropOn(map);
            Assert.Same(TreeSpecies.BestToPlant(Biome("BorealForest")), crop);
            Assert.True(TreesForWood.Worker.CellsWanted(map, town) > 0, "A town burning wood on a treeless tile should want trees.");
            CropDemandFields.Run(map, town);
            Zone_Growing farm = CropDemandFields.FieldOf(map, TreesForWood.fieldLabel)!;
            Assert.NotNull(farm);
            Assert.Same(crop, farm.plantDefToGrow);
            Assert.True(farm.CellCount > 0);
            Assert.Contains(farm.Cells, c => new WorkGiver_GrowerSow().HasJobOnCell(town.Citizens[0], c));

            // A second pass keeps growing the same farm: its own trees do not count as another zone in the way.
            int before = farm.CellCount;
            CropDemandFields.Run(map, town);
            Assert.True(farm.CellCount >= before);

            Find.World = null;
            var bare = new CoreMap(60, 60, TerrainDefOf.Soil);
            Assert.Same(TreesForWood.crop, TreesForWood.CropOn(bare));
        }

        private static Settlement TownOn(CoreMap map)
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Pinetown", 0);
            for (int i = 0; i < 4; i++)
            {
                Pawn p = new Pawn(Human, "Forester" + i);
                settlement.AddCitizen(p);
                GenSpawn.Spawn(p, new IntVec3(30 + i, 0, 30), map);
                p.skills!.GetSkill(SkillDefOf.Plants)!.Level = 10;
            }
            for (int i = 0; i < 3; i++) GenSpawn.Spawn(ThingMaker.MakeThing(Def("Campfire")), new IntVec3(4 + 3 * i, 0, 4), map);
            return settlement;
        }

        // ---- save/load ----

        [Fact]
        public void A_part_grown_tree_of_any_species_round_trips_through_scribe()
        {
            var map = new CoreMap(6, 6, TerrainDefOf.Soil);
            var oak = (Plant)ThingMaker.MakeThing(Def("Plant_TreeOak"));
            oak.Growth = 0.45f;
            GenSpawn.Spawn(oak, new IntVec3(2, 0, 3), map);

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Plant tree = loaded.thingGrid.ThingsListAt(new IntVec3(2, 0, 3)).OfType<Plant>().Single();
            Assert.Same(Def("Plant_TreeOak"), tree.def);
            Assert.Equal(0.45f, tree.Growth, 3);
            Assert.True(tree.HarvestableNow);
        }
    }
}
