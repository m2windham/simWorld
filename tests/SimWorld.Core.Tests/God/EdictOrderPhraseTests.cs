using SimWorld.Defs;
using SimWorld.God;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// A letter names an order as English does: "the order to take up arms", but "the great works mandate", not
    /// "the order to great works mandate" (round 6 review, rusher seed 101, every grumbling letter from day 180).
    /// </summary>
    [Collection("GlobalDefs")]
    public class EdictOrderPhraseTests : ContentTestBase
    {
        public EdictOrderPhraseTests(CoreContentFixture content) : base(content) { }

        private static EdictDef Edict(string label)
        {
            foreach (EdictDef e in DefDatabase<EdictDef>.AllDefs)
            {
                if (e.label == label) return e;
            }
            throw new Xunit.Sdk.XunitException("no edict labelled " + label);
        }

        [Theory]
        [InlineData("take up arms", "the order to take up arms")]
        [InlineData("break the sod", "the order to break the sod")]
        [InlineData("raise the roofs", "the order to raise the roofs")]
        [InlineData("great works mandate", "the great works mandate")]
        [InlineData("iron discipline", "the iron discipline")]
        [InlineData("public health act", "the public health act")]
        public void An_order_is_named_as_a_command_only_where_its_label_is_one(string label, string phrase)
        {
            Assert.Equal(phrase, EdictReview.OrderPhrase(Edict(label)));
        }

        /// <summary>Through the grievance letter's own wording, where the review found it.</summary>
        [Fact]
        public void The_grievance_names_a_mandate_as_the_mandate()
        {
            EdictDef mandate = Edict("hunter's mandate"); // issuable from the first age, so no era to raise
            Assert.True(Find.God.Activate(mandate));
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 30 * GenDate.TicksPerDay);
            string source = EdictReview.SourceText(mandate.moodThought!, Find.TickManager.TicksGame);
            Assert.StartsWith(", from the hunter's mandate, which has stood 30 days", source, System.StringComparison.Ordinal);
        }

        [Fact]
        public void No_shipped_edict_reads_as_the_order_to_a_thing()
        {
            foreach (EdictDef e in DefDatabase<EdictDef>.AllDefs)
            {
                string phrase = EdictReview.OrderPhrase(e);
                Assert.DoesNotContain("order to great", phrase);
                Assert.DoesNotContain("order to iron", phrase);
                Assert.True(phrase.StartsWith("the ", System.StringComparison.Ordinal), phrase);
            }
        }
    }
}
