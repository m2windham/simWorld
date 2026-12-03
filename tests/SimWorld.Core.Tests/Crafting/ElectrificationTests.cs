using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using Xunit;
using Xunit.Abstractions;

using CoreMap = SimWorld.Map.Map;
using CoreRecipeDef = SimWorld.Crafting.RecipeDef;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// Backlog item 44: an industrial town that has learned Electricity electrifies its works. It raises the electric
    /// smelter, the grid is laid to run it, and the smelter works only while it has power (RimWorld's
    /// <c>CurrentlyUsableForBills</c>). Before, only a house heater ever asked for power and warm towns never ran a
    /// grid, so the Information age's 60 powered days never came.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ElectrificationTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public ElectrificationTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingWithComps Spawn(CoreMap map, IntVec3 cell, string defName, Faction? faction = null)
        {
            var thing = (ThingWithComps)ThingMaker.MakeThing(Def(defName));
            if (faction != null) thing.SetFaction(faction);
            GenSpawn.Spawn(thing, cell, map);
            return thing;
        }

        private static void TickMap(CoreMap map, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                Find.TickManager.DoSingleTick();
                map.MapTick();
            }
        }

        private static IntVec3 Middle(CellRect r) => new IntVec3(r.minX + r.Width / 2, 0, r.minZ + r.Height / 2);

        private static void ClearBills(CompBillGiver giver)
        {
            foreach (Bill b in giver.BillStack.Bills.ToList()) giver.BillStack.Delete(b);
        }

        private static CompPowerTrader Trader(Thing t) => ((ThingWithComps)t).GetComp<CompPowerTrader>()!;

        private static CompFlickable Switch(Thing t) => ((ThingWithComps)t).GetComp<CompFlickable>()!;

        /// <summary>A generated tribal start, opened, knowing the metallurgy and Electricity, in its own (mild) weather:
        /// no cold snap, so no house ever asks for a heater.</summary>
        private static (Settlement settlement, CoreMap map) NewIndustrialTown(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            GodCommands.OpenSettlement(settlement.tile);
            CoreMap map = settlement.InteriorMap!;
            for (int i = 0; i < 2 * ConstructionInitiativeTuning.IntervalTicks; i++) game.TickManager.DoSingleTick();
            Assert.NotNull(map.settlementCompound);
            foreach (string p in new[] { "Fire", "Copper", "Iron", "Steel", "Electricity" })
            {
                Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed(p));
            }
            foreach (Thing site in map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).ToList()) site.Destroy();
            foreach (Thing site in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame).ToList()) site.Destroy();
            return (settlement, map);
        }

        /// <summary>Finishes every blueprint of something on the grid (the smelter, the plant, the conduit) at once, as
        /// builders would.</summary>
        private static int BuildPowerSites(Settlement settlement, CoreMap map)
        {
            var sites = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint)
                .Where(b => b.def.entityToBuild?.comps?.Any(c => c is CompProperties_Power) == true).ToList();
            foreach (Thing site in sites)
            {
                ThingDef def = site.def.entityToBuild!;
                IntVec3 cell = site.Position;
                site.Destroy();
                Thing built = ThingMaker.MakeThing(def);
                built.SetFaction(settlement.faction);
                GenSpawn.Spawn(built, cell, map, Rot4.North);
            }
            return sites.Count;
        }

        /// <summary>
        /// The whole loop in a warm town: Electricity lands with ore to smelt and steel to build with, so the electric
        /// smelter is planned; the grid's first generator follows it; the smelter, standing, is wired; and the town's
        /// grid is in service by the measure the Information age counts.
        /// </summary>
        [Fact]
        public void A_warm_town_that_learns_electricity_raises_its_works_and_a_grid_to_run_it()
        {
            (Settlement settlement, CoreMap map) = NewIndustrialTown("electrify-warm");
            IntVec3 yard = Middle(map.settlementCompound!.WorkYard);
            settlement.AddStore(Def("Steel"), 200);
            settlement.AddStore(Def("IronOre"), 100);

            Assert.Equal(0, SettlementPower.Tick(settlement, map));
            Assert.True(Electrification.RaiseWorks(map), "no works was planned");
            Assert.Contains(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint), b => b.def.entityToBuild?.defName == "ElectricSmelter");
            Assert.False(Electrification.RaiseWorks(map), "a second works was planned beside the first");

            Assert.True(SettlementPower.Tick(settlement, map) > 0, "no generator was planned for the works");
            Assert.Contains(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint), b => b.def.entityToBuild == PowerThingDefOf.WoodFiredGenerator);
            BuildPowerSites(settlement, map);

            Thing smelter = map.listerThings.ThingsOfDef(Def("ElectricSmelter")).Single();
            Thing generator = map.listerThings.ThingsOfDef(PowerThingDefOf.WoodFiredGenerator).Single();
            if (!ReferenceEquals(Trader(smelter).powerNet, Trader(generator).powerNet))
            {
                Assert.True(SettlementPower.Tick(settlement, map) > 0, "the smelter was not wired");
                BuildPowerSites(settlement, map);
            }
            Assert.Same(Trader(generator).powerNet, Trader(smelter).powerNet);
            output.WriteLine("smelter " + smelter.Position + ", generator " + generator.Position + ", yard " + yard);

            Assert.False(IndustryRecord.GridWorking(map), "a cold generator counted as a grid");
            ((ThingWithComps)generator).GetComp<CompRefuelable>()!.Refuel(75f);
            Assert.True(IndustryRecord.GridWorking(map));
            Assert.True(PoweredBench.CanBePowered(smelter));
        }

        /// <summary>The boiler is stoked for work: the generator is switched on while the smelter has a bill to work and
        /// off when it has none.</summary>
        [Fact]
        public void The_generator_is_switched_on_only_while_the_smelter_has_work()
        {
            (Settlement settlement, CoreMap map) = NewIndustrialTown("electrify-switch");
            IntVec3 at = Middle(map.settlementCompound!.WorkYard);
            ThingWithComps generator = Spawn(map, at, "WoodFiredGenerator", settlement.faction);
            ThingWithComps smelter = Spawn(map, new IntVec3(at.x + 1, 0, at.z), "ElectricSmelter", settlement.faction);
            generator.GetComp<CompRefuelable>()!.Refuel(75f);
            Assert.Same(Trader(generator).powerNet, Trader(smelter).powerNet);
            CompBillGiver bills = smelter.GetComp<CompBillGiver>()!;
            ClearBills(bills);

            SettlementPower.Tick(settlement, map);
            Assert.False(Switch(generator).WantSwitchOn, "the generator burned for an idle smelter");

            bills.BillStack.AddBill(new Bill_Production(DefDatabase<CoreRecipeDef>.GetNamed("Smelt_Steel")) { repeatMode = BillRepeatMode.RepeatCount, repeatCount = 2 });
            SettlementPower.Tick(settlement, map);
            Assert.True(Switch(generator).WantSwitchOn, "the generator was not lit for the smelter's work");

            ClearBills(bills);
            SettlementPower.Tick(settlement, map);
            Assert.False(Switch(generator).WantSwitchOn, "the generator kept burning once the work was done");
        }

        /// <summary>A smelter on a dead net cannot be worked, and nobody is sent to it; on a fuelled grid it can.</summary>
        [Fact]
        public void A_smelter_with_no_power_cannot_be_worked()
        {
            var map = new CoreMap(10, 6, TerrainDefOf.Soil);
            ThingWithComps smelter = Spawn(map, new IntVec3(4, 0, 2), "ElectricSmelter");
            TickMap(map, 2);
            Assert.False(Trader(smelter).PowerOn);
            Assert.False(PoweredBench.UsableNow(smelter));
            Assert.False(PoweredBench.CanBePowered(smelter));

            ThingWithComps generator = Spawn(map, new IntVec3(5, 0, 2), "WoodFiredGenerator");
            Assert.False(PoweredBench.CanBePowered(smelter), "a generator with an empty tank counted as power");
            generator.GetComp<CompRefuelable>()!.Refuel(75f);
            Assert.True(PoweredBench.CanBePowered(smelter));
            TickMap(map, 2);
            Assert.True(Trader(smelter).PowerOn);
            Assert.True(PoweredBench.UsableNow(smelter));
        }

        /// <summary>The works is planned only where there is something to smelt: a town with no ore of any kind on its
        /// map, in its ledger or in the ground raises none.</summary>
        [Fact]
        public void A_town_with_nothing_to_smelt_raises_no_works()
        {
            (Settlement settlement, CoreMap map) = NewIndustrialTown("electrify-bare");
            foreach (string name in new[] { "MineableSteel", "MineableCopper", "IronOre", "CopperOre", "Iron", "Copper" })
            {
                foreach (Thing t in map.listerThings.ThingsOfDef(Def(name)).ToList()) t.Destroy();
            }
            settlement.AddStore(Def("Steel"), 200);
            Assert.False(Electrification.HasWorkFor(map, Def("ElectricSmelter")));
            Assert.False(Electrification.RaiseWorks(map));
            Assert.DoesNotContain(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint), b => b.def.entityToBuild?.defName == "ElectricSmelter");
        }

        /// <summary>A save keeps the works on its grid: loaded, the smelter and generator share a net and the smelter can
        /// be powered.</summary>
        [Fact]
        public void A_powered_works_survives_a_save_and_load()
        {
            var map = new CoreMap(10, 6, TerrainDefOf.Soil);
            ThingWithComps smelter = Spawn(map, new IntVec3(4, 0, 2), "ElectricSmelter");
            ThingWithComps generator = Spawn(map, new IntVec3(5, 0, 2), "WoodFiredGenerator");
            generator.GetComp<CompRefuelable>()!.Refuel(40f);

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Thing s = loaded.listerThings.ThingsOfDef(Def("ElectricSmelter")).Single();
            Thing g = loaded.listerThings.ThingsOfDef(PowerThingDefOf.WoodFiredGenerator).Single();
            Assert.Same(Trader(g).powerNet, Trader(s).powerNet);
            Assert.True(PoweredBench.CanBePowered(s));
        }
    }
}
