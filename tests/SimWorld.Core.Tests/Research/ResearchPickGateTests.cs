using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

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
