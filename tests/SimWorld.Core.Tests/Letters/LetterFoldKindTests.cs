using System.Collections.Generic;
using System.Linq;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Letters
{
    /// <summary>
    /// What kind of news a letter is, for a host that draws same-kind letters on one card (backlog 80), and
    /// which letters must be read on their own. The core's burst fold and the view's <c>FoldKind</c> go by one
    /// rule (<see cref="Letter.StandsAlone"/>), so the host can never group what the core would keep apart.
    /// </summary>
    [Collection("GlobalDefs")]
    public class LetterFoldKindTests : ContentTestBase
    {
        public LetterFoldKindTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
        }

        private static LetterView ViewOf(Letter letter) =>
            LetterView.On(Find.LetterStack).Single(v => v.LetterID == letter.letterID);

        [Fact]
        public void Routine_news_is_grouped_by_the_title_before_its_colon()
        {
            Letter caravan = Find.LetterStack.ReceiveLetter("Caravan: Red Tribe", "Traders came.", CalendarLetterDefOf.CaravanArrival);
            Letter wanderer = Find.LetterStack.ReceiveLetter("A wanderer joins: Ottilie", "Ottilie stays.", LetterDefOf.PositiveEvent);
            Letter research = Find.LetterStack.ReceiveLetter("Research finished: Pottery", "Pots.", DefDatabase<LetterDef>.GetNamed("ResearchFinished"));
            Letter plain = Find.LetterStack.ReceiveLetter("Heat wave", "Hot.", LetterDefOf.NegativeEvent);

            Assert.Equal("Caravan", ViewOf(caravan).FoldKind);
            Assert.Equal("A wanderer joins", ViewOf(wanderer).FoldKind);
            Assert.Equal("Research finished", ViewOf(research).FoldKind);
            Assert.Equal("Heat wave", ViewOf(plain).FoldKind);
        }

        [Theory]
        [InlineData("ThreatBig")]
        [InlineData("ThreatSmall")]
        [InlineData("Death")]
        [InlineData("EraReached")]
        [InlineData("EndlessAgeOpened")]
        [InlineData("SeasonDispatch")]
        [InlineData("YearReckoning")]
        [InlineData("EraMilestone")]
        [InlineData("EraStall")]
        [InlineData("RivalEraNews")]
        public void Threats_deaths_era_turns_and_reports_stand_alone(string defName)
        {
            LetterDef def = DefDatabase<LetterDef>.GetNamed(defName);
            Assert.True(def.standsAlone, defName + " should stand alone.");
            Letter letter = Find.LetterStack.ReceiveLetter("News: here", "Text.", def);

            Assert.True(letter.StandsAlone);
            Assert.Null(ViewOf(letter).FoldKind);
            Assert.False(LetterFoldDef.CanEverFold(letter), "The core's burst fold keeps it apart too.");
        }

        [Fact]
        public void Every_decision_stands_alone()
        {
            foreach (LetterDef def in DefDatabase<LetterDef>.AllDefs.Where(d => typeof(ChoiceLetter).IsAssignableFrom(d.letterClass)))
            {
                Assert.True(def.standsAlone, def.defName + " asks for a decision and should say it stands alone.");
            }
            var choice = new ChoiceLetter { def = LetterDefOf.AcceptQuest, label = "Offer: help", text = "Decide." };
            Find.LetterStack.ReceiveLetter(choice);
            Assert.Null(ViewOf(choice).FoldKind);
        }

        [Fact]
        public void A_letter_marked_alone_stands_alone_whatever_its_kind_and_keeps_the_mark_through_a_save()
        {
            Letter account = Find.LetterStack.ReceiveLetter("After the raid: Bramblemarsh", "They came and went.", LetterDefOf.NegativeEvent);
            Assert.Equal("After the raid", ViewOf(account).FoldKind);
            account.alone = true;
            Assert.Null(ViewOf(account).FoldKind);
            Assert.False(LetterFoldDef.CanEverFold(account));

            string xml = Scribe.SaveToString(Find.LetterStack, "letters");
            LetterStack loaded = Scribe.Load<LetterStack>(xml, "letters", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Letter back = loaded.LettersListForReading.Single(l => l.letterID == account.letterID);
            Assert.True(back.alone);
            Assert.True(back.StandsAlone);
        }

        [Fact]
        public void A_title_with_no_words_has_no_kind()
        {
            Letter letter = Find.LetterStack.ReceiveLetter("", "Text only.", LetterDefOf.NeutralEvent);
            Assert.Null(ViewOf(letter).FoldKind);
        }
    }
}
