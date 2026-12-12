using System.Collections.Generic;
using System.Linq;
using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Letters
{
    /// <summary>
    /// A burst of same-kind letters folds into one list (lane L1, Boredom C3): the first goes out at once, the
    /// rest of the window is released as one letter, and nothing that is a threat, a death, an era turn, a
    /// choice or the first of its kind is ever held.
    /// </summary>
    [Collection("GlobalDefs")]
    public class LetterFoldTests : ContentTestBase
    {
        public LetterFoldTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
        }

        private static LetterStack Stack => Find.LetterStack;

        private static LetterFoldDef Breaks => DefDatabase<LetterFoldDef>.GetNamed("MentalBreaks");

        private static Letter Break(string kind, string who) =>
            Stack.ReceiveLetter(kind + ": " + who, who + " broke.", LetterDefOf.NegativeEvent);

        private static void AdvanceTo(int tick)
        {
            Find.TickManager.DebugSetTicksGame(tick);
            Stack.LetterStackTick();
        }

        [Fact]
        public void The_shipped_rule_loads_and_folds_mental_breaks()
        {
            Assert.True(Breaks.mentalBreaks);
            Assert.Empty(Breaks.ConfigErrors());
        }

        [Fact]
        public void A_rule_can_match_by_title_prefix_or_by_letter_kind()
        {
            // The shipped rule matches mental breaks; these are the general forms for the next burst kind.
            var byPrefix = new LetterFoldDef { defName = "TestByPrefix", labelPrefixes = new List<string> { "wanderer joins" } };
            var byKind = new LetterFoldDef { defName = "TestByKind", letterDefs = new List<LetterDef> { LetterDefOf.PositiveEvent } };
            Letter wanderer = Stack.ReceiveLetter("Wanderer joins: Mara", "Mara joined.", LetterDefOf.NeutralEvent);
            Letter good = Stack.ReceiveLetter("Good harvest", "The barns are full.", LetterDefOf.PositiveEvent);

            Assert.True(byPrefix.Matches(wanderer));
            Assert.False(byPrefix.Matches(good));
            Assert.True(byKind.Matches(good));
            Assert.False(byKind.Matches(wanderer));
        }

        [Fact]
        public void The_first_of_a_burst_goes_out_at_once_and_the_rest_come_as_one_list()
        {
            Break("Hiding away", "Mara");
            Assert.Single(Stack.LettersListForReading);

            AdvanceTo(GenDate.TicksPerDay);
            Break("Hiding away", "Corrin");
            Break("Hiding away", "Elian");
            Assert.Single(Stack.LettersListForReading);
            Assert.Equal(2, Stack.HeldForFoldCount);

            AdvanceTo(Breaks.WindowTicks - 1);
            Assert.Single(Stack.LettersListForReading);

            AdvanceTo(Breaks.WindowTicks);
            Assert.Equal(2, Stack.LettersListForReading.Count);
            Assert.Equal(0, Stack.HeldForFoldCount);
            Letter list = Stack.LettersListForReading[1];
            Assert.Contains("2", list.label);
            Assert.Contains("Corrin (hiding away, day 1)", list.text);
            Assert.Contains("Elian (hiding away, day 1)", list.text);
        }

        [Fact]
        public void After_the_list_a_new_burst_starts_with_a_letter_sent_at_once()
        {
            Break("Hiding away", "Mara");
            Break("Hiding away", "Corrin");
            AdvanceTo(Breaks.WindowTicks);
            int afterList = Stack.LettersListForReading.Count;

            AdvanceTo(Breaks.WindowTicks * 3);
            Break("Hiding away", "Elian");
            Assert.Equal(afterList + 1, Stack.LettersListForReading.Count);
            Assert.Equal(0, Stack.HeldForFoldCount);
        }

        [Fact]
        public void The_first_letter_of_a_kind_is_never_held_even_inside_a_burst()
        {
            Break("Hiding away", "Mara");
            Break("Smashing fit", "Corrin");
            Assert.Equal(2, Stack.LettersListForReading.Count);
            Break("Smashing fit", "Elian");
            Assert.Equal(2, Stack.LettersListForReading.Count);
            Assert.Equal(1, Stack.HeldForFoldCount);
        }

        [Fact]
        public void Threats_deaths_era_turns_and_choices_never_fold()
        {
            Break("Hiding away", "Mara");
            int before = Stack.LettersListForReading.Count;

            // The same title under a threat's kind is still sent: a berserk break is a threat.
            Stack.ReceiveLetter("Hiding away: Corrin", "x", LetterDefOf.ThreatBig);
            Stack.ReceiveLetter("Hiding away: Elian", "x", DeathLetterDefOf.Death);
            Stack.ReceiveLetter("Hiding away: Silas", "x", LetterDefOf.EraReached);
            Stack.ReceiveLetter("Hiding away: Quinley", "x", LetterDefOf.AcceptQuest);

            Assert.Equal(before + 4, Stack.LettersListForReading.Count);
            Assert.Equal(0, Stack.HeldForFoldCount);
        }

        [Fact]
        public void Letters_no_rule_names_are_never_held()
        {
            Stack.ReceiveLetter("Heat wave", "hot", LetterDefOf.NegativeEvent);
            Stack.ReceiveLetter("Heat wave", "hot", LetterDefOf.NegativeEvent);
            Assert.Equal(2, Stack.LettersListForReading.Count);
        }

        [Fact]
        public void A_rule_that_names_a_never_fold_kind_is_a_config_error()
        {
            var def = new LetterFoldDef { defName = "Bad", letterDefs = new List<LetterDef> { LetterDefOf.ThreatBig } };
            Assert.Contains(def.ConfigErrors(), e => e.Contains("never fold"));
        }

        [Fact]
        public void Held_letters_and_the_open_burst_survive_a_save()
        {
            Break("Hiding away", "Mara");
            Break("Hiding away", "Corrin");
            Assert.Equal(1, Stack.HeldForFoldCount);

            LetterStack loaded = Scribe.Load<LetterStack>(Scribe.SaveToString(Stack, "letters"), "letters");
            Assert.Equal(1, loaded.HeldForFoldCount);
            Find.LetterStack = loaded;

            // The kind was seen before the save, so a later one inside the burst is still held after it.
            Break("Hiding away", "Elian");
            Assert.Equal(2, loaded.HeldForFoldCount);

            AdvanceTo(Breaks.WindowTicks);
            Letter list = loaded.LettersListForReading.Last();
            Assert.Contains("Corrin", list.text);
            Assert.Contains("Elian", list.text);
        }
    }
}
