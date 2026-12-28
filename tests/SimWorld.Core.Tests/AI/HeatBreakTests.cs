using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.MindState;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// In killing heat people break off outdoor work for the shade (<see cref="JobGiver_HeatBreak"/>, backlog 94/107),
    /// and a dazed one sits it out instead of wandering in the sun. Round 6 (Dec 18) logged 38 people with heatstroke
    /// out in the open at 43-54 °C, 20 of them on a wander, while the shade tier waited for their jobs to end.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HeatBreakTests : ContentTestBase
    {
        private const float KillingHeat = 54f;

        public HeatBreakTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static CoreMap HotMap(float air)
        {
            var map = new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = air };
            // A roofed patch to run to.
            for (int x = 18; x <= 22; x++)
            {
                for (int z = 8; z <= 12; z++) map.roofGrid.SetRoof(new IntVec3(x, 0, z), RoofDefOf.RoofConstructed);
            }
            return map;
        }

        private static Pawn Worker(CoreMap map, IntVec3 cell, float age = 30f)
        {
            Pawn p = NewHuman("Worker");
            p.ageTracker.DebugSetAge(age);
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        /// <summary>The body has begun to take the heat: a few intervals out in it.</summary>
        private static void Heat(Pawn p, int intervals = 3)
        {
            for (int i = 0; i < intervals; i++) TemperatureInjuryUtility.TemperatureInterval(p);
        }

        private static void Busy(Pawn p, JobDef def, IntVec3 target) =>
            p.jobs.StartJob(new Job(def, target), JobCondition.InterruptForced);

        private static Job? Constant(Pawn p) => ConstantThinkTreeDefOf.HumanlikeConstant.thinkRoot.TryIssueJobPackage(p).Job;

        [Fact]
        public void In_killing_heat_an_outdoor_job_is_broken_off_for_the_nearest_roof()
        {
            CoreMap map = HotMap(KillingHeat);
            Pawn p = Worker(map, new IntVec3(5, 0, 10));
            Busy(p, JobDefOf.GotoWander, new IntVec3(2, 0, 30));
            Heat(p);

            Assert.True(JobGiver_HeatBreak.ShouldBreak(p));
            Job? job = Constant(p);
            Assert.NotNull(job);
            Assert.Equal(SafeTemperatureJobDefOf.GotoSafeTemperature, job!.def);
            Assert.True(map.roofGrid.Roofed(job.GetTarget(TargetIndex.A).Cell));
        }

        [Fact]
        public void Once_in_the_shade_the_shade_tier_keeps_them_there_until_it_cools()
        {
            CoreMap map = HotMap(KillingHeat);
            Pawn p = Worker(map, new IntVec3(20, 0, 10));
            Heat(p);

            // Under the roof nothing breaks off, and the main tree's shade tier still says rest.
            Assert.False(JobGiver_HeatBreak.ShouldBreak(p));
            Assert.True(JobGiver_SeekShade.TooHotToWork(p));

            // In the cool of the evening it says work again.
            map.outdoorTemperature = 30f;
            Assert.False(JobGiver_SeekShade.TooHotToWork(p));
        }

        [Fact]
        public void In_merely_hot_air_the_job_runs_on_so_work_and_rest_alternate()
        {
            // Past the safe maximum (36 °C unclothed) but cool enough in the shade to work: the main tree sends the pawn
            // in when its job ends, and nothing tears it off the job every second.
            CoreMap map = HotMap(38f);
            Pawn p = Worker(map, new IntVec3(5, 0, 10));
            Busy(p, JobDefOf.GotoWander, new IntVec3(2, 0, 30));
            Heat(p);
            Assert.NotNull(p.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Heatstroke));

            Assert.False(JobGiver_HeatBreak.ShouldBreak(p));
            Assert.Null(Constant(p));
            Assert.True(JobGiver_SeekShade.TooHotToWork(p), "the shade tier still sends them in at the job's end");
        }

        [Fact]
        public void Heatstroke_that_has_begun_to_tell_breaks_off_work_even_in_merely_hot_air()
        {
            CoreMap map = HotMap(38f);
            Pawn p = Worker(map, new IntVec3(5, 0, 10));
            Busy(p, JobDefOf.GotoWander, new IntVec3(2, 0, 30));
            HealthUtility.AdjustSeverity(p, TemperatureDefOf.Heatstroke, 0.25f);

            Assert.True(JobGiver_HeatBreak.ShouldBreak(p));
        }

        [Fact]
        public void A_body_not_yet_heating_and_a_pawn_under_a_roof_are_left_alone()
        {
            CoreMap map = HotMap(KillingHeat);
            Pawn fresh = Worker(map, new IntVec3(5, 0, 10));
            Busy(fresh, JobDefOf.GotoWander, new IntVec3(2, 0, 30));
            Assert.False(JobGiver_HeatBreak.ShouldBreak(fresh));

            Pawn roofed = Worker(map, new IntVec3(19, 0, 10));
            Heat(roofed);
            Busy(roofed, JobDefOf.GotoWander, new IntVec3(21, 0, 10));
            Assert.False(JobGiver_HeatBreak.ShouldBreak(roofed));
        }

        [Fact]
        public void Rest_and_the_duties_that_outrank_the_heat_are_not_broken_off()
        {
            Assert.False(JobGiver_HeatBreak.MayBreakOff(JobDefOf.Ingest));
            Assert.False(JobGiver_HeatBreak.MayBreakOff(JobDefOf.LayDown));
            Assert.False(JobGiver_HeatBreak.MayBreakOff(SafeTemperatureJobDefOf.Wait_SafeTemperature));
            Assert.False(JobGiver_HeatBreak.MayBreakOff(SafeTemperatureJobDefOf.GotoSafeTemperature));
            Assert.False(JobGiver_HeatBreak.MayBreakOff(FireJobDefOf.BeatFire));
            Assert.False(JobGiver_HeatBreak.MayBreakOff(JobDefOf.TendPatient));
            Assert.False(JobGiver_HeatBreak.MayBreakOff(JobDefOf.FeedPatient));
            Assert.False(JobGiver_HeatBreak.MayBreakOff(JobDefOf.Rescue));
            Assert.True(JobGiver_HeatBreak.MayBreakOff(JobDefOf.Mine));
            Assert.True(JobGiver_HeatBreak.MayBreakOff(JobDefOf.HaulToCell));

            CoreMap map = HotMap(KillingHeat);
            Pawn eating = Worker(map, new IntVec3(5, 0, 10));
            Heat(eating);
            Busy(eating, JobDefOf.Ingest, new IntVec3(6, 0, 10));
            Assert.False(JobGiver_HeatBreak.ShouldBreak(eating));
        }

        [Fact]
        public void A_dazed_pawn_sits_out_killing_heat_in_the_shade_instead_of_wandering()
        {
            CoreMap map = HotMap(KillingHeat);
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Colony", "F_Colony");
            Find.FactionManager.Add(f);
            Pawn p = Worker(map, new IntVec3(5, 0, 10));
            p.faction = f;
            Assert.True(p.mindState.mentalStateHandler.TryStartMentalState(DefDatabase<MentalStateDef>.GetNamed("Wander_Sad"), "test"));
            Heat(p);

            // The constant tree leaves a mental state to its own tier...
            Assert.False(JobGiver_HeatBreak.ShouldBreak(p));
            // ...and that tier sends them to shade.
            p.jobs.TryFindAndStartJob();
            Assert.Equal(SafeTemperatureJobDefOf.GotoSafeTemperature, p.jobs.curJob?.def);
            Assert.True(p.InMentalState);

            // On a mild day the daze wanders as before.
            map.outdoorTemperature = 22f;
            p.health.hediffSet.hediffs.Clear();
            p.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
            p.jobs.TryFindAndStartJob();
            Assert.Equal(JobDefOf.GotoWander, p.jobs.curJob?.def);
        }
    }
}
