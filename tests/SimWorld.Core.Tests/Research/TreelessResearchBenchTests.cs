using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// A band with no timber still has somewhere to work things out (backlog 115). On the playstyle bench's seed 99, a
    /// nearly treeless steppe, the research bench was planned in logs on day 1 and waited for them for 190 days: with
    /// no bench nobody studied, only visitors moved the study on, and the first age sat at "no house can be raised
    /// yet: the first plan waits on Pit dwellings research" the whole time. The town held 36 hides by day 17. A band
    /// on the steppe lays its tools out on a hide by the fire, as it sleeps on hides (<see cref="HideBedding"/>).
    /// </summary>
    [Collection("GlobalDefs")]
    public class TreelessResearchBenchTests : ContentTestBase
    {
        public TreelessResearchBenchTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Wood => Def("WoodLog");

        private static ThingDef Hides => Def("Leather_Plain");

        private static ThingDef Bench => ResearchWorkDefOf.ResearchBench;

        private static int BenchHides => Bench.CostListCountFor(Hides, Hides);

        private static void Spawn(CoreMap map, ThingDef def, int count, IntVec3 at)
        {
            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = count;
            GenSpawn.Spawn(thing, at, map);
        }

        private static IEnumerable<Blueprint> BenchSites(CoreMap map) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().Where(b => ReferenceEquals(b.EntityToBuild, Bench));

        /// <summary>A founded town on its own map with every log, tree, hide and planned site taken away.</summary>
        private static (CoreWorld, Settlement, CoreMap) TreelessTown()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "treeless-bench", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "TreelessBench", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(115), "Steppehold");
            CoreMap map = town.EnterMap(world);
            var gone = new List<Thing>(map.listerThings.ThingsOfDef(Hides).Concat(map.listerThings.ThingsOfDef(Wood)));
            gone.AddRange(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint));
            gone.AddRange(map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame));
            gone.AddRange(map.listerThings.ThingsOfDef(Bench));
            gone.AddRange(map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant)
                .Where(t => t is Plant p && ReferenceEquals(p.def.plant?.harvestedThingDef, Wood)));
            foreach (Thing t in gone.Distinct().ToList())
            {
                if (!t.Destroyed) t.Destroy();
            }
            town.SetStoreCount(Hides, 0);
            town.SetStoreCount(Wood, 0);
            return (world, town, map);
        }

        [Fact]
        public void A_treeless_town_lays_its_research_bench_in_the_hides_it_holds_and_keeps_them_through_a_save()
        {
            (CoreWorld world, Settlement town, CoreMap map) = TreelessTown();
            Assert.False(ObtainableStuff.WoodCanCome(map, Bench));

            // No hides yet: nothing better to wait on than wood, as before.
            Assert.Same(Wood, GenStuff.AffordableStuffFor(map, Bench));

            town.AddStore(Hides, BenchHides * 3);
            Assert.Same(Hides, GenStuff.AffordableStuffFor(map, Bench));

            SettlementWorksInitiative.Run(town, map);
            Blueprint planned = Assert.Single(BenchSites(map));
            Assert.Same(Hides, planned.stuffToUse);
            IntVec3 cell = planned.Position;

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Find.World = loaded;
            CoreMap back = loaded.Settlements.Single(s => s.name == "Steppehold").InteriorMap!;
            Blueprint again = back.thingGrid.ThingsListAt(cell).OfType<Blueprint>().Single();
            Assert.Same(Bench, again.EntityToBuild);
            Assert.Same(Hides, again.stuffToUse);
            Assert.Equal(BenchHides, again.ThingCountNeeded(Hides));
        }

        [Fact]
        public void Where_trees_stand_to_fell_banked_hides_do_not_take_the_bench_from_wood()
        {
            (CoreWorld _, Settlement town, CoreMap map) = TreelessTown();
            town.AddStore(Hides, BenchHides * 3);
            foreach (IntVec3 c in map.AllCells.Where(x => x.x % 3 == 0 && map.thingGrid.ThingsListAt(x).Count == 0 && GenGrid.Standable(x, map)).Take(6).ToList())
            {
                var tree = (Plant)GenSpawn.Spawn(ThingMaker.MakeThing(Def("Plant_TreePoplar")), c, map);
                tree.Growth = 1f;
            }

            Assert.True(ObtainableStuff.WoodCanCome(map, Bench));
            Assert.Same(Wood, GenStuff.AffordableStuffFor(map, Bench));
        }

        [Fact]
        public void A_research_bench_waiting_on_logs_nobody_can_bring_is_laid_again_in_hides()
        {
            var map = new CoreMap(40, 40, TerrainDefOf.Soil);
            var waiting = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(Bench)!);
            waiting.stuffToUse = Wood;
            var cell = new IntVec3(20, 0, 20);
            GenSpawn.Spawn(waiting, cell, map);

            // Without hides it keeps waiting on wood: nothing churns.
            Assert.Equal(0, SettlementConstructionInitiative.ReplanStalledSites(map));
            Assert.Same(Wood, Assert.Single(BenchSites(map)).stuffToUse);

            Spawn(map, Hides, BenchHides, new IntVec3(5, 0, 5));
            Assert.Equal(1, SettlementConstructionInitiative.ReplanStalledSites(map));
            Blueprint again = Assert.Single(BenchSites(map));
            Assert.Same(Hides, again.stuffToUse);
            Assert.Equal(cell, again.Position);
            Assert.Equal(0, SettlementConstructionInitiative.ReplanStalledSites(map));
        }

        [Fact]
        public void With_logs_on_hand_the_bench_is_wood_as_before()
        {
            var map = new CoreMap(40, 40, TerrainDefOf.Soil);
            Spawn(map, Hides, BenchHides * 3, new IntVec3(5, 0, 5));
            Spawn(map, Wood, Bench.CostListCountFor(Wood, Wood), new IntVec3(8, 0, 8));

            Assert.Same(Wood, GenStuff.DefaultStuffFor(Bench));
            Assert.Same(Wood, GenStuff.AffordableStuffFor(map, Bench));
        }
    }
}
