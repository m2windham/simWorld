using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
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
    /// A mental state used to pre-empt the whole tree, eating included, so one person in a daze or shut away could
    /// starve beside three weeks of food (round 4 review, builder seed 99, days 281 and 366). A person in a bad state
    /// skips meals; once they are starving, they eat.
    /// </summary>
    public class BrokenStillEatTests : ContentTestBase
    {
        public BrokenStillEatTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static (Pawn pawn, CoreMap map) Setup(string state)
        {
            var map = new CoreMap(12, 12, SimWorld.Map.TerrainDefOf.Soil);
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Colony", "F_Colony");
            Find.FactionManager.Add(f);
            Pawn p = NewHuman("Bracken");
            p.faction = f;
            GenSpawn.Spawn(p, new IntVec3(1, 0, 1), map);
            Thing food = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("RawPotatoes"));
            food.stackCount = 20;
            GenSpawn.Spawn(food, new IntVec3(3, 0, 1), map);
            Assert.True(p.mindState.mentalStateHandler.TryStartMentalState(DefDatabase<MentalStateDef>.GetNamed(state), "test"));
            return (p, map);
        }

        [Theory]
        [InlineData("Wander_Sad")]
        [InlineData("Wander_OwnRoom")]
        public void Someone_in_a_bad_state_eats_once_starving(string state)
        {
            (Pawn p, _) = Setup(state);
            p.needs.food!.CurLevel = 0f;
            Assert.True(p.needs.food.Starving);
            p.jobs.TryFindAndStartJob();
            Assert.Equal(JobDefOf.Ingest, p.jobs.curJob?.def);
            Assert.True(p.InMentalState, "eating does not end the state");
        }

        [Fact]
        public void Merely_hungry_they_still_keep_to_themselves()
        {
            (Pawn p, _) = Setup("Wander_Sad");
            var need = p.needs.food!;
            need.CurLevelPercentage = need.PercentageThreshHungry * 0.75f;
            Assert.False(need.Starving);
            p.jobs.TryFindAndStartJob();
            Assert.NotEqual(JobDefOf.Ingest, p.jobs.curJob?.def);
        }
    }
}
