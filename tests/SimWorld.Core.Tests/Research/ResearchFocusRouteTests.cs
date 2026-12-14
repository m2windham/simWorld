using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

using ResearchManager = global::SimWorld.Research.ResearchManager;
using ResearchProjectDef = global::SimWorld.Research.ResearchProjectDef;
using ResearchRoute = global::SimWorld.Research.ResearchRoute;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// A research focus that names a project the town cannot start yet is studied through what it needs first
    /// (<see cref="ResearchManager.FocusOn"/>, <see cref="ResearchRoute"/>). The Dec 13 engagement run on seed 99:
    /// the player put the scholars on Woodworking on day 5, issued "raise the roofs" on day 15, and the edict's
    /// focus, Pit dwellings, replaced it outright although Pit dwellings needs Woodworking; research progress never
    /// asks about prerequisites, so the town was learning to frame the house before it could shape the timber.
    /// </summary>
    public class ResearchFocusRouteTests : ContentTestBase
    {
        private readonly ResearchManager manager;

        public ResearchFocusRouteTests(CoreContentFixture content) : base(content)
        {
            manager = new ResearchManager();
            Find.ResearchManager = manager;
            Find.LetterStack = new LetterStack();
        }

        private static ResearchProjectDef Project(string defName) => DefDatabase<ResearchProjectDef>.GetNamed(defName);

        private static EdictDef RaiseTheRoofs => DefDatabase<EdictDef>.GetNamed("RaiseTheRoofs");

        /// <summary>Puts enough research into the current project to finish it, as work at a bench does.</summary>
        private void FinishCurrentByWork()
        {
            ResearchProjectDef current = Assert.IsType<ResearchProjectDef>(manager.CurrentProj);
            manager.ResearchPerformed(current.baseCost * current.CostFactor(manager.ResearcherTechLevel) * 1000f, null);
            Assert.True(manager.IsFinished(current));
        }

        /// <summary>Works the current project to its end, again and again, until <paramref name="goal"/> is done,
        /// checking at every step that only a project the town can start is ever studied. The projects in the order
        /// they finished.</summary>
        private List<ResearchProjectDef> StudyUntilFinished(ResearchProjectDef goal)
        {
            var order = new List<ResearchProjectDef>();
            void OnFinished(ResearchProjectDef p) => order.Add(p);
            manager.ProjectFinished += OnFinished;
            try
            {
                for (int guard = 0; !manager.IsFinished(goal) && guard < 100; guard++)
                {
                    ResearchProjectDef current = Assert.IsType<ResearchProjectDef>(manager.CurrentProj);
                    Assert.True(current.CanStartNow, current.defName + " is studied before what it needs");
                    FinishCurrentByWork();
                }
            }
            finally
            {
                manager.ProjectFinished -= OnFinished;
            }
            Assert.True(manager.IsFinished(goal));
            return order;
        }

        // ---- the misorder, reproduced through the edict that showed it ----

        [Fact]
        public void Raise_the_roofs_before_woodworking_studies_woodworking_first_and_then_pit_dwellings()
        {
            ResearchProjectDef woodworking = Project("Woodworking");
            ResearchProjectDef pit = Project("PitDwellings");
            foreach (ResearchProjectDef before in woodworking.prerequisites ?? new List<ResearchProjectDef>())
            {
                manager.SetProjectFinishedForSetup(before);
            }
            Assert.Contains(woodworking, pit.prerequisites!);
            Assert.True(woodworking.CanStartNow);
            Assert.False(pit.CanStartNow);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.SetResearchProject("Woodworking").Outcome);
            manager.ResearchPerformed(woodworking.baseCost * woodworking.CostFactor(manager.ResearcherTechLevel) * 0.3f, null);
            float banked = manager.GetProgress(woodworking);
            Assert.True(banked > 0f);

            Assert.True(Find.God.Activate(RaiseTheRoofs));

            // The house waits on the wood: the scholars keep on Woodworking, with Pit dwellings as the goal.
            Assert.Equal(woodworking, manager.CurrentProj);
            Assert.Equal(pit, manager.FocusGoal);
            Assert.Equal(banked, manager.GetProgress(woodworking));
            Assert.Equal(0f, manager.GetProgress(pit));

            List<ResearchProjectDef> order = StudyUntilFinished(pit);
            Assert.Equal(new[] { woodworking, pit }, order);
            Assert.Null(manager.FocusGoal);
        }

        [Fact]
        public void A_focus_far_ahead_finishes_every_project_only_after_all_it_needs()
        {
            // An ad-hoc edict, as GodTests does, aimed several rungs up the tree from a fresh band.
            ResearchProjectDef goal = Project("Bronze");
            List<ResearchProjectDef> route = ResearchRoute.UnfinishedPrerequisites(goal);
            Assert.True(route.Count >= 3, "Bronze should be several rungs up from a fresh band");
            var edict = new EdictDef { defName = "TestFarAheadFocus", researchFocus = goal };

            Assert.True(Find.God.Activate(edict));
            Assert.Equal(goal, manager.FocusGoal);
            Assert.Contains(manager.CurrentProj!, route);

            List<ResearchProjectDef> order = StudyUntilFinished(goal);

            Assert.Equal(goal, order[order.Count - 1]);
            for (int i = 0; i < order.Count; i++)
            {
                foreach (ResearchProjectDef needed in order[i].prerequisites ?? new List<ResearchProjectDef>())
                {
                    int at = order.IndexOf(needed);
                    Assert.True(at < 0 ? manager.IsFinished(needed) : at < i,
                        order[i].defName + " finished before " + needed.defName);
                }
            }
            // Only the way to the goal was studied, nothing off to the side of it.
            Assert.All(order.Take(order.Count - 1), p => Assert.Contains(p, route));
        }

        [Fact]
        public void A_focus_that_can_be_started_now_is_studied_at_once_with_no_goal_kept()
        {
            ResearchProjectDef fire = Project("Fire");
            Assert.True(fire.CanStartNow);

            Assert.Equal(fire, manager.FocusOn(fire, byPlayer: false));

            Assert.Equal(fire, manager.CurrentProj);
            Assert.Null(manager.FocusGoal);
        }

        [Fact]
        public void A_finished_focus_changes_nothing()
        {
            ResearchProjectDef fire = Project("Fire");
            manager.SetProjectFinishedForSetup(fire);
            manager.CurrentProj = null;

            Assert.Null(manager.FocusOn(fire, byPlayer: true));
            Assert.Null(manager.CurrentProj);
            Assert.Null(manager.FocusGoal);
        }

        // ---- the player's own pick ----

        [Fact]
        public void The_players_pick_of_a_locked_project_is_routed_and_every_step_stays_theirs()
        {
            // Pit dwellings needs Woodworking, which needs Stone tools: two steps from a fresh band.
            ResearchProjectDef goal = Project("PitDwellings");
            Assert.Equal(2, ResearchRoute.UnfinishedPrerequisites(goal).Count);

            GodCommandResult result = GodCommands.SetResearchProject("PitDwellings");

            Assert.Equal(GodCommandOutcome.Done, result.Outcome);
            Assert.Contains("Woodworking first", result.Reason);
            Assert.Contains("begin with Stone tools", result.Reason);
            Assert.Equal(Project("StoneTools"), manager.CurrentProj);
            Assert.Equal(goal, manager.FocusGoal);
            Assert.True(manager.CurrentChosenByPlayer);
            Assert.Equal("PitDwellings", GodViewSnapshot.Capture().Research.FocusGoalDefName);

            FinishCurrentByWork();

            // The next step follows at once, still the player's, and no pick is put to them on the way.
            Assert.Equal(Project("Woodworking"), manager.CurrentProj);
            Assert.True(manager.CurrentChosenByPlayer);
            Assert.Equal(-1, manager.PickOpenUntilTick);

            FinishCurrentByWork();

            Assert.Equal(goal, manager.CurrentProj);
            Assert.Null(manager.FocusGoal);
            Assert.Null(GodViewSnapshot.Capture().Research.FocusGoalDefName);
            Assert.True(manager.CurrentChosenByPlayer);
        }

        [Fact]
        public void Naming_the_goal_again_keeps_the_route_and_naming_another_project_drops_it()
        {
            GodCommands.SetResearchProject("PitDwellings");
            ResearchProjectDef step = manager.CurrentProj!;

            GodCommandResult again = GodCommands.SetResearchProject("PitDwellings");
            Assert.Equal(GodCommandOutcome.NoChange, again.Outcome);
            Assert.Equal(step, manager.CurrentProj);
            Assert.Equal(Project("PitDwellings"), manager.FocusGoal);

            // Confirming the step itself keeps the goal it leads to.
            GodCommands.SetResearchProject(step.defName);
            Assert.Equal(Project("PitDwellings"), manager.FocusGoal);

            ResearchProjectDef other = DefDatabase<ResearchProjectDef>.AllDefsListForReading
                .First(p => p.CanStartNow && p != step);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.SetResearchProject(other.defName).Outcome);
            Assert.Equal(other, manager.CurrentProj);
            Assert.Null(manager.FocusGoal);
        }

        [Fact]
        public void An_edicts_focus_after_the_players_is_the_newer_order_and_is_not_the_players_pick()
        {
            GodCommands.SetResearchProject("Fire");
            Assert.True(Find.God.Activate(new EdictDef { defName = "TestLaterFocus", researchFocus = Project("Agriculture") }));

            Assert.Equal(Project("Agriculture"), manager.FocusGoal);
            Assert.False(manager.CurrentChosenByPlayer);
        }

        // ---- what the edict says it will do ----

        [Fact]
        public void The_edicts_research_line_names_the_first_step_while_the_focus_still_needs_one()
        {
            ResearchProjectDef woodworking = Project("Woodworking");
            foreach (ResearchProjectDef before in woodworking.prerequisites ?? new List<ResearchProjectDef>())
            {
                manager.SetProjectFinishedForSetup(before);
            }

            string locked = EdictOption.ResearchFocusLine(Project("PitDwellings"));
            Assert.Contains("Pit dwellings", locked);
            Assert.Contains("starting with Woodworking", locked);

            manager.SetProjectFinishedForSetup(woodworking);
            Assert.Equal("Research turns to Pit dwellings.", EdictOption.ResearchFocusLine(Project("PitDwellings")));
        }

        // ---- save and load ----

        [Fact]
        public void A_focus_on_its_way_round_trips_through_Scribe_and_carries_on_to_its_goal()
        {
            ResearchProjectDef goal = Project("PitDwellings");
            GodCommands.SetResearchProject("PitDwellings");
            ResearchProjectDef step = manager.CurrentProj!;

            string xml = Scribe.SaveToString(manager, "research");
            ResearchManager loaded = Scribe.Load<ResearchManager>(xml, "research", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Equal(step, loaded.CurrentProj);
            Assert.Equal(goal, loaded.FocusGoal);
            Assert.True(loaded.CurrentChosenByPlayer);

            Find.ResearchManager = loaded;
            loaded.ResearchPerformed(step.baseCost * step.CostFactor(loaded.ResearcherTechLevel) * 1000f, null);
            Assert.Equal(Project("Woodworking"), loaded.CurrentProj);
            Assert.Equal(goal, loaded.FocusGoal);
            Assert.True(loaded.CurrentChosenByPlayer);
        }

        [Fact]
        public void A_save_from_before_the_goal_was_kept_loads_with_no_goal()
        {
            GodCommands.SetResearchProject("Fire");
            string xml = Scribe.SaveToString(manager, "research");
            Assert.Contains("focusGoal", xml);
            string old = System.Text.RegularExpressions.Regex.Replace(xml, "<focusGoal>[^<]*</focusGoal>", "");

            ResearchManager loaded = Scribe.Load<ResearchManager>(old, "research", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Equal(Project("Fire"), loaded.CurrentProj);
            Assert.Null(loaded.FocusGoal);
        }
    }
}
