using System;
using System.Linq;
using System.Text.RegularExpressions;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Sim
{
    /// <summary>
    /// The recap reads as a chronicle a townsperson would keep. Its first-of-a-kind highlights took the incident's
    /// own description ("A pawn catches the flu.", "Hostiles attack the civilization.", a drought "on every watched
    /// map") and put "First" before any label ("First maddened beasts", "First lull").
    /// </summary>
    [Collection("GlobalDefs")]
    public class RecapTextTests : ContentTestBase
    {
        public RecapTextTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
        }

        private static readonly Regex Jargon = new Regex(@"\b(pawns?|civilization|watched map|unwatched|hostiles)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        [Fact]
        public void Every_incidents_first_highlight_is_plain_words()
        {
            foreach (IncidentDef def in DefDatabase<IncidentDef>.AllDefsListForReading)
            {
                var entry = new ChronicleEntry(100, def.defName, Storyteller.CivilizationTargetLabel, 0f);
                RecapHighlight? h = GodViewSnapshot.HighlightOf(entry);
                if (h == null) continue;
                Assert.False(Jargon.IsMatch(h.Title), def.defName + ": " + h.Title);
                Assert.False(Jargon.IsMatch(h.Line), def.defName + ": " + h.Line);
                Assert.DoesNotContain(def.defName, h.Title + " " + h.Line, StringComparison.Ordinal);
                Assert.DoesNotMatch(@"^First (one of|maddened)", h.Title);
            }
        }

        [Theory]
        [InlineData("Lull: the raiders move on after 3 deaths.", "The raiders move on")]
        [InlineData("Too few to come: Grey Keep has too few fighting men left to raid us.", "An enemy too weak to raid")]
        [InlineData("Beasts gone: 4 wolves at Ashford, 2 killed; we lost 1.", "Beasts at the town")]
        [InlineData("Birth: Lyra is born at Ashford.", "First birth")]
        public void A_kind_that_does_not_read_after_first_has_a_headline_of_its_own(string line, string title)
        {
            RecapHighlight h = GodViewSnapshot.HighlightOf(new ChronicleEntry(100, line, "", 0f))!;
            Assert.Equal(title, h.Title);
        }
    }
}
