using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// Three or more of your people dead of one occasion in one day come as one casualty list (engagement lane
    /// L4; stories and feedback blueprints B).
    ///
    /// <para/><b>Why.</b> A raid that killed twenty sent twenty letters of one line each, and the player learned
    /// nothing from the twentieth they had not from the second, except that the stack was full. Real casualty
    /// reporting works the other way: the first deaths are reported as they happen, and once it is plainly a
    /// disaster the reporting turns into a list, the notable named first and the rest counted (the Times
    /// casualty lists of 1914-18, a mine owner's notice after a pit disaster).
    ///
    /// <para/><b>What changes.</b> Nothing is held back or delayed. The first two deaths of an occasion that day
    /// still come as letters of their own, the moment they happen. The third turns the day into a list: one
    /// letter, "Deaths: the Steel Vale raid of day 70", naming the three most notable (an office holder, then a
    /// founder, then the eldest) and counting the rest. Each later death that day rewrites that same letter and
    /// brings it back to the top rather than adding another. Every death is still in the chronicle, by name.
    ///
    /// <para/>Not saved: a list open across a save and load starts again at the next death, which costs at
    /// worst one more letter. Per thread, like every other <see cref="Find"/> service.
    /// </summary>
    public static class DeathCasualtyList
    {
        /// <summary>The death that turns a day's letters into a list.</summary>
        public const int ListFrom = 3;

        /// <summary>How many a list names before it counts the rest.</summary>
        public const int Named = 3;

        private sealed class Casualty
        {
            public string tag = "";
            public int notability;
            public int order;
        }

        private sealed class Day
        {
            public int day;
            public string source = "";
            public string occasion = "";
            public readonly List<Casualty> dead = new List<Casualty>();
            public Letter? letter;
        }

        [ThreadStatic] private static LetterStack? owner;
        [ThreadStatic] private static List<Day>? days;

        /// <summary>
        /// Notes one of your people dead of <paramref name="source"/> today. True when this death went into a
        /// casualty list (sent or rewritten here) and needs no letter of its own; false for the first two.
        /// </summary>
        public static bool TakeIntoList(Pawn pawn, string source, string? occasion)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(occasion)) return false;

            LetterStack stack = Find.LetterStack;
            if (!ReferenceEquals(owner, stack) || days == null)
            {
                owner = stack;
                days = new List<Day>();
            }

            int today = GenDate.DaysPassedAt(Find.TickManager.TicksGame);
            days.RemoveAll(d => d.day != today);
            Day? group = days.Find(d => string.Equals(d.source, source, StringComparison.Ordinal));
            if (group == null)
            {
                group = new Day { day = today, source = source, occasion = occasion! };
                days.Add(group);
            }
            group.dead.Add(new Casualty { tag = Eulogy.Tag(pawn), notability = Eulogy.Notability(pawn), order = group.dead.Count });
            if (group.dead.Count < ListFrom) return false;

            string label = "Deaths: " + group.occasion;
            string text = ListText(group);
            if (group.letter == null || stack.FindByID(group.letter.letterID) == null)
            {
                group.letter = stack.ReceiveLetter(label, text, DeathLetterDefOf.Death, new List<string> { pawn.GetUniqueLoadID() });
                group.letter.location = EventLocation.Of(pawn);
            }
            else
            {
                group.letter.label = label;
                group.letter.text = text;
                group.letter.arrivalTick = Find.TickManager.TicksGame;
                group.letter.lookTargets ??= new List<string>();
                group.letter.lookTargets.Add(pawn.GetUniqueLoadID());
            }
            return true;
        }

        /// <summary>"Five of your people have died of the Steel Vale raid of day 70: Ivo, the steward, 34;
        /// Quill, a founder, 51; Tobin, 19; and two more."</summary>
        private static string ListText(Day group)
        {
            var sorted = new List<Casualty>(group.dead);
            sorted.Sort((a, b) => a.notability != b.notability ? b.notability.CompareTo(a.notability) : a.order.CompareTo(b.order));
            int n = sorted.Count;
            var named = new List<string>();
            for (int i = 0; i < n && i < Named; i++) named.Add(sorted[i].tag);
            string count = Eulogy.CountWord(n);
            string text = char.ToUpperInvariant(count[0]) + count.Substring(1) + " of your people have died of " + group.occasion + ": ";
            text += string.Join("; ", named);
            int rest = n - named.Count;
            if (rest > 0) text += "; and " + Eulogy.CountWord(rest) + " more";
            return text + ".";
        }

        /// <summary>Forgets every open list (tests).</summary>
        internal static void Clear()
        {
            owner = null;
            days = null;
        }
    }
}
