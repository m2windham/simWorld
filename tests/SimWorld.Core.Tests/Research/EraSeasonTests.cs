using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// Backlog items 99 and 111: a town lives a season in every age before the next opens, its scholars run at
    /// most one age ahead of the age it lives in except for the research its own age waits on, and the letters say
    /// which age the town is in when the learning of another is done.
    /// </summary>
    [Collection("GlobalDefs")]
    public class EraSeasonTests : ContentTestBase
    {
        public EraSeasonTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static EraDef Era(string name) => DefDatabase<EraDef>.GetNamed(name);

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static int Day => GenDate.TicksPerDay;

        /// <summary>An ask no town can meet in a test: it holds an era's gate shut.</summary>
        private static EraCondition_Made Steel(int count = 50) =>
            new EraCondition_Made { things = new List<ThingDef> { Def("Steel") }, count = count, verb = "made" };

        /// <summary>A started game with its settlement open, every era's conditions replaced by
        /// <paramref name="asks"/> (the shipped ones come back on dispose), in the first era.</summary>
        private sealed class Town : IDisposable
        {
            private readonly Dictionary<EraDef, List<EraCondition>> shipped = new Dictionary<EraDef, List<EraCondition>>();

            public Town(string seed)
            {
                Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
                Settlement = game.World!.worldObjects.OfType<Settlement>().First();
                Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(Settlement.tile).Outcome);
                Assert.True(EraConditionContext.Now().Measurable);
            }

            public Settlement Settlement { get; }

            /// <summary>Gives <paramref name="era"/> these conditions until dispose.</summary>
            public void Ask(EraDef era, params EraCondition[] conditions)
            {
                if (!shipped.ContainsKey(era)) shipped[era] = era.conditions;
                era.conditions = conditions.ToList();
            }

            public void Dispose()
            {
                foreach (KeyValuePair<EraDef, List<EraCondition>> pair in shipped) pair.Key.conditions = pair.Value;
            }
        }

        private static void Learn(ResearchProjectDef project)
        {
            if (project.IsFinished) return;
            if (project.prerequisites != null) foreach (ResearchProjectDef p in project.prerequisites) Learn(p);
            if (project.hiddenPrerequisites != null) foreach (ResearchProjectDef p in project.hiddenPrerequisites) Learn(p);
            Find.ResearchManager.FinishProject(project);
        }

        private static void LearnAll(EraDef era)
        {
            foreach (ResearchProjectDef p in era.Projects) Learn(p);
        }

        /// <summary>Into the Agrarian age by a turn, with every era from there on asking nothing.</summary>
        private static void TurnIntoAgrarian(Town town)
        {
            town.Ask(Era("SticksAndStones"), Steel());
            LearnAll(Era("SticksAndStones"));
            Assert.Same(Era("SticksAndStones"), Find.ResearchManager.CurrentEra);
            town.Ask(Era("SticksAndStones"));
            town.Ask(Era("Agrarian"));
            town.Ask(Era("Bronze"));
            Assert.True(Find.ResearchManager.TryAdvanceEra());
            Assert.Same(Era("Agrarian"), Find.ResearchManager.CurrentEra);
        }

        // ---- a season in every age (items 99, 111) ----

        [Fact]
        public void A_town_lives_most_of_each_ages_length_in_it_and_never_less_than_a_season()
        {
            // Dec 19 (Doug: "slow the ages"): a town that followed the age's card crossed the Bronze age in 43 of its
            // 90 days and reached the last age 157 days early; a town left to itself took 69 or more of the 90.
            foreach (EraDef era in DefDatabase<EraDef>.AllDefsListForReading.Where(e => e.intendedYears > 0f))
            {
                int dwell = ResearchManager.DwellDaysFor(era);
                float intended = era.intendedYears * GenDate.DaysPerYear;
                Assert.True(dwell >= ResearchManager.EraDwellDays, era.defName + " holds a town less than a season.");
                Assert.True(dwell <= intended, era.defName + " holds a town longer than the age is written to last.");
                if (intended >= 4 * ResearchManager.EraDwellDays) Assert.InRange(dwell, intended / 2f, intended);
            }
            Assert.Equal(ResearchManager.EraDwellDays, ResearchManager.DwellDaysFor(null));
            Assert.True(ResearchManager.DwellDaysFor(Era("Bronze")) > ResearchManager.DwellDaysFor(Era("Agrarian")));
        }

        [Fact]
        public void A_town_lives_a_season_in_an_age_before_the_next_opens_even_with_its_gate_open()
        {
            using var town = new Town("era-season");
            ResearchManager research = Find.ResearchManager;
            int entered = Find.TickManager.TicksGame;
            TurnIntoAgrarian(town);
            Assert.Equal(entered, research.EraEnteredTick);
            Assert.Equal(entered + ResearchManager.DwellDaysFor(Era("Agrarian")) * Day, research.EraDwellEndsTick);

            // The Agrarian gate opens the same day: every project learned, nothing asked. The town stays.
            LearnAll(Era("Agrarian"));
            Assert.True(Era("Agrarian").IsComplete);
            Assert.False(research.TryAdvanceEra());
            Assert.Same(Era("Agrarian"), research.CurrentEra);

            // A day short of the season, still held; on the day it ends, the age turns, once.
            Find.TickManager.DebugSetTicksGame(research.EraDwellEndsTick - Day);
            Assert.False(research.TryAdvanceEra());
            Find.TickManager.DebugSetTicksGame(research.EraDwellEndsTick);
            var reached = new List<EraDef>();
            research.EraReached += (from, to) => reached.Add(to);
            Assert.True(research.TryAdvanceEra());
            Assert.Equal(new[] { Era("Bronze") }, reached);
        }

        [Fact]
        public void One_turn_crosses_one_age_however_much_learning_the_town_has_in_hand()
        {
            using var town = new Town("era-season-one");
            ResearchManager research = Find.ResearchManager;
            town.Ask(Era("SticksAndStones"), Steel());
            LearnAll(Era("SticksAndStones"));
            LearnAll(Era("Agrarian"));
            LearnAll(Era("Bronze"));
            town.Ask(Era("SticksAndStones"));
            town.Ask(Era("Agrarian"));
            town.Ask(Era("Bronze"));

            var reached = new List<EraDef>();
            research.EraReached += (from, to) => reached.Add(to);
            Assert.True(research.TryAdvanceEra());
            Assert.Equal(new[] { Era("Agrarian") }, reached);
        }

        [Fact]
        public void The_era_a_game_starts_in_is_not_held_for_a_season()
        {
            using var town = new Town("era-season-start");
            town.Ask(Era("SticksAndStones"));
            Assert.Equal(-1, Find.ResearchManager.EraEnteredTick);
            LearnAll(Era("SticksAndStones"));
            Assert.Same(Era("Agrarian"), Find.ResearchManager.CurrentEra);
        }

        [Fact]
        public void A_world_with_no_town_to_live_in_is_not_held()
        {
            var manager = new ResearchManager();
            Find.ResearchManager = manager;
            Assert.False(EraConditionContext.Now().Measurable);
            foreach (string era in new[] { "SticksAndStones", "Agrarian", "Bronze" })
            {
                foreach (ResearchProjectDef p in Era(era).Projects) manager.FinishProject(p);
            }
            Assert.Same(Era("Classical"), manager.CurrentEra);
        }

        [Fact]
        public void The_day_an_age_was_entered_round_trips_and_an_old_save_is_not_held()
        {
            using var town = new Town("era-season-save");
            TurnIntoAgrarian(town);
            ResearchManager manager = Find.ResearchManager;
            int entered = manager.EraEnteredTick;
            Assert.True(entered >= 0);

            string xml = Scribe.SaveToString(manager, "research");
            ResearchManager loaded = Scribe.Load<ResearchManager>(xml, "research", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(entered, loaded.EraEnteredTick);
            Assert.Equal(manager.EraDwellEndsTick, loaded.EraDwellEndsTick);

            string legacy = System.Text.RegularExpressions.Regex.Replace(xml, @"\s*<eraEnteredTick>[^<]*</eraEnteredTick>", "");
            Assert.DoesNotContain("eraEnteredTick", legacy);
            ResearchManager old = Scribe.Load<ResearchManager>(legacy, "research", out IReadOnlyList<string> legacyErrors);
            Assert.Empty(legacyErrors);
            Assert.Equal(-1, old.EraEnteredTick);
            Assert.Equal(-1, old.EraDwellEndsTick);
        }

        // ---- the scholars run one age ahead, not two (item 99) ----

        [Fact]
        public void A_stalled_town_studies_the_next_age_but_not_the_one_after_it()
        {
            using var town = new Town("era-season-cap");
            town.Ask(Era("SticksAndStones"), new EraCondition_Housed { share = 1f });
            LearnAll(Era("SticksAndStones"));
            LearnAll(Era("Agrarian"));
            Assert.Same(Era("SticksAndStones"), Find.ResearchManager.CurrentEra);
            Assert.Same(Era("Agrarian"), EraPacing.AgendaFrontier());
            Assert.True(EraPacing.FrontierEra()!.order > Era("Agrarian").order);

            for (int i = 0; i < 200; i++)
            {
                ResearchProjectDef? next = ResearchAgenda.NextProject();
                if (next == null) break;
                Assert.True(next.era == null || next.era.order <= Era("Agrarian").order,
                    next.defName + " (" + next.era?.defName + ") was picked by a town still in Sticks and stones.");
                Find.ResearchManager.FinishProject(next);
            }
            Assert.False(Era("Bronze").IsComplete);
        }

        [Fact]
        public void The_players_own_pick_is_never_held_back_by_the_cap()
        {
            using var town = new Town("era-season-pick");
            town.Ask(Era("SticksAndStones"), Steel());
            LearnAll(Era("SticksAndStones"));
            LearnAll(Era("Agrarian"));
            ResearchProjectDef bronze = Era("Bronze").Projects.First(p => p.CanStartNow);
            Find.ResearchManager.SetProjectByPlayer(bronze);
            Assert.Same(bronze, ResearchAgenda.EnsureProject());
        }

        // ---- the letters (items 99, 111) ----

        [Fact]
        public void Learning_an_age_ahead_says_the_town_still_lives_in_its_own()
        {
            using var town = new Town("era-season-letter");
            town.Ask(Era("SticksAndStones"), Steel());
            LearnAll(Era("SticksAndStones"));
            LearnAll(Era("Agrarian"));
            Assert.Same(Era("SticksAndStones"), Find.ResearchManager.CurrentEra);

            string line = ResearchFinishedLetter.EraLine(Era("Agrarian"));
            Assert.StartsWith("That completes the learning of the Agrarian age, though the town still lives in the Sticks and stones age", line);
        }

        [Fact]
        public void Learning_that_completes_an_age_whose_season_is_not_yet_lived_names_the_day_the_next_opens()
        {
            using var town = new Town("era-season-letter-day");
            TurnIntoAgrarian(town);
            LearnAll(Era("Agrarian"));
            ResearchManager research = Find.ResearchManager;
            string day = (GenDate.DaysPassedAt(research.EraDwellEndsTick) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

            string line = ResearchFinishedLetter.EraLine(Era("Agrarian"));
            Assert.Contains("That completes the learning of the Agrarian age.", line);
            string lived = ResearchManager.DwellDaysFor(Era("Agrarian")).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.Contains("The Bronze age opens on day " + day + ", once the town has lived " + lived + " days in this one.", line);

            // Once the season is lived, the line says nothing of it.
            Find.TickManager.DebugSetTicksGame(research.EraDwellEndsTick);
            Assert.Equal("", EraGoalWatch.SeasonLine(Era("Agrarian")));
        }

        [Fact]
        public void The_ask_that_opens_a_gate_is_told_before_the_new_age_is()
        {
            using var town = new Town("era-season-order");
            town.Ask(Era("SticksAndStones"), Steel());
            LearnAll(Era("SticksAndStones"));
            Find.God.EraGoals.Check(Find.TickManager.TicksGame);
            int before = Find.Storyteller.Chronicle.Count;

            town.Ask(Era("SticksAndStones"), Steel(count: 1));
            Find.ResearchManager.Industry.Notify_Made(Def("Steel"), 1);
            Assert.True(Find.ResearchManager.TryAdvanceEra());

            List<string> lines = Find.Storyteller.Chronicle.Skip(before).Select(e => e.incidentDefName).ToList();
            int milestone = lines.FindIndex(l => l.StartsWith("Milestone:", StringComparison.Ordinal) && l.Contains("steel"));
            int era = lines.FindIndex(l => l.StartsWith("Era reached:", StringComparison.Ordinal));
            Assert.True(milestone >= 0, "no milestone line: " + string.Join(" | ", lines));
            Assert.True(era > milestone, "the era line came first: " + string.Join(" | ", lines));
        }

        // ---- research the age waits on stays open ----

        [Fact]
        public void The_research_an_age_waits_on_is_never_held_back_by_the_cap()
        {
            using var town = new Town("era-season-asks");
            var steel = Steel();
            town.Ask(Era("SticksAndStones"), steel);
            LearnAll(Era("SticksAndStones"));
            LearnAll(Era("Agrarian"));
            Assert.Same(Era("SticksAndStones"), Find.ResearchManager.CurrentEra);

            IReadOnlyList<ResearchProjectDef> route = EraConditionBlockers.ResearchWaitedOn(steel, EraConditionContext.Now());
            Assert.NotEmpty(route);
            HashSet<ResearchProjectDef> asks = ResearchAgenda.AsksOfTheAge();
            Assert.True(asks.SetEquals(route));

            // Steel lies ages past the town's, where the agenda otherwise does not go, and with the rest of the
            // shelf learned it still works its way there: every pick until the route is done is on it.
            Assert.Same(Era("Agrarian"), EraPacing.AgendaFrontier());
            for (int i = 0; i < 100 && route.Any(p => !p.IsFinished); i++)
            {
                ResearchProjectDef? next = ResearchAgenda.NextProject();
                Assert.NotNull(next);
                Assert.Contains(next!, route);
                Find.ResearchManager.FinishProject(next!);
            }
            Assert.All(route, p => Assert.True(p.IsFinished, p.defName + " is still unlearned."));
            Assert.Contains(route, p => p.era != null && p.era.order > Era("Agrarian").order);
        }
    }
}
