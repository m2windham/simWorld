using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// Babies and the helpless are fed by whoever is near, as a standing behaviour (backlog 98 and 106). In the
    /// Dec 11 play-style runs four children under two starved with 735 nutrition in store and ten adults at home:
    /// feeding was a Doctor job in the routine work tier, below every edict, and nobody ever reached it.
    /// </summary>
    [Collection("GlobalDefs")]
    public class FeedTheHelplessTests : ContentTestBase
    {
        public FeedTheHelplessTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static CoreMap NewMap(int size = 16) => new CoreMap(size, size, TerrainDefOf.Soil);

        private static Faction Colony()
        {
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Colony", "F_Colony");
            Find.FactionManager.Add(f);
            return f;
        }

        private static Pawn SpawnAdult(CoreMap map, IntVec3 cell, Faction f, string name)
        {
            Pawn p = NewHuman(name);
            p.faction = f;
            GenSpawn.Spawn(p, cell, map);
            Sated(p);
            return p;
        }

        private static void Sated(Pawn p)
        {
            p.needs.food!.CurLevel = p.needs.food.MaxLevel;
            if (p.needs.rest != null) p.needs.rest.CurLevel = 1f;
            if (p.needs.joy != null) p.needs.joy.CurLevel = 1f;
        }

        private static Pawn SpawnBaby(CoreMap map, IntVec3 cell, Faction f, Pawn? parent = null)
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: f);
            if (parent != null) baby.relations.parentIdA = parent.thingIDNumber;
            GenSpawn.Spawn(baby, cell, map);
            Find.TickManager.DoSingleTick();
            Assert.True(baby.Downed, "a newborn is down from birth");
            return baby;
        }

        private static Thing SpawnFood(CoreMap map, IntVec3 cell, int count = 20)
        {
            Thing food = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("MealSimple"));
            food.stackCount = count;
            GenSpawn.Spawn(food, cell, map);
            return food;
        }

        private static void Rethink(Pawn p)
        {
            p.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
            p.jobs.TryFindAndStartJob();
        }

        [Fact]
        public void A_hungry_baby_is_fed_by_an_adult_who_does_no_doctoring()
        {
            CoreMap map = NewMap();
            Faction f = Colony();
            Pawn adult = SpawnAdult(map, new IntVec3(2, 0, 2), f, "Hunter");
            adult.workSettings?.DisableAll();
            Pawn baby = SpawnBaby(map, new IntVec3(8, 0, 8), f);
            baby.needs.food!.CurLevelPercentage = 0.05f;
            SpawnFood(map, new IntVec3(4, 0, 4));

            Rethink(adult);

            Assert.Equal(JobDefOf.FeedPatient, adult.jobs.curJob?.def);
            Assert.Same(baby, adult.jobs.curJob!.GetTarget(TargetIndex.B).Thing);
        }

        [Fact]
        public void Fed_through_the_think_tree_the_baby_ends_up_fed()
        {
            CoreMap map = NewMap();
            Faction f = Colony();
            Pawn adult = SpawnAdult(map, new IntVec3(2, 0, 2), f, "Mother");
            Pawn baby = SpawnBaby(map, new IntVec3(8, 0, 8), f, adult);
            baby.needs.food!.CurLevelPercentage = 0.05f;
            SpawnFood(map, new IntVec3(4, 0, 4));

            Rethink(adult);
            for (int i = 0; i < 2000 && adult.jobs.curJob?.def == JobDefOf.FeedPatient; i++) RunTicks(1, adult, baby);

            Assert.Equal(HungerCategory.Fed, baby.needs.food.CurCategory);
        }

        [Fact]
        public void A_parent_feeds_their_own_baby_before_a_nearer_one()
        {
            CoreMap map = NewMap(24);
            Faction f = Colony();
            Pawn parent = SpawnAdult(map, new IntVec3(2, 0, 2), f, "Parent");
            Pawn stranger = SpawnBaby(map, new IntVec3(3, 0, 3), f);
            Pawn own = SpawnBaby(map, new IntVec3(18, 0, 18), f, parent);
            stranger.needs.food!.CurLevelPercentage = 0.05f;
            own.needs.food!.CurLevelPercentage = 0.05f;
            SpawnFood(map, new IntVec3(10, 0, 10));

            Job? job = JobGiver_FeedTheHelpless.TryGiveFeedJob(parent, HungerCategory.Hungry);

            Assert.NotNull(job);
            Assert.Same(own, job!.GetTarget(TargetIndex.B).Thing);
        }

        [Fact]
        public void A_fed_baby_is_left_alone()
        {
            CoreMap map = NewMap();
            Faction f = Colony();
            Pawn adult = SpawnAdult(map, new IntVec3(2, 0, 2), f, "Adult");
            Pawn baby = SpawnBaby(map, new IntVec3(8, 0, 8), f);
            baby.needs.food!.CurLevel = baby.needs.food.MaxLevel;
            SpawnFood(map, new IntVec3(4, 0, 4));

            Assert.Null(JobGiver_FeedTheHelpless.TryGiveFeedJob(adult, HungerCategory.Hungry));
        }

        [Fact]
        public void A_child_is_not_asked_to_mind_the_baby_and_neither_is_another_people()
        {
            CoreMap map = NewMap();
            Faction f = Colony();
            Faction other = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Other", "F_Other");
            Find.FactionManager.Add(other);
            Pawn child = SpawnAdult(map, new IntVec3(2, 0, 2), f, "Child");
            child.ageTracker.DebugSetAge(8f);
            Pawn stranger = SpawnAdult(map, new IntVec3(3, 0, 2), other, "Stranger");
            Pawn baby = SpawnBaby(map, new IntVec3(8, 0, 8), f);
            baby.needs.food!.CurLevelPercentage = 0.05f;
            SpawnFood(map, new IntVec3(4, 0, 4));

            Assert.False(JobGiver_FeedTheHelpless.CanFeedOthers(child));
            Assert.Null(JobGiver_FeedTheHelpless.TryGiveFeedJob(child, HungerCategory.Hungry));
            Assert.Null(JobGiver_FeedTheHelpless.TryGiveFeedJob(stranger, HungerCategory.Hungry));
        }

        [Fact]
        public void A_parent_asleep_wakes_for_their_baby_crying_with_hunger_but_not_for_a_peckish_one()
        {
            CoreMap map = NewMap();
            Faction f = Colony();
            Pawn parent = SpawnAdult(map, new IntVec3(2, 0, 2), f, "Parent");
            Pawn baby = SpawnBaby(map, new IntVec3(8, 0, 8), f, parent);
            SpawnFood(map, new IntVec3(4, 0, 4));

            baby.needs.food!.CurLevelPercentage = baby.needs.food.PercentageThreshHungry - 0.01f;
            Assert.Equal(HungerCategory.Hungry, baby.needs.food.CurCategory);
            Assert.Null(JobDriver_LayDown.WakingHunger(parent));

            baby.needs.food.CurLevelPercentage = 0.01f;
            Assert.Equal(HungerCategory.UrgentlyHungry, baby.needs.food.CurCategory);
            Assert.Equal(JobDefOf.FeedPatient, JobDriver_LayDown.WakingHunger(parent)?.def);
        }

        [Fact]
        public void A_neighbour_wakes_only_for_someone_else_s_baby_that_is_starving()
        {
            CoreMap map = NewMap();
            Faction f = Colony();
            Pawn neighbour = SpawnAdult(map, new IntVec3(2, 0, 2), f, "Neighbour");
            Pawn baby = SpawnBaby(map, new IntVec3(8, 0, 8), f);
            SpawnFood(map, new IntVec3(4, 0, 4));

            baby.needs.food!.CurLevelPercentage = 0.01f;
            Assert.Null(JobDriver_LayDown.WakingHunger(neighbour));

            baby.needs.food.CurLevel = 0f;
            Assert.Equal(JobDefOf.FeedPatient, JobDriver_LayDown.WakingHunger(neighbour)?.def);
        }

        [Fact]
        public void A_starving_sleeper_gets_up_to_eat_when_there_is_food()
        {
            CoreMap map = NewMap();
            Faction f = Colony();
            Pawn sleeper = SpawnAdult(map, new IntVec3(2, 0, 2), f, "Sleeper");
            sleeper.needs.rest!.CurLevel = 0.1f;
            sleeper.needs.food!.CurLevel = 0f;
            sleeper.jobs.StartJob(new Job(JobDefOf.LayDown, sleeper.Position), JobCondition.InterruptForced);
            for (int i = 0; i < 300; i++) RunTicks(1, sleeper);
            Assert.Equal(JobDefOf.LayDown, sleeper.jobs.curJob?.def);

            SpawnFood(map, new IntVec3(6, 0, 6));
            bool gotUpToEat = false;
            for (int i = 0; i < 2 * JobDriver_LayDown.LookForOtherJobsIntervalTicks; i++)
            {
                RunTicks(1, sleeper);
                gotUpToEat |= sleeper.jobs.curJob?.def == JobDefOf.Ingest;
            }

            Assert.True(gotUpToEat, "a starving sleeper gets up to eat");
            Assert.False(sleeper.needs.food.Starving);
        }
    }
}
