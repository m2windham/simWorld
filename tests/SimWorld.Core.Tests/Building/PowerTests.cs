using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Conditions;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// The power lane: the wood-fired generator burns its wood (wiki: 1000 W, 22 a day from a 75-log tank), a battery
    /// keeps half of what it is given in watt-days, the heater warms its room by 21 heat a second up to 21 C and idles at
    /// a tenth of its draw, and a settlement with Electricity builds a generator and a heater with conduit to it, keeps the
    /// hearth out while the heater carries the house and lights it when the power fails.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PowerTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public PowerTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingWithComps Spawn(CoreMap map, IntVec3 cell, string defName)
        {
            var thing = (ThingWithComps)ThingMaker.MakeThing(Def(defName));
            GenSpawn.Spawn(thing, cell, map);
            return thing;
        }

        private static void Tick(CoreMap map, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                Find.TickManager.DoSingleTick();
                map.MapTick();
            }
        }

        private static CompRefuelable Tank(Thing t) => ((ThingWithComps)t).GetComp<CompRefuelable>()!;

        private static CompPowerTrader Trader(Thing t) => ((ThingWithComps)t).GetComp<CompPowerTrader>()!;

        // ---- the plant ----

        /// <summary>A full generator burns 22 logs in a day while it powers a heater; emptied, it makes nothing and the
        /// heater on its net goes dark.</summary>
        [Fact]
        public void A_wood_fired_generator_burns_22_logs_a_day_and_goes_dark_when_empty()
        {
            var map = new CoreMap(8, 4, TerrainDefOf.Soil);
            ThingWithComps generator = Spawn(map, new IntVec3(0, 0, 0), "WoodFiredGenerator");
            ThingWithComps heater = Spawn(map, new IntVec3(1, 0, 0), "Heater");
            CompRefuelable tank = Tank(generator);
            Assert.Equal(0f, tank.Fuel);
            tank.Refuel(75f);

            Tick(map, GenDate.TicksPerDay);
            output.WriteLine("fuel after a day " + tank.Fuel.ToString("0.00"));
            Assert.InRange(tank.Fuel, 75f - 22f - 0.05f, 75f - 22f + 0.05f);
            Assert.Equal(1000f, Trader(generator).PowerOutput);
            Assert.True(Trader(heater).PowerOn);

            tank.ConsumeFuel(tank.Fuel - 0.01f);
            Tick(map, 60);
            Assert.False(tank.HasFuel);
            Assert.Equal(0f, Trader(generator).PowerOutput);
            Assert.False(Trader(heater).PowerOn, "the heater stayed powered off an empty generator");
        }

        /// <summary>Switched off, the generator neither burns nor makes power (wiki).</summary>
        [Fact]
        public void A_switched_off_generator_burns_nothing_and_makes_nothing()
        {
            var map = new CoreMap(8, 4, TerrainDefOf.Soil);
            ThingWithComps generator = Spawn(map, new IntVec3(0, 0, 0), "WoodFiredGenerator");
            Tank(generator).Refuel(75f);
            generator.GetComp<CompFlickable>()!.SwitchIsOn = false;
            Tick(map, GenDate.TicksPerDay / 4);
            Assert.Equal(75f, Tank(generator).Fuel);
            Assert.Equal(0f, map.powerNetManager.Nets.Sum(n => n.Generation()));
        }

        /// <summary>A tenth of a day of 1000 W spare charges a battery 50 Wd, less its own 5 W leak: RimWorld's units and
        /// its 50% efficiency. Then a 700 W smelter empties it at 700 Wd a day.</summary>
        [Fact]
        public void A_battery_keeps_half_of_what_it_is_given_in_watt_days()
        {
            var map = new CoreMap(8, 4, TerrainDefOf.Soil);
            ThingWithComps generator = Spawn(map, new IntVec3(0, 0, 0), "WoodFiredGenerator");
            ThingWithComps battery = Spawn(map, new IntVec3(1, 0, 0), "Battery");
            Tank(generator).Refuel(75f);
            var store = battery.GetComp<CompPowerBattery>()!;

            Tick(map, GenDate.TicksPerDay / 10);
            output.WriteLine("stored " + store.storedEnergy.ToString("0.000"));
            Assert.InRange(store.storedEnergy, 50f - 0.5f - 0.05f, 50f - 0.5f + 0.05f);

            generator.Destroy();
            ThingWithComps smelter = Spawn(map, new IntVec3(2, 0, 0), "ElectricSmelter");
            Assert.Same(store.powerNet, Trader(smelter).powerNet);
            float before = store.storedEnergy;
            Tick(map, GenDate.TicksPerDay / 100);
            float drained = before - store.storedEnergy;
            Assert.InRange(drained, (700f + 5f) / 100f - 0.01f, (700f + 5f) / 100f + 0.01f);
            Assert.True(Trader(smelter).PowerOn);
        }

        /// <summary>The wind wanders over hours between calm and gale, the same at the same tick, and a turbine makes its
        /// 2300 W times it, capped at 150%.</summary>
        [Fact]
        public void The_wind_wanders_and_a_turbine_follows_it()
        {
            var samples = Enumerable.Range(0, 400).Select(h => CompPowerPlantWind.BaseWind(3, 77, h * GenDate.TicksPerHour)).ToList();
            Assert.True(samples.Min() < 0.4f && samples.Max() > 1.6f, "the base wind never wandered: " + samples.Min() + ".." + samples.Max());
            Assert.All(samples, w => Assert.InRange(w, CompPowerPlantWind.MinBaseWind, CompPowerPlantWind.MaxBaseWind));
            Assert.Equal(CompPowerPlantWind.BaseWind(3, 77, 123456), CompPowerPlantWind.BaseWind(3, 77, 123456));
            float step = Enumerable.Range(1, 399).Max(i => System.Math.Abs(samples[i] - samples[i - 1]));
            Assert.True(step < 0.6f, "the wind jumps rather than wanders: " + step);

            var map = new CoreMap(8, 4, TerrainDefOf.Soil);
            ThingWithComps turbine = Spawn(map, new IntVec3(0, 0, 0), "WindTurbine");
            float wind = CompPowerPlantWind.WindAt(map, Find.TickManager.TicksAbs);
            Assert.Equal(2300f * System.Math.Min(wind, 1.5f), Trader(turbine).DesiredPowerOutput, 1);
        }

        // ---- the heater ----

        private static (CoreMap map, ThingWithComps heater, ThingWithComps generator, RoomGroup room) SealedRoomWithHeater()
        {
            var map = new CoreMap(10, 10, TerrainDefOf.Soil);
            map.outdoorTemperature = -10f;
            var rect = new CellRect(2, 2, 6, 6); // 4x4 inside
            foreach (IntVec3 c in rect.EdgeCells) Spawn(map, c, "Wall");
            foreach (IntVec3 c in rect.Cells) map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            ThingWithComps heater = Spawn(map, new IntVec3(4, 0, 4), "Heater");
            // Conduit under the wall and the floor: the generator stands outside.
            Spawn(map, new IntVec3(4, 0, 3), "PowerConduit");
            Spawn(map, new IntVec3(4, 0, 2), "PowerConduit");
            ThingWithComps generator = Spawn(map, new IntVec3(4, 0, 1), "WoodFiredGenerator");
            Tank(generator).Refuel(75f);
            Tick(map, 2);
            RoomGroup room = map.roomTracker.RoomAt(new IntVec3(5, 0, 5))!.Group;
            return (map, heater, generator, room);
        }

        /// <summary>One rare tick puts 21 heat a second for 250 ticks into a 16-cell room, at full draw; at its 21 C
        /// target it puts in nothing and idles at a tenth of its 175 W. The conduit under the wall carries the power in.</summary>
        [Fact]
        public void A_heater_warms_its_room_by_21_heat_a_second_and_idles_at_its_target()
        {
            (CoreMap map, ThingWithComps heater, ThingWithComps _, RoomGroup room) = SealedRoomWithHeater();
            Assert.Equal(16, room.CellCount);
            Assert.True(Trader(heater).PowerOn, "the conduit under the wall did not carry the generator's power in");

            room.temperature = 0f;
            heater.TickRare();
            float expected = 21f * 250f / 60f / 16f;
            output.WriteLine("one rare tick: +" + room.temperature.ToString("0.000") + ", expected " + expected.ToString("0.000"));
            Assert.InRange(room.temperature, expected - 0.01f, expected + 0.01f);
            Assert.Equal(-175f, Trader(heater).DesiredPowerOutput, 3);

            room.temperature = 21f;
            heater.TickRare();
            Assert.Equal(21f, room.temperature, 3);
            Assert.Equal(-17.5f, Trader(heater).DesiredPowerOutput, 3);

            room.temperature = 20.5f;
            heater.TickRare();
            Assert.Equal(21f, room.temperature, 3);
        }

        /// <summary>Unpowered, the heater does nothing.</summary>
        [Fact]
        public void A_heater_without_power_does_not_heat()
        {
            (CoreMap map, ThingWithComps heater, ThingWithComps generator, RoomGroup room) = SealedRoomWithHeater();
            generator.Destroy();
            Tick(map, 1);
            Assert.False(Trader(heater).PowerOn);
            room.temperature = 0f;
            heater.TickRare();
            Assert.Equal(0f, room.temperature);
        }

        /// <summary>A conduit's blueprint on a wall cell neither replaces the wall nor is refused by it.</summary>
        [Fact]
        public void A_conduit_goes_under_a_wall_and_replaces_nothing()
        {
            var map = new CoreMap(6, 6, TerrainDefOf.Soil);
            Thing wall = Spawn(map, new IntVec3(2, 0, 2), "Wall");
            Assert.True(GenConstruct.CanPlaceBlueprintAt(Def("PowerConduit"), wall.Position, map, out string? why), why);
            Assert.False(GenConstruct.CanPlaceBlueprintAt(Def("Heater"), wall.Position, map, out _));
            Thing site = ThingMaker.MakeThing(Def("Blueprint_PowerConduit"));
            GenSpawn.Spawn(site, wall.Position, map);
            Assert.Null(GenConstruct.ThingToReplace(site));
        }

        // ---- Scribe ----

        [Fact]
        public void The_grid_round_trips_fuel_switches_charge_and_target()
        {
            (CoreMap map, ThingWithComps heater, ThingWithComps generator, RoomGroup _) = SealedRoomWithHeater();
            ThingWithComps battery = Spawn(map, new IntVec3(5, 0, 1), "Battery");
            Tick(map, 3000);
            Tank(generator).ConsumeFuel(30f);
            heater.GetComp<CompFlickable>()!.SetWantSwitchOn(false);
            heater.GetComp<CompTempControl>()!.targetTemperature = 18f;
            float fuel = Tank(generator).Fuel;
            float stored = battery.GetComp<CompPowerBattery>()!.storedEnergy;
            Assert.True(stored > 0f);

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            var g = (ThingWithComps)loaded.listerThings.ThingsOfDef(Def("WoodFiredGenerator")).Single();
            var h = (ThingWithComps)loaded.listerThings.ThingsOfDef(Def("Heater")).Single();
            var b = (ThingWithComps)loaded.listerThings.ThingsOfDef(Def("Battery")).Single();
            Assert.Equal(fuel, Tank(g).Fuel);
            Assert.False(h.GetComp<CompFlickable>()!.WantSwitchOn);
            Assert.Equal(18f, h.GetComp<CompTempControl>()!.targetTemperature);
            Assert.Equal(stored, b.GetComp<CompPowerBattery>()!.storedEnergy);
            Assert.Same(Trader(g).powerNet, Trader(h).powerNet);
        }

        // ---- the settlement ----

        private sealed class Village
        {
            public Game Game = null!;
            public Settlement Settlement = null!;
            public CoreMap Map = null!;
            public Dwelling House = null!;
            public Thing Hearth = null!;
            public int Family;
        }

        private static void Run(Game game, int ticks)
        {
            for (int i = 0; i < ticks; i++) game.TickManager.DoSingleTick();
        }

        /// <summary>A generated tribal start with Electricity known, in a held cold snap, one household in a finished
        /// House_Medieval with a fuelled hearth.</summary>
        private static Village NewElectricVillage(string seed)
        {
            var v = new Village
            {
                Game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20),
            };
            v.Settlement = v.Game.World!.worldObjects.OfType<Settlement>().First();
            GodCommands.OpenSettlement(v.Settlement.tile);
            v.Map = v.Settlement.InteriorMap!;
            Run(v.Game, 2 * ConstructionInitiativeTuning.IntervalTicks);
            Assert.NotNull(v.Map.settlementCompound);
            foreach (string p in new[] { "Fire", "Electricity", "Iron" }) Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed(p));
            v.Family = DwellingUtility.Households(v.Settlement).Keys.First();
            v.House = ShelterKit.RaiseOnPlot(v.Map, ShelterKit.Rung("House_Medieval"), v.Family, v.Settlement.faction)!;
            Assert.NotNull(v.House);
            IntVec3 spot = v.House.Spots(DwellingPartKind.HearthSpot).First();
            v.Hearth = ThingMaker.MakeThing(ShelterThingDefOf.Campfire);
            v.Hearth.SetFaction(v.Settlement.faction);
            GenSpawn.Spawn(v.Hearth, spot, v.Map, Rot4.North);
            int lerp = GameCondition_TemperatureOffset.LerpTicks;
            v.Map.gameConditionManager.RegisterCondition(
                GameConditionMaker.MakeCondition(DefDatabase<GameConditionDef>.GetNamed("ColdSnap"), 10 * GenDate.TicksPerDay + 2 * lerp));
            Run(v.Game, lerp);
            return v;
        }

        /// <summary>Finishes every power blueprint at once, as builders would, with the settlement's faction.</summary>
        private static int BuildPowerSites(Village v)
        {
            var sites = v.Map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint)
                .Where(b => b.def.entityToBuild?.comps?.Any(c => c is CompProperties_Power) == true).ToList();
            foreach (Thing site in sites)
            {
                ThingDef def = site.def.entityToBuild!;
                IntVec3 cell = site.Position;
                site.Destroy();
                Thing built = ThingMaker.MakeThing(def);
                built.SetFaction(v.Settlement.faction);
                GenSpawn.Spawn(built, cell, v.Map, Rot4.North);
            }
            return sites.Count;
        }

        private static bool Lit(Thing hearth) => ((ThingWithComps)hearth).GetComp<CompFlickable>()!.WantSwitchOn;

        /// <summary>
        /// The settlement's grid, end to end: with Electricity and a cold house it places a generator in the work yard,
        /// then a heater on the house's floor with conduit run to it from the generator, nothing new while a site stands.
        /// The heater is switched on for the cold; the generator, fed, powers it; the heater carries the house, so its
        /// hearth goes out at 18 C where it would have burned to 21. When the generator's wood runs out the heater goes
        /// dark and the hearth burns again. A finished house with a powered heater is a warm bed.
        /// </summary>
        [Fact]
        public void A_settlement_builds_a_grid_and_its_hearth_is_the_fallback()
        {
            Village v = NewElectricVillage("power-grid");
            CoreMap map = v.Map;

            // The game's own construction pass has already run the initiative during the frost's onset.
            SettlementPower.Tick(v.Settlement, map);
            Thing genSite = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).Single(b => b.def.entityToBuild == PowerThingDefOf.WoodFiredGenerator);
            IntVec3 genCell = genSite.Position;
            Assert.True(map.settlementCompound!.WorkYard.Contains(genCell), "the generator is not in the work yard: " + genCell);
            Assert.Equal(0, SettlementPower.Tick(v.Settlement, map));
            BuildPowerSites(v);

            int placed = SettlementPower.Tick(v.Settlement, map);
            Assert.True(placed > 1, "no heater and conduit were placed");
            Thing heaterSite = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).Single(b => b.def.entityToBuild == PowerThingDefOf.Heater);
            Assert.True(v.House.InteriorContains(heaterSite.Position));
            output.WriteLine("generator " + genCell + ", heater " + heaterSite.Position + ", conduits " + (placed - 1));
            BuildPowerSites(v);
            Thing generator = map.listerThings.ThingsOfDef(PowerThingDefOf.WoodFiredGenerator).Single();
            Thing heater = SettlementPower.HeaterOf(map, v.House)!;
            Assert.Same(Trader(generator).powerNet, Trader(heater).powerNet);

            // A baby at home in a cold room: the heater is switched on for it.
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: v.Settlement.faction);
            baby.relations.familyId = v.Family;
            v.Settlement.AddCitizen(baby);
            Thing bed = v.House.Beds(map).First();
            GenSpawn.Spawn(baby, bed.GetSleepingSlotPos(), map);
            RoomGroup room = map.roomTracker.RoomAt(bed.GetSleepingSlotPos())!.Group;
            room.temperature = 10f;

            // Fed, with the engine cold: it is started for the cold and the heater waits for it, so the net is not
            // browned out while a hauler walks to the generator (backlog 18). Once the engine makes power the heater
            // goes on (switches flip at once here, as if a hauler had walked over).
            CompFlickable heaterSwitch = ((ThingWithComps)heater).GetComp<CompFlickable>()!;
            heaterSwitch.SetWantSwitchOn(false);
            heaterSwitch.SwitchIsOn = false;
            CompFlickable engine = ((ThingWithComps)generator).GetComp<CompFlickable>()!;
            engine.SetWantSwitchOn(false);
            engine.SwitchIsOn = false;
            Tank(generator).Refuel(75f);
            SettlementPower.Tick(v.Settlement, map);
            Assert.True(engine.WantSwitchOn, "the generator was not started for the cold");
            Assert.False(heaterSwitch.WantSwitchOn, "the heater was switched on before its engine made power");
            engine.SwitchIsOn = true;
            map.MapTick();
            SettlementPower.Tick(v.Settlement, map);
            Assert.True(heaterSwitch.WantSwitchOn, "the heater was not switched on once its engine ran");
            Assert.True(engine.WantSwitchOn, "the generator was let go out under its heater");
            heaterSwitch.SwitchIsOn = true;
            map.MapTick();
            Assert.True(SettlementPower.HeatsHouse(map, v.House));

            // The room at 18 C, the hearth lit: with the heater carrying the house it goes out.
            ((ThingWithComps)v.Hearth).GetComp<CompFlickable>()!.SetWantSwitchOn(true);
            room.temperature = 18f;
            float comfyMin = TemperatureInjuryUtility.ComfortableTemperatureRange(baby).min;
            Assert.True(18f >= comfyMin && 18f < comfyMin + SettlementClimate.HearthWarmthMargin, "the scene is not between comfort and the margin");
            SettlementClimate.Tick(v.Settlement, map);
            Assert.False(Lit(v.Hearth), "the hearth kept burning beside a powered heater");
            CompRefuelable hearthTank = ((ThingWithComps)v.Hearth).GetComp<CompRefuelable>()!;
            float hearthFuel = hearthTank.Fuel;
            hearthTank.ConsumeFuel(hearthFuel);
            Assert.True(SettlementClimate.WillWarm(map, bed), "a house with a powered heater and a cold hearth is not a warm bed");
            hearthTank.Refuel(hearthFuel);

            // The wood runs out: the heater goes dark and the hearth burns again.
            Tank(generator).ConsumeFuel(Tank(generator).Fuel);
            map.MapTick();
            Assert.False(SettlementPower.HeatsHouse(map, v.House));
            ((ThingWithComps)v.Hearth).GetComp<CompFlickable>()!.SetWantSwitchOn(true);
            room.temperature = 18f;
            SettlementClimate.Tick(v.Settlement, map);
            Assert.True(Lit(v.Hearth), "the hearth was let go out in a blackout");

            // The conduit beside the heater is lost, as when renewal pulls a house down over the run: it is wired again.
            Thing cut = map.listerThings.ThingsOfDef(PowerThingDefOf.PowerConduit)
                .First(c => GenAdj.CellsAdjacentCardinal(heater.Position).Contains(c.Position));
            cut.Destroy();
            map.MapTick();
            Assert.NotSame(Trader(generator).powerNet, Trader(heater).powerNet);
            Assert.True(SettlementPower.Tick(v.Settlement, map) > 0, "the cut-off heater was not wired again");
            Assert.Contains(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint), b => b.def.entityToBuild == PowerThingDefOf.PowerConduit);
            BuildPowerSites(v);
            Assert.Same(Trader(generator).powerNet, Trader(heater).powerNet);
        }

        /// <summary>A generator blueprint asks the smelters for its steel, less what the ledger holds; and iron ore banked
        /// in the ledger counts as ore the bloomery can be given, where the map has none.</summary>
        [Fact]
        public void Steel_for_a_generator_and_ore_in_the_ledger_reach_the_smelting_plan()
        {
            Village v = NewElectricVillage("power-steel");
            CoreMap map = v.Map;
            ThingDef steel = Def("Steel"), ore = Def("IronOre"), iron = Def("Iron");
            foreach (Thing vein in map.listerThings.ThingsOfDef(Def("MineableSteel")).ToList()) vein.Destroy();
            foreach (Thing pile in map.listerThings.ThingsOfDef(ore).ToList()) pile.Destroy();

            foreach (Thing site in map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).ToList()) site.Destroy();
            foreach (Thing site in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame).ToList()) site.Destroy();
            Assert.False(MaterialLadder.ConstructionMetalWanted(map).TryGetValue(steel, out int none) && none > 0);
            GenSpawn.Spawn(ThingMaker.MakeThing(Def("Blueprint_WoodFiredGenerator")), new IntVec3(map.settlementCompound!.WorkYard.maxX, 0, map.settlementCompound.StreetZ + 3), map);
            Assert.Equal(100, MaterialLadder.ConstructionMetalWanted(map)[steel]);
            v.Settlement.AddStore(steel, 30);
            Assert.Equal(70, MaterialLadder.ConstructionMetalWanted(map)[steel]);
            Assert.True(MaterialLadder.MetalWanted(map).TryGetValue(steel, out int wanted) && wanted >= 70);

            Assert.Null(MaterialLadder.BestRecipeFor(map, iron));
            v.Settlement.AddStore(ore, 100);
            RecipeDef? smelt = MaterialLadder.BestRecipeFor(map, iron);
            Assert.NotNull(smelt);
            output.WriteLine("iron from the ledger's ore by " + smelt!.defName);
        }
    }
}
