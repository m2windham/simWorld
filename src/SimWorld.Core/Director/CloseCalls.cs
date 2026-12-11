using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// Close calls written into the history (engagement lane L4; tension blueprint C6, stories blueprint E):
    /// the raid that came nearest to breaking the town and did not, the fewest days of food a winter left.
    /// Near-misses and recoveries are what make a run worth telling somebody about (<c>CLAUDE.md</c>, "the
    /// player is the point"), and nothing recorded them: a raid that downed half the defenders and killed one
    /// left the same trace as one that downed nobody.
    ///
    /// <para/><b>Each kind is a record, so each is bounded.</b> A close call of a kind is written only when it
    /// is closer than every one of that kind before it (<see cref="CloseCallLedger"/>), the same ratchet the
    /// curator's worst day and heaviest blow use, so they come less often the longer a run goes. Every line
    /// starts "Close call:" and is always a moment (<see cref="MomentCurator"/>).
    ///
    /// <para/><b>Callers.</b> <see cref="NoteRaidHeld"/> is for whoever closes a raid's account (it knows how
    /// many came, how many stood, fell and went down). <see cref="Note"/> is the general form, for another
    /// kind of close call such as the hungriest the stores have been: the caller names the kind, how close
    /// it was (higher is closer), and the sentence.
    /// </summary>
    public static class CloseCalls
    {
        /// <summary>Kind for the most outnumbered raid the town held.</summary>
        public const string OutnumberedKind = "OutnumberedRaidHeld";

        /// <summary>Kind for a raid that put at least half the defenders down and killed at most one.</summary>
        public const string NearMissKind = "RaidNearMiss";

        /// <summary>The line prefix, and the curator's category for every close call.</summary>
        public const string Category = "Close call";

        /// <summary>
        /// Writes "Close call: <paramref name="text"/>" when <paramref name="closeness"/> beats every close call of
        /// <paramref name="kind"/> before it. Returns whether it was written. The text completes the sentence and
        /// carries its own facts: who, how many, which day. Does nothing without a storyteller.
        /// </summary>
        public static bool Note(string kind, float closeness, string text)
        {
            if (string.IsNullOrEmpty(kind)) throw new ArgumentException("A close call needs a kind.", nameof(kind));
            if (string.IsNullOrEmpty(text)) throw new ArgumentException("A close call needs a sentence.", nameof(text));
            Storyteller? st = Find.Storyteller;
            if (st == null || !st.moments.CloseCallRecords.Beats(kind, closeness)) return false;
            st.RecordChronicle(Category + ": " + text);
            return true;
        }

        /// <summary>
        /// A raid the town came through. <paramref name="raiders"/> came, <paramref name="defenders"/> stood
        /// against them, <paramref name="ourDowned"/> of those went down (the dead among them) and
        /// <paramref name="ourDead"/> died. Writes at most one line: the near-miss when at least half the
        /// defenders went down and at most one died (closeness is the share downed), else the most outnumbered
        /// raid held when the band outnumbered the defenders (closeness is raiders per defender). A raid that
        /// killed more than one is not a close call; the death letters and the worst day tell it.
        /// </summary>
        public static bool NoteRaidHeld(string band, int raiders, int defenders, int ourDowned, int ourDead, int tick)
        {
            if (raiders <= 0 || defenders <= 0) return false;
            string day = GenDate.DaysPassedAt(tick).ToString(CultureInfo.InvariantCulture);
            string who = string.IsNullOrEmpty(band) ? "the raiders" : band;

            if (ourDead <= 1 && ourDowned * 2 >= defenders)
            {
                string lost = ourDead == 0 ? "and nobody died" : "and one died";
                string text = Num(ourDowned) + " of " + Num(defenders) + " defenders went down against " + who
                    + " on day " + day + ", " + lost + ".";
                if (Note(NearMissKind, (float)ourDowned / defenders, text)) return true;
            }

            if (ourDead <= 1 && raiders > defenders)
            {
                string text = Num(defenders) + " held off " + Num(raiders) + " of " + who + " on day " + day
                    + ", the most the town has ever faced for its numbers.";
                return Note(OutnumberedKind, (float)raiders / defenders, text);
            }
            return false;
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The closest call of each kind so far (<see cref="CloseCalls"/>), saved with the curator.</summary>
    public sealed class CloseCallLedger : IExposable
    {
        private Dictionary<string, float> closest = new Dictionary<string, float>(StringComparer.Ordinal);

        /// <summary>The closest call of <paramref name="kind"/> so far, or null before the first.</summary>
        public float? Closest(string kind) => closest.TryGetValue(kind, out float v) ? v : (float?)null;

        /// <summary>Whether <paramref name="closeness"/> beats every call of <paramref name="kind"/> so far; if
        /// it does, it becomes the record.</summary>
        public bool Beats(string kind, float closeness)
        {
            if (closest.TryGetValue(kind, out float best) && closeness <= best) return false;
            closest[kind] = closeness;
            return true;
        }

        public void ExposeData()
        {
            List<string>? kinds = Scribe.mode == LoadSaveMode.Saving ? new List<string>(closest.Keys) : null;
            List<float>? values = null;
            if (kinds != null)
            {
                kinds.Sort(StringComparer.Ordinal);
                values = new List<float>(kinds.Count);
                foreach (string k in kinds) values.Add(closest[k]);
            }
            Scribe_Collections.Look(ref kinds, "kinds", LookMode.Value);
            Scribe_Collections.Look(ref values, "values", LookMode.Value);
            if (Scribe.mode != LoadSaveMode.LoadingVars) return;
            closest = new Dictionary<string, float>(StringComparer.Ordinal);
            if (kinds == null || values == null) return;
            for (int i = 0; i < kinds.Count && i < values.Count; i++) closest[kinds[i]] = values[i];
        }
    }
}
