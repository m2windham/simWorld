using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Farming;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;
using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Farming
{
    /// <summary>
    /// A town plants trees for wood when the wild near it cannot keep its fires going (<c>TreesForWood</c>,
    /// <see cref="CropDemandWorker_Wood"/>), as a RimWorld player zones a tree farm once the forest round the walls is
    /// felled. Pinned as trends (a wood-short town sows, a wood-rich one does not, a farm tree is a crop that waits to
    /// be grown), not as the worker's figures.
    /// </summary>
    public class TreeFarmTests : ContentTestBase
    {
        public TreeFarmTests(CoreContentFixture content) : base(content)
        {
        }

        private const int Size = 60;

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static CropDemandDef Trees => DefDatabase<CropDemandDef>.GetNamed("TreesForWood");

        private static Zone_Growing? Farm(CoreMap map) => CropDemandFields.FieldOf(map, Trees.fieldLabel);

        private static CoreMap NewMap() => new CoreMap(Size, Size, TerrainDefOf.Soil);

        private static Settlement TownOf(CoreMap map, int citizens, int plantsSkill = 10, int x0 = 30)
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Woodtown", 0);
            for (int i = 0; i < citizens; i++)
            {
                Pawn p = new Pawn(Human, "Forester" + i);
                settlement.AddCitizen(p);
                GenSpawn.Spawn(p, new IntVec3(x0 + i, 0, 30), map);
                p.skills!.GetSkill(SkillDefOf.Plants)!.Level = plantsSkill;
            }
            return settlement;
        }

        /// <summary>Lit campfires along the map's south edge, each burning wood every day.</summary>
        private static void Hearths(CoreMap map, int count)
        {
            for (int i = 0; i < count; i++) GenSpawn.Spawn(ThingMaker.MakeThing(Def("Campfire")), new IntVec3(4 + 3 * i, 0, 4), map);
        }

        private static void PutWood(CoreMap map, int count)
        {
            for (int left = count, x = 4; left > 0; x++)
            {
                Thing logs = ThingMaker.MakeThing(Def("WoodLog"));
                logs.stackCount = System.Math.Min(left, logs.def.stackLimit);
                left -= logs.stackCount;
                GenSpawn.Spawn(logs, new IntVec3(x, 0, 50), map);
            }
        }

        [Fact]
        public void Poplar_is_sown_as_RimWorld_sows_it_and_the_food_field_never_picks_it()
        {
            Assert.Empty(Content.Result.Errors);
            ThingDef poplar = Def("Plant_TreePoplar");
            Assert.True(poplar.plant!.SowableInGround);
            Assert.Equal(6, poplar.plant.sowMinSkill);
            Assert.Same(poplar, Trees.crop);
            Assert.IsType<CropDemandWorker_Wood>(Trees.Worker);
            Assert.NotSame(poplar, FarmingInitiative.CropFor(NewMap()));
        }

        [Fact]
        public void A_town_burning_wood_with_none_in_hand_or_in_reach_zones_a_tree_farm_its_growers_can_sow()
        {
            CoreMap map = NewMap();
            Settlement town = TownOf(map, 4);
            Hearths(map, 3);

            int wanted = Trees.Worker.CellsWanted(map, town);
            Assert.True(wanted > 0, "A town burning wood with none to fell should want trees.");
            CropDemandFields.Run(map, town);

            Zone_Growing farm = Farm(map)!;
            Assert.NotNull(farm);
            Assert.True(farm.allowSow);
            Assert.Same(Def("Plant_TreePoplar"), farm.plantDefToGrow);
            Assert.Equal(wanted, farm.CellCount);
            // No two farm trees side by side, and none against a building.
            foreach (IntVec3 cell in farm.Cells)
            {
                Assert.DoesNotContain(GenAdj.CellsAdjacent8Way(cell), c => farm.Cells.Contains(c));
                Assert.DoesNotContain(GenAdj.CellsAdjacent8Way(cell), c => GenGrid.InBounds(c, map) && map.edificeGrid[c] != null);
            }

            Pawn grower = town.Citizens[0];
            Assert.Contains(farm.Cells, c => new WorkGiver_GrowerSow().HasJobOnCell(grower, c));
        }

        [Fact]
        public void A_town_with_wood_to_spare_plants_no_trees_and_stops_sowing_a_farm_it_no_longer_needs()
        {
            CoreMap map = NewMap();
            Settlement town = TownOf(map, 4);
            Hearths(map, 3);
            CropDemandFields.Run(map, town);
            Zone_Growing farm = Farm(map)!;
            Assert.True(farm.allowSow);

            // A year of what it burns, in hand.
            PutWood(map, 3 * 10 * GenDate.DaysPerYear);
            Assert.Equal(0, Trees.Worker.CellsWanted(map, town));
            CropDemandFields.Run(map, town);
            Assert.False(farm.allowSow);

            CoreMap rich = NewMap();
            Settlement richTown = TownOf(rich, 4);
            Hearths(rich, 3);
            PutWood(rich, 3 * 10 * GenDate.DaysPerYear);
            CropDemandFields.Run(rich, richTown);
            Assert.Null(Farm(rich));
        }

        [Fact]
        public void Wild_regrowth_that_keeps_up_with_the_fires_plants_nothing_and_a_rock_wall_that_cuts_it_off_does()
        {
            var world = new global::SimWorld.World.World(
                new WorldInfo { name = "Test", seedString = "tree-farm", seed = 11, subdivisionLevel = 2 },
                WorldGrid.Generate(2));
            Find.World = world;
            Tile tile = world.grid.Tiles[5];
            tile.biome = DefDatabase<BiomeDef>.GetNamed("TemperateForest");
            tile.deposits.Add(new TileDeposit(DepositDefOf.Timber, 0.4f));

            var map = new CoreMap(Size, Size, TerrainDefOf.Soil) { tile = 5 };
            Settlement town = TownOf(map, 4, x0: 56);
            Hearths(map, 3);
            Assert.True(WildPlantSpawner.TreesRegrownPerDayNear(map, town.Citizens[0].Position) * Def("Plant_TreePoplar").plant!.harvestYield > 30f,
                "The forest should regrow more wood a day than three campfires burn.");
            Assert.Equal(0, Trees.Worker.CellsWanted(map, town));

            // Wall the town into a strip at the map's edge: the regrowth it can reach no longer keeps up.
            for (int z = 0; z < Size; z++) GenSpawn.Spawn(ThingMaker.MakeThing(Def("Limestone")), new IntVec3(54, 0, z), map);
            Assert.True(Trees.Worker.CellsWanted(map, town) > 0, "Walled off from most of the forest, the town should plant trees.");
        }

        /// <summary>A map on the forest tile whose ground is sand but for a strip of soil <paramref name="soilRows"/>
        /// rows deep along its north edge: the tile says forest, the ground says otherwise.</summary>
        private static CoreMap ForestTileMap(int soilRows)
        {
            var world = new global::SimWorld.World.World(
                new WorldInfo { name = "Test", seedString = "tree-farm", seed = 11, subdivisionLevel = 2 },
                WorldGrid.Generate(2));
            Find.World = world;
            Tile tile = world.grid.Tiles[5];
            tile.biome = DefDatabase<BiomeDef>.GetNamed("TemperateForest");
            tile.deposits.Add(new TileDeposit(DepositDefOf.Timber, 0.4f));

            var map = new CoreMap(Size, Size, TerrainDefOf.Soil) { tile = 5 };
            TerrainDef sand = DefDatabase<TerrainDef>.GetNamed("Sand");
            for (int x = 0; x < Size; x++)
                for (int z = 0; z < Size - soilRows; z++) map.terrainGrid.SetTerrain(new IntVec3(x, 0, z), sand);
            return map;
        }

        // Seed 99, builder play style: about 400 cells fertile enough for a tree, none placed by generation and never
        // more than four standing, while the wild was credited with 3.2 trees a day, so no farm was sown and the pit
        // houses waited a hundred days on wooden beds. A strip of soil regrows a strip's worth of forest.
        [Fact]
        public void A_forest_tile_whose_ground_is_mostly_sand_is_credited_only_the_trees_its_soil_can_root_and_plants_a_farm()
        {
            CoreMap forest = ForestTileMap(soilRows: Size);
            Settlement forestTown = TownOf(forest, 4);
            Hearths(forest, 3);
            float wildOnSoil = WildPlantSpawner.TreesRegrownPerDayNear(forest, forestTown.Citizens[0].Position);
            Assert.Equal(0, Trees.Worker.CellsWanted(forest, forestTown));

            CoreMap sandy = ForestTileMap(soilRows: 2);
            Settlement sandyTown = TownOf(sandy, 4);
            Hearths(sandy, 3);
            float wildOnSand = WildPlantSpawner.TreesRegrownPerDayNear(sandy, sandyTown.Citizens[0].Position);
            Assert.True(wildOnSand > 0f, "A strip of soil still regrows some trees.");
            Assert.True(wildOnSand < wildOnSoil / 4f,
                $"Sand roots no tree: {wildOnSand:0.00} trees a day credited against {wildOnSoil:0.00} on all soil.");

            Assert.True(Trees.Worker.CellsWanted(sandy, sandyTown) > 0, "A town whose wild cannot keep its fires should plant trees.");
            CropDemandFields.Run(sandy, sandyTown);
            Zone_Growing farm = Farm(sandy)!;
            Assert.NotNull(farm);
            Assert.All(farm.Cells, c => Assert.True(sandy.terrainGrid.TerrainAt(c).fertility >= global::SimWorld.MapGen.TreeTuning.MinFertility));
        }

        // Seed 99 again: counting fertile ground still credited 0.56 trees a day while one tree stood, because scrub
        // covered the soil and a cell with a plant on it takes no tree.
        [Fact]
        public void Soil_under_undergrowth_takes_no_tree_so_the_wild_is_credited_only_the_bare_ground()
        {
            CoreMap open = ForestTileMap(soilRows: Size);
            Settlement openTown = TownOf(open, 4);
            Hearths(open, 3);
            float wildOnBare = WildPlantSpawner.TreesRegrownPerDayNear(open, openTown.Citizens[0].Position);

            CoreMap scrub = ForestTileMap(soilRows: Size);
            Settlement scrubTown = TownOf(scrub, 4);
            Hearths(scrub, 3);
            for (int x = 0; x < Size; x++)
                for (int z = 0; z < Size - 2; z++)
                {
                    var c = new IntVec3(x, 0, z);
                    if (global::SimWorld.MapGen.TreeTuning.CanGrowTreeAt(scrub, c)) GenSpawn.Spawn(ThingMaker.MakeThing(WildPlantDefOf.WildPlant), c, scrub);
                }
            float wildOnScrub = WildPlantSpawner.TreesRegrownPerDayNear(scrub, scrubTown.Citizens[0].Position);
            Assert.True(wildOnScrub < wildOnBare / 4f,
                $"Undergrowth roots no tree: {wildOnScrub:0.00} trees a day credited against {wildOnBare:0.00} on bare soil.");
            Assert.True(Trees.Worker.CellsWanted(scrub, scrubTown) > 0, "A town whose wild cannot keep its fires should plant trees.");
        }

        // Seed 99 (builder): the town wanted trees and some forty cells would take them, all beyond the radial
        // spiral's 60 cells from where the farm starts, so the farm stayed at none for the whole run.
        [Fact]
        public void A_tree_farm_is_zoned_on_the_only_soil_on_the_map_however_far_it_lies_from_the_town()
        {
            const int big = 150;
            var map = new CoreMap(big, big, DefDatabase<TerrainDef>.GetNamed("Sand"));
            for (int x = 120; x < 140; x++)
                for (int z = 120; z < 140; z++) map.terrainGrid.SetTerrain(new IntVec3(x, 0, z), TerrainDefOf.Soil);
            Settlement town = TownOf(map, 4, x0: 10);
            Hearths(map, 3);

            Assert.True(Trees.Worker.CellsWanted(map, town) > 0);
            CropDemandFields.Run(map, town);
            Zone_Growing farm = Farm(map)!;
            Assert.NotNull(farm);
            Assert.True(farm.CellCount > 0, "The soil a hundred cells off is still the town's to plant.");
            Assert.All(farm.Cells, c => Assert.True(c.x >= 120 && c.z >= 120, "a farm tree on sand at " + c));
            Pawn grower = town.Citizens[0];
            Assert.Contains(farm.Cells, c => new WorkGiver_GrowerSow().HasJobOnCell(grower, c));
        }

        [Fact]
        public void Nobody_with_Plants_6_means_no_farm()
        {
            CoreMap map = NewMap();
            Settlement town = TownOf(map, 4, plantsSkill: 3);
            Hearths(map, 3);
            Assert.Equal(0, Trees.Worker.CellsWanted(map, town));
        }

        [Fact]
        public void A_farm_tree_waits_to_be_grown_and_a_wild_tree_in_a_food_field_does_not()
        {
            CoreMap map = NewMap();
            ThingDef poplar = Def("Plant_TreePoplar");
            var farm = new Zone_Growing { label = Trees.fieldLabel, plantDefToGrow = poplar };
            map.zoneManager.RegisterZone(farm);
            map.zoneManager.AddCell(farm, new IntVec3(10, 0, 10));
            var field = new Zone_Growing { label = FarmingInitiative.FieldLabel, plantDefToGrow = Def("Plant_Potato") };
            map.zoneManager.RegisterZone(field);
            map.zoneManager.AddCell(field, new IntVec3(20, 0, 20));

            var sown = (Plant)ThingMaker.MakeThing(poplar);
            GenSpawn.Spawn(sown, new IntVec3(10, 0, 10), map);
            sown.Growth = 0.6f;
            var wild = (Plant)ThingMaker.MakeThing(poplar);
            GenSpawn.Spawn(wild, new IntVec3(20, 0, 20), map);
            wild.Growth = 0.6f;

            Assert.True(sown.HarvestableNow);
            Assert.False(WorkGiver_GrowerHarvest.EarlyHarvestWanted(sown));
            Assert.True(WorkGiver_GrowerHarvest.EarlyHarvestWanted(wild));
        }
    }
}
