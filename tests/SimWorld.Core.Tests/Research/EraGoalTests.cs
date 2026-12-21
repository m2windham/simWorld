using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Letters;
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
    /// Lane L2 (engagement blueprint, goals C1-C4, feedback A, pacing P1): each era condition says what it waits on,
    /// the bar counts a condition by how much of it is done, and the town hears when a condition first moves, is half
    /// done, is met, stands still, and when the world around it moves ahead.
    /// </summary>
    [Collection("GlobalDefs")]
    public class EraGoalTests : ContentTestBase
    {
        public EraGoalTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static EraDef Era(string name) => DefDatabase<EraDef>.GetNamed(name);

        private static ResearchProjectDef Project(string name) => DefDatabase<ResearchProjectDef>.GetNamed(name);

        private static IndustryRecord Record => Find.ResearchManager.Industry;

        private static int Day => GenDate.TicksPerDay;

        /// <summary>A started game with its settlement open, in the first era with its research done, asking
        /// <paramref name="conditions"/> of it. Restores the shipped conditions on dispose.</summary>
        private sealed class FirstEraAsking : IDisposable
        {
            private readonly EraDef first;
            private readonly List<EraCondition> shipped;

            public FirstEraAsking(params EraCondition[] conditions)
            {
                Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "era-goals", subdivisionOverride: 3, soloStart: true,
                    startTile: global::SimWorld.Tests.Content.WrittenOnSite.Of("era-goals"), bandSize: 20);
                Settlement = game.World!.worldObjects.OfType<Settlement>().First();
                Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(Settlement.tile).Outcome);
                first = Era("SticksAndStones");
                shipped = first.conditions;
                first.conditions = conditions.ToList();
                foreach (ResearchProjectDef p in first.Projects) Find.ResearchManager.FinishProject(p);
                Assert.Same(first, Find.ResearchManager.CurrentEra);
            }

            public Settlement Settlement { get; }

            public void Dispose() => first.conditions = shipped;
        }

        private static EraCondition_Made Steel(int count = 50) =>
            new EraCondition_Made { things = new List<ThingDef> { Def("Steel") }, count = count, verb = "made" };

        private static List<Letter> Letters(LetterDef def) =>
            Find.LetterStack.LettersListForReading.Where(l => l.def == def).ToList();

        private static List<string> Chronicle(string category) =>
            Find.Storyteller.Chronicle.Select(e => e.incidentDefName).Where(t => t.StartsWith(category + ":", StringComparison.Ordinal)).ToList();

        /// <summary>Finishes <paramref name="project"/> and everything it stands on.</summary>
        private static void Learn(ResearchProjectDef project)
        {
            if (project.IsFinished) return;
            if (project.prerequisites != null) foreach (ResearchProjectDef p in project.prerequisites) Learn(p);
            if (project.hiddenPrerequisites != null) foreach (ResearchProjectDef p in project.hiddenPrerequisites) Learn(p);
            Find.ResearchManager.FinishProject(project);
        }

        // ---- C1: each condition says what it waits on ----

        [Fact]
        public void An_unmet_condition_names_the_research_it_waits_on_and_none_yet_replaces_a_count_of_nothing()
        {
            using var era = new FirstEraAsking(Steel(), new EraCondition_PoweredDays { days = 60f });
            EraOutlook outlook = GodViewSnapshot.Capture().Era;

            EraConditionLine steel = outlook.Conditions.Single(c => c.Unit == EraConditionUnit.Made);
            Assert.StartsWith("50 steel made: none yet; waits on ", steel.Text);
            Assert.Contains("research", steel.Blocker);
            Assert.Contains(steel.Blocker!, steel.Text);
            Assert.DoesNotContain("0 made", steel.Text);

            EraConditionLine grid = outlook.Conditions.Single(c => c.Unit == EraConditionUnit.PoweredDays);
            Assert.StartsWith("A grid in service for 60 days: none yet; waits on " + Project("Electricity").LabelCap + " research", grid.Text);
            Assert.Matches(@"\((not the research focus|.+ is being studied now)\)$", grid.Blocker);
            // A fact, never an order: the line names what it waits on and does not tell the player to research it.
            Assert.DoesNotContain("research " + Project("Electricity").LabelCap, grid.Text);
        }

        [Fact]
        public void Once_the_research_is_done_the_grid_line_names_the_missing_plant_and_the_lever_that_builds_it()
        {
            using var era = new FirstEraAsking(new EraCondition_PoweredDays { days = 60f });
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading.Where(d =>
                d.GetCompProperties<global::SimWorld.Building.CompProperties_PowerTrader>()?.basePowerConsumption < 0f))
            {
                if (def.researchPrerequisites != null) foreach (ResearchProjectDef p in def.researchPrerequisites) Learn(p);
            }

            EraConditionLine grid = GodViewSnapshot.Capture().Era.Conditions.Single();
            Assert.NotNull(grid.Blocker);
            Assert.StartsWith("no ", grid.Blocker);
            Assert.EndsWith(" stands", grid.Blocker);
            Assert.Contains("can be placed from the town's build menu", grid.Lever);
            Assert.DoesNotContain("waits on", grid.Text);
        }

        [Fact]
        public void Housing_waits_on_the_first_house_plan_and_once_one_is_known_names_only_the_lever()
        {
            using var era = new FirstEraAsking(new EraCondition_Housed { share = 0.5f });
            // The fixture has finished the first era's research, windbreak huts with it; put every plan behind
            // electricity instead, as a band that has not yet learned to raise a windbreak stands.
            var houses = DefDatabase<global::SimWorld.Building.DwellingDef>.AllDefs.ToList();
            var shipped = houses.Select(h => h.researchPrerequisites).ToList();
            try
            {
                foreach (var h in houses) h.researchPrerequisites = new List<ResearchProjectDef> { Project("Electricity") };

                EraConditionLine housed = GodViewSnapshot.Capture().Era.Conditions.Single();
                Assert.StartsWith("no house can be raised yet: the first plan waits on " + Project("Electricity").LabelCap + " research", housed.Blocker);
                Assert.Contains(housed.Blocker!, housed.Text);
            }
            finally
            {
                for (int i = 0; i < houses.Count; i++) houses[i].researchPrerequisites = shipped[i];
            }

            Assert.Null(GodViewSnapshot.Capture().Era.Conditions.Single().Blocker);
        }

        [Fact]
        public void Beats_for_roofs_food_and_people_read_as_news_not_as_a_quoted_label()
        {
            EraDef first = Era("SticksAndStones");
            string roofs = EraGoalWatch.BeatLine(new EraCondition_Housed { share = 0.5f }, 1, 0.06f, "Bramblemarsh", first);
            Assert.StartsWith("The first households move under their own roofs at Bramblemarsh: 6% of the people, of the 50% ", roofs);
            Assert.DoesNotContain("\"", roofs);
            Assert.Contains("days of food in store", EraGoalWatch.BeatLine(new EraCondition_FoodStores { days = 10f }, 4, 12f, "Bramblemarsh", first));
            Assert.StartsWith("Bramblemarsh has grown to 10 people, half the 20 ",
                EraGoalWatch.BeatLine(new EraCondition_Population { count = 20 }, 2, 10f, "Bramblemarsh", first));
        }

        [Fact]
        public void A_met_condition_carries_no_blocker_and_reads_as_before()
        {
            using var era = new FirstEraAsking(Steel(20));
            Record.Notify_Made(Def("Steel"), 25);
            EraConditionLine steel = GodViewSnapshot.Capture().Era.Conditions.Single();
            Assert.True(steel.IsMet);
            Assert.Null(steel.Blocker);
            Assert.Null(steel.Lever);
            Assert.Equal(0, steel.DaysUnchanged);
            Assert.Equal("20 steel made: 25 made", steel.Text);
        }

        // ---- C3: an honest bar ----

        [Fact]
        public void The_bar_counts_a_condition_by_how_much_of_it_is_done_and_one_at_nothing_counts_nothing()
        {
            using var era = new FirstEraAsking(Steel(50));
            EraOutlook nothing = GodViewSnapshot.Capture().Era;
            Assert.Equal(1f, nothing.ResearchProgress);
            // The research part is done and the one ask is at nothing: half the way, not "all but one unit".
            Assert.Equal(0.5f, nothing.Progress, 3);

            Record.Notify_Made(Def("Steel"), 25);
            Assert.Equal(0.75f, GodViewSnapshot.Capture().Era.Progress, 3);

            Record.Notify_Made(Def("Steel"), 100);
            Assert.Equal(1f, GodViewSnapshot.Capture().Era.Progress, 3);
        }

        [Fact]
        public void Research_progress_weighs_each_gate_by_its_points()
        {
            Find.ResearchManager.SetProjectFinishedForSetup(Era("SticksAndStones").SpineProjects[0]);
            EraOutlook era = GodViewSnapshot.Capture().Era;
            IReadOnlyList<ResearchProjectDef> spine = Era("SticksAndStones").SpineProjects;
            float total = spine.Sum(p => p.baseCost * EraPacing.CostFactorFor(p));
            Assert.Equal(spine[0].baseCost * EraPacing.CostFactorFor(spine[0]) / total, era.ResearchProgress, 3);
        }

        // ---- C2 / P1: milestone beats ----

        [Fact]
        public void A_condition_is_marked_when_it_first_moves_when_half_done_and_when_met_and_never_twice()
        {
            using var era = new FirstEraAsking(Steel(50));
            EraGoalWatch watch = Find.God.EraGoals;
            watch.Check(0);
            Assert.Empty(Letters(EraGoalLetterDefOf.EraMilestone));

            // A first move is told at the next day's look, with that day's reading.
            Record.Notify_Made(Def("Steel"), 10);
            watch.Check(Day);
            Assert.Empty(Letters(EraGoalLetterDefOf.EraMilestone));
            watch.Check(2 * Day);
            Letter first = Assert.Single(Letters(EraGoalLetterDefOf.EraMilestone));
            Assert.Contains("The first steel is made at " + era.Settlement.name, first.text);
            Assert.Contains("10 of the 50", first.text);

            watch.Check(3 * Day);
            Assert.Single(Letters(EraGoalLetterDefOf.EraMilestone));

            Record.Notify_Made(Def("Steel"), 20);
            watch.Check(4 * Day);
            watch.Check(5 * Day);
            Assert.Contains("Half the steel", Letters(EraGoalLetterDefOf.EraMilestone)[1].text);

            // Met is told the day it happens.
            Record.Notify_Made(Def("Steel"), 30);
            watch.Check(6 * Day);
            List<Letter> all = Letters(EraGoalLetterDefOf.EraMilestone);
            Assert.Equal(3, all.Count);
            Assert.Contains("ask is met", all[2].text);
            Assert.Equal(3, Chronicle("Milestone").Count);
        }

        [Fact]
        public void An_ask_met_the_same_day_it_passed_half_is_told_once_as_met()
        {
            // Backlog 132, round 4: "halfway, 32%" at dawn and "the ask is met" and a new era by dusk.
            using var era = new FirstEraAsking(Steel(50), new EraCondition_Made { things = new List<ThingDef> { Def("Iron") }, count = 10, verb = "smelted" });
            EraGoalWatch watch = Find.God.EraGoals;
            watch.Check(0);

            Record.Notify_Made(Def("Steel"), 30);
            watch.Check(Day);
            Record.Notify_Made(Def("Steel"), 30);
            watch.Check(Day + GenDate.TicksPerHour * 10);
            watch.Check(2 * Day);

            Assert.DoesNotContain(Letters(EraGoalLetterDefOf.EraMilestone), l => l.text.Contains("alf the steel"));
            Letter met = Assert.Single(Letters(EraGoalLetterDefOf.EraMilestone));
            Assert.Contains("50 steel made", met.text);
            Assert.Single(Chronicle("Milestone"));
        }

        [Fact]
        public void A_beat_held_for_the_next_day_survives_a_save()
        {
            using var era = new FirstEraAsking(Steel(50));
            Find.God.EraGoals.Check(0);
            Record.Notify_Made(Def("Steel"), 5);
            Find.God.EraGoals.Check(Day);
            Assert.Empty(Letters(EraGoalLetterDefOf.EraMilestone));

            string xml = Scribe.SaveToString(Find.God, "god");
            GodManager loaded = Scribe.Load<GodManager>(xml, "god", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Find.God = loaded;

            loaded.EraGoals.Check(2 * Day);
            Assert.Contains("The first steel", Assert.Single(Letters(EraGoalLetterDefOf.EraMilestone)).text);
        }

        [Fact]
        public void Beats_on_the_same_day_fold_into_one_letter_and_what_was_true_at_the_start_is_not_news()
        {
            using var era = new FirstEraAsking(Steel(50), new EraCondition_Made { things = new List<ThingDef> { Def("Iron") }, count = 10, verb = "smelted" },
                new EraCondition_Population { count = 1 });
            EraGoalWatch watch = Find.God.EraGoals;
            watch.Check(0);

            Record.Notify_Made(Def("Steel"), 5);
            Record.Notify_Made(Def("Iron"), 3);
            watch.Check(Day);
            watch.Check(2 * Day);

            Letter letter = Assert.Single(Letters(EraGoalLetterDefOf.EraMilestone));
            Assert.Equal("Milestones at " + era.Settlement.name, letter.label);
            Assert.Contains("steel", letter.text);
            Assert.Contains("iron", letter.text);
            // Population was met the day the era began: not a milestone.
            Assert.DoesNotContain("people", letter.text);
            Assert.Equal(2, Chronicle("Milestone").Count);
        }

        // ---- C2: one stall letter per cause ----

        [Fact]
        public void A_condition_that_stands_still_for_half_a_year_sends_one_letter_naming_its_cause_and_another_only_when_the_cause_changes()
        {
            using var era = new FirstEraAsking(Steel(50));
            EraGoalWatch watch = Find.God.EraGoals;
            watch.Check(0);

            watch.Check((EraGoalWatch.StallDays - 1) * Day);
            Assert.Empty(Letters(EraGoalLetterDefOf.EraStall));

            watch.Check(EraGoalWatch.StallDays * Day);
            Letter stall = Assert.Single(Letters(EraGoalLetterDefOf.EraStall));
            Assert.Contains("Waits on", stall.text);
            Assert.Contains("for " + EraGoalWatch.StallDays + " days", stall.text);
            Assert.Single(Chronicle("Stalled"));

            // The same cause, checked again and again within the year: no second letter.
            int lastQuiet = EraGoalWatch.StallDays + EraGoalWatch.StallRetellDays - 1;
            for (int d = EraGoalWatch.StallDays + 1; d < lastQuiet; d++) watch.Check(d * Day);
            Assert.Single(Letters(EraGoalLetterDefOf.EraStall));

            // A change of research focus alone is not a new cause.
            ResearchProjectDef any = DefDatabase<ResearchProjectDef>.AllDefsListForReading.First(p => p.CanStartNow);
            GodCommands.SetResearchProject(any.defName);
            watch.Check(lastQuiet * Day);
            Assert.Single(Letters(EraGoalLetterDefOf.EraStall));

            // The research it waited on is learned: what stops it now is something else, and that is news.
            foreach (ResearchProjectDef r in SteelResearch()) Learn(r);
            watch.Check(lastQuiet * Day + Day);
            Assert.Equal(2, Letters(EraGoalLetterDefOf.EraStall).Count);
            Assert.DoesNotContain("Waits on", Letters(EraGoalLetterDefOf.EraStall)[1].text);
        }

        /// <summary>A stall that lasts, for the same reason, is told again once a year, not once and then never (round 6
        /// review, trader seed 101: one letter on day 213, then 200 silent days while the age stood still).</summary>
        [Fact]
        public void A_stall_that_lasts_for_the_same_reason_is_told_again_once_a_year()
        {
            using var era = new FirstEraAsking(Steel(50));
            EraGoalWatch watch = Find.God.EraGoals;
            watch.Check(0);
            int told = EraGoalWatch.StallDays;
            for (int d = 1; d < told + EraGoalWatch.StallRetellDays; d++) watch.Check(d * Day);
            Letter first = Assert.Single(Letters(EraGoalLetterDefOf.EraStall));

            watch.Check((told + EraGoalWatch.StallRetellDays) * Day);
            List<Letter> both = Letters(EraGoalLetterDefOf.EraStall);
            Assert.Equal(2, both.Count);
            Assert.Equal(first.label, both[1].label);
            Assert.Contains("for " + (told + EraGoalWatch.StallRetellDays) + " days", both[1].text);
        }

        /// <summary>The research of every recipe that makes steel, and of its benches.</summary>
        private static IEnumerable<ResearchProjectDef> SteelResearch()
        {
            foreach (global::SimWorld.Crafting.RecipeDef r in DefDatabase<global::SimWorld.Crafting.RecipeDef>.AllDefsListForReading)
            {
                if (r.products == null || !r.products.Any(p => p.thingDef == Def("Steel"))) continue;
                if (r.researchPrerequisites != null) foreach (ResearchProjectDef p in r.researchPrerequisites) yield return p;
                foreach (ThingDef bench in r.AllRecipeUsers)
                {
                    if (bench.researchPrerequisites != null) foreach (ResearchProjectDef p in bench.researchPrerequisites) yield return p;
                }
            }
        }

        [Fact]
        public void Days_unchanged_reach_the_view_and_a_season_of_stillness_is_named_in_the_line()
        {
            using var era = new FirstEraAsking(Steel(50));
            Record.Notify_Made(Def("Steel"), 5);
            Find.God.EraGoals.Check(0);
            Find.TickManager.DebugSetTicksGame(20 * Day);
            Find.God.EraGoals.Check(20 * Day);

            EraConditionLine line = GodViewSnapshot.Capture().Era.Conditions.Single();
            Assert.Equal(20, line.DaysUnchanged);
            Assert.Contains("5 made so far, unchanged for 20 days", line.Text);
        }

        // ---- save and load ----

        [Fact]
        public void The_watch_round_trips_with_the_god_and_a_stall_already_told_is_not_told_again_after_a_load()
        {
            using var era = new FirstEraAsking(Steel(50));
            Find.God.EraGoals.Check(0);
            Record.Notify_Made(Def("Steel"), 5);
            Find.God.EraGoals.Check(Day);
            Find.God.EraGoals.Check(40 * Day);
            Assert.Single(Letters(EraGoalLetterDefOf.EraStall));
            Assert.Single(Letters(EraGoalLetterDefOf.EraMilestone));

            string xml = Scribe.SaveToString(Find.God, "god");
            GodManager loaded = Scribe.Load<GodManager>(xml, "god", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Find.God = loaded;

            Find.TickManager.DebugSetTicksGame(41 * Day);
            Assert.Equal(40, loaded.EraGoals.DaysUnchanged(Era("SticksAndStones"), 0));
            loaded.EraGoals.Check(41 * Day);
            Assert.Single(Letters(EraGoalLetterDefOf.EraStall));
            Assert.Single(Letters(EraGoalLetterDefOf.EraMilestone));

            // A save from before the watch loads with an empty one.
            string legacy = System.Text.RegularExpressions.Regex.Replace(xml, @"\s*<eraGoals>.*</eraGoals>", "",
                System.Text.RegularExpressions.RegexOptions.Singleline);
            Assert.DoesNotContain("<eraGoals>", legacy);
            GodManager old = Scribe.Load<GodManager>(legacy, "god", out IReadOnlyList<string> legacyErrors);
            Assert.Empty(legacyErrors);
            Assert.NotNull(old.EraGoals);
            Assert.Equal(0, old.EraGoals.DaysUnchanged(Era("SticksAndStones"), 0));
        }

        // ---- C4: rival-race notices ----

        [Fact]
        public void Word_comes_when_the_world_enters_an_age_the_town_has_not_reached_once_per_age()
        {
            using var era = new FirstEraAsking(Steel(50));
            var notice = new RivalEraNotice();
            notice.Check();
            Assert.Empty(Chronicle("Rivals"));

            // The world enters the Bronze age while the town is still in its first era.
            Find.TickManager.DebugSetTicksGame((int)(FactionAdvancement.DayReached(Era("Bronze")) * Day) + 1);
            notice.Check();
            notice.Check();
            Assert.Single(Chronicle("Rivals"));
            // Before the town's first era turn the word goes to the chronicle only.
            Assert.Empty(Letters(EraGoalLetterDefOf.RivalEraNews));
        }

        [Fact]
        public void After_its_first_era_turn_the_town_gets_the_news_as_a_letter_that_names_what_it_costs_now()
        {
            using var era = new FirstEraAsking(Steel(50));
            var notice = new RivalEraNotice();
            notice.Check();
            // Turn the town into its second era, then let the world run two ages past it.
            Record.Notify_Made(Def("Steel"), 50);
            Assert.True(Find.ResearchManager.TryAdvanceEra(), "fixture: the town turns its first era");
            Assert.True(Find.God.LastEraTurnTick >= 0, "fixture: the town has turned an era");
            notice.Check();
            Find.TickManager.DebugSetTicksGame((int)(FactionAdvancement.DayReached(Era("Classical")) * Day) + 1);
            notice.Check();

            Letter news = Assert.Single(Letters(EraGoalLetterDefOf.RivalEraNews));
            Assert.Contains(era.Settlement.name, news.text);
            Assert.Contains("cost less", news.text);
        }

        [Fact]
        public void The_watch_and_the_notice_round_trip_on_their_own()
        {
            using var era = new FirstEraAsking(Steel(50));
            var notice = new RivalEraNotice();
            notice.Check();
            string xml = Scribe.SaveToString(notice, "rivals");
            RivalEraNotice loaded = Scribe.Load<RivalEraNotice>(xml, "rivals", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(xml, Scribe.SaveToString(loaded, "rivals"));

            Find.God.EraGoals.Check(0);
            string watchXml = Scribe.SaveToString(Find.God.EraGoals, "eraGoals");
            EraGoalWatch watch = Scribe.Load<EraGoalWatch>(watchXml, "eraGoals", out IReadOnlyList<string> watchErrors);
            Assert.Empty(watchErrors);
            Assert.Equal(watchXml, Scribe.SaveToString(watch, "eraGoals"));
        }
    }
}
