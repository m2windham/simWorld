using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.MindState;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// A person standing about says why (<see cref="CitizenView.WhyNotWorking"/>, composed by
    /// <see cref="IdleReason"/>): a break, a fall, their work switched off, or nothing they are set to do
    /// needing doing — and, when a building site is stuck, what it is stuck on. A busy person gets no reason.
    /// </summary>
    [Collection("GlobalDefs")]
    public class IdleReasonTests : ContentTestBase
    {
        public IdleReasonTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            Find.God = new global::SimWorld.God.GodManager();
            ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Find.FactionManager.Add(ours);
        }

        private readonly Faction ours;

        private static CoreMap NewMap() => new CoreMap(14, 14, SimWorld.Map.TerrainDefOf.Soil);

        private Pawn Citizen(CoreMap map, string name = "Tam")
        {
            Pawn p = NewHuman(name);
            p.faction = ours;
            GenSpawn.Spawn(p, new IntVec3(1, 0, 1), map);
            return p;
        }

        [Fact]
        public void Someone_with_every_kind_of_work_switched_off_is_told_so()
        {
            Pawn tam = Citizen(NewMap());
            tam.workSettings.DisableAll();

            string? why = IdleReason.Of(tam);
            Assert.NotNull(why);
            Assert.Contains("switched off", why);
            Assert.Contains(tam.Label, why);
        }

        [Fact]
        public void Someone_with_work_on_and_nothing_to_do_is_told_nothing_needs_doing()
        {
            Pawn tam = Citizen(NewMap());

            string? why = IdleReason.Of(tam);
            Assert.NotNull(why);
            Assert.Contains("needs doing", why);
            Assert.DoesNotContain("Building", why);
        }

        /// <summary>The case that matters most in play: people idle beside a site that cannot go up. The reason
        /// says what the site is waiting for.</summary>
        [Fact]
        public void An_idle_builder_beside_a_stuck_site_is_told_what_it_waits_for()
        {
            CoreMap map = NewMap();
            Pawn tam = Citizen(map);
            GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Blueprint_StorageHut")), new IntVec3(6, 0, 6), map);

            string? why = IdleReason.Of(tam);
            Assert.NotNull(why);
            Assert.Contains("Building is held up", why);
            Assert.Contains(DefDatabase<ThingDef>.GetNamed("WoodLog").label!, why);
        }

        [Fact]
        public void Someone_in_a_break_is_told_it_stops_them_working()
        {
            Pawn tam = Citizen(NewMap());
            Assert.True(tam.mindState.mentalStateHandler.TryStartMentalState(DefDatabase<MentalStateDef>.GetNamed("Berserk")));

            string? why = IdleReason.Of(tam);
            Assert.NotNull(why);
            Assert.Contains("right mind", why);
        }

        [Fact]
        public void Someone_down_is_told_they_cannot_get_up()
        {
            Pawn tam = Citizen(NewMap());
            tam.health.ForceDowned = true;

            string? why = IdleReason.Of(tam);
            Assert.NotNull(why);
            Assert.Contains("can't get up", why);
        }

        [Fact]
        public void Someone_busy_has_no_reason_and_neither_does_a_stranger()
        {
            CoreMap map = NewMap();
            Pawn tam = Citizen(map);
            tam.jobs.curJob = new Job(JobDefOf.HaulToCell, new IntVec3(5, 0, 5));   // set, not started: only "has a job" matters here
            Assert.Null(IdleReason.Of(tam));

            Pawn stranger = NewHuman("Stranger");
            GenSpawn.Spawn(stranger, new IntVec3(3, 0, 3), map);
            stranger.workSettings.DisableAll();
            Assert.Null(IdleReason.Of(stranger));
        }

        [Fact]
        public void The_citizen_view_carries_the_reason_and_asking_draws_nothing()
        {
            Pawn tam = Citizen(NewMap());
            tam.workSettings.DisableAll();

            uint before = Rand.Current.Iterations;
            CitizenView view = CitizenView.Of(tam, new List<Pawn> { tam });
            Assert.Equal(before, Rand.Current.Iterations);
            Assert.Equal(IdleReason.Of(tam), view.WhyNotWorking);
        }
    }
}
