using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;
using IntVec3 = SimWorld.Map.IntVec3;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Wood in the settlement's ledger is wood the town has: the felling decision
    /// (<see cref="WorkGiver_ConstructChopWood.WoodShortfall(CoreMap, ThingDef)"/>) counts all of it, since the ledger
    /// issues to the sites (<see cref="SettlementBuildStock"/>) and to the lit fires (<see cref="SettlementFuelStock"/>),
    /// so neither a site nor a hearth the ledger can supply is felled for as well.
    /// </summary>
    public class LedgerWoodTests : ContentTestBase
    {
        public LedgerWoodTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Wood => DefDatabase<ThingDef>.GetNamed("WoodLog");

        private static int BedWood => ConstructionThingDefOf.Bed.CostListCountFor(Wood);

        private static void SpawnBed(CoreMap map, IntVec3 cell) =>
            GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Blueprint_Bed")), cell, map);

        private static Settlement Unattached() => new Settlement(WorldObjectDefOf.Settlement, 0, null, "Logham", 0);

        [Fact]
        public void Ledger_wood_counts_toward_a_site()
        {
            var map = new CoreMap(16, 16, SimWorld.Map.TerrainDefOf.Soil);
            SpawnBed(map, new IntVec3(4, 0, 4));
            Settlement town = Unattached();

            Assert.Equal(BedWood, WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, town));

            town.AddStore(Wood, BedWood / 2);
            Assert.Equal(BedWood - BedWood / 2, WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, town));

            town.AddStore(Wood, BedWood * 10);
            Assert.True(WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, town) <= 0);

            // A map no settlement owns has no ledger.
            Assert.Equal(BedWood, WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, null));
        }

        /// <summary>The ledger feeds a lit hearth now (<see cref="SettlementFuelStock"/>), so firewood banked there is
        /// firewood the town has. Before, the woodcutters felled for every relit hearth while the last lot sat in the
        /// ledger, and seed 2025 of the Dec 1 arc runs piled 62k logs.</summary>
        [Fact]
        public void Ledger_wood_stands_in_for_a_hearths_fuel()
        {
            var map = new CoreMap(16, 16, SimWorld.Map.TerrainDefOf.Soil);
            var hearth = (ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Campfire"));
            GenSpawn.Spawn(hearth, new IntVec3(5, 0, 5), map);
            CompRefuelable tank = hearth.GetComp<CompRefuelable>()!;
            tank.ConsumeFuel(tank.Fuel);
            Settlement town = Unattached();

            int fuelOnly = WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, null);
            Assert.True(fuelOnly > 0);
            Assert.Equal(fuelOnly, WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, town));

            town.AddStore(Wood, fuelOnly / 2);
            Assert.Equal(fuelOnly - fuelOnly / 2, WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, town));

            town.AddStore(Wood, 1000);
            Assert.True(WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, town) <= 0);

            // With a site as well, one pile covers both.
            SpawnBed(map, new IntVec3(9, 0, 9));
            Assert.Equal(fuelOnly + BedWood, WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, null));
            Assert.True(WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, town) <= 0);
        }

        /// <summary>A founded town's own map, emptied of loose wood and of other sites, with a bed planned on open ground.</summary>
        private static (CoreWorld World, Settlement Town, CoreMap Map) TownWithABedToBuild()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "ledger-wood", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "LedgerWood", 2, soloStart: true);
            Find.World = world; // how the felling decision finds the map's owner
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(77), "Logham");
            CoreMap map = town.EnterMap(world);

            foreach (Thing log in map.listerThings.ThingsOfDef(Wood).ToList()) log.Destroy();
            // Only the one site: whatever the founding planned is cleared away.
            foreach (Thing site in map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.Blueprint)
                .Concat(map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.BuildingFrame)).ToList()) site.Destroy();
            IntVec3 open = OpenCell(map);
            SpawnBed(map, open);
            return (world, town, map);
        }

        private static IntVec3 OpenCell(CoreMap map)
        {
            for (int x = map.Size.x / 2; x < map.Size.x - 1; x++)
            {
                for (int z = map.Size.z / 2; z < map.Size.z - 1; z++)
                {
                    var c = new IntVec3(x, 0, z);
                    if (map.thingGrid.ThingsListAt(c).Count == 0 && SimWorld.Map.GenGrid.Standable(c, map)
                        && (map.settlementCompound == null || !map.settlementCompound.Interior.Contains(c))) return c;
                }
            }
            throw new Xunit.Sdk.XunitException("no open cell on the generated map");
        }

        [Fact]
        public void On_a_towns_own_map_its_ledger_wood_stops_the_felling_and_is_issued_to_the_site()
        {
            (CoreWorld _, Settlement town, CoreMap map) = TownWithABedToBuild();
            int withNoLedger = WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, null);
            Assert.True(withNoLedger >= BedWood);

            town.AddStore(Wood, BedWood * 3);
            Assert.Equal(withNoLedger - BedWood * 3, WorkGiver_ConstructChopWood.WoodShortfall(map, Wood));

            // The ledger then supplies the site from what it holds: the wood has moved, not grown or shrunk, so the
            // felling decision sees the same pile.
            SettlementBuildStock.IssueConstructionMaterialsFromStores(town, map);
            Assert.Equal(BedWood * 2, town.StoreCountOf(Wood));
            Assert.Equal(withNoLedger - BedWood * 3, WorkGiver_ConstructChopWood.WoodShortfall(map, Wood));
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_ledger_wood_counting_toward_the_site()
        {
            (CoreWorld world, Settlement town, CoreMap map) = TownWithABedToBuild();
            town.AddStore(Wood, BedWood * 3);
            int before = WorkGiver_ConstructChopWood.WoodShortfall(map, Wood);

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Find.World = loaded;

            Settlement back = loaded.Settlements.Single(s => s.name == "Logham");
            Assert.Equal(BedWood * 3, back.StoreCountOf(Wood));
            Assert.Equal(before, WorkGiver_ConstructChopWood.WoodShortfall(back.InteriorMap!, Wood));
        }
    }
}
