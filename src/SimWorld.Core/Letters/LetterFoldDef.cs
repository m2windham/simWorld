using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SimWorld.Defs;
using SimWorld.MindState;
using SimWorld.Sim;

namespace SimWorld.Letters
{
    /// <summary>
    /// One rule for folding a burst of same-kind letters into a list (simWorld's own; RimWorld has no fold, it
    /// stacks every letter). The first letter of a burst goes out at once; later ones that match inside
    /// <see cref="windowDays"/> are held and released as one letter when the window closes.
    ///
    /// <para/><b>Real-life analogue:</b> the First World War casualty lists. The first telegram went to the
    /// family the day it happened; the newspaper printed the rest of the week as one list. A reader learns that
    /// something is happening from the first, and how far it went from the list.
    ///
    /// <para/><b>What can never fold</b>, whatever a rule names: a letter that asks for a decision (any
    /// <see cref="ChoiceLetter"/>), a death, an era turn, a threat, and the first letter of its kind in the whole
    /// game. The first four are refused by <see cref="CanEverFold"/> in code, not by content, so a careless rule
    /// cannot delay a threat into a digest; the last is <see cref="LetterFold"/>'s <c>seenKeys</c>.
    /// </summary>
    public class LetterFoldDef : Def
    {
        /// <summary>Letter kinds this rule folds.</summary>
        public List<LetterDef> letterDefs = new List<LetterDef>();

        /// <summary>Title prefixes (the part before the first colon) this rule folds, compared without case.</summary>
        public List<string> labelPrefixes = new List<string>();

        /// <summary>Fold every letter a mental break sends, recognised by the break's own letter title
        /// (<see cref="MentalStateDef.beginLetterLabel"/>), so the rule follows the content's wording rather
        /// than copying it.</summary>
        public bool mentalBreaks;

        /// <summary>How long a burst stays open after its first letter, in days.</summary>
        public float windowDays = 5f;

        /// <summary>Title of the released list. <c>{0}</c> is how many it holds.</summary>
        public string foldLabel = "{0} more";

        /// <summary>First line of the released list. <c>{0}</c> is how many it holds, <c>{1}</c> the day the
        /// burst began.</summary>
        public string foldIntro = "{0} more since day {1}:";

        /// <summary>Letter kinds that never fold, by defName: threats, deaths, era turns and decisions.</summary>
        private static readonly HashSet<string> NeverFold = new HashSet<string>(StringComparer.Ordinal)
        {
            "ThreatBig", "ThreatSmall", "Death", "EraReached", "EndlessAgeOpened", "AcceptQuest",
        };

        [Unsaved] private HashSet<string>? mentalBreakPrefixes;

        public int WindowTicks => Math.Max(1, (int)(windowDays * GenDate.TicksPerDay));

        /// <summary>Whether any rule may hold <paramref name="letter"/>: a plain letter of a kind that is not a
        /// threat, a death, an era turn or a decision.</summary>
        public static bool CanEverFold(Letter letter)
        {
            if (letter == null || letter.def == null) return false;
            if (letter.GetType() != typeof(StandardLetter)) return false;
            if (letter.def.letterClass != typeof(StandardLetter)) return false;
            if (letter.StandsAlone) return false;
            return !NeverFold.Contains(letter.def.defName);
        }

        /// <summary>
        /// The kind of news <paramref name="letter"/> is, for grouping letters of one kind on one card: its title
        /// before the first colon, as <see cref="Prefix"/> reads it ("Caravan: Red Tribe" is "Caravan"); null for a
        /// letter that stands alone (<see cref="Letter.StandsAlone"/>) or one of the kinds that can never fold.
        /// </summary>
        public static string? FoldKindOf(Letter letter)
        {
            if (letter == null || letter.StandsAlone) return null;
            if (letter.def != null && NeverFold.Contains(letter.def.defName)) return null;
            string prefix = Prefix(letter.label);
            return prefix.Length == 0 ? null : prefix;
        }

        /// <summary>The part of a title before its first colon, trimmed: "Hiding away: Mara" gives "Hiding away".</summary>
        public static string Prefix(string label)
        {
            if (string.IsNullOrEmpty(label)) return "";
            int colon = label.IndexOf(':');
            return (colon >= 0 ? label.Substring(0, colon) : label).Trim();
        }

