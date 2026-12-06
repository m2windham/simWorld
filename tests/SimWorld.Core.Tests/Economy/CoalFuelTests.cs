using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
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

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// Backlog 32, coal for industry. Real industry ran on coal: a boiler house burned it where a seam could be dug, and
    /// wood only where coal was far. The steam generator takes either; a town that can come by coal burns it, digs its
    /// coal yard as the fires want it and stops felling for its boilers, and a town with no coal burns wood exactly as
    /// before.
    /// </summary>
    public class CoalFuelTests : ContentTestBase
    {
        public CoalFuelTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Wood => DefDatabase<ThingDef>.GetNamed("WoodLog");

        private static ThingDef Coal => DefDatabase<ThingDef>.GetNamed("Coal");

        private static ThingDef Seam => DefDatabase<ThingDef>.GetNamed("MineableCoal");

        private static ThingDef Generator => DefDatabase<ThingDef>.GetNamed("WoodFiredGenerator");

        /// <summary>A founded town's map with no coal on it, in the ground or loose, and no building sites.</summary>
        private static (CoreWorld World, Settlement Town, CoreMap Map) CoallessTown()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "coal-fuel", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "CoalFuel", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(78), "Pitbridge");
            CoreMap map = town.EnterMap(world);

            foreach (Thing t in map.listerThings.ThingsOfDef(Seam).Concat(map.listerThings.ThingsOfDef(Coal)).ToList()) t.Destroy();
            foreach (Thing site in map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.Blueprint)
                .Concat(map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.BuildingFrame)).ToList()) site.Destroy();
            return (world, town, map);
        }

        private static IntVec3 OpenCell(CoreMap map, int skip = 0)
        {
            IntVec3? band = SettlementReach.BandCell(map);
            for (int x = map.Size.x / 2; x < map.Size.x - 2; x++)
            {
                for (int z = map.Size.z / 2; z < map.Size.z - 2; z++)
                {
                    var c = new IntVec3(x, 0, z);
                    if (map.thingGrid.ThingsListAt(c).Count != 0 || !SimWorld.Map.GenGrid.Standable(c, map)) continue;
                    if (!SettlementReach.CanReach(map, band, c)) continue;
                    if (skip-- > 0) continue;
                    return c;
                }
            }
            throw new Xunit.Sdk.XunitException("no open cell on the generated map");
        }

        private static ThingWithComps SpawnGenerator(CoreMap map, IntVec3 cell)
        {
            var generator = (ThingWithComps)ThingMaker.MakeThing(Generator);
            GenSpawn.Spawn(generator, cell, map);
            return generator;
        }

        private static float Burn(CoreMap map, ThingDef fuel) =>
            SettlementFuelStock.DailyBurn(map).TryGetValue(fuel, out float b) ? b : 0f;

        [Fact]
        public void The_steam_generator_takes_coal_as_well_as_wood()
        {
            CompProperties_Refuelable props = Generator.GetCompProperties<CompProperties_Refuelable>()!;
            Assert.True(props.fuelFilter.Allows(Wood));
            Assert.True(props.fuelFilter.Allows(Coal));
            Assert.True(MiningInitiative.IsMinedYield(Coal));
        }

        [Fact]
        public void A_town_with_no_coal_burns_wood_and_digs_nothing_for_its_boilers()
        {
            (CoreWorld _, Settlement _, CoreMap map) = CoallessTown();
            float woodBefore = Burn(map, Wood);
            ThingWithComps generator = SpawnGenerator(map, OpenCell(map));
            float rate = generator.GetComp<CompRefuelable>()!.Props.fuelConsumptionRate;

            Assert.Equal(woodBefore + rate, Burn(map, Wood), 3);
            Assert.Equal(0f, Burn(map, Coal));
            Assert.Equal(woodBefore + rate, WoodStock.DailyBurn(map, Wood), 3);
            Assert.Empty(SettlementFuelStock.MinedFuelWanted(map));
            Assert.False(MiningInitiative.MaterialsNeeded(map).ContainsKey(Coal));
        }

        [Fact]
        public void A_town_beside_a_seam_burns_coal_stops_felling_for_the_boiler_and_digs_its_coal_yard()
        {
            (CoreWorld _, Settlement town, CoreMap map) = CoallessTown();
            float woodBefore = Burn(map, Wood);
            ThingWithComps generator = SpawnGenerator(map, OpenCell(map));
            CompRefuelable tank = generator.GetComp<CompRefuelable>()!;
            GenSpawn.Spawn(ThingMaker.MakeThing(Seam), OpenCell(map, skip: 60), map);
            Assert.True(SimWorld.Crafting.MaterialLadder.HasReachableVein(map, Coal));

            Assert.Equal(tank.Props.fuelConsumptionRate, Burn(map, Coal), 3);
            Assert.Equal(woodBefore, WoodStock.DailyBurn(map, Wood), 3);

            // The coal yard: the tank topped up and a season of the burn, as the woodpile keeps for wood.
            Dictionary<ThingDef, int> yard = SettlementFuelStock.MinedFuelWanted(map);
            Assert.True(yard.TryGetValue(Coal, out int wanted));
            Assert.True(wanted >= tank.TargetFuelLevel + tank.Props.fuelConsumptionRate * WoodStock.ReserveDays - 1f);
            Assert.Contains(MiningInitiative.YieldShortfall(town, map), kv => kv.Key == Coal && kv.Value > 0);

            // Once the yard holds it, nothing more is dug.
            town.AddStore(Coal, wanted);
            Assert.DoesNotContain(MiningInitiative.YieldShortfall(town, map), kv => kv.Key == Coal);
        }

        [Fact]
        public void The_ledger_issues_coal_before_wood_once_it_holds_any()
        {
            (CoreWorld _, Settlement town, CoreMap map) = CoallessTown();
            foreach (Thing log in map.listerThings.ThingsOfDef(Wood).ToList()) log.Destroy();
            SpawnGenerator(map, OpenCell(map));
            town.AddStore(Wood, 1000);
            town.AddStore(Coal, 400);

            Assert.True(SettlementFuelStock.IssueFuelFromStores(town, map) > 0);
            Assert.True(town.StoreCountOf(Coal) < 400);
            Assert.Equal(1000, town.StoreCountOf(Wood));
        }

        [Fact]
        public void A_map_over_a_coal_basin_holds_seams()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "coal-seams", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "CoalSeams", 3, soloStart: true);
            Find.World = world;
            int tile = Enumerable.Range(0, world.grid.TilesCount)
                .Where(i => !world.grid.Tiles[i].WaterCovered
                    && (world.grid.Tiles[i].hilliness == Hilliness.SmallHills || world.grid.Tiles[i].hilliness == Hilliness.LargeHills))
                .OrderByDescending(i => world.grid.Tiles[i].DepositMagnitude(DepositDefOf.Coal))
                .ThenBy(i => i)
                .First();
            Assert.True(world.grid.Tiles[tile].DepositMagnitude(DepositDefOf.Coal) >= 0.5f, "no coal-rich hill tile in this world");

            Settlement town = SettlementFounder.Found(world, tile, world.factions.First(), 20, new RandomStream(79), "Coalbrook");
            CoreMap map = town.EnterMap(world);
            Assert.True(map.listerThings.ThingsOfDef(Seam).Count >= 15, "seams on a coal-rich map: " + map.listerThings.ThingsOfDef(Seam).Count);
        }

        [Fact]
        public void The_coal_basins_cover_about_their_share_of_land_and_repeat_for_a_seed()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "coal-basins", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "CoalBasins", 3, soloStart: true);
            float[] a = WorldGenStep_Deposits.CoalMeasures(world.grid, 1234);
            float[] b = WorldGenStep_Deposits.CoalMeasures(world.grid, 1234);
            Assert.Equal(a, b);

            int land = 0, inBasin = 0;
            for (int i = 0; i < world.grid.TilesCount; i++)
            {
                if (world.grid.Tiles[i].WaterCovered) { Assert.Equal(0f, a[i]); continue; }
                land++;
                if (a[i] > 0f) inBasin++;
                Assert.InRange(a[i], 0f, 1f);
            }
            Assert.InRange(inBasin / (double)land, DepositTuning.CoalMeasuresLandShare * 0.8, DepositTuning.CoalMeasuresLandShare * 1.2);
        }

        /// <summary>The choice of fuel is read from the map and the ledger each time; nothing new is kept. After a save
        /// and load a town with coal in its ledger still burns coal.</summary>
        [Fact]
        public void Scribe_round_trip_keeps_the_coal_choice()
        {
            (CoreWorld world, Settlement town, CoreMap map) = CoallessTown();
            SpawnGenerator(map, OpenCell(map));
            town.AddStore(Coal, 300);
            Assert.True(Burn(map, Coal) > 0f);

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Find.World = loaded;
            CoreMap back = loaded.Settlements.Single(s => s.name == "Pitbridge").InteriorMap!;
            Assert.True(Burn(back, Coal) > 0f);
            Assert.Equal(300, loaded.Settlements.Single(s => s.name == "Pitbridge").StoreCountOf(Coal));
        }
    }
}
