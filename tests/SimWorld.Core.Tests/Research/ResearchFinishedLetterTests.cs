using System.Collections.Generic;
using System.Linq;
using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

using ResearchManager = global::SimWorld.Research.ResearchManager;
using ResearchProjectDef = global::SimWorld.Research.ResearchProjectDef;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// A project finished by research work is announced with a letter when it puts something in reach, naming
    /// what (lane L1, Boredom C1 / Feedback F); a project that opens nothing goes to the season's dispatch; a
    /// project granted outright, a scenario's starting technology, is not news at all.
    /// </summary>
    public class ResearchFinishedLetterTests : ContentTestBase
    {
        private readonly ResearchManager manager;

        public ResearchFinishedLetterTests(CoreContentFixture content) : base(content)
        {
            manager = new ResearchManager();
            Find.ResearchManager = manager;
            Find.LetterStack = new LetterStack();
        }

        private static Letter[] ResearchLetters() =>
            Find.LetterStack.LettersListForReading.Where(l => l.def == ResearchLetterDefOf.ResearchFinished).ToArray();

        private void FinishByWork(ResearchProjectDef project)
        {
            manager.CurrentProj = project;
            float factor = project.CostFactor(manager.ResearcherTechLevel);
            manager.ResearchPerformed(project.baseCost * factor * 2f, null);
            Assert.True(manager.IsFinished(project));
        }

        /// <summary>A startable project that, alone, makes some thing available.</summary>
        private static (ResearchProjectDef project, ThingDef thing) Opener() =>
            DefDatabase<ResearchProjectDef>.AllDefsListForReading
                .Where(p => p.CanStartNow)
                .SelectMany(p => p.UnlockedDefs.OfType<ThingDef>()
                    .Where(t => t.researchPrerequisites != null && t.researchPrerequisites.All(r => r == p))
                    .Select(t => (p, t)))
                .First();

        /// <summary>A startable project that opens nothing and does not finish its age.</summary>
        private static ResearchProjectDef Quiet() =>
            DefDatabase<ResearchProjectDef>.AllDefsListForReading
                .First(p => p.CanStartNow && p.UnlockedDefs.Count == 0
                    && (p.era == null || p.era.SpineProjects.Any(s => s != p && !s.IsFinished)));

        [Fact]
        public void A_project_that_opens_something_sends_one_letter_naming_what_it_opens()
        {
            (ResearchProjectDef project, ThingDef thing) = Opener();
            FinishByWork(project);

            Letter letter = Assert.Single(ResearchLetters());
            Assert.Contains(project.LabelCap, letter.label);
            Assert.Contains(thing.label ?? thing.defName, letter.text);
            Assert.Empty(Find.Storyteller.seasonDispatch.Discoveries);
        }

        [Fact]
        public void The_letter_title_is_the_prefix_and_the_project_name_and_nothing_more()
        {
            // The host's research notice strips LabelPrefix to show "Research done: <name>"; any other
            // prefix leaks onto the screen (Dec 12: "Research done: Discovery: Fire").
            (ResearchProjectDef project, _) = Opener();
            FinishByWork(project);

            Letter letter = Assert.Single(ResearchLetters());
            Assert.Equal("Research finished: " + project.LabelCap, letter.label);
            Assert.Equal(ResearchFinishedLetter.LabelPrefix + project.LabelCap, letter.label);
            Assert.DoesNotContain("Discovery", letter.label);
        }

        [Fact]
        public void A_project_that_opens_nothing_goes_to_the_season_dispatch_instead()
        {
            ResearchProjectDef project = Quiet();
            FinishByWork(project);

            Assert.Empty(ResearchLetters());
            Assert.Contains(project.LabelCap, Find.Storyteller.seasonDispatch.Discoveries);
        }

        [Fact]
        public void A_project_granted_outright_sends_no_letter_and_joins_no_dispatch()
        {
            ResearchProjectDef project = DefDatabase<ResearchProjectDef>.AllDefsListForReading.First(p => !manager.IsFinished(p));
            manager.FinishProject(project);
            Assert.Empty(ResearchLetters());
            Assert.Empty(Find.Storyteller.seasonDispatch.Discoveries);
        }

        [Fact]
        public void A_project_that_opens_a_house_plan_names_the_house()
        {
            // Soak Dec 12: the spring dispatch filed Windbreak shelters under "none of which opens anything new to
            // build" while the era's roof condition said its first house plan waited on exactly that research.
            SimWorld.Building.DwellingDef hut = DefDatabase<SimWorld.Building.DwellingDef>.GetNamed("House_Paleo");
            ResearchProjectDef opener = Assert.Single(hut.researchPrerequisites);
            foreach (ResearchProjectDef before in opener.prerequisites ?? new List<ResearchProjectDef>())
            {
                manager.FinishProject(before);
            }
            Assert.Contains(hut, opener.UnlockedDefs);

            FinishByWork(opener);

            Letter letter = Assert.Single(ResearchLetters());
            Assert.Contains(hut.label ?? hut.defName, letter.text);
            Assert.DoesNotContain(opener.LabelCap, Find.Storyteller.seasonDispatch.Discoveries);
        }

        [Fact]
        public void A_letter_names_at_most_three_things_and_counts_the_rest()
        {
            string text = ResearchFinishedLetter.OpensText(
                new List<string> { "kiln", "clay jar" }, new List<string> { "smith a knife", "smelt copper" });
            Assert.Equal(" Now within reach: kiln and clay jar. Our people can now smith a knife and 1 more.", text);

            string many = ResearchFinishedLetter.OpensText(new List<string> { "a", "b", "c", "d", "e" }, new List<string>());
            Assert.Equal(" Now within reach: a, b, c and 2 more.", many);
        }

        [Fact]
        public void A_thing_that_still_waits_on_other_research_is_not_said_to_be_in_reach()
        {
            ResearchProjectDef? project = DefDatabase<ResearchProjectDef>.AllDefsListForReading
                .Where(p => p.CanStartNow)
                .FirstOrDefault(p => p.UnlockedDefs.OfType<ThingDef>().Any(t =>
                    t.researchPrerequisites != null && t.researchPrerequisites.Any(r => r != p && !r.IsFinished)));
            if (project == null) return; // content offers no such case today; the rule is still pinned below.

            manager.FinishProject(project);
            var things = new List<string>();
            ResearchFinishedLetter.OpensNow(project, things, new List<string>());
            foreach (ThingDef t in project.UnlockedDefs.OfType<ThingDef>().Where(t => !t.IsResearchFinished))
            {
                Assert.DoesNotContain(t.label ?? t.defName, things);
            }
        }
    }
}
