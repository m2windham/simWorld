using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.God.View;
using SimWorld.GreatWorks;
using SimWorld.Map;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.GreatWorks
{
    /// <summary>
    /// The great work's stone is quarried for it (<see cref="GreatWorkReserve.RoughStoneWanted"/>). The levy takes stone
    /// only from the town's keeping, and the miners dug only for blueprints, frames and bills, so a town that had no
    /// spare stone when its stone stage began waited on it for ever. A real cathedral town opened a quarry for the
    /// fabric; here the work's remaining stone is a need the miners dig toward, as its timber is for the woodcutters.
    /// </summary>
    [Collection("GlobalDefs")]
    public class GreatWorkStoneQuarryTests : ContentTestBase
    {
        public GreatWorkStoneQuarryTests(CoreContentFixture content) : base(content)
        {
        }

        private static GreatWorkDef Monument => GreatWorkDefOf.Monument;

        private static Game StartedTown(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 2, soloStart: true, bandSize: 20);
            Settlement town = game.World!.worldObjects.OfType<Settlement>().First();
            if (town.InteriorMap == null) town.EnterMap(game.World);
            for (int i = 0; i < 2 * RunStory.CheckIntervalTicks; i++) game.TickManager.DoSingleTick();
            ResearchManager research = Find.ResearchManager;
            for (int guard = 0; guard < 20 && research.CurrentEra!.order < Monument.minEra!.order; guard++)
            {
                EraDef current = research.CurrentEra!;
                foreach (ResearchProjectDef p in research.AllProjects.Where(p => p.era == current).ToList()) research.SetProjectFinishedForSetup(p);
            }
            Assert.Equal(GodCommandOutcome.Done, GodCommands.StartGreatWork().Outcome);
            return game;
        }

        /// <summary>Takes every block and chunk of the stage's stone out of the ledger and off the map.</summary>
        private static void NoStone(Settlement town, CoreMap map, GreatWorkMaterial stone)
        {
            foreach (ThingDef d in stone.things.Concat(stone.rough)) town.SetStoreCount(d, 0);
            foreach (Thing t in stone.things.Concat(stone.rough).SelectMany(d => map.listerThings.ThingsOfDef(d)).ToList()) t.Destroy();
        }

        private static ThingDef? RockYielding(CoreMap map, List<ThingDef> rough) =>
            rough.FirstOrDefault(r => map.listerThings.ThingsInGroup(ThingRequestGroup.Building).Any(b => b.def.mineable && b.def.mineableThing == r));

        [Fact]
        public void A_stone_stage_with_no_stone_in_hand_sets_the_miners_quarrying_for_it()
        {
            Game game = StartedTown("gw-quarry");
            Settlement town = game.HomeSettlement()!;
            CoreMap map = town.InteriorMap!;
            GreatWorkMaterial stone = Monument.stages[0].materials[0];
            NoStone(town, map, stone);
            ThingDef? quarried = RockYielding(map, stone.rough);
            Assert.NotNull(quarried);

            List<KeyValuePair<ThingDef, int>> wanted = GreatWorkReserve.RoughStoneWanted(map);
            KeyValuePair<ThingDef, int> want = Assert.Single(wanted);
            Assert.Same(quarried, want.Key);
            int chunksForStage = (stone.count + GreatWorkTuning.BlocksPerChunk - 1) / GreatWorkTuning.BlocksPerChunk;
            Assert.Equal(chunksForStage, want.Value);

            // The miners see it as a shortfall and mark rock that yields it.
            Assert.Contains(MiningInitiative.YieldShortfall(town, map), kv => kv.Key == quarried && kv.Value >= chunksForStage);
            map.designationManager.SetSettlementInitiative(DesignationDefOf.Mine, true);
            MiningInitiative.Run(town, map);
            Assert.Contains(map.designationManager.SpawnedDesignationsOfDef(DesignationDefOf.Mine),
                d => WorkGiver_Miner.FirstMineable(d.target.Cell, map)?.def.mineableThing == quarried);

            // What they bring in moves the stage on.
            GreatWorkProject work = game.GreatWork;
            town.AddStore(quarried!, chunksForStage);
            Assert.DoesNotContain(stone.label, work.Levy(Monument.stages[0], town, map));
            Assert.Equal(stone.count, work.Delivered(0));
            Assert.Empty(GreatWorkReserve.RoughStoneWanted(map));
        }

        [Fact]
        public void Cut_blocks_already_spare_are_counted_so_the_miners_do_not_dig_for_them()
        {
            Game game = StartedTown("gw-quarry-blocks");
            Settlement town = game.HomeSettlement()!;
            CoreMap map = town.InteriorMap!;
            GreatWorkMaterial stone = Monument.stages[0].materials[0];
            NoStone(town, map, stone);
            Assert.NotNull(RockYielding(map, stone.rough));

            ThingDef blocks = stone.things[0];
            town.AddStore(blocks, stone.count + GreatWorkReserve.Keep(map, blocks));
            Assert.Empty(GreatWorkReserve.RoughStoneWanted(map));

            town.SetStoreCount(blocks, stone.count / 2 + GreatWorkReserve.Keep(map, blocks));
            int half = stone.count - stone.count / 2;
            Assert.Equal((half + GreatWorkTuning.BlocksPerChunk - 1) / GreatWorkTuning.BlocksPerChunk,
                Assert.Single(GreatWorkReserve.RoughStoneWanted(map)).Value);
        }
    }
}
