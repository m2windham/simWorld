using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Thoughts;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Backlog 93: "Visitors and eclipses fire and do nothing." Both used to run
    /// <see cref="IncidentWorker_Placeholder"/>: a chronicle line over a day on which nothing happened. These pin
    /// that each now changes something a player can see, and that the letter says what.
    /// </summary>
    [Collection("GlobalDefs")]
    public class EclipseAndVisitorsTests : ContentTestBase
    {
        public EclipseAndVisitorsTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            Find.ResearchManager = new ResearchManager();
            NameUseChecker.Clear();
        }

        private static IncidentDef Eclipse => DefDatabase<IncidentDef>.GetNamed("Eclipse");

        private static IncidentDef Visitors => DefDatabase<IncidentDef>.GetNamed("VisitorGroup");

        private Faction Home()
        {
            var home = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Home", "F_Home");
            Find.FactionManager.Add(home);
            return home;
        }

        private static Faction Neighbour(string name)
        {
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), name, "F_" + name);
            Find.FactionManager.Add(f);
            return f;
        }

        private Settlement Town(Faction? home, int citizens = 4)
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, home, "Hearth", 0);
            for (int i = 0; i < citizens; i++) settlement.AddCitizen(NewHuman("Resident" + i));
            return settlement;
        }

        private static IncidentParms Onto(Settlement settlement)
        {
            var civ = new CivilizationTarget();
            civ.SetSettlements(new[] { settlement });
            return new IncidentParms { target = civ, forced = true };
        }

        private static bool Carries(Pawn pawn, ThoughtDef def) =>
            pawn.needs!.mood!.thoughts.memories.Memories.Any(m => m.def == def);

        private static float Mood(ThoughtDef def) => def.stages[0].baseMoodEffect;

        // ---- the eclipse ----

        [Fact]
        public void Before_astronomy_an_eclipse_frightens_everyone_and_the_letter_names_the_study_that_would_have_warned_them()
        {
            Settlement town = Town(Home());
            Assert.False(Find.ResearchManager.IsFinished(SignsDefOf.Astronomy));

            Assert.True(Eclipse.Worker.TryExecute(Onto(town)));

            Assert.All(town.Citizens, p => Assert.True(Carries(p, SignsDefOf.EclipseDread)));
            Assert.True(Mood(SignsDefOf.EclipseDread) < 0f);
            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading);
            Assert.Equal(IncidentWorker_Eclipse.DreadLabel, letter.label);
            Assert.Contains("Hearth", letter.text);
            Assert.Contains(SignsDefOf.Astronomy.label!, letter.text);
            Assert.Same(LetterDefOf.NegativeEvent, letter.def);
        }

        [Fact]
        public void After_astronomy_a_foretold_eclipse_is_a_point_of_pride()
        {
            Settlement town = Town(Home());
            Find.ResearchManager.SetProjectFinishedForSetup(SignsDefOf.Astronomy);

            Assert.True(Eclipse.Worker.TryExecute(Onto(town)));

            Assert.All(town.Citizens, p =>
            {
                Assert.True(Carries(p, SignsDefOf.EclipseForetold));
                Assert.False(Carries(p, SignsDefOf.EclipseDread));
            });
            Assert.True(Mood(SignsDefOf.EclipseForetold) > 0f);
            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading);
            Assert.Equal(IncidentWorker_Eclipse.ForetoldLabel, letter.label);
            Assert.Same(LetterDefOf.PositiveEvent, letter.def);
        }

        [Fact]
        public void An_eclipse_is_felt_for_about_a_day_and_small()
        {
            foreach (ThoughtDef def in new[] { SignsDefOf.EclipseDread, SignsDefOf.EclipseForetold })
            {
                Assert.InRange(def.durationDays, 0.5f, 2f);
                Assert.InRange(System.Math.Abs(Mood(def)), 1f, 6f);
            }
        }

        [Fact]
        public void With_nobody_to_see_it_an_eclipse_does_not_fire()
        {
            Settlement empty = Town(Home(), citizens: 0);
            Assert.False(Eclipse.Worker.CanFireNow(Onto(empty)));
            Assert.False(Eclipse.Worker.TryExecute(Onto(empty)));
            Assert.Empty(Find.LetterStack.LettersListForReading);
        }

        // ---- the visitors ----

        [Fact]
        public void Visitors_who_know_our_study_move_it_on_and_leave_goodwill_and_a_letter_naming_both()
        {
            Faction home = Home();
            Faction guests = Neighbour("Riverfolk");
            Settlement town = Town(home);
            ResearchProjectDef study = ResearchProjectDefOf.Fire;
            Find.ResearchManager.SetProjectByPlayer(study);
            Assert.True(IncidentWorker_VisitorGroup.Knows(guests, study));
            int goodwillBefore = home.GoodwillWith(guests);

            Assert.True(Visitors.Worker.TryExecute(Onto(town)));

            Assert.True(Find.ResearchManager.GetProgress(study) > 0f, "the visit should have moved the study on");
            Assert.True(home.GoodwillWith(guests) > goodwillBefore);
            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading);
            Assert.Contains("Riverfolk", letter.label);
            Assert.Contains("Hearth", letter.text);
            Assert.Contains(study.label!, letter.text);
            Assert.Contains("goodwill", letter.text);
        }

        [Fact]
        public void Visitors_who_do_not_know_our_study_teach_nothing_and_say_so()
        {
            Faction home = Home();
            Faction guests = Neighbour("Riverfolk");
            Settlement town = Town(home);
            ResearchProjectDef beyond = SignsDefOf.Astronomy;
            Find.ResearchManager.SetProjectByPlayer(beyond);
            Assert.False(IncidentWorker_VisitorGroup.Knows(guests, beyond));

            Assert.True(Visitors.Worker.TryExecute(Onto(town)));

            Assert.Equal(0f, Find.ResearchManager.GetProgress(beyond));
            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading);
            Assert.Contains("never heard of " + beyond.label, letter.text);
        }

        [Fact]
        public void No_visitors_come_from_a_people_hostile_to_us_or_at_war_with_us()
        {
            Faction home = Home();
            Faction hostile = Neighbour("Ashfolk");
            Faction atWar = Neighbour("Spearfolk");
            Faction friendly = Neighbour("Riverfolk");
            home.SetRelationDirect(hostile, FactionRelationKind.Hostile, -100);
            hostile.SetRelationDirect(home, FactionRelationKind.Hostile, -100);
            home.DeclareWar(atWar);

            var candidates = IncidentWorker_VisitorGroup.Candidates();
            Assert.DoesNotContain(hostile, candidates);
            Assert.DoesNotContain(atWar, candidates);
            Assert.Contains(friendly, candidates);

            Settlement town = Town(home);
            for (int i = 0; i < 6; i++)
            {
                Find.TickManager.DebugSetTicksGame(i * 7919);
                Assert.True(Visitors.Worker.TryExecute(Onto(town)));
                Assert.Same(friendly, ((IncidentWorker_VisitorGroup)Visitors.Worker).LastFaction);
            }
        }

        [Fact]
        public void With_nobody_who_could_come_the_visit_does_not_fire()
        {
            Faction home = Home();
            Faction hostile = Neighbour("Ashfolk");
            home.SetRelationDirect(hostile, FactionRelationKind.Hostile, -100);
            hostile.SetRelationDirect(home, FactionRelationKind.Hostile, -100);
            Settlement town = Town(home);

            Assert.False(Visitors.Worker.CanFireNow(Onto(town)));
            Assert.False(Visitors.Worker.TryExecute(Onto(town)));
            Assert.Empty(Find.LetterStack.LettersListForReading);
        }

        [Fact]
        public void The_same_tick_brings_the_same_guests()
        {
            Faction home = Home();
            Neighbour("Riverfolk");
            Neighbour("Hillfolk");
            Neighbour("Marshfolk");
            Settlement town = Town(home);
            Find.TickManager.DebugSetTicksGame(123457);

            Assert.True(Visitors.Worker.TryExecute(Onto(town)));
            Faction? first = ((IncidentWorker_VisitorGroup)Visitors.Worker).LastFaction;
            Assert.True(Visitors.Worker.TryExecute(Onto(town)));
            Assert.Same(first, ((IncidentWorker_VisitorGroup)Visitors.Worker).LastFaction);
        }

        [Fact]
        public void A_visit_draws_nothing_from_the_ambient_stream()
        {
            Faction home = Home();
            Neighbour("Riverfolk");
            Settlement town = Town(home);
            int expected = new RandomStream(4242).Int;
            Rand.Current = new RandomStream(4242);

            Assert.True(Visitors.Worker.TryExecute(Onto(town)));

            Assert.Equal(expected, Rand.Current.Int);
        }
    }
}
