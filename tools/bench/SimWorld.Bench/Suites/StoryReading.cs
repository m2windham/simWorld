using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Director;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Sim;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// Everything a player would read, as it arrives: each letter (label and body) and each chronicle line, with its
    /// day, and at the end the run recap a host draws on its story screen. For reading a long run the way a player
    /// would, to find lines that are wrong, contradictory or strange. Off unless the environment variable
    /// <c>SIMWORLD_STORY</c> is set, so no existing log changes. Reads only: it draws no random number.
    /// </summary>
    internal sealed class StoryReading
    {
        public static bool Enabled => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SIMWORLD_STORY"));

        private int chronicleTick = -1;

        public StoryReading()
        {
            Find.LetterStack.LetterReceived += OnLetter;
        }

        private static string Day(int tick) =>
            (tick / GenDate.TicksPerDay).ToString(CultureInfo.InvariantCulture);

        private static void OnLetter(Letter l)
        {
            string body = (l.text ?? "").Replace("\n", " | ");
            string choices = "";
            if (l is ChoiceLetter c && c.choices.Count > 0)
            {
                var labels = new List<string>();
                foreach (LetterChoice ch in c.choices) labels.Add(ch.label);
                choices = " [choices: " + string.Join(" / ", labels) + "]";
            }
            Console.WriteLine("  letter d" + Day(l.arrivalTick) + " (" + (l.def?.defName ?? "-") + ") " + l.label + " :: " + body + choices);
        }

        /// <summary>Print the chronicle lines written since the last call. Call once a day.</summary>
        public void Daily()
        {
            IReadOnlyList<ChronicleEntry> chronicle = Find.Storyteller.Chronicle;
            int start = chronicle.Count;
            while (start > 0 && chronicle[start - 1].tick > chronicleTick) start--;
            for (int i = start; i < chronicle.Count; i++)
            {
                ChronicleEntry e = chronicle[i];
                Console.WriteLine("  chron d" + Day(e.tick) + " " + e.incidentDefName
                    + (string.IsNullOrEmpty(e.targetLabel) ? "" : " @" + e.targetLabel)
                    + (e.reason == null ? "" : " because " + e.reason)
                    + (e.isMoment ? " [moment]" : ""));
                if (e.tick > chronicleTick) chronicleTick = e.tick;
            }
        }

        /// <summary>Print the recap as a story screen would show it.</summary>
        public static void Recap()
        {
            GodViewSnapshot snap = GodViewSnapshot.Capture();
            RunRecap? r = snap.Recap;
            Console.WriteLine();
            Console.WriteLine("story recap:");
            if (r == null)
            {
                Console.WriteLine("  (none)");
                return;
            }
            Console.WriteLine("  " + r.TownName + ", outcome " + r.Outcome + ", ending " + r.Ending + ", cause " + r.Cause
                + ", days " + r.FoundedDay + "-" + r.EndDay);
            Console.WriteLine("  headline: " + r.Headline);
            Console.WriteLine("  closing: " + r.ClosingLine);
            foreach (RecapChapter ch in r.Chapters)
            {
                Console.WriteLine("  chapter " + ch.Index + " " + ch.Label + " (d" + ch.StartDay + "-" + ch.EndDay + ")");
                foreach (RecapHighlight h in ch.Highlights)
                    Console.WriteLine("    d" + h.Day + " " + h.Kind + " [" + h.Category + "] " + h.Title + " :: " + h.Line
                        + (string.IsNullOrEmpty(h.Person) ? "" : " (person " + h.Person + ")")
                        + (string.IsNullOrEmpty(h.Place) ? "" : " (place " + h.Place + ")"));
            }
            foreach (RecapPerson p in r.People) Console.WriteLine("  person " + p.Role + " " + p.Name + " :: " + p.Line);
            RecapTotals t = r.Totals;
            Console.WriteLine("  totals: peak " + t.PeakPopulation + ", births " + t.Births + ", deaths " + t.Deaths
                + ", raids met " + t.RaidsMet + ", withstood " + t.RaidsWithstood + ", built " + t.Built
                + ", research " + t.ResearchCompleted + ", ages " + t.AgesReached + ", comebacks " + t.Comebacks
                + ", days " + t.DaysLived);
            foreach (DeathCauseLine d in t.DeathsByCause) Console.WriteLine("    death cause " + d.Cause + " " + d.Count);
            foreach (RecapStat s in t.Stats) Console.WriteLine("    stat " + s.Key + " " + s.Label + " = " + s.Value);
            Console.WriteLine("  ending offer: available " + snap.Ending.Available + ", " + snap.Ending.Kind + ", " + snap.Ending.Label + " :: " + snap.Ending.Reason);
        }
    }
}
