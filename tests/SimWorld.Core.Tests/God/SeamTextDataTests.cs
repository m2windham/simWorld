using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// Text cleanup round 2: what the seam's sentences carried in their wording, carried beside them as data, so a
    /// host can draw a mark or ink a line instead of printing a prefix. The sentences themselves do not change.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SeamTextDataTests : ContentTestBase
    {
        public SeamTextDataTests(CoreContentFixture content) : base(content)
        {
        }

        private static EdictDef Edict(string name) => DefDatabase<EdictDef>.GetNamed(name);

        // ---- chronicle ----

        [Theory]
        [InlineData("Birth: Ada joins family 3.", "Birth", "Ada joins family 3.")]
        [InlineData("Edict issued: Break the Sod", "Edict issued", "Break the Sod")]
        [InlineData("Harvest home, a thin one: the stores are low.", "Harvest home, a thin one", "the stores are low.")]
        [InlineData("A line with no category", "A line with no category", "A line with no category")]
        public void A_free_form_line_gives_its_category_and_the_rest(string text, string category, string detail)
        {
            (string c, string d) = ChronicleLine.Split(text, ChronicleKind.Event, null);
            Assert.Equal(category, c);
            Assert.Equal(detail, d);
            Assert.Equal(MomentCurator.CategoryForFreeform(text), c);
        }

        [Fact]
        public void A_chronicle_line_keeps_its_prefix_in_the_text_and_gives_it_as_data()
        {
            Find.Storyteller = new Storyteller();
            Find.Storyteller.RecordChronicle("Treaty signed: peace with the Ashfell.");
            ChronicleLine line = Assert.Single(GodViewSnapshot.ChronicleSince(-1));
            Assert.Equal("Treaty signed: peace with the Ashfell.", line.Text);
            Assert.Equal("Treaty signed", line.Category);
            Assert.Equal("peace with the Ashfell.", line.Detail);
        }

        [Fact]
        public void A_death_and_an_incident_have_their_own_categories()
        {
            (string death, string who) = ChronicleLine.Split("Death: Ash", ChronicleKind.Death, null);
            Assert.Equal("Death", death);
            Assert.Equal("Ash", who);
            (string c, string d) = ChronicleLine.Split("Raid: Ashford", ChronicleKind.Incident, "RaidEnemy");
            Assert.Equal("RaidEnemy", c);
            Assert.Equal("Raid: Ashford", d); // not the category's prefix, so the words stay whole
        }

        // ---- edicts ----

        [Fact]
        public void Every_edict_line_has_its_data_and_the_same_words()
        {
            foreach (EdictDef def in DefDatabase<EdictDef>.AllDefsListForReading)
            {
                List<EdictEffect> effects = EdictOption.EffectLinesOf(def);
                Assert.Equal(EdictOption.EffectsOf(def), effects.Select(e => e.Text).ToList());
            }
        }

        [Fact]
        public void A_stat_line_cuts_by_whether_more_of_the_stat_helps()
        {
            EdictEffect research = EdictOption.EffectLinesOf(Edict("UniversityCharter")).Single(e => e.Text == "Research speed +25%.");
            Assert.Equal(EdictEffectKind.Stat, research.Kind);
            Assert.Equal(EffectSide.Gain, research.Side);
            Assert.Equal(25f, research.Value);

            // A lower breakdown threshold means people break later: a gain though the figure falls.
            EdictEffect threshold = EdictOption.EffectLinesOf(Edict("FactoryActs")).Single(e => e.Text.StartsWith("Breakdown threshold -3%"));
            Assert.Equal(EffectSide.Gain, threshold.Side);
            Assert.Equal("MentalBreakThreshold", threshold.DefName);
        }

        [Fact]
        public void A_mood_cost_is_a_cost_and_names_its_thought()
        {
            EdictEffect mood = EdictOption.EffectLinesOf(Edict("BreakTheSod")).Single(e => e.Kind == EdictEffectKind.Mood);
            Assert.Equal(EffectSide.Cost, mood.Side);
            Assert.True(mood.Value < 0f);
            Assert.Equal("UnderBreakTheSod", mood.DefName);
            Assert.Equal(EdictEffectKind.Work, EdictOption.EffectLinesOf(Edict("BreakTheSod"))[0].Kind);
        }
    }
}
