using System.Linq;

using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// A host finds a quest's accept by what the answer does, not by its words (release verify, Dec 18: a border price
    /// whose accept reads "Pay for the harm" was skipped by a host looking for "Accept").
    /// </summary>
    [Collection("GlobalDefs")]
    public class LetterChoiceKindViewTests : ContentTestBase
    {
        public LetterChoiceKindViewTests(CoreContentFixture content) : base(content)
        {
        }

        [Fact]
        public void The_accept_and_the_decline_are_marked_whatever_their_labels_say()
        {
            var letter = new ChoiceLetter { def = LetterDefOf.AcceptQuest, label = "Feud brewing", text = "They ask a price." };
            letter.choices.Add(new LetterChoice("Pay for the harm", () => { }, LetterChoiceKind.AcceptQuest));
            letter.choices.Add(new LetterChoice("Refuse", () => { }, LetterChoiceKind.RejectQuest));
            letter.choices.Add(new LetterChoice("Close"));
            Find.LetterStack.ReceiveLetter(letter);

            PendingLetterView pending = GodViewSnapshot.Capture().PendingLetters.Single(p => p.LetterID == letter.letterID);

            PendingLetterChoiceView accept = Assert.Single(pending.Choices, c => c.AcceptsQuest);
            Assert.Equal("Pay for the harm", accept.Label);
            PendingLetterChoiceView decline = Assert.Single(pending.Choices, c => c.DeclinesQuest);
            Assert.Equal("Refuse", decline.Label);
            Assert.False(pending.Choices.Single(c => c.Label == "Close").AcceptsQuest);
        }
    }
}
