using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Sim;
using SimWorld.God;
using SimWorld.Tests.Content;
using SimWorld.Thoughts;

using Xunit;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// The grievance letter's wording (round 4 review): "no raider has come in 0 days" on the day of a raid, a count of
    /// 30 beside a town of 42 with babies in it unexplained, and a thought's label capitalised mid-sentence.
    /// </summary>
    [Collection("GlobalDefs")]
    public class GrievanceWordingTests : ContentTestBase
    {
        public GrievanceWordingTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new global::SimWorld.Letters.LetterStack();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
        }

        private static void Advance(int days) => Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + days * GenDate.TicksPerDay);

        private static List<EdictReview.Cause> Causes()
        {
            ThoughtDef def = DefDatabase<ThoughtDef>.AllDefs.First();
            return new List<EdictReview.Cause>
            {
                new EdictReview.Cause("Called to arms", def, -12f * 30, 30),
                new EdictReview.Cause("Hungry", def, -6f * 10, 10),
            };
        }

        [Fact]
        public void Babies_set_aside_are_said_and_causes_read_lower_case()
        {
            string text = EdictReview.GrievanceText("Bramblemarsh", 12, 30, Causes(), 0, babies: 12);
            Assert.StartsWith("12 of 30 people in Bramblemarsh (leaving aside 12 babies) are at breaking point. "
                + "What weighs on most of them is called to arms (-12 each, on 30 people)", text);
            Assert.Contains("Next: hungry (-6 each, on 10).", text);

            Assert.StartsWith("12 of 30 people in Bramblemarsh (leaving aside 1 baby) are",
                EdictReview.GrievanceText("Bramblemarsh", 12, 30, Causes(), 0, babies: 1));
            Assert.StartsWith("12 of 30 people in Bramblemarsh are at breaking point.",
                EdictReview.GrievanceText("Bramblemarsh", 12, 30, Causes(), 0));
        }

        [Fact]
        public void A_raid_today_or_yesterday_is_said_so_and_not_as_no_raider_in_0_days()
        {
            EdictDef arms = global::SimWorld.AI.CombatAIDefOf.TakeUpArms;
            Advance(3);
            Assert.True(Find.God.Activate(arms));
            int now = Find.TickManager.TicksGame;
            Assert.EndsWith("; raiders came today", EdictReview.SourceText(arms.moodThought!, now));
            Assert.EndsWith("; the last raiders came yesterday", EdictReview.SourceText(arms.moodThought!, now + GenDate.TicksPerDay));
            Assert.EndsWith("; no raider has come in 5 days", EdictReview.SourceText(arms.moodThought!, now + 5 * GenDate.TicksPerDay));
        }
    }
}
