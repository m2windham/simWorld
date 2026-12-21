using System.Linq;
using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

using ResearchManager = global::SimWorld.Research.ResearchManager;
using ResearchProjectDef = global::SimWorld.Research.ResearchProjectDef;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// A scholar who died before the work came in is not said to have worked it out that day. Round 6 review,
    /// hands-off seed 101, day 7: "Eastwick has worked out Cooking" came the hour after Eastwick's death letter.
    /// </summary>
    public class ResearchCreditTests : ContentTestBase
    {
        private readonly ResearchManager manager;

        public ResearchCreditTests(CoreContentFixture content) : base(content)
        {
            manager = new ResearchManager();
            Find.ResearchManager = manager;
            Find.LetterStack = new LetterStack();
        }

        [Fact]
        public void The_living_are_credited_and_the_dead_are_remembered_for_what_they_left()
        {
            Pawn scholar = NewHuman("Eastwick");
            Assert.Equal("Eastwick has worked out Cooking.", ResearchFinishedLetter.Credit("Cooking", scholar));
            Assert.Equal("Cooking has been worked out.", ResearchFinishedLetter.Credit("Cooking", null));
            scholar.health.Kill(null, null, DeathCause.Disease);
            Assert.Equal("Cooking has been worked out, from what Eastwick left unfinished.",
                ResearchFinishedLetter.Credit("Cooking", scholar));
        }

        [Fact]
        public void The_letter_for_work_a_dead_scholar_left_does_not_say_they_worked_it_out()
        {
            ResearchProjectDef project = DefDatabase<ResearchProjectDef>.AllDefsListForReading
                .First(p => p.CanStartNow && p.UnlockedDefs.OfType<ThingDef>()
                    .Any(t => t.researchPrerequisites != null && t.researchPrerequisites.All(r => r == p)));
            Pawn scholar = NewHuman("Eastwick");
            scholar.health.Kill(null, null, DeathCause.Disease);

            manager.CurrentProj = project;
            manager.ResearchPerformed(project.baseCost * project.CostFactor(manager.ResearcherTechLevel) * 2f, scholar);

            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading, l => l.def == ResearchLetterDefOf.ResearchFinished);
            Assert.DoesNotContain("Eastwick has worked out", letter.text);
            Assert.Contains("from what Eastwick left unfinished", letter.text);
        }
    }
}