        /// <summary>Whether this rule folds <paramref name="letter"/>. Never true for a letter
        /// <see cref="CanEverFold"/> refuses.</summary>
        public bool Matches(Letter letter)
        {
            if (!CanEverFold(letter)) return false;
            if (letterDefs.Contains(letter.def)) return true;
            string prefix = Prefix(letter.label);
            if (prefix.Length == 0) return false;
            for (int i = 0; i < labelPrefixes.Count; i++)
            {
                if (string.Equals(labelPrefixes[i], prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return mentalBreaks && MentalBreakPrefixes().Contains(prefix);
        }

        private HashSet<string> MentalBreakPrefixes()
        {
            if (mentalBreakPrefixes != null) return mentalBreakPrefixes;
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MentalStateDef state in DefDatabase<MentalStateDef>.AllDefsListForReading)
            {
                if (string.IsNullOrEmpty(state.beginLetter)) continue;
                string label = string.IsNullOrEmpty(state.beginLetterLabel) ? state.LabelCap : state.beginLetterLabel!;
                if (!string.IsNullOrEmpty(label)) set.Add(label.Trim());
            }
            mentalBreakPrefixes = set;
            return set;
        }

        public override void ClearCachedData()
        {
            base.ClearCachedData();
            mentalBreakPrefixes = null;
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (windowDays <= 0f) yield return "windowDays must be > 0.";
            if (letterDefs.Count == 0 && labelPrefixes.Count == 0 && !mentalBreaks) yield return "folds nothing: name letterDefs, labelPrefixes or mentalBreaks.";
            foreach (LetterDef def in letterDefs)
            {
                if (def != null && NeverFold.Contains(def.defName)) yield return def.defName + " can never fold.";
            }
        }
    }

    /// <summary>
    /// The running state of one <see cref="LetterFoldDef"/>: the burst open now, the letters it holds, and
    /// every kind of letter it has ever let through (so the first of a kind always goes out at once). Owned by
    /// <see cref="LetterStack"/> and saved with it.
    /// </summary>
    public sealed class LetterFold : IExposable
    {
        public LetterFoldDef def = null!;

        /// <summary>The tick the open burst closes, or -1 with no burst open.</summary>
        public int openUntilTick = -1;

        /// <summary>The tick the open burst began.</summary>
        public int openedTick;

        /// <summary>Letters held back since the burst's first went out, oldest first.</summary>
        public List<Letter> held = new List<Letter>();

        /// <summary>Kinds (lower-cased title prefixes) this rule has already let through at least once.</summary>
        public HashSet<string> seenKeys = new HashSet<string>(StringComparer.Ordinal);

        public LetterFold()
        {
        }

        public LetterFold(LetterFoldDef def)
        {
            this.def = def ?? throw new ArgumentNullException(nameof(def));
        }

        public bool Open(int now) => openUntilTick >= 0 && now < openUntilTick;

        /// <summary>Decides one matching letter: false to send it now (and open a burst if none is open), true
        /// when it has been held for the list.</summary>
        public bool TryHold(Letter letter, int now)
        {
            string key = LetterFoldDef.Prefix(letter.label).ToLowerInvariant();
            bool first = seenKeys.Add(key);
            if (Open(now) && !first)
            {
                held.Add(letter);
                return true;
            }
            if (!Open(now))
            {
                openedTick = now;
                openUntilTick = now + def.WindowTicks;
            }
            return false;
        }

        /// <summary>The list letter for everything held, or null with nothing held. Clears the burst when its
        /// window has closed.</summary>
        public Letter? ReleaseIfDue(int now)
        {
            if (openUntilTick < 0 || now < openUntilTick) return null;
            openUntilTick = -1;
            if (held.Count == 0) return null;
            Letter list = BuildList(held, openedTick);
            held.Clear();
            return list;
        }

        private Letter BuildList(List<Letter> letters, int burstStartTick)
        {
            int count = letters.Count;
            string countText = count.ToString(CultureInfo.InvariantCulture);
            string day = (burstStartTick / GenDate.TicksPerDay).ToString(CultureInfo.InvariantCulture);
            var text = new StringBuilder();
            text.Append(string.Format(CultureInfo.InvariantCulture, def.foldIntro, countText, day));
            var targets = new List<string>();
            for (int i = 0; i < letters.Count; i++)
            {
                Letter l = letters[i];
                text.Append(i == 0 ? " " : "; ");
                text.Append(Item(l));
                if (l.lookTargets != null) targets.AddRange(l.lookTargets);
            }
            text.Append('.');
            var list = new StandardLetter
            {
                def = letters[0].def,
                label = string.Format(CultureInfo.InvariantCulture, def.foldLabel, countText),
                text = text.ToString(),
                lookTargets = targets.Count > 0 ? targets : null,
                location = letters[0].location,
            };
            return list;
        }

        /// <summary>"Hiding away: Mara" on day 34 reads "Mara (hiding away, day 34)"; a title without a colon
        /// reads as itself with its day.</summary>
        private static string Item(Letter l)
        {
            string day = (l.arrivalTick / GenDate.TicksPerDay).ToString(CultureInfo.InvariantCulture);
            int colon = l.label.IndexOf(':');
            if (colon < 0) return l.label.Trim() + " (day " + day + ")";
            string kind = l.label.Substring(0, colon).Trim().ToLowerInvariant();
            string who = l.label.Substring(colon + 1).Trim();
            return who + " (" + kind + ", day " + day + ")";
        }

        public void ExposeData()
        {
            LetterFoldDef? d = def;
            Scribe_Defs.Look(ref d, "def");
            def = d!;
            Scribe_Values.Look(ref openUntilTick, "openUntilTick", -1);
            Scribe_Values.Look(ref openedTick, "openedTick");
            List<Letter>? h = held;
            Scribe_Collections.Look(ref h, "held", LookMode.Deep);
            held = h ?? new List<Letter>();
            List<string>? keys = new List<string>(seenKeys);
            Scribe_Collections.Look(ref keys, "seenKeys", LookMode.Value);
            seenKeys = new HashSet<string>(keys ?? new List<string>(), StringComparer.Ordinal);
        }
    }
}
