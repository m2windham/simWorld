using System.Collections.Generic;
using System.Linq;

using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Letters
{
    /// <summary>
    /// <see cref="LetterStack.LetterStackTick"/> asks only the stack's choice letters whether a timeout is due, and
    /// walks the whole stack as before only when one is. These tests hold the kept list to a filter of the stack after
    /// every change, a load included, and hold the tick to the walk it replaced, written out here, on a twin stack given
    /// the same letters, removals and timeouts, with timeouts whose actions receive further letters mid-walk.
    /// </summary>
    [Collection("GlobalDefs")]
    public class LetterStackTickIndexTests : ContentTestBase
    {
        public LetterStackTickIndexTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
        }

        private static void AssertIndexMatches(LetterStack stack) =>
            Assert.Equal(stack.LettersListForReading.OfType<ChoiceLetter>().ToList(), stack.ChoiceLettersForTick);

        /// <summary>The walk the tick made before the index (folds aside: none of these letters folds).</summary>
        private static void PlainTick(LetterStack stack)
        {
            IReadOnlyList<Letter> letters = stack.LettersListForReading;
            for (int i = letters.Count - 1; i >= 0; i--)
            {
                if (letters[i] is ChoiceLetter choice && choice.TimeoutActive && choice.TimeoutTicks <= 0)
                {
                    System.Action? action = choice.timeoutAction;
                    stack.RemoveLetter(choice);
                    action?.Invoke();
                }
            }
        }

        /// <summary>One random change to <paramref name="stack"/>, drawn from <paramref name="rand"/>; a timeout's
        /// action may itself receive a letter, as a quest's lapse does.</summary>
        private static void RandomChange(LetterStack stack, RandomStream rand, List<string> log, ref int serial)
        {
            int roll = rand.Range(0, 100);
            int n = serial++;
            if (roll < 45)
            {
                stack.ReceiveLetter("News " + n, "Plain.", LetterDefOf.NeutralEvent);
            }
            else if (roll < 75)
            {
                var choice = new ChoiceLetter { def = LetterDefOf.AcceptQuest, label = "Offer " + n, text = "Decide." };
                int kind = rand.Range(0, 3);
                int ticks = rand.Range(0, 40);
                // An action that receives a letter, as a quest's lapse does. (One that removed a letter mid-walk could
                // run the walk's index off the end of the stack, before the index as after, so none does here.)
                System.Action action = kind switch
                {
                    0 => () => log.Add("lapsed " + n),
                    1 => () => { log.Add("lapsed " + n + " with news"); stack.ReceiveLetter("After " + n, "Then.", LetterDefOf.NeutralEvent); },
                    _ => () =>
                    {
                        log.Add("lapsed " + n + " with an offer");
                        var next = new ChoiceLetter { def = LetterDefOf.AcceptQuest, label = "Again " + n, text = "Decide." };
                        next.SetTimeout(5, () => log.Add("lapsed again " + n));
                        stack.ReceiveLetter(next);
                    },
                };
                bool armFirst = rand.Range(0, 2) == 0;
                if (armFirst) choice.SetTimeout(ticks, action);
                stack.ReceiveLetter(choice);
                if (!armFirst && rand.Range(0, 3) > 0) choice.SetTimeout(ticks, action);
            }
            else
            {
                IReadOnlyList<Letter> all = stack.LettersListForReading;
                if (all.Count > 0) stack.RemoveLetter(all[rand.Range(0, all.Count)]);
            }
        }

        [Fact]
        public void The_tick_acts_exactly_as_the_plain_walk_does()
        {
            var a = new LetterStack();
            var b = new LetterStack();
            var randA = new RandomStream(900);
            var randB = new RandomStream(900);
            var logA = new List<string>();
            var logB = new List<string>();
            int serialA = 0, serialB = 0;
            int start = Find.TickManager.TicksGame;
            for (int t = 1; t <= 2000; t++)
            {
                Find.TickManager.DebugSetTicksGame(start + t);
                if (t % 3 == 0)
                {
                    RandomChange(a, randA, logA, ref serialA);
                    RandomChange(b, randB, logB, ref serialB);
                }
                a.LetterStackTick();
                PlainTick(b);
                Assert.Equal(b.LettersListForReading.Select(l => l.label), a.LettersListForReading.Select(l => l.label));
                AssertIndexMatches(a);
            }
            Assert.Equal(logB, logA);
            Assert.Contains(logA, l => l.EndsWith("with news"));
            Assert.Contains(logA, l => l.EndsWith("with an offer"));
            Assert.Contains(logA, l => l.StartsWith("lapsed again"));
        }

        [Fact]
        public void A_timeout_armed_after_the_letter_arrived_still_fires_among_many_plain_letters()
        {
            LetterStack stack = Find.LetterStack;
            for (int i = 0; i < 300; i++) stack.ReceiveLetter("News " + i, "Plain.", LetterDefOf.NeutralEvent);
            var offer = new ChoiceLetter { def = LetterDefOf.AcceptQuest, label = "Offer", text = "Decide." };
            stack.ReceiveLetter(offer);
            int fired = 0;
            offer.SetTimeout(10, () => fired++);
            int start = Find.TickManager.TicksGame;
            for (int t = 1; t <= 9; t++)
            {
                Find.TickManager.DebugSetTicksGame(start + t);
                stack.LetterStackTick();
            }
            Assert.Equal(0, fired);
            Assert.Contains(offer, stack.LettersListForReading);
            Find.TickManager.DebugSetTicksGame(start + 10);
            stack.LetterStackTick();
            Assert.Equal(1, fired);
            Assert.DoesNotContain(offer, stack.LettersListForReading);
            Assert.Equal(300, stack.LettersListForReading.Count);
            AssertIndexMatches(stack);
        }

        [Fact]
        public void The_index_is_rebuilt_on_load()
        {
            LetterStack stack = Find.LetterStack;
            var rand = new RandomStream(103);
            var log = new List<string>();
            int serial = 0;
            for (int i = 0; i < 120; i++) RandomChange(stack, rand, log, ref serial);
            Assert.NotEmpty(stack.ChoiceLettersForTick);

            LetterStack loaded = Scribe.Load<LetterStack>(Scribe.SaveToString(stack, "letters"), "letters", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(stack.LettersListForReading.Select(l => l.letterID), loaded.LettersListForReading.Select(l => l.letterID));
            AssertIndexMatches(loaded);
            Assert.Equal(stack.ChoiceLettersForTick.Select(l => l.letterID), loaded.ChoiceLettersForTick.Select(l => l.letterID));

            // A loaded letter's armed timeout still runs (its action is not saved, so the letter simply goes).
            ChoiceLetter? armed = loaded.ChoiceLettersForTick.FirstOrDefault(c => c.TimeoutActive);
            Assert.NotNull(armed);
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 100);
            loaded.LetterStackTick();
            Assert.DoesNotContain(armed!, loaded.LettersListForReading);
            AssertIndexMatches(loaded);
        }
    }
}
