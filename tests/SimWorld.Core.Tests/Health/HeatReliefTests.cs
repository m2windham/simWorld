using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Health
{
    /// <summary>
    /// Shade and rest ease heat, and people stop work to find them in a heat wave (backlog 107): in the Dec 11
    /// militarist-99 run a single heat wave killed 32 people in one day, babies and founders alike, because the
    /// heat felt the same at work in the sun as at rest under a roof and nobody stopped working until the
    /// serious stage, by when there was nowhere comfortable to go.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HeatReliefTests : ContentTestBase
    {
        private const float HeatWaveAir = 48f;

        public HeatReliefTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static CoreMap HotMap(float air = HeatWaveAir) =>
            new CoreMap(40, 40, TerrainDefOf.Soil) { outdoorTemperature = air };

        private static Pawn Spawn(CoreMap map, IntVec3 cell, float age = 30f)
        {
            Pawn p = NewHuman("Hot");
            p.ageTracker.DebugSetAge(age);
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static void Roof(CoreMap map, IntVec3 centre, int radius)
        {
            for (int x = centre.x - radius; x <= centre.x + radius; x++)
            {
                for (int z = centre.z - radius; z <= centre.z + radius; z++)
                {
                    map.roofGrid.SetRoof(new IntVec3(x, 0, z), RoofDefOf.RoofConstructed);
                }
            }
        }

        private static float SeverityAfter(Pawn p, int intervals)
        {
            for (int i = 0; i < intervals; i++) TemperatureInjuryUtility.TemperatureInterval(p);
            return p.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Heatstroke)?.Severity ?? 0f;
        }

        [Fact]
        public void Shade_and_rest_each_ease_the_heat_and_together_more()
        {
            CoreMap map = HotMap();
            Roof(map, new IntVec3(30, 0, 30), 3);
            Pawn sun = Spawn(map, new IntVec3(5, 0, 5));
            Pawn shade = Spawn(map, new IntVec3(30, 0, 30));
            Pawn restSun = Spawn(map, new IntVec3(8, 0, 5));
            Pawn restShade = Spawn(map, new IntVec3(31, 0, 30));
            restSun.Asleep = true;
            restShade.Asleep = true;

            float sSun = SeverityAfter(sun, 200);
            float sShade = SeverityAfter(shade, 200);
            float sRestSun = SeverityAfter(restSun, 200);
            float sRestShade = SeverityAfter(restShade, 200);

            Assert.True(sShade < sSun, "shade " + sShade + " vs sun " + sSun);
            Assert.True(sRestSun < sSun, "rest " + sRestSun + " vs work " + sSun);
            Assert.True(sRestShade < sShade && sRestShade < sRestSun, "both " + sRestShade);
        }

        [Fact]
        public void The_old_get_less_relief_than_the_young()
        {
            CoreMap map = HotMap();
            Roof(map, new IntVec3(20, 0, 20), 3);
            Pawn young = Spawn(map, new IntVec3(20, 0, 20), 30f);
            Pawn old = Spawn(map, new IntVec3(21, 0, 20), 75f);
            young.Asleep = true;
            old.Asleep = true;

            Assert.True(HeatRelief.Degrees(old) < HeatRelief.Degrees(young));
            Assert.True(SeverityAfter(old, 200) > SeverityAfter(young, 200));
        }

        [Fact]
        public void Resting_in_shade_lets_heatstroke_heal_in_air_that_would_build_it_at_work()
        {
            CoreMap map = HotMap(30f);
            Roof(map, new IntVec3(20, 0, 20), 3);
            Pawn p = Spawn(map, new IntVec3(20, 0, 20));
            HealthUtility.AdjustSeverity(p, TemperatureDefOf.Heatstroke, 0.3f);
            p.Asleep = true;

            float after = SeverityAfter(p, 100);

            Assert.True(after < 0.3f, "severity " + after);
        }

        [Fact]
        public void In_a_heat_wave_a_worker_in_the_sun_heads_for_the_nearest_roof()
        {
            CoreMap map = HotMap();
            Roof(map, new IntVec3(15, 0, 10), 2);
            Pawn p = Spawn(map, new IntVec3(5, 0, 10));

            Job? job = new JobGiver_SeekShade().TryIssueJobPackage(p).Job;

            Assert.NotNull(job);
            Assert.Equal(SafeTemperatureJobDefOf.GotoSafeTemperature, job!.def);
            Assert.True(map.roofGrid.Roofed(job.GetTarget(TargetIndex.A).Cell));
        }

        [Fact]
        public void Under_a_roof_with_nowhere_cooler_they_wait_out_the_heat()
        {
            CoreMap map = HotMap();
            Roof(map, new IntVec3(15, 0, 10), 2);
            Pawn p = Spawn(map, new IntVec3(15, 0, 10));

            Job? job = new JobGiver_SeekShade().TryIssueJobPackage(p).Job;

            Assert.Equal(SafeTemperatureJobDefOf.Wait_SafeTemperature, job?.def);
            Assert.True(HeatRelief.IsResting(StartAndReturn(p, job!)));
        }

        private static Pawn StartAndReturn(Pawn p, Job job)
        {
            p.jobs.StartJob(job, JobCondition.InterruptForced);
            return p;
        }

        [Fact]
        public void A_warm_day_is_no_reason_to_stop_work()
        {
            CoreMap map = HotMap(30f);
            Pawn p = Spawn(map, new IntVec3(5, 0, 10));

            Assert.False(JobGiver_SeekShade.TooHotToWork(p));
            Assert.Null(new JobGiver_SeekShade().TryIssueJobPackage(p).Job);
        }

        [Fact]
        public void Heatstroke_already_telling_keeps_them_resting_once_the_air_cools()
        {
            CoreMap map = HotMap(30f);
            Pawn p = Spawn(map, new IntVec3(5, 0, 10));
            HealthUtility.AdjustSeverity(p, TemperatureDefOf.Heatstroke, 0.3f);
            Assert.True(p.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Heatstroke)!.CurStageIndex >= (int)TemperatureInjuryStage.Minor);

            Assert.True(JobGiver_SeekShade.TooHotToWork(p));
        }

        [Fact]
        public void In_a_heat_wave_a_tired_pawn_lies_down_in_the_shade_not_out_in_the_sun()
        {
            CoreMap map = HotMap();
            Roof(map, new IntVec3(15, 0, 10), 2);
            Pawn p = Spawn(map, new IntVec3(5, 0, 10));

            Job? job = new JobGiver_GetRest().TryIssueJobPackage(p).Job;

            Assert.Equal(JobDefOf.LayDown, job?.def);
            Assert.True(map.roofGrid.Roofed(job!.GetTarget(TargetIndex.A).Cell), "lay down at " + job.GetTarget(TargetIndex.A).Cell);
        }

        [Fact]
        public void On_a_warm_night_a_tired_pawn_lies_down_where_it_would_anyway()
        {
            CoreMap map = HotMap(28f);
            Roof(map, new IntVec3(15, 0, 10), 2);
            Pawn p = Spawn(map, new IntVec3(5, 0, 10));

            Job? job = new JobGiver_GetRest().TryIssueJobPackage(p).Job;

            Assert.Equal(JobDefOf.LayDown, job?.def);
            Assert.Equal(new IntVec3(5, 0, 10), job!.GetTarget(TargetIndex.A).Cell);
        }

        [Fact]
        public void A_sleeper_out_in_a_heat_wave_gets_up_for_the_shade_and_one_in_it_stays()
        {
            CoreMap map = HotMap();
            Roof(map, new IntVec3(15, 0, 10), 2);
            Pawn sun = Spawn(map, new IntVec3(5, 0, 10));
            Pawn shade = Spawn(map, new IntVec3(15, 0, 10));

            Job? moved = JobDriver_LayDown.WakingHeat(sun);
            Assert.Equal(JobDefOf.LayDown, moved?.def);
            Assert.True(map.roofGrid.Roofed(moved!.GetTarget(TargetIndex.A).Cell));
            Assert.Null(JobDriver_LayDown.WakingHeat(shade));
        }
    }
}
