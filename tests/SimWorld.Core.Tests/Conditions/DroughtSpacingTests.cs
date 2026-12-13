using SimWorld.Conditions;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Conditions
{
    /// <summary>
    /// Backlog 117: droughts came back 11 days after the last one broke. The storyteller counts an incident's
    /// wait from the day it fires, and the drought's was 20 days against a 6 to 16 day drought, so a soak run
    /// (hands-off seed 99) was dry 47 of 87 days in four separate droughts. A real drought is one long failed
    /// season and the next comes in another year. These pin the relation (a full year of ordinary weather between
    /// the end of one drought and the start of the next), never the content's literal.
    /// </summary>
    [Collection("GlobalDefs")]
    public class DroughtSpacingTests : ContentTestBase
    {
        public DroughtSpacingTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
        }

        private static IncidentDef Drought => DefDatabase<IncidentDef>.GetNamed("Drought");

        [Fact]
        public void The_wait_covers_the_longest_drought_and_a_year_after_it()
        {
            float longest = DroughtGameConditionDefOf.Drought.durationDays.max;
            Assert.True(Drought.minRefireDays >= GenDate.DaysPerYear + longest,
                $"a drought may start {Drought.minRefireDays - longest} days after the last one broke");
        }

        [Fact]
        public void A_drought_that_broke_is_not_followed_by_another_within_the_year()
        {
            var world = new CoreWorld();
            Find.World = world;
            int start = (Drought.earliestDay + 1) * GenDate.TicksPerDay;
            Find.TickManager.DebugSetTicksGame(start);
            var civ = new CivilizationTarget();
            IncidentParms Parms() => new IncidentParms { target = civ };

            Assert.True(Drought.Worker.CanFireNow(Parms()));
            Assert.True(Drought.Worker.TryExecute(Parms()));
            GameCondition drought = world.gameConditionManager.GetActiveCondition(DroughtGameConditionDefOf.Drought)!;
            int broke = drought.startTick + drought.duration;

            // Let it run out the way the world's tick does.
            Find.TickManager.DebugSetTicksGame(broke + 1);
            world.gameConditionManager.GameConditionManagerTick();
            Assert.False(world.gameConditionManager.ConditionIsActive(DroughtGameConditionDefOf.Drought));

            foreach (int days in new[] { 11, GenDate.DaysPerYear / 2, GenDate.DaysPerYear - 1 })
            {
                Find.TickManager.DebugSetTicksGame(broke + days * GenDate.TicksPerDay);
                Assert.False(Drought.Worker.CanFireNow(Parms()), days + " days after a drought broke, another may start");
            }
        }
    }
}
