using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// Backlog item 59, from main's #105: RimWorld leaves an animal alone for half a day after a taming attempt
    /// (<c>TameUtility.TriedToTameTooRecently</c>, 30000 ticks) and never sends a handler to a downed or sleeping
    /// one (<c>WorkGiver_InteractAnimal.CanInteractWithAnimal</c>). Real handlers do the same: a frightened
    /// animal is given time, and nobody gentles a muffalo in its sleep.
    /// </summary>
    public class TamingCooldownTests : ContentTestBase
    {
        public TamingCooldownTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static CoreMap NewMap() => new CoreMap(14, 14, SimWorld.Map.TerrainDefOf.Soil);

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static WorkGiver_TameAnimals TameGiver =>
            (WorkGiver_TameAnimals)DefDatabase<WorkGiverDef>.GetNamed("TameAnimals").Worker;

        private static Faction Settlers()
        {
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Settlers", "F_Settlers");
            Find.FactionManager.Add(f);
            return f;
        }

        private static (CoreMap map, Pawn handler, Pawn animal) Scene()
        {
            CoreMap map = NewMap();
            Pawn handler = NewHuman("Handler");
            handler.faction = Settlers();
            GenSpawn.Spawn(handler, new IntVec3(2, 0, 2), map);
            var animal = new Pawn(Def("Muffalo"), "Muffalo");
            GenSpawn.Spawn(animal, new IntVec3(6, 0, 6), map);
            return (map, handler, animal);
        }

        [Fact]
        public void An_attempt_is_logged_on_the_animal_win_or_lose()
        {
            (_, Pawn handler, Pawn animal) = Scene();
            Assert.False(TameUtility.TriedToTameTooRecently(animal), "A fresh animal has never been tried.");

            TameUtility.TryTame(animal, handler);

            Assert.Equal(Find.TickManager.TicksGame, animal.mindState.lastAssignedInteractTime);
            Assert.True(TameUtility.TriedToTameTooRecently(animal));
        }

        [Fact]
        public void An_animal_tried_in_the_last_half_day_is_not_offered_and_is_offered_again_after()
        {
            (_, Pawn handler, Pawn animal) = Scene();
            Assert.True(TameGiver.HasJobOnThing(handler, animal), "Precondition: a wild, awake muffalo is taming work.");

            animal.mindState.lastAssignedInteractTime = Find.TickManager.TicksGame;
            Assert.False(TameGiver.HasJobOnThing(handler, animal), "Just tried: left alone.");

            animal.mindState.lastAssignedInteractTime = Find.TickManager.TicksGame - TameUtility.MinTameIntervalTicks + 1;
            Assert.False(TameGiver.HasJobOnThing(handler, animal), "One tick short of half a day: still left alone.");

            animal.mindState.lastAssignedInteractTime = Find.TickManager.TicksGame - TameUtility.MinTameIntervalTicks;
            Assert.True(TameGiver.HasJobOnThing(handler, animal), "Half a day on, it may be tried again.");
        }

        [Fact]
        public void A_downed_or_sleeping_animal_is_not_taming_work()
        {
            (_, Pawn handler, Pawn animal) = Scene();

            animal.Asleep = true;
            Assert.False(TameGiver.HasJobOnThing(handler, animal), "Nobody gentles an animal in its sleep.");
            animal.Asleep = false;

            animal.health.ForceDowned = true;
            Assert.False(TameGiver.HasJobOnThing(handler, animal), "A downed animal is not being won over.");
            animal.health.ForceDowned = false;

            Assert.True(TameGiver.HasJobOnThing(handler, animal));
        }

        [Fact]
        public void The_player_designated_tamer_keeps_the_same_rules()
        {
            (CoreMap map, Pawn handler, Pawn animal) = Scene();
            map.designationManager.AddDesignation(new Designation(animal, PlayerDesignationDefOf.Tame, DesignationSource.Player));
            var giver = (WorkGiver_Tamer)DefDatabase<WorkGiverDef>.GetNamed("Tame").Worker;
            Assert.True(giver.HasJobOnThing(handler, animal), "Precondition: the marked animal is work.");

            animal.Asleep = true;
            Assert.False(giver.HasJobOnThing(handler, animal));
            animal.Asleep = false;

            animal.mindState.lastAssignedInteractTime = Find.TickManager.TicksGame;
            Assert.False(giver.HasJobOnThing(handler, animal), "The player's mark does not override the half-day wait.");
        }

        [Fact]
        public void A_handler_sent_to_a_fit_animal_does_make_the_attempt()
        {
            // The control for the two tests below: the job runs to its roll when nothing stops it.
            (_, Pawn handler, Pawn animal) = Scene();
            handler.jobs.StartJob(new Job(JobDefOf.Tame, animal));
            RunTicks(JobDriver_Tame.TameDurationTicks + 200, handler);

            Assert.True(animal.faction != null || TameUtility.TriedToTameTooRecently(animal), "The attempt was made.");
        }

        [Fact]
        public void A_handler_who_arrives_inside_the_wait_makes_no_attempt()
        {
            (_, Pawn handler, Pawn animal) = Scene();
            // Another handler has just tried it; this one was sent before that and arrives after.
            int stamp = Find.TickManager.TicksGame;
            animal.mindState.lastAssignedInteractTime = stamp;

            handler.jobs.StartJob(new Job(JobDefOf.Tame, animal));
            RunTicks(JobDriver_Tame.TameDurationTicks + 200, handler);

            Assert.Null(animal.faction);
            Assert.Equal(stamp, animal.mindState.lastAssignedInteractTime);
        }

        [Fact]
        public void An_animal_that_falls_asleep_mid_attempt_is_not_won_over()
        {
            (_, Pawn handler, Pawn animal) = Scene();
            handler.jobs.StartJob(new Job(JobDefOf.Tame, animal));
            animal.Asleep = true;

            RunTicks(JobDriver_Tame.TameDurationTicks + 200, handler);

            Assert.Null(animal.faction);
            Assert.False(TameUtility.TriedToTameTooRecently(animal), "No attempt was made, so none was logged.");
        }

        [Fact]
        public void The_last_attempt_survives_a_save_round_trip()
        {
            (_, _, Pawn animal) = Scene();
            animal.mindState.lastAssignedInteractTime = 12345;

            string xml = Scribe.SaveToString(animal, "pawn");
            Pawn loaded = Scribe.Load<Pawn>(xml, "pawn", out IReadOnlyList<string> errors, Content.Database);

            Assert.Empty(errors);
            Assert.Equal(12345, loaded.mindState.lastAssignedInteractTime);
        }
    }
}
