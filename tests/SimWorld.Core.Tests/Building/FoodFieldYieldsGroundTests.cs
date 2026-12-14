using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Farming;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// <b>The food field gives ground to the other crops when the map has no more</b>
    /// (<see cref="FarmingInitiative.YieldGroundToOtherCrops"/>). On builder seed 99, a desert with one patch of gravel,
    /// the food field sown for its normal surplus held all of it before a tree farm was wanted, no wood was ever grown,
    /// and the wooden beds of the first houses waited a hundred and twenty days. A village turned a strip of grain land
    /// into a woodlot or a herb plot when it needed one. Pinned with the comfrey field, whose demand a test can set.
    /// </summary>
    public class FoodFieldYieldsGroundTests : ContentTestBase
    {
        public FoodFieldYieldsGroundTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static CropDemandDef Healroot => DefDatabase<CropDemandDef>.GetNamed("HealrootForMedicine");

        /// <summary>A sand map with one 12×12 patch of soil in its middle, the only ground anything can be sown in.</summary>
        private static CoreMap PatchMap(out CellRect patch)
        {
            var map = new CoreMap(40, 40, TerrainDefOf.Sand);
            patch = new CellRect(14, 14, 12, 12);
            foreach (IntVec3 c in patch.Cells) map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
            return map;
        }

        private static Settlement Town(CoreMap map, int citizens, bool fed = true)
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Oasis", 0);
            for (int i = 0; i < citizens; i++)
            {
                Pawn p = new Pawn(Human, "Grower" + i);
                settlement.AddCitizen(p);
                GenSpawn.Spawn(p, new IntVec3(i, 0, 1), map);
                p.skills!.GetSkill(SkillDefOf.Plants)!.Level = 10;
            }
            if (!fed) return settlement;
            // Fed, so the comfrey field is wanted (it waits on food).
            ThingDef meal = Def("MealSimple");
            Thing food = ThingMaker.MakeThing(meal);
            food.stackCount = (int)(HuntingInitiative.NutritionWanted(settlement, map) / meal.ingestible!.nutrition) + 2;
            GenSpawn.Spawn(food, new IntVec3(39, 0, 39), map);
            return settlement;
        }

        /// <summary>The food field already holds every cell of the patch, as on seed 99 by day 60.</summary>
        private static Zone_Growing FoodFieldOver(CoreMap map, CellRect patch)
        {
            var field = new Zone_Growing { label = FarmingInitiative.FieldLabel, plantDefToGrow = Def("Plant_Rice") };
            map.zoneManager.RegisterZone(field);
            foreach (IntVec3 c in patch.Cells) map.zoneManager.AddCell(field, c);
            return field;
        }

        [Fact]
        public void A_crop_field_with_no_ground_left_is_given_some_of_the_food_fields()
        {
            CoreMap map = PatchMap(out CellRect patch);
            Settlement town = Town(map, 5);
            Zone_Growing food = FoodFieldOver(map, patch);
            int before = food.CellCount;
            int wanted = Healroot.Worker.CellsWanted(map, town);
            Assert.True(wanted > 0, "the town wants comfrey");

            CropDemandFields.Run(map, town);
            Zone_Growing? comfrey = CropDemandFields.FieldOf(map, Healroot.fieldLabel);
            Assert.True(comfrey == null || comfrey.CellCount == 0, "the comfrey field found ground with the patch all taken");

            int given = FarmingInitiative.YieldGroundToOtherCrops(map, town);
            CropDemandFields.Run(map, town);

            comfrey = CropDemandFields.FieldOf(map, Healroot.fieldLabel);
            Assert.True(given > 0);
            Assert.NotNull(comfrey);
            Assert.InRange(comfrey!.CellCount, 1, wanted);
            Assert.True(food.CellCount < before, "the food field kept every cell");
            // A crop that stands anywhere takes a cell alone: the food field loses what the comfrey gained, no more.
            Assert.Equal(before - comfrey.CellCount, food.CellCount);
        }

        [Fact]
        public void A_tree_farm_with_no_ground_left_is_given_cells_with_room_round_them()
        {
            CoreMap map = PatchMap(out CellRect patch);
            Settlement town = Town(map, 4);
            // Fires burning wood and none in hand: the town wants a tree farm.
            for (int i = 0; i < 3; i++) GenSpawn.Spawn(ThingMaker.MakeThing(Def("Campfire")), new IntVec3(4 + 3 * i, 0, 4), map);
            CropDemandDef trees = DefDatabase<CropDemandDef>.GetNamed("TreesForWood");
            Zone_Growing food = FoodFieldOver(map, patch);
            int before = food.CellCount;
            Assert.True(trees.Worker.CellsWanted(map, town) > 0, "the town wants trees");

            Assert.True(FarmingInitiative.YieldGroundToOtherCrops(map, town) > 0);
            CropDemandFields.Run(map, town);

            Zone_Growing? farm = CropDemandFields.FieldOf(map, trees.fieldLabel);
            Assert.NotNull(farm);
            Assert.True(farm!.CellCount > 0);
            Assert.True(food.CellCount < before);
            foreach (IntVec3 tree in farm.Cells)
            {
                Assert.True(patch.Contains(tree));
                foreach (IntVec3 n in GenAdj.CellsAdjacent8Way(tree))
                {
                    Assert.False(ReferenceEquals(map.zoneManager.ZoneAt(n), food), "a farm tree stands beside the food field");
                }
            }
        }

        [Fact]
        public void However_many_trees_the_town_wants_the_food_field_keeps_its_break_even_ground_and_part_of_its_margin()
        {
            CoreMap map = PatchMap(out CellRect patch);
            Settlement town = Town(map, 4);
            // A town burning a great deal of wood: the farm it wants is larger than the whole patch.
            for (int i = 0; i < 12; i++) GenSpawn.Spawn(ThingMaker.MakeThing(Def("Campfire")), new IntVec3(1 + 3 * i, 0, 4), map);
            CropDemandDef trees = DefDatabase<CropDemandDef>.GetNamed("TreesForWood");
            Zone_Growing food = FoodFieldOver(map, patch);
            int before = food.CellCount;
            int keeps = FarmingInitiative.FoodFieldKeeps(town, map);
            float breakEven = FarmingInitiative.FieldCellsWantedFor(town, map) / FarmingTuning.NormalSurplus;
            Assert.True(keeps > breakEven, "the food field may give away its break-even ground");
            Assert.True(trees.Worker.CellsWanted(map, town) > before - keeps, "the town does not want more trees than the field may spare");

            int given = 0;
            for (int pass = 0; pass < 5; pass++) given += FarmingInitiative.YieldGroundToOtherCrops(map, town);

            Assert.InRange(given, 1, before - keeps);
        }

        [Fact]
        public void A_town_short_of_food_gives_no_ground()
        {
            CoreMap map = PatchMap(out CellRect patch);
            Settlement town = Town(map, 4, fed: false);
            for (int i = 0; i < 3; i++) GenSpawn.Spawn(ThingMaker.MakeThing(Def("Campfire")), new IntVec3(4 + 3 * i, 0, 4), map);
            Zone_Growing food = FoodFieldOver(map, patch);
            int before = food.CellCount;
            Assert.True(DefDatabase<CropDemandDef>.GetNamed("TreesForWood").Worker.CellsWanted(map, town) > 0);

            Assert.Equal(0, FarmingInitiative.YieldGroundToOtherCrops(map, town));
            Assert.Equal(before, food.CellCount);
        }

        [Fact]
        public void The_food_field_gives_nothing_while_other_ground_is_free()
        {
            CoreMap map = new CoreMap(40, 40, TerrainDefOf.Soil);
            Settlement town = Town(map, 5);
            Zone_Growing food = FoodFieldOver(map, new CellRect(14, 14, 12, 12));
            int before = food.CellCount;

            Assert.Equal(0, FarmingInitiative.YieldGroundToOtherCrops(map, town));
            Assert.Equal(before, food.CellCount);
        }

        [Fact]
        public void The_food_field_gives_nothing_when_no_other_crop_wants_ground()
        {
            CoreMap map = PatchMap(out CellRect patch);
            Settlement town = Town(map, 5);
            // Medicine enough for everyone: the comfrey field wants nothing.
            Thing meds = ThingMaker.MakeThing(Def("MedicineHerbal"));
            meds.stackCount = 50;
            GenSpawn.Spawn(meds, new IntVec3(2, 0, 30), map);
            Zone_Growing food = FoodFieldOver(map, patch);
            int before = food.CellCount;

            Assert.Equal(0, FarmingInitiative.YieldGroundToOtherCrops(map, town));
            Assert.Equal(before, food.CellCount);
        }
    }
}
