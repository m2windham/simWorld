using System.Collections.Generic;
using System.Linq;

using SimWorld.God.View;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

using EraDef = global::SimWorld.Research.EraDef;
using EraPacing = global::SimWorld.Research.EraPacing;
using ResearchAgenda = global::SimWorld.Research.ResearchAgenda;
using ResearchManager = global::SimWorld.Research.ResearchManager;
using ResearchPickTuning = global::SimWorld.Research.ResearchPickTuning;
using ResearchProjectDef = global::SimWorld.Research.ResearchProjectDef;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// Lane L7, onboarding C1: the research pick is asked only when it matters. A playtest opened the pick window
    /// for every project of the first age, several a day, each one a question about a choice that would be
    /// overtaken before the player read it. It now opens on an era turn, or when the next project will take
    /// <see cref="ResearchPickTuning.MinDaysWorthAPick"/> days or more at the pace the scholars are keeping.
    /// </summary>
    public class ResearchPickGateTests : ContentTestBase
    {
        public ResearchPickGateTests(CoreContentFixture content) : base(content)
        {
            Find.ResearchManager = new ResearchManager();
        }

        private static ResearchManager Manager => Find.ResearchManager;

        private static bool PickOpen => Manager.PickOpenUntilTick > Find.TickManager.TicksGame;

        /// <summary>When the window the first finish opened closes.</summary>
        private static int firstWindowEnd;

        /// <summary>Finishes the first project with no pace yet, then studies the next one over <paramref name="days"/>
        /// days, and returns the project that follows it.</summary>
        private static ResearchProjectDef StudyNextOver(float days)
        {
            Manager.FinishProject(ResearchAgenda.EnsureProject()!);
            firstWindowEnd = Manager.PickOpenUntilTick;
            ResearchProjectDef current = ResearchAgenda.EnsureProject()!;
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)(days * GenDate.TicksPerDay));
            float left = current.baseCost * current.CostFactor(Manager.ResearcherTechLevel);
            for (int i = 0; i < 100 && !Manager.IsFinished(current); i++) Manager.ResearchPerformed(left / 20f, null);
            Assert.True(Manager.IsFinished(current));
            return ResearchAgenda.NextProject()!;
        }

        [Fact]
        public void The_view_shows_the_days_a_project_will_take_and_what_the_town_really_pays()
        {
            // Onboarding blueprint F2: the tree's number is not the town's price, so the view carries both the
            // priced points and, once the town has a pace, the days.
            ResearchProjectDef first = ResearchAgenda.EnsureProject()!;
            GodViewSnapshot before = GodViewSnapshot.Capture(Find.TickManager.TicksGame);
            ResearchProjectOption fresh = before.Research.Projects.Single(p => p.DefName == first.defName);
            Assert.Null(fresh.DaysLeft);
            Assert.Null(fresh.DaysLeftText);
            Assert.Equal(first.baseCost * first.CostFactor(Manager.ResearcherTechLevel), fresh.PricedCost, 3);
            Assert.True(fresh.PricedCost >= fresh.Cost);

            ResearchProjectDef next = StudyNextOver(10f);
            GodViewSnapshot after = GodViewSnapshot.Capture(Find.TickManager.TicksGame);
            ResearchProjectOption shown = after.Research.Projects.Single(p => p.DefName == next.defName);
            Assert.NotNull(shown.DaysLeft);
            Assert.Equal(Manager.DaysToResearch(next), shown.DaysLeft!.Value, 3);
            Assert.False(string.IsNullOrEmpty(shown.DaysLeftText));
            Assert.All(after.Research.Projects.Where(p => p.IsFinished), p => Assert.Null(p.DaysLeft));
        }

        [Fact]
        public void The_view_marks_what_the_way_into_the_next_age_goes_through()
        {
            EraDef? frontier = EraPacing.FrontierEra();
            Assert.NotNull(frontier);
            HashSet<ResearchProjectDef> gate = ResearchAgenda.GateWork(frontier);
            Assert.NotEmpty(gate);
            GodViewSnapshot view = GodViewSnapshot.Capture(Find.TickManager.TicksGame);
            foreach (ResearchProjectOption p in view.Research.Projects)
            {
                bool inGate = gate.Any(g => g.defName == p.DefName);
                Assert.Equal(inGate, p.OnWayToNextAge);
                if (p.IsFinished) Assert.False(p.AgeWaitsOn);
            }
        }

        [Fact]
        public void With_no_pace_yet_the_first_finish_still_asks()
        {
            Manager.FinishProject(ResearchAgenda.EnsureProject()!);
            Assert.True(PickOpen);
        }

        [Fact]
        public void A_project_the_scholars_will_finish_within_a_day_or_so_is_not_asked_about()
        {
            ResearchProjectDef next = StudyNextOver(0.1f);
            Assert.True(Manager.DaysToResearch(next) < ResearchPickTuning.MinDaysWorthAPick, $"{next.defName}: {Manager.DaysToResearch(next)} days.");
            Assert.Equal(firstWindowEnd, Manager.PickOpenUntilTick);
        }

        [Fact]
        public void A_project_that_will_take_days_is_asked_about()
        {
            ResearchProjectDef next = StudyNextOver(10f);
            Assert.True(Manager.DaysToResearch(next) >= ResearchPickTuning.MinDaysWorthAPick, $"{next.defName}: {Manager.DaysToResearch(next)} days.");
            Assert.True(PickOpen);
            Assert.True(Manager.PickOpenUntilTick > firstWindowEnd);
        }

        [Fact]
        public void The_pick_question_says_how_long_the_scholars_choice_takes_and_whether_the_age_needs_it()
        {
            // Onboarding blueprint C6: "Pit dwellings: about 1 day; needed to leave this age", on the chip itself.
            StudyNextOver(10f);
            GodViewSnapshot view = GodViewSnapshot.Capture(Find.TickManager.TicksGame);
            Assert.True(view.Research.AwaitingResearchPick);
            ResearchProjectOption chosen = view.Research.Projects.Single(p => p.DefName == view.Research.SuggestedProjectDefName);
            Assert.NotNull(chosen.DaysLeftText);

            PendingDecisionView row = view.PendingDecisions.Single(d => d.Kind == DecisionKind.Research);
            Assert.Contains(chosen.Label + ", about " + chosen.DaysLeftText, row.Summary);
            Assert.Equal(chosen.AgeWaitsOn, row.Summary.Contains("the age waits on it"));
            Assert.Equal(!chosen.AgeWaitsOn && chosen.OnWayToNextAge, row.Summary.Contains("it leads to the next age"));
            Assert.EndsWith("Pick another to change course.", row.Summary);
        }

        [Fact]
        public void The_pace_survives_a_save()
        {
            ResearchProjectDef next = StudyNextOver(3f);
            float before = Manager.DaysToResearch(next);

            ResearchManager read = Scribe.Load<ResearchManager>(Scribe.SaveToString(Manager, "research"), "research");
            Find.ResearchManager = read;

            Assert.Equal(before, read.DaysToResearch(next), 3);
        }
    }
}
