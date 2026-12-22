using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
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
    /// The age's line says what a site that is "going up" waits on (<see cref="EraConditionBlockers"/>). Round 6
    /// (builder 99, trader 99, rusher 101) read "a steam generator is going up" for 170 to 400 days while the
    /// generator waited on steel the town could not make. A works clerk names what the job waits on.
    /// </summary>
    [Collection("GlobalDefs")]
    public class GoingUpHoldTests : ContentTestBase
    {
        public GoingUpHoldTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static (Settlement Town, CoreMap Map) SteellessTown()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "going-up", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "GoingUp", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(43), "Coldforge");
            CoreMap map = town.EnterMap(world);
            ThingDef steel = Def("Steel");
            foreach (Thing t in map.listerThings.ThingsOfDef(steel).ToList()) t.Destroy();
            town.AddStore(steel, -town.StoreCountOf(steel));
            foreach (Thing site in map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.Blueprint)
                .Concat(map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.BuildingFrame)).ToList()) site.Destroy();
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed("Electricity"));
            return (town, map);
        }

        [Fact]
        public void A_generator_going_up_without_its_steel_says_so_and_with_the_steel_in_store_says_only_that_it_is_going_up()
        {
            (Settlement town, CoreMap map) = SteellessTown();
            ThingDef generator = Def("WoodFiredGenerator");
            Assert.True(SettlementWorksInitiative.TryPlaceBlueprint(map, generator, anchor: null, radius: 0));
            var powered = new EraCondition_PoweredDays { days = 60f };

            EraConditionBlocker waiting = EraConditionBlockers.Explain(powered, EraConditionContext.Now());
            Assert.Equal("power:planned", waiting.Key);
            Assert.Equal("a steam generator is going up: waiting for 100 steel, and the settlement has none", waiting.Blocker);

            town.AddStore(Def("Steel"), 100);
            EraConditionBlocker moving = EraConditionBlockers.Explain(powered, EraConditionContext.Now());
            Assert.Equal("power:planned", moving.Key);
            Assert.Equal("a steam generator is going up", moving.Blocker);
        }
    }
}
