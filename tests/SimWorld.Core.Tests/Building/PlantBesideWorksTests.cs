using System;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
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

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Where the first generator goes (found on backlog 42's seed 102): in the work yard when a run from there reaches
    /// the works it is for, and beside the works when it does not, so a town never waits in the dark for a plant it
    /// cannot place.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PlantBesideWorksTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public PlantBesideWorksTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        /// <summary>A generated tribal start with Electricity known and no power sites on the map.</summary>
        private static CoreMap NewElectricTown(string seed, out Settlement settlement)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            settlement = game.World!.worldObjects.OfType<Settlement>().First();
            GodCommands.OpenSettlement(settlement.tile);
            CoreMap map = settlement.InteriorMap!;
            for (int i = 0; i < 2 * ConstructionInitiativeTuning.IntervalTicks; i++) game.TickManager.DoSingleTick();
            Assert.NotNull(map.settlementCompound);
            foreach (string p in new[] { "Fire", "Electricity", "Iron" })
            {
                Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed(p));
            }
            Assert.DoesNotContain(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint), b => b.def.entityToBuild == PowerThingDefOf.WoodFiredGenerator);
            return map;
        }

        /// <summary>Conduit cells, counted the way <see cref="SettlementPower.FindRun"/> counts a run, from
        /// <paramref name="c"/> to the nearest cell of the work yard: no run can be shorter.</summary>
        private static int CellsToYard(CoreMap map, IntVec3 c)
        {
            CellRect yard = map.settlementCompound!.WorkYard;
            int dx = c.x < yard.minX ? yard.minX - c.x : c.x > yard.maxX ? c.x - yard.maxX : 0;
            int dz = c.z < yard.minZ ? yard.minZ - c.z : c.z > yard.maxZ ? c.z - yard.maxZ : 0;
            return dx + dz;
        }

        /// <summary>The first cell, scanning the map in order, where the smelter may stand on ground the compound does
        /// not keep, with open buildable ground all round it, at a run distance from the yard that
        /// <paramref name="accept"/> takes.</summary>
        private static IntVec3 SmelterCell(CoreMap map, Func<int, bool> accept)
        {
            ThingDef smelter = Def("ElectricSmelter");
            foreach (IntVec3 c in new CellRect(0, 0, map.Size.x, map.Size.z).ContractedBy(SettlementPower.BesideRadius + 1).Cells
                         .OrderBy(c => CellsToYard(map, c)).ThenBy(c => c.x).ThenBy(c => c.z))
            {
                if (!accept(CellsToYard(map, c))) continue;
                if (SettlementCompound.Refuses(map, smelter, c)) continue;
                bool open = CellRect.CenteredOn(c, 2).Cells.All(n =>
                    !SettlementCompound.Refuses(map, PowerThingDefOf.WoodFiredGenerator, n)
                    && map.thingGrid.ThingsListAt(n).Count == 0
                    && GenConstruct.CanPlaceBlueprintAt(PowerThingDefOf.WoodFiredGenerator, n, map, out _));
                if (open) return c;
            }
            throw new InvalidOperationException("no open ground for the smelter at that distance");
        }

        private static IntVec3 PlanSmelter(CoreMap map, IntVec3 cell)
        {
            GenSpawn.Spawn(ThingMaker.MakeThing(Def("Blueprint_ElectricSmelter")), cell, map);
            return cell;
        }

        private static Thing GeneratorSite(CoreMap map) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).Single(b => b.def.entityToBuild == PowerThingDefOf.WoodFiredGenerator);

        [Fact]
        public void A_works_past_the_yards_reach_gets_its_generator_beside_it()
        {
            CoreMap map = NewElectricTown("plant-beside-far", out Settlement settlement);
            IntVec3 smelter = PlanSmelter(map, SmelterCell(map, d => d > SettlementPower.MaxRunCells + 5));

            int placed = SettlementPower.Tick(settlement, map);

            Assert.True(placed > 0, "no generator was placed for a works beyond the yard's reach");
            IntVec3 gen = GeneratorSite(map).Position;
            output.WriteLine($"smelter {smelter}, generator {gen}, {placed - 1} conduit, {CellsToYard(map, smelter)} cells from the yard");
            Assert.False(map.settlementCompound!.WorkYard.Contains(gen));
            Assert.True((gen - smelter).LengthHorizontalSquared <= 2 * SettlementPower.BesideRadius * SettlementPower.BesideRadius,
                $"the generator at {gen} is not beside the smelter at {smelter}");
            Assert.False(SettlementCompound.Refuses(map, PowerThingDefOf.WoodFiredGenerator, gen), "the generator went on ground the compound keeps");
            Assert.NotNull(SettlementPower.FindRun(map, gen));
        }

        [Fact]
        public void A_works_within_reach_still_gets_its_generator_in_the_yard()
        {
            CoreMap map = NewElectricTown("plant-beside-near", out Settlement settlement);
            PlanSmelter(map, SmelterCell(map, d => d >= 3 && d <= SettlementPower.MaxRunCells / 3));

            Assert.True(SettlementPower.Tick(settlement, map) > 0);

            Assert.True(map.settlementCompound!.WorkYard.Contains(GeneratorSite(map).Position));
        }
    }
}
