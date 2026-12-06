using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Pawns;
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
    /// The ledger feeds a switched-on generator or hearth (<see cref="SettlementFuelStock"/>). Every town in the Dec 1
    /// 600-day games built wood-fired generators that stood cold beside a ledger of thousands of logs: banked wood
    /// could never come back to the map, so nobody had anything to stoke with. A boiler house keeps a full firebox and
    /// a day's burn stacked beside it, and that is what is issued.
    /// </summary>
    public class SettlementFuelStockTests : ContentTestBase
    {
        public SettlementFuelStockTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Wood => DefDatabase<ThingDef>.GetNamed("WoodLog");

        private static ThingDef Generator => DefDatabase<ThingDef>.GetNamed("WoodFiredGenerator");

        /// <summary>A founded town's own map with no loose wood and no building sites on it.</summary>
        private static (CoreWorld World, Settlement Town, CoreMap Map) BareTown()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "fuel-stock", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "FuelStock", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(77), "Stokeham");
            CoreMap map = town.EnterMap(world);

            foreach (Thing log in map.listerThings.ThingsOfDef(Wood).ToList()) log.Destroy();
            // A seam on the map would have the generator burn coal (backlog 32); these tests are about wood.
            foreach (Thing coal in map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("MineableCoal")).ToList()) coal.Destroy();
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

        private static int WoodOnMap(CoreMap map) =>
            map.listerThings.ThingsOfDef(Wood).Where(t => t.Spawned).Sum(t => t.stackCount);

        private static int FullAndADay(CompRefuelable tank) =>
            (int)System.Math.Ceiling(tank.TargetFuelLevel - tank.Fuel + tank.Props.fuelConsumptionRate * SettlementFuelStock.ReserveDays);

        [Fact]
        public void A_lit_empty_generator_gets_a_full_firebox_and_a_days_burn_beside_it_from_the_ledger()
        {
            (CoreWorld _, Settlement town, CoreMap map) = BareTown();
            ThingWithComps generator = SpawnGenerator(map, OpenCell(map));
            CompRefuelable tank = generator.GetComp<CompRefuelable>()!;
            Assert.True(FlickUtility.WantsToBeOn(generator)); // fixture: built switched on
            Assert.Equal(0f, tank.Fuel);
            town.AddStore(Wood, 1000);

            int wants = FullAndADay(tank);
            Assert.True(wants > tank.TargetFuelLevel);
            Assert.Equal(wants, SettlementFuelStock.IssueFuelFromStores(town, map));
            Assert.Equal(1000 - wants, town.StoreCountOf(Wood));
            Assert.Equal(wants, WoodOnMap(map));

            // Every issued stack lies beside the generator, not across the map at the granary.
            foreach (Thing log in map.listerThings.ThingsOfDef(Wood))
            {
                Assert.True((log.Position - generator.Position).LengthHorizontal <= 3f, "a log was put down " + log.Position + ", far from the generator at " + generator.Position);
            }

            // The next pass sees it on the map and issues nothing more until it is burned.
            Assert.Equal(0, SettlementFuelStock.IssueFuelFromStores(town, map));
            Assert.Equal(1000 - wants, town.StoreCountOf(Wood));
        }

        /// <summary>A generator on standby burns nothing, so it wants a full tank and no day's burn beside it; a hearth put
        /// out for the summer wants nothing at all.</summary>
        [Fact]
        public void A_generator_on_standby_wants_a_full_tank_and_a_hearth_put_out_wants_nothing()
        {
            (CoreWorld _, Settlement town, CoreMap map) = BareTown();
            var hearth = (ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Campfire"));
            GenSpawn.Spawn(hearth, OpenCell(map), map);
            hearth.GetComp<CompRefuelable>()!.ConsumeFuel(1000f);
            CompFlickable hearthSwitch = hearth.GetComp<CompFlickable>()!;
            hearthSwitch.SwitchIsOn = false;
            hearthSwitch.SetWantSwitchOn(false);
            town.AddStore(Wood, 1000);
            Assert.Equal(0, SettlementFuelStock.IssueFuelFromStores(town, map));

            ThingWithComps generator = SpawnGenerator(map, OpenCell(map, skip: 40));
            CompFlickable flick = generator.GetComp<CompFlickable>()!;
            flick.SwitchIsOn = false;
            flick.SetWantSwitchOn(false);
            CompRefuelable tank = generator.GetComp<CompRefuelable>()!;
            Assert.Equal((int)tank.TargetFuelLevel, SettlementFuelStock.IssueFuelFromStores(town, map));

            // The grid calls on it: a hauler has yet to throw the switch, and its day's burn is wanted as well.
            flick.SetWantSwitchOn(true);
            Assert.Equal(FullAndADay(tank) - (int)tank.TargetFuelLevel, SettlementFuelStock.IssueFuelFromStores(town, map));
        }

        /// <summary>A generator is stoked while switched off, so it can start the moment the grid calls on it; a hearth put
        /// out is not (RimWorld's rule, kept for everything but a standby plant).</summary>
        [Fact]
        public void A_generator_is_stoked_on_standby_and_a_hearth_put_out_is_not()
        {
            (CoreWorld _, Settlement town, CoreMap map) = BareTown();
            ThingWithComps generator = SpawnGenerator(map, OpenCell(map));
            CompFlickable flick = generator.GetComp<CompFlickable>()!;
            flick.SwitchIsOn = false;
            flick.SetWantSwitchOn(false);
            var hearth = (ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Campfire"));
            GenSpawn.Spawn(hearth, OpenCell(map, skip: 40), map);
            hearth.GetComp<CompRefuelable>()!.ConsumeFuel(1000f);
            hearth.GetComp<CompFlickable>()!.SwitchIsOn = false;
            hearth.GetComp<CompFlickable>()!.SetWantSwitchOn(false);
            town.AddStore(Wood, 1000);
            SettlementFuelStock.IssueFuelFromStores(town, map);

            Assert.True(generator.GetComp<CompRefuelable>()!.ShouldAutoRefuelNow);
            Assert.False(hearth.GetComp<CompRefuelable>()!.ShouldAutoRefuelNow);

            Pawn stoker = town.Citizens.First(p => p.Spawned && p.Map == map);
            generator.SetFaction(stoker.Faction);
            var giver = new WorkGiver_StokeGenerator();
            Assert.Contains(generator, giver.PotentialWorkThingsGlobal(stoker));
            Assert.DoesNotContain(hearth, giver.PotentialWorkThingsGlobal(stoker));
            Assert.True(giver.HasJobOnThing(stoker, generator));

            // Once full it is no longer a target.
            generator.GetComp<CompRefuelable>()!.Refuel(1000f);
            Assert.DoesNotContain(generator, giver.PotentialWorkThingsGlobal(stoker));
        }

        [Fact]
        public void The_ledger_issues_only_what_it_holds_and_what_the_map_lacks()
        {
            (CoreWorld _, Settlement town, CoreMap map) = BareTown();
            ThingWithComps generator = SpawnGenerator(map, OpenCell(map));
            int wants = FullAndADay(generator.GetComp<CompRefuelable>()!);

            town.AddStore(Wood, 10);
            Assert.Equal(10, SettlementFuelStock.IssueFuelFromStores(town, map));
            Assert.Equal(0, town.StoreCountOf(Wood));

            town.AddStore(Wood, 1000);
            Assert.Equal(wants - 10, SettlementFuelStock.IssueFuelFromStores(town, map));
            Assert.Equal(wants, WoodOnMap(map));
        }

        /// <summary>Logs on the map that a blueprint is waiting for are the builder's: they do not stand in for the fuel.</summary>
        [Fact]
        public void Wood_a_building_site_is_waiting_for_does_not_count_as_fuel()
        {
            (CoreWorld _, Settlement town, CoreMap map) = BareTown();
            ThingWithComps generator = SpawnGenerator(map, OpenCell(map));
            int wants = FullAndADay(generator.GetComp<CompRefuelable>()!);
            GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Blueprint_Bed")), OpenCell(map, skip: 40), map);
            int bedWood = ConstructionThingDefOf.Bed.CostListCountFor(Wood);
            Thing pile = ThingMaker.MakeThing(Wood);
            pile.stackCount = bedWood;
            GenSpawn.Spawn(pile, OpenCell(map, skip: 80), map);
            town.AddStore(Wood, 1000);

            Assert.Equal(wants, SettlementFuelStock.IssueFuelFromStores(town, map));
        }

        /// <summary>Through the stock pass as the game runs it: the issued fuel is not banked straight back while the
        /// generator burns, and is once it is switched off for good.</summary>
        [Fact]
        public void The_stock_pass_issues_fuel_and_banks_it_back_only_once_nothing_burns_it()
        {
            (CoreWorld _, Settlement town, CoreMap map) = BareTown();
            ThingWithComps generator = SpawnGenerator(map, OpenCell(map));
            int wants = FullAndADay(generator.GetComp<CompRefuelable>()!);
            town.AddStore(Wood, 1000);

            SettlementStockInitiative.Run(town, map);
            Assert.Equal(wants, WoodOnMap(map));
            SettlementStockInitiative.Run(town, map);
            Assert.Equal(wants, WoodOnMap(map));
            Assert.Equal(1000 - wants, town.StoreCountOf(Wood));
        }

        [Fact]
        public void Daily_burn_counts_what_the_switched_on_burners_take_a_day()
        {
            (CoreWorld _, Settlement _, CoreMap map) = BareTown();
            float before = SettlementFuelStock.DailyBurn(map).TryGetValue(Wood, out float b) ? b : 0f;
            ThingWithComps on = SpawnGenerator(map, OpenCell(map));
            ThingWithComps off = SpawnGenerator(map, OpenCell(map, skip: 40));
            off.GetComp<CompFlickable>()!.SwitchIsOn = false;

            Dictionary<ThingDef, float> burn = SettlementFuelStock.DailyBurn(map);
            Assert.Equal(before + on.GetComp<CompRefuelable>()!.Props.fuelConsumptionRate, burn[Wood], 3);
        }

        /// <summary>The class keeps no state of its own: after a save and load the issued stack is still on the map and
        /// the next pass issues nothing more.</summary>
        [Fact]
        public void Scribe_round_trip_keeps_the_issued_fuel_and_issues_no_more()
        {
            (CoreWorld world, Settlement town, CoreMap map) = BareTown();
            SpawnGenerator(map, OpenCell(map));
            town.AddStore(Wood, 1000);
            int issued = SettlementFuelStock.IssueFuelFromStores(town, map);
            Assert.True(issued > 0);

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Find.World = loaded;

            Settlement back = loaded.Settlements.Single(s => s.name == "Stokeham");
            CoreMap backMap = back.InteriorMap!;
            Assert.Equal(1000 - issued, back.StoreCountOf(Wood));
            Assert.Equal(issued, WoodOnMap(backMap));
            Assert.Equal(0, SettlementFuelStock.IssueFuelFromStores(back, backMap));
        }
    }
}
