using System.Collections.Generic;
using System.Linq;

using SimWorld.Conditions;
using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Conditions
{
    /// <summary>
    /// A cold snap that is killing our people says so while it lasts, and its end names who it killed (backlog 128).
    /// On trader-99 a cold snap took nineteen small children and babies to serious hypothermia on day 474 and killed
    /// seven of them on day 476, and nothing between the snap's opening line and the death letters said the children
    /// were freezing. A town knows when its children are freezing.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WeatherHarmWarningTests : ContentTestBase
    {
        public WeatherHarmWarningTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.LetterStack = new LetterStack();
        }

        private static GameCondition ColdSnap(CoreWorld world, float days)
        {
            GameCondition c = GameConditionMaker.MakeCondition(DefDatabase<GameConditionDef>.GetNamed("ColdSnap"), (int)(days * GenDate.TicksPerDay));
            world.gameConditionManager.RegisterCondition(c);
            return c;
        }

        private static Pawn Person(string name, float age, float hypothermia)
        {
            Pawn p = NewHuman(name);
            p.ageTracker.DebugSetAge(age);
            if (hypothermia > 0f)
            {
                Hediff cold = HediffMaker.MakeHediff(TemperatureDefOf.Hypothermia, p);
                cold.Severity = hypothermia;
                p.health.AddHediff(cold);
            }
            return p;
        }

        private static List<Letter> Labelled(string label) =>
            Find.LetterStack.LettersListForReading.Where(l => l.label == label).ToList();

        [Fact]
        public void Children_freezing_in_a_cold_snap_are_warned_of_once_while_it_lasts()
        {
            var world = new CoreWorld();
            Find.World = world;
            GameCondition snap = ColdSnap(world, 3f);
            var people = new List<Pawn>
            {
                Person("Wren", 2f, 0.5f),      // a baby, seriously cold
                Person("Tamsin", 5f, 0.5f),    // a small child, seriously cold
                Person("Osric", 34f, 0.5f),    // a grown man, seriously cold
                Person("Hale", 40f, 0.1f),     // only shivering: not in danger
            };

            WeatherHarmWatch.Sample(snap, people);

            Letter warning = Assert.Single(Labelled("The cold is killing"));
            Assert.Same(LetterDefOf.ThreatBig, warning.def);
            Assert.Contains("3 of our people", warning.text, System.StringComparison.Ordinal);
            Assert.Contains("Wren", warning.text, System.StringComparison.Ordinal);
            Assert.DoesNotContain("Hale", warning.text, System.StringComparison.Ordinal);
            Assert.Contains("2 of them are small children or babies", warning.text, System.StringComparison.Ordinal);
            Assert.Contains("still to run", warning.text, System.StringComparison.Ordinal);

            // An hour on, still freezing: the warning is not sent twice.
            WeatherHarmWatch.Sample(snap, people);
            Assert.Single(Labelled("The cold is killing"));
        }

        [Fact]
        public void A_cold_snap_that_is_only_uncomfortable_sends_no_warning()
        {
            var world = new CoreWorld();
            Find.World = world;
            GameCondition snap = ColdSnap(world, 2f);
            WeatherHarmWatch.Sample(snap, new[] { Person("Hale", 40f, 0.1f), Person("Pip", 3f, 0f) });
            Assert.Empty(Labelled("The cold is killing"));
            Assert.False(snap.harmWarned);
        }

        [Fact]
        public void The_end_of_a_cold_snap_names_the_children_it_killed_and_never_calls_itself_harmless()
        {
            var world = new CoreWorld();
            Find.World = world;
            GameCondition snap = ColdSnap(world, 3f);
            Pawn baby = Person("Wren", 1f, 0.7f);
            Pawn man = Person("Osric", 34f, 0.5f);
            WeatherHarmWatch.Sample(snap, new[] { baby, man });

            int before = Find.Storyteller.deaths.DiedOf("Hypothermia");
            baby.health.Kill(null, baby.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Hypothermia), DeathCause.Exposure);
            if (Find.Storyteller.deaths.DiedOf("Hypothermia") == before)
            {
                // Not a citizen of any town in this bare world, so the ledger did not take it: record it as the funnel would.
                Find.Storyteller.deaths.Record(DeathCause.Exposure);
                Find.Storyteller.deaths.RecordDiedOf("Hypothermia");
            }
            Assert.True(baby.Dead);

            Find.TickManager.DebugSetTicksGame(snap.startTick + snap.duration + 1);
            world.gameConditionManager.GameConditionManagerTick();

            Letter over = Assert.Single(Labelled("Cold snap over"));
            Assert.Contains("one of our people died of the cold in it, a small child: Wren.", over.text, System.StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Osric", over.text, System.StringComparison.Ordinal);
            string line = Assert.Single(Find.Storyteller.seasonDispatch.DeadlyWeather);
            Assert.Contains("a small child", line, System.StringComparison.Ordinal);
            string? dispatch = global::SimWorld.Letters.SeasonDispatch.DispatchText(new string[0], Find.Storyteller.seasonDispatch.Weather,
                default, Find.Storyteller.seasonDispatch.DeadlyWeather);
            Assert.DoesNotContain("without lasting harm", dispatch!, System.StringComparison.Ordinal);
        }

        [Fact]
        public void Someone_in_danger_who_dies_of_something_else_is_not_counted_among_the_spell_s_dead()
        {
            var world = new CoreWorld();
            Find.World = world;
            GameCondition snap = ColdSnap(world, 3f);
            Pawn child = Person("Tamsin", 5f, 0.5f);
            WeatherHarmWatch.Sample(snap, new[] { child });
            child.health.Kill(null, null, DeathCause.Disease);
            snap.NoteHarmDead();
            Assert.Empty(snap.harmDeadNames);
        }

        [Fact]
        public void The_warning_and_the_named_dead_survive_a_save()
        {
            var world = new CoreWorld();
            Find.World = world;
            GameCondition snap = ColdSnap(world, 3f);
            snap.harmWarned = true;
            snap.harmDeadNames.Add("Wren");
            snap.harmDeadChildren = 1;

            GameCondition loaded = Scribe.Load<GameCondition_TemperatureOffset>(Scribe.SaveToString(snap, "c"), "c");
            Assert.True(loaded.harmWarned);
            Assert.Equal(new[] { "Wren" }, loaded.harmDeadNames);
            Assert.Equal(1, loaded.harmDeadChildren);
        }

        [Fact]
        public void The_children_clause_counts_what_it_was_given()
        {
            Assert.Equal("", WeatherHarmWatch.ChildrenClause(3, 0));
            Assert.Equal(", a small child", WeatherHarmWatch.ChildrenClause(1, 1));
            Assert.Equal(", all of them small children or babies", WeatherHarmWatch.ChildrenClause(7, 7));
            Assert.Equal(", 2 of them small children or babies", WeatherHarmWatch.ChildrenClause(5, 2));
        }
    }
}
