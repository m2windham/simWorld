using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;
using IntVec3 = SimWorld.Map.IntVec3;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// The settlement's wood stock target (<see cref="WoodStock"/>): the woodcutters fell toward what the town builds
    /// and burns and a season's reserve, counting the woodpile wherever it lies, and then stop. Before this, seed 2025
    /// of the Dec 1 600-day arc runs felled wood for every relit hearth while the last lot sat banked in the ledger, and
    /// piled 62k logs: most of its wealth, and the reason its raids ran twice the size of the other seeds'.
    /// </summary>
    public class WoodStockTests : ContentTestBase
    {
        public WoodStockTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Wood => Def("WoodLog");

        private static CoreMap NewMap(int sizeX, int sizeZ) => new CoreMap(sizeX, sizeZ, SimWorld.Map.TerrainDefOf.Soil);

        private static WorkGiver_ConstructChopWood ChopGiver =>
            (WorkGiver_ConstructChopWood)DefDatabase<WorkGiverDef>.GetNamed("ConstructChopWood").Worker;

        private static Job? ChopJobFor(Pawn pawn) =>
            ChopGiver.ShouldSkip(pawn) ? null : WorkGiverScanUtility.TryFindJobOnScanner(pawn, ChopGiver);

        private static Plant SpawnTree(CoreMap map, IntVec3 cell)
        {
            var tree = (Plant)ThingMaker.MakeThing(TreeDefOf.Plant_TreePoplar);
            tree.Growth = 1f;
            GenSpawn.Spawn(tree, cell, map);
            return tree;
        }

        private static Pawn SpawnBuilder(CoreMap map, IntVec3 cell)
        {
            Pawn p = NewHuman("Woodcutter");
            p.skills!.GetSkill(SkillDefOf.Construction)!.Level = 20;
            p.skills!.GetSkill(SkillDefOf.Plants)!.Level = 20;
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static void SpawnWood(CoreMap map, IntVec3 cell, int count)
        {
            Thing wood = ThingMaker.MakeThing(Wood);
            wood.stackCount = count;
            GenSpawn.Spawn(wood, cell, map);
        }

        private static ThingWithComps SpawnHearth(CoreMap map, IntVec3 cell)
        {
            var hearth = (ThingWithComps)ThingMaker.MakeThing(Def("Campfire"));
            GenSpawn.Spawn(hearth, cell, map);
            return hearth;
        }

        private static void PutOut(ThingWithComps fire)
        {
            CompFlickable flick = fire.GetComp<CompFlickable>()!;
            flick.SetWantSwitchOn(false);
            flick.DoFlick();
        }

        private static Settlement Unattached() => new Settlement(WorldObjectDefOf.Settlement, 0, null, "Logham", 0);

        [Fact]
        public void A_lit_fire_is_stocked_for_a_season_and_the_felling_stops_there()
        {
            CoreMap map = NewMap(20, 20);
            Pawn cutter = SpawnBuilder(map, new IntVec3(1, 0, 1));
            SpawnTree(map, new IntVec3(15, 0, 15));
            ThingWithComps hearth = SpawnHearth(map, new IntVec3(6, 0, 6));
            float burn = hearth.GetComp<CompRefuelable>()!.Props.fuelConsumptionRate;

            // A full tank still wants its season's woodpile beside it.
            int target = WoodStock.Target(map, Wood);
            Assert.True(target >= burn * WoodStock.ReserveDays, "A lit fire is stocked for a season: " + target + ".");
            Assert.NotNull(ChopJobFor(cutter));

            SpawnWood(map, new IntVec3(3, 0, 3), target - 1);
            Assert.Equal(1, WorkGiver_ConstructChopWood.WoodShortfall(map, Wood));
            Assert.NotNull(ChopJobFor(cutter));

            // At the target the woodcutter is done.
            SpawnWood(map, new IntVec3(3, 0, 4), 1);
            Assert.True(WorkGiver_ConstructChopWood.WoodShortfall(map, Wood) <= 0);
            Assert.Null(ChopJobFor(cutter));
        }

        [Fact]
        public void Nothing_lit_and_nothing_to_build_wants_no_wood()
        {
            CoreMap map = NewMap(16, 16);
            Pawn cutter = SpawnBuilder(map, new IntVec3(1, 0, 1));
            SpawnTree(map, new IntVec3(12, 0, 12));
            ThingWithComps hearth = SpawnHearth(map, new IntVec3(6, 0, 6));
            PutOut(hearth);

            Assert.Equal(0f, WoodStock.DailyBurn(map, Wood));
            Assert.Equal(0, WoodStock.Target(map, Wood));
            Assert.Null(ChopJobFor(cutter));
        }

        [Fact]
        public void The_reserve_follows_the_fires_switched_on()
        {
            CoreMap map = NewMap(20, 20);
            ThingWithComps first = SpawnHearth(map, new IntVec3(4, 0, 4));
            ThingWithComps second = SpawnHearth(map, new IntVec3(12, 0, 12));
            float one = first.GetComp<CompRefuelable>()!.Props.fuelConsumptionRate;

            Assert.Equal(2 * one, WoodStock.DailyBurn(map, Wood), 3);
            int bothLit = WoodStock.Target(map, Wood);

            PutOut(second);
            Assert.Equal(one, WoodStock.DailyBurn(map, Wood), 3);
            Assert.True(WoodStock.Target(map, Wood) < bothLit);
        }

        /// <summary>The fire is stoked before anyone goes out for more: while a lit fire has burned down to its refuel
        /// trigger, the season's reserve waits, so a woodcutter with logs at hand is not sent to the forest. Felling
        /// ranks above hauling, and WarmthTests' cold baby lost its hearth to a reserve counted then.</summary>
        [Fact]
        public void The_reserve_waits_while_a_fire_wants_stoking()
        {
            CoreMap map = NewMap(20, 20);
            Pawn cutter = SpawnBuilder(map, new IntVec3(1, 0, 1));
            SpawnTree(map, new IntVec3(15, 0, 15));
            ThingWithComps hearth = SpawnHearth(map, new IntVec3(6, 0, 6));
            CompRefuelable tank = hearth.GetComp<CompRefuelable>()!;
            tank.ConsumeFuel(tank.Fuel);
            int wantNow = WorkGiver_ConstructChopWood.FuelWanted(map, Wood);
            SpawnWood(map, new IntVec3(3, 0, 3), wantNow);

            Assert.True(WoodStock.AnyFireWantsStoking(map, Wood));
            Assert.Equal(wantNow, WoodStock.Target(map, Wood));
            Assert.Null(ChopJobFor(cutter));

            // Stoked, the woodpile for the season is cut.
            tank.Refuel(tank.TargetFuelLevel);
            Assert.False(WoodStock.AnyFireWantsStoking(map, Wood));
            Assert.True(WoodStock.Target(map, Wood) > WorkGiver_ConstructChopWood.FuelWanted(map, Wood));
            Assert.NotNull(ChopJobFor(cutter));
        }

        [Fact]
        public void The_woodpile_is_one_pile_wherever_it_lies()
        {
            CoreMap map = NewMap(16, 16);
            SpawnWood(map, new IntVec3(3, 0, 3), 30);
            Settlement town = Unattached();
            town.AddStore(Wood, 50);

            Assert.Equal(30, WoodStock.Held(map, Wood, null));
            Assert.Equal(80, WoodStock.Held(map, Wood, town));
        }

        /// <summary>The loop that piled seed 2025's 62k logs, closed: a town whose ledger holds its season's firewood
        /// fells nothing when an empty hearth is relit, since the ledger now issues to it; with no ledger the same hearth
        /// is felled for.</summary>
        [Fact]
        public void A_town_whose_ledger_holds_its_firewood_fells_nothing_for_a_relit_hearth()
        {
            CoreMap map = NewMap(16, 16);
            ThingWithComps hearth = SpawnHearth(map, new IntVec3(6, 0, 6));
            CompRefuelable tank = hearth.GetComp<CompRefuelable>()!;
            tank.ConsumeFuel(tank.Fuel);
            Settlement town = Unattached();

            int wanted = WoodStock.Target(map, Wood);
            Assert.Equal(wanted, WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, town));

            town.AddStore(Wood, wanted);
            Assert.True(WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, town) <= 0);
            Assert.Equal(wanted, WorkGiver_ConstructChopWood.WoodShortfall(map, Wood, null));
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_target_and_the_pile()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "wood-stock", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "WoodStock", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(78), "Logham");
            CoreMap map = town.EnterMap(world);
            town.AddStore(Wood, 120);

            int target = WoodStock.Target(map, Wood);
            int held = WoodStock.Held(map, Wood, town);
            int shortfall = WorkGiver_ConstructChopWood.WoodShortfall(map, Wood);
            Assert.True(held >= 120);

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Find.World = loaded;

            Settlement back = loaded.Settlements.Single(s => s.name == "Logham");
            CoreMap backMap = back.InteriorMap!;
            Assert.Equal(target, WoodStock.Target(backMap, Wood));
            Assert.Equal(held, WoodStock.Held(backMap, Wood, back));
            Assert.Equal(shortfall, WorkGiver_ConstructChopWood.WoodShortfall(backMap, Wood));
        }
    }
}
