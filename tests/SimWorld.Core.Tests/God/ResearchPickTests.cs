using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

using ResearchAgenda = global::SimWorld.Research.ResearchAgenda;
using ResearchManager = global::SimWorld.Research.ResearchManager;
using ResearchPickTuning = global::SimWorld.Research.ResearchPickTuning;
using ResearchProjectDef = global::SimWorld.Research.ResearchProjectDef;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// The pick after a project finishes is the player's question (host ux-plan 2.2, core request C3), and the
    /// scholars do not wait for the answer. See <see cref="ResearchPickTuning"/>.
    /// </summary>
    public class ResearchPickTests : ContentTestBase
    {
        public ResearchPickTests(CoreContentFixture content) : base(content)
        {
            Find.ResearchManager = new ResearchManager();
        }

        private static ResearchManager Manager => Find.ResearchManager;

        private static ResearchProjectDef Project(string defName) => DefDatabase<ResearchProjectDef>.GetNamed(defName);

        private static ResearchOverview Overview() => GodViewSnapshot.Capture().Research;

        /// <summary>The scholars finish whatever they were on, then take the agenda's next pick the way the
        /// works tick does.</summary>
        private static ResearchProjectDef FinishCurrentAndLetTheScholarsPick()
        {
            ResearchProjectDef current = ResearchAgenda.EnsureProject()!;
            Manager.FinishProject(current);
            return ResearchAgenda.EnsureProject()!;
        }

        [Fact]
        public void Nothing_is_awaited_before_any_project_has_finished()
        {
            ResearchAgenda.EnsureProject();

            ResearchOverview overview = Overview();

            Assert.False(overview.AwaitingResearchPick);
            Assert.Null(overview.ResearchPickTicksLeft);
            Assert.Null(overview.SuggestedProjectDefName);
            Assert.False(overview.ChosenByPlayer);
            Assert.DoesNotContain(GodViewSnapshot.Capture().PendingDecisions, d => d.Kind == DecisionKind.Research);
        }

        [Fact]
        public void A_finish_opens_the_pick_and_the_scholars_carry_on_with_their_own_choice()
        {
            ResearchProjectDef scholars = FinishCurrentAndLetTheScholarsPick();

            ResearchOverview overview = Overview();

            Assert.Same(scholars, Manager.CurrentProj);
            Assert.True(overview.AwaitingResearchPick);
            Assert.Equal(ResearchPickTuning.WindowTicks, overview.ResearchPickTicksLeft);
            Assert.Equal(scholars.defName, overview.SuggestedProjectDefName);
            Assert.False(overview.ChosenByPlayer);
            Assert.NotNull(overview.ResearchPickTimeLeftText);

            PendingDecisionView row = Assert.Single(GodViewSnapshot.Capture().PendingDecisions,
                d => d.Kind == DecisionKind.Research);
            Assert.Equal(scholars.defName, row.ResearchDefName);
            Assert.Equal(ResearchPickTuning.WindowTicks, row.TicksLeft);
            Assert.Contains(scholars.LabelCap, row.Summary);
        }

        [Fact]
        public void Before_the_scholars_look_the_suggestion_is_what_the_agenda_would_pick()
        {
            ResearchProjectDef first = ResearchAgenda.EnsureProject()!;
            Manager.FinishProject(first);

            ResearchOverview overview = Overview();

            Assert.Null(Manager.CurrentProj);
            Assert.True(overview.AwaitingResearchPick);
            Assert.Equal(ResearchAgenda.NextProject()!.defName, overview.SuggestedProjectDefName);
        }

        [Fact]
        public void Picking_another_closes_the_question_and_keeps_the_scholars_progress_banked()
        {
            ResearchProjectDef scholars = FinishCurrentAndLetTheScholarsPick();
            Manager.ResearchPerformed(1f, null);
            float banked = Manager.GetProgress(scholars);
            Assert.True(banked > 0f);
            ResearchProjectDef other = OtherStartable(scholars);

            GodCommandResult result = GodCommands.SetResearchProject(other.defName);

            Assert.Equal(GodCommandOutcome.Done, result.Outcome);
            ResearchOverview overview = Overview();
            Assert.Same(other, Manager.CurrentProj);
            Assert.True(overview.ChosenByPlayer);
            Assert.False(overview.AwaitingResearchPick);
            Assert.Equal(banked, Manager.GetProgress(scholars));
            Assert.DoesNotContain(GodViewSnapshot.Capture().PendingDecisions, d => d.Kind == DecisionKind.Research);
        }

        [Fact]
        public void Naming_the_scholars_pick_confirms_it_as_the_players()
        {
            ResearchProjectDef scholars = FinishCurrentAndLetTheScholarsPick();

            GodCommandResult result = GodCommands.SetResearchProject(scholars.defName);

            Assert.Equal(GodCommandOutcome.Done, result.Outcome);
            Assert.Same(scholars, Manager.CurrentProj);
            Assert.True(Overview().ChosenByPlayer);
            Assert.False(Overview().AwaitingResearchPick);

            Assert.Equal(GodCommandOutcome.NoChange, GodCommands.SetResearchProject(scholars.defName).Outcome);
        }

        [Fact]
        public void Ignored_the_question_lapses_and_the_scholars_pick_stands()
        {
            ResearchProjectDef scholars = FinishCurrentAndLetTheScholarsPick();
            int opened = Find.TickManager.TicksGame;

            Find.TickManager.DebugSetTicksGame(opened + ResearchPickTuning.WindowTicks - 1);
            Assert.Equal(1, Overview().ResearchPickTicksLeft);

            Find.TickManager.DebugSetTicksGame(opened + ResearchPickTuning.WindowTicks);
            ResearchOverview overview = Overview();
            Assert.False(overview.AwaitingResearchPick);
            Assert.Null(overview.SuggestedProjectDefName);
            Assert.Same(scholars, Manager.CurrentProj);
            Assert.False(overview.ChosenByPlayer);
        }

        [Fact]
        public void The_agenda_and_an_edict_style_assignment_are_never_counted_as_the_players_pick()
        {
            GodCommands.SetResearchProject("Fire");
            Assert.True(Manager.CurrentChosenByPlayer);

            Manager.CurrentProj = Project("Fire");

            Assert.False(Manager.CurrentChosenByPlayer);
        }

        [Fact]
        public void The_players_pick_and_an_open_question_survive_a_save()
        {
            ResearchProjectDef scholars = FinishCurrentAndLetTheScholarsPick();
            int until = Manager.PickOpenUntilTick;
            Assert.True(until > 0);

            ResearchManager open = RoundTrip(Manager);
            Assert.Equal(until, open.PickOpenUntilTick);
            Assert.False(open.CurrentChosenByPlayer);
            Assert.Same(scholars, open.CurrentProj);

            GodCommands.SetResearchProject(OtherStartable(scholars).defName);
            ResearchManager picked = RoundTrip(Manager);
            Assert.True(picked.CurrentChosenByPlayer);
            Assert.Equal(-1, picked.PickOpenUntilTick);
        }

        private static ResearchManager RoundTrip(ResearchManager manager)
        {
            string xml = Scribe.SaveToString(manager, "research");
            ResearchManager loaded = Scribe.Load<ResearchManager>(xml, "research", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            return loaded;
        }

        private static ResearchProjectDef OtherStartable(ResearchProjectDef not)
        {
            foreach (ResearchProjectDef p in Manager.AllProjects)
            {
                if (p != not && p.CanStartNow) return p;
            }
            throw new Xunit.Sdk.XunitException("No second startable project after the first finish.");
        }
    }
}
