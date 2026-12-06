using System.Collections.Generic;
using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using Xunit;
using CoreMap = SimWorld.Map.Map;
using ResearchManager = global::SimWorld.Research.ResearchManager;
using ResearchProjectDefOf = global::SimWorld.Research.ResearchProjectDefOf;
using ResearchWorkDefOf = global::SimWorld.Research.ResearchWorkDefOf;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// The citizen the settlement made its researcher gets the bench back from a stand-in (see
    /// <see cref="WorkGiver_Research"/>'s <c>StandInAt</c>). Long runs found the town's one bench held by
    /// low-skill citizens while the scholar wandered, costing about a tenth of all research.
    /// </summary>
    public class ResearchBenchHandoverTests : ContentTestBase
    {
        public ResearchBenchHandoverTests(CoreContentFixture content) : base(content)
        {
            Find.ResearchManager = new ResearchManager { CurrentProj = ResearchProjectDefOf.Agriculture };
        }

        private static WorkGiverDef ResearchGiverDef => DefDatabase<WorkGiverDef>.GetNamed("Research");

        private static RoleDef Scholar => DefDatabase<RoleDef>.GetNamed("Scholar");

        private static Pawn SpawnHuman(CoreMap map, IntVec3 cell, string name)
        {
            Pawn p = NewHuman(name);
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static Thing SpawnBench(CoreMap map, IntVec3 cell)
        {
            Thing bench = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("ResearchBench"));
            GenSpawn.Spawn(bench, cell, map);
            return bench;
        }

        private static Job? Scan(Pawn pawn) =>
            WorkGiverScanUtility.TryGiveJobInGivers(pawn, new List<WorkGiverDef> { ResearchGiverDef });

        /// <summary>Puts <paramref name="pawn"/> at the bench through the real giver and job start.</summary>
        private static void SitAtBench(Pawn pawn, Thing bench)
        {
            Job? job = Scan(pawn);
            Assert.NotNull(job);
            Assert.Same(bench, job!.GetTarget(TargetIndex.A).Thing);
            pawn.jobs.StartJob(job);
            Assert.True(bench.Map!.reservationManager.IsReservedBy(pawn, bench));
        }

        [Fact]
        public void The_scholar_takes_the_bench_from_a_stand_in()
        {
            CoreMap map = new CoreMap(8, 8, TerrainDefOf.Soil);
            Thing bench = SpawnBench(map, new IntVec3(4, 0, 4));
            Pawn standIn = SpawnHuman(map, new IntVec3(1, 0, 1), "StandIn");
            Pawn scholar = SpawnHuman(map, new IntVec3(6, 0, 6), "Scholar");
            SitAtBench(standIn, bench);
            // Named while the stand-in sits: once a town has a scholar nobody else sits down (backlog 43).
            scholar.workSettings.SetRole(Scholar);

            Job? job = Scan(scholar);

            Assert.NotNull(job);
            Assert.Same(bench, job!.GetTarget(TargetIndex.A).Thing);
            Assert.NotEqual(ResearchWorkDefOf.Research, standIn.jobs.curJob?.def);
            scholar.jobs.StartJob(job);
            Assert.True(map.reservationManager.IsReservedBy(scholar, bench));
            Assert.False(map.reservationManager.IsReservedBy(standIn, bench));
        }

        [Fact]
        public void The_stand_in_does_not_take_the_bench_straight_back()
        {
            CoreMap map = new CoreMap(8, 8, TerrainDefOf.Soil);
            Thing bench = SpawnBench(map, new IntVec3(4, 0, 4));
            Pawn standIn = SpawnHuman(map, new IntVec3(1, 0, 1), "StandIn");
            Pawn scholar = SpawnHuman(map, new IntVec3(6, 0, 6), "Scholar");
            SitAtBench(standIn, bench);
            // Named while the stand-in sits: once a town has a scholar nobody else sits down (backlog 43).
            scholar.workSettings.SetRole(Scholar);
            scholar.jobs.StartJob(Scan(scholar)!);

            RunTicks(60, standIn, scholar);

            Assert.True(map.reservationManager.IsReservedBy(scholar, bench));
            Assert.Equal(ResearchWorkDefOf.Research, scholar.jobs.curJob?.def);
            Assert.NotEqual(ResearchWorkDefOf.Research, standIn.jobs.curJob?.def);
        }

        [Fact]
        public void A_stand_in_never_takes_the_bench_from_the_scholar()
        {
            CoreMap map = new CoreMap(8, 8, TerrainDefOf.Soil);
            Thing bench = SpawnBench(map, new IntVec3(4, 0, 4));
            Pawn scholar = SpawnHuman(map, new IntVec3(6, 0, 6), "Scholar");
            scholar.workSettings.SetRole(Scholar);
            Pawn standIn = SpawnHuman(map, new IntVec3(1, 0, 1), "StandIn");
            SitAtBench(scholar, bench);

            Assert.Null(Scan(standIn));
            Assert.Equal(ResearchWorkDefOf.Research, scholar.jobs.curJob?.def);
        }

        [Fact]
        public void Without_a_role_the_bench_stays_first_come_first_served()
        {
            CoreMap map = new CoreMap(8, 8, TerrainDefOf.Soil);
            Thing bench = SpawnBench(map, new IntVec3(4, 0, 4));
            Pawn first = SpawnHuman(map, new IntVec3(1, 0, 1), "First");
            Pawn second = SpawnHuman(map, new IntVec3(6, 0, 6), "Second");
            SitAtBench(first, bench);

            Assert.Null(Scan(second));
            Assert.True(map.reservationManager.IsReservedBy(first, bench));
        }

        [Fact]
        public void Two_scholars_do_not_bump_each_other()
        {
            CoreMap map = new CoreMap(8, 8, TerrainDefOf.Soil);
            Thing bench = SpawnBench(map, new IntVec3(4, 0, 4));
            Pawn first = SpawnHuman(map, new IntVec3(1, 0, 1), "First");
            Pawn second = SpawnHuman(map, new IntVec3(6, 0, 6), "Second");
            first.workSettings.SetRole(Scholar);
            second.workSettings.SetRole(Scholar);
            SitAtBench(first, bench);

            Assert.Null(Scan(second));
            Assert.True(map.reservationManager.IsReservedBy(first, bench));
        }
    }
}
