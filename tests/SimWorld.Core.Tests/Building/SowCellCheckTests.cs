using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// <see cref="WorkGiver_GrowerSow.HasJobOnCell"/> reads a field cell's things once (backlog 120) where it used to
    /// read them four times, once per question. The answer, and which question wins, must be what it was: anything
    /// planned on the cell refuses it whatever else stands there, a plant that is not the crop is the one to cut
    /// first, and the crop alone means the cell is done.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SowCellCheckTests : ContentTestBase
    {
        public SowCellCheckTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static readonly IntVec3 Cell = new IntVec3(4, 0, 4);

        private (CoreMap map, Pawn farmer, WorkGiver_GrowerSow sow) Field()
        {
            var map = new CoreMap(8, 8, SimWorld.Map.TerrainDefOf.Soil);
            Pawn farmer = NewHuman("Farmer");
            GenSpawn.Spawn(farmer, new IntVec3(0, 0, 0), map);
            var zone = new Zone_Growing { plantDefToGrow = Def("Plant_Potato"), allowSow = true };
            map.zoneManager.RegisterZone(zone);
            map.zoneManager.AddCell(zone, Cell);
            var sow = (WorkGiver_GrowerSow)DefDatabase<WorkGiverDef>.GetNamed("GrowerSow").Worker;
            return (map, farmer, sow);
        }

        private static Plant Grow(CoreMap map, string def)
        {
            var plant = (Plant)ThingMaker.MakeThing(Def(def));
            GenSpawn.Spawn(plant, Cell, map);
            return plant;
        }

        private static void PlanWall(CoreMap map) =>
            GenSpawn.Spawn(ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(Def("Wall"))!), Cell, map);

        [Fact]
        public void A_bare_field_cell_is_sown()
        {
            (CoreMap map, Pawn farmer, WorkGiver_GrowerSow sow) = Field();
            Assert.True(sow.HasJobOnCell(farmer, Cell));
            Assert.Equal(BuildingJobDefOf.Sow, sow.JobOnCell(farmer, Cell)!.def);
        }

        [Fact]
        public void A_cell_holding_its_crop_is_done_with()
        {
            (CoreMap map, Pawn farmer, WorkGiver_GrowerSow sow) = Field();
            Grow(map, "Plant_Potato");
            Assert.False(sow.HasJobOnCell(farmer, Cell));
        }

        [Fact]
        public void Another_plant_on_the_cell_is_cut_first_whether_or_not_the_crop_is_there_too()
        {
            (CoreMap map, Pawn farmer, WorkGiver_GrowerSow sow) = Field();
            Plant tree = Grow(map, "Plant_TreePoplar");
            Assert.True(sow.HasJobOnCell(farmer, Cell));
            Job cut = sow.JobOnCell(farmer, Cell)!;
            Assert.Equal(PlantCuttingJobDefOf.CutPlant, cut.def);
            Assert.Same(tree, cut.targetA.Thing);

            Grow(map, "Plant_Potato");
            Assert.True(sow.HasJobOnCell(farmer, Cell), "the crop beside it does not hide the plant in the way");
        }

        [Fact]
        public void Anything_planned_on_the_cell_refuses_it_even_with_a_plant_to_cut()
        {
            (CoreMap map, Pawn farmer, WorkGiver_GrowerSow sow) = Field();
            Grow(map, "Plant_TreePoplar");
            PlanWall(map);
            Assert.False(sow.HasJobOnCell(farmer, Cell));
        }
    }
}
