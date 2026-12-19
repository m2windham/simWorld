using System.Collections.Generic;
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
    /// Stores at their real size (works lane). Every store after the storage hut is a building of its own size: a
    /// granary on posts, a storeroom, a horreum, a tithe barn several times a house, a goods shed. None fits the
    /// compound's one-cell storage strip, so the town raises each on its own open ground at the edge of the village
    /// (<see cref="StoreSiting"/>, <see cref="TownSiting"/>). Asserted as shapes and places, never as the sizes, which
    /// are SimWorld's own.
    /// </summary>
    [Collection("GlobalDefs")]
    public class StoreSitingTests : ContentTestBase
    {
        public StoreSitingTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Wood => Def("WoodLog");

        private static void Learn(string project) =>
            Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed(project));

        private static int Area(IntVec2 size) => size.x * size.z;

        private static List<Thing> StoreSites(CoreMap map) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>()
                .Where(bp => StorageForms.IsStorage(bp.EntityToBuild)).Cast<Thing>().ToList();

        private static void RunPasses(Settlement settlement, CoreMap map, int passes)
        {
            for (int i = 0; i < passes; i++)
            {
                Find.TickManager.DebugSetTicksGame(i * ConstructionInitiativeTuning.IntervalTicks);
                SettlementConstructionInitiative.TickSettlement(settlement, map);
            }
        }

        [Fact]
        public void Every_store_after_the_hut_is_a_building_of_its_own_and_the_great_barns_dwarf_a_house()
        {
            IReadOnlyList<ThingDef> ladder = StorageForms.All;
            Assert.Equal(1, Area(ConstructionThingDefOf.StorageHut.size));
            Assert.All(ladder.Where(f => !ReferenceEquals(f, ConstructionThingDefOf.StorageHut)),
                f => Assert.True(StoreSiting.HasOwnSite(f), f.defName + " is still one cell"));

            // A tithe barn and a horreum were far bigger than a house of their age; a granary on posts far smaller.
            IntVec2 house = DefDatabase<DwellingDef>.GetNamed("House_Medieval").Size;
            Assert.True(Area(StorageFormDefOf.TitheBarn.size) > 3 * Area(house), "a tithe barn no bigger than three houses");
            Assert.True(Area(StorageFormDefOf.Horreum.size) > Area(DwellingUtility.PlotSize), "a horreum fits on a house plot");
            Assert.True(Area(StorageFormDefOf.Granary.size) < Area(house), "a granary as big as a house");
            // Long buildings, as the real ones were: a barn is several times as long as it is wide.
            Assert.True(StorageFormDefOf.TitheBarn.size.x >= 2 * StorageFormDefOf.TitheBarn.size.z);
        }

        [Fact]
        public void A_town_that_knows_the_tithe_barn_raises_one_on_open_ground_beside_the_village_and_claims_it()
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Barnstead", 0);
            for (int i = 0; i < SettlementTuning.FoundingBandRange.min; i++) settlement.AddCitizen(NewHuman("Citizen" + i));
            settlement.AddStore(Wood, 60 * Wood.stackLimit);
            var map = new CoreMap(120, 120, SimWorld.Map.TerrainDefOf.Soil);
            Learn("Feudalism");
            Assert.Equal("TitheBarn", StorageForms.Newest().defName);

            RunPasses(settlement, map, 30);

            SettlementCompound? compound = map.settlementCompound;
            Assert.NotNull(compound);
            List<Thing> stores = StoreSites(map);
            Assert.NotEmpty(stores);
            Assert.All(stores, s => Assert.Equal("TitheBarn", ((Blueprint)s).EntityToBuild.defName));
            // One barn holds the stock: a town does not ring itself with barns.
            Assert.Single(stores);
            Thing barn = stores[0];
            CellRect rect = barn.OccupiedRect();
            Assert.Equal(Area(StorageFormDefOf.TitheBarn.size), rect.Area);
            Assert.False(compound!.Reserves(rect), "the barn stands on the compound's own ground");
            Assert.All(rect.Cells, c => Assert.True(map.areaManager.Home[c], "the barn's ground is not claimed as home"));
            // Open ground all round it: it walls nothing in and leans on nothing.
            foreach (IntVec3 c in rect.ExpandedBy(TownSiting.Margin).EdgeCells)
            {
                Assert.True(map.thingGrid.ThingsListAt(c).All(t => t.def.category != ThingCategory.Building
                    && t.def.category != ThingCategory.Blueprint && t.def.category != ThingCategory.Frame), "something stands against the barn at " + c);
            }
            // Its front faces the town's door.
            IntVec3 door = compound.DoorCell;
            if (!barn.Rotation.IsHorizontal) Assert.Equal(door.z > rect.maxZ ? Rot4.South : Rot4.North, barn.Rotation);
            else Assert.Equal(door.x > rect.maxX ? Rot4.West : Rot4.East, barn.Rotation);
        }

        [Fact]
        public void A_store_is_never_raised_on_a_field()
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Fieldside", 0);
            settlement.AddStore(Wood, 30 * Wood.stackLimit);
            var map = new CoreMap(80, 80, SimWorld.Map.TerrainDefOf.Soil);
            var field = new Zone_Growing { label = "field", plantDefToGrow = Def("Plant_Rice") };
            map.zoneManager.RegisterZone(field);
            IntVec3 hub = SettlementConstructionInitiative.RoadHub(map);
            foreach (IntVec3 c in CellRect.CenteredOn(hub, 12).Cells) map.zoneManager.AddCell(field, c);
            Learn("Bureaucracy");
            Assert.Equal("Storehouse", StorageForms.Newest().defName);

            RunPasses(settlement, map, 20);

            List<Thing> stores = StoreSites(map);
            Assert.NotEmpty(stores);
            Assert.All(stores, s => Assert.All(s.OccupiedRect().Cells, c => Assert.Null(map.zoneManager.ZoneAt(c))));
            // Still kept near: the nearest open ground past the field, not across the map.
            Assert.All(stores, s => Assert.True(s.OccupiedRect().ClipInsideRect(CellRect.CenteredOn(hub, 20)).Area > 0,
                "a store was carried off to " + s.Position));
        }

        [Fact]
        public void A_map_with_no_open_ground_for_a_barn_says_so_and_plans_none()
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Cramped", 0);
            settlement.AddStore(Wood, 30 * Wood.stackLimit);
            // Narrower than a tithe barn is wide either way round, with its margin.
            var map = new CoreMap(9, 9, SimWorld.Map.TerrainDefOf.Soil);
            Learn("Feudalism");

            RunPasses(settlement, map, 5);

            Assert.Empty(StoreSites(map));
            Assert.False(StoreSiting.TryFindSite(map, StorageForms.Newest(), out _));
        }
    }
}
