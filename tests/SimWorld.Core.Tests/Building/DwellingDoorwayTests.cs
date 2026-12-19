using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// A house is never planned with its door against a wall (<see cref="DwellingDoorway"/>; backlog 98/106). On chaotic
    /// seed 101 a house was planned with a ruin's wall on the cell outside its only door; when its last wall went up
    /// with a man inside, he starved in it beside 57 stacks of food, and nobody could reach him to feed him. Pinned:
    /// a plot whose doorway is walled is passed over for one that opens, and a house is not planned over a
    /// neighbour's doorway.
    /// </summary>
    [Collection("GlobalDefs")]
    public class DwellingDoorwayTests : ContentTestBase
    {
        public DwellingDoorwayTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static DwellingDef House => DefDatabase<DwellingDef>.GetNamed("House_Paleo");

        /// <summary>A village of ten households whose compound and home area are laid out, on open soil.</summary>
        private static (CoreMap Map, SettlementCompound Compound) Village()
        {
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed("WindbreakShelters"));
            var map = new CoreMap(120, 120, TerrainDefOf.Soil);
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Village", 0);
            for (int i = 0; i < 10; i++)
            {
                Pawn a = NewHuman("A" + i), b = NewHuman("B" + i);
                settlement.AddCitizen(a);
                settlement.AddCitizen(b);
                Find.FamilyManager.FoundHousehold(a, b, 0);
            }
            SettlementConstructionInitiative.EnsureCompound(settlement, map);
            Assert.NotNull(map.settlementCompound);
            return (map, map.settlementCompound!);
        }

        /// <summary>A wall of the ruin the map was made with: nobody's, built before the town.</summary>
        private static void Ruin(CoreMap map, IntVec3 cell)
        {
            ThingDef wall = Def("Wall");
            GenSpawn.Spawn(ThingMaker.MakeThing(wall, wall.MadeFromStuff ? Def("BlocksGranite") : null), cell, map);
        }

        [Fact]
        public void A_plot_whose_doorway_a_ruin_walls_off_is_passed_over_for_one_that_opens()
        {
            (CoreMap map, SettlementCompound compound) = Village();
            Dwelling? first = DwellingPlanner.TryFindPlot(map, compound, House);
            Assert.NotNull(first);
            IntVec3[] fronts = DwellingDoorway.DoorFronts(first!).ToArray();
            Assert.NotEmpty(fronts);
            Assert.True(DwellingDoorway.OpensOntoOpenGround(map, first!));

            // The ruin stands just outside where that house's door would be, and on nothing of the house itself.
            foreach (IntVec3 front in fronts)
            {
                Assert.False(first!.footprint.Contains(front));
                Ruin(map, front);
            }
            Assert.False(DwellingDoorway.OpensOntoOpenGround(map, first!));

            Dwelling? next = DwellingPlanner.TryFindPlot(map, compound, House);
            Assert.NotNull(next);
            Assert.NotEqual(first!.footprint, next!.footprint);
            Assert.True(DwellingDoorway.OpensOntoOpenGround(map, next));
            foreach (IntVec3 front in DwellingDoorway.DoorFronts(next))
            {
                Assert.Null(map.edificeGrid[front]);
            }
        }

        [Fact]
        public void No_house_is_planned_over_a_neighbours_doorway_and_a_door_between_rooms_is_no_doorway()
        {
            (CoreMap map, SettlementCompound compound) = Village();
            Dwelling? house = DwellingPlanner.TryFindPlot(map, compound, House);
            Assert.NotNull(house);
            compound.dwellings.Add(house!);
            compound.EnsureDwellingIds();

            IntVec3 front = DwellingDoorway.DoorFronts(house!).First();
            Assert.True(DwellingDoorway.CoversADoorway(map, CellRect.SingleCell(front)));
            Assert.False(DwellingDoorway.CoversADoorway(map, CellRect.SingleCell(new IntVec3(1, 0, 1))));
            // The house coming down to make room does not guard its own doorway.
            Assert.False(DwellingDoorway.CoversADoorway(map, CellRect.SingleCell(front), house));

            // Every doorway is off its own house's footprint.
            Assert.All(DwellingDoorway.DoorFronts(house!), c => Assert.False(house!.footprint.Contains(c)));

            // The next house planned keeps clear of it.
            Dwelling? next = DwellingPlanner.TryFindPlot(map, compound, House);
            Assert.NotNull(next);
            Assert.All(DwellingDoorway.DoorFronts(house!), c => Assert.False(next!.footprint.Contains(c)));
        }
    }
}
