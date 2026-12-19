using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// A work bench on a map with no wood to come is laid in what the town can get (backlog 125). Seed 99 keeps one
    /// to five trees, every log already owed to beds and doors, and its smithy blueprint waited on wood from day 220
    /// to day 900 while the Bronze age waited on the smithy. Real smithies on treeless land were stone, clay or mud
    /// brick.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ObtainableStuffTests : ContentTestBase
    {
        public ObtainableStuffTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Wood => Def("WoodLog");
        private static ThingDef Smithy => Def("Smithy");
        private static ThingDef LimestoneBlocks => Def("BlocksLimestone");

        private static CoreMap NewMap() => new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);

        private static void Spawn(CoreMap map, ThingDef def, int count, IntVec3 at, ThingDef? stuff = null)
        {
            Thing thing = ThingMaker.MakeThing(def, stuff);
            thing.stackCount = count;
            GenSpawn.Spawn(thing, at, map);
        }

        /// <summary>A treeless map with a stonecutter's table standing and a chunk of limestone beside it, the stone
        /// the town has learned to cut.</summary>
        private static CoreMap StoneCountry()
        {
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed("Masonry"));
            CoreMap map = NewMap();
            Spawn(map, Def("TableStonecutter"), 1, new IntVec3(5, 0, 5), Wood);
            Spawn(map, Def("ChunkLimestone"), 2, new IntVec3(8, 0, 8));
            return map;
        }

        private static void Trees(CoreMap map, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var tree = (Plant)GenSpawn.Spawn(ThingMaker.MakeThing(Def("Plant_TreePoplar")), new IntVec3(20 + i % 10, 0, 20 + i / 10), map);
                tree.Growth = 1f;
            }
        }

        [Fact]
        public void A_bench_on_a_treeless_map_is_laid_in_stone_the_town_can_cut()
        {
            CoreMap map = StoneCountry();

            Assert.False(ObtainableStuff.WoodCanCome(map, Smithy));
            Assert.Same(LimestoneBlocks, GenStuff.AffordableStuffFor(map, Smithy));
            Assert.Same(Wood, GenStuff.AffordableStuffFor(map, Def("Door"))); // a house's door is the dwelling planner's call
        }

        [Fact]
        public void With_wood_standing_to_fell_the_bench_is_wood_as_before()
        {
            CoreMap map = StoneCountry();
            Trees(map, 5);

            Assert.True(ObtainableStuff.WoodCanCome(map, Smithy));
            Assert.Same(Wood, GenStuff.AffordableStuffFor(map, Smithy));
        }

        [Fact]
        public void Trees_already_owed_to_other_sites_are_not_wood_the_bench_will_see()
        {
            CoreMap map = StoneCountry();
            Trees(map, 2);
            Assert.True(ObtainableStuff.WoodCanCome(map, Smithy));
            ThingDef bed = Def("Bed");
            for (int i = 0; i < 12; i++)
            {
                var bp = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(bed)!);
                bp.stuffToUse = Wood;
                GenSpawn.Spawn(bp, new IntVec3(2 + i * 2, 0, 34), map);
            }

            Assert.False(ObtainableStuff.WoodCanCome(map, Smithy));
            Assert.Same(LimestoneBlocks, GenStuff.AffordableStuffFor(map, Smithy));
        }

        [Fact]
        public void With_no_cutter_standing_and_nothing_else_to_get_the_answer_is_still_wood()
        {
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed("Masonry"));
            CoreMap map = NewMap();
            Spawn(map, Def("ChunkLimestone"), 2, new IntVec3(8, 0, 8));

            Assert.Same(Wood, GenStuff.AffordableStuffFor(map, Smithy));
        }

        [Fact]
        public void A_smithy_waiting_on_wood_nobody_can_bring_is_laid_again_in_stone()
        {
            CoreMap map = StoneCountry();
            var waiting = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(Smithy)!);
            waiting.stuffToUse = Wood;
            IntVec3 cell = new IntVec3(15, 0, 15);
            GenSpawn.Spawn(waiting, cell, map);

            Assert.Equal(1, SettlementConstructionInitiative.ReplanStalledSites(map));

            Blueprint again = Assert.Single(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>());
            Assert.Same(Smithy, again.EntityToBuild);
            Assert.Same(LimestoneBlocks, again.stuffToUse);
            Assert.Equal(cell, again.Position);

            // Laid in what can come, it is left alone: no churn.
            Assert.Equal(0, SettlementConstructionInitiative.ReplanStalledSites(map));
        }

        [Fact]
        public void The_bronze_age_asks_for_its_smithy_and_an_earlier_age_does_not()
        {
            Assert.False(SettlementWorkshops.AgeAsksFor(Smithy)); // a fresh game is in its first age

            ResearchManager research = Find.ResearchManager;
            foreach (EraDef era in DefDatabase<EraDef>.AllDefsListForReading.Where(e => e.order < Era("Bronze").order))
            {
                foreach (ResearchProjectDef p in era.Projects) research.SetProjectFinishedForSetup(p);
            }
            Assert.Same(Era("Bronze"), research.CurrentEra);

            Assert.True(SettlementWorkshops.AgeAsksFor(Smithy));
            Assert.False(SettlementWorkshops.AgeAsksFor(Def("TableTailor")));
        }

        private static EraDef Era(string name) => DefDatabase<EraDef>.GetNamed(name);
    }
}
