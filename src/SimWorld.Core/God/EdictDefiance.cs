using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Thoughts;

namespace SimWorld.God
{
    /// <summary>
    /// A standing order the town has resented for months stops being obeyed (backlog 91, round 6 engagement review).
    ///
    /// <para/><b>What was wrong.</b> A standing order wears on the people (<see cref="EdictWear"/>) and the town says so
    /// (<see cref="EdictReview"/>), but nothing came of saying so. Militarist seed 99 kept the call to arms from day 14
    /// to day 600; from about day 197 thirty to fifty-nine people "broke under the strain" every five days for four
    /// hundred days, and the town asked to lay down arms four times. A great works mandate did the same to a builder
    /// town for four hundred days. A loop with no end is not a hardship, it is a dull stretch.
    ///
    /// <para/><b>The history it follows.</b> An order is only as strong as the people who carry it out. In 1917 half the
    /// French divisions on the Western Front refused to attack again until they were given rest and leave. The Roman
    /// plebs walked out of the city in 494 BC rather than serve under the debt laws. The English poll tax of 1380 was
    /// met by the rising of 1381, and the poll tax of 1990 was dropped within a year of the refusals to pay. In each case
    /// the measure was resented for months, the grievance was spoken, and when nothing changed people stopped obeying
    /// it. So here: when a town has written its grievance (<see cref="EdictReview"/>) <see cref="GrievancesToDefy"/> times
    /// within <see cref="WindowDays"/> days, the standing order weighing most on its people at the last of them lapses.
    /// The town tells the player in a letter, the order stands down as a rescinded one does, and the player may give it
    /// again: it starts fresh, so its wear starts again from new.
    ///
    /// <para/>This does not refuse the player's choice: the order was given, kept, and paid for with months of breakdowns,
    /// and the lapse is what keeping it against the town's will comes to. Our own rule (translation); RimWorld's
    /// policies never lapse. The counts are this port's own reading of that history, pinned in tests by behaviour (three
    /// grievances in a season end the order, two do not, another cause does not), not by value.
    /// </summary>
    public static class EdictDefiance
    {
        /// <summary>How many grievance letters naming the same order it takes before the town stops heeding it.</summary>
        public const int GrievancesToDefy = 3;

        /// <summary>The span those letters must fall in: a season and a half. Grievance letters come at most once a
        /// month (<see cref="EdictReview.GrievanceSpacingDays"/>), so three in a row take at least two months.</summary>
        public const int WindowDays = 100;

        /// <summary>Chronicle prefix of a lapse.</summary>
        public const string ChroniclePrefix = "Order lapsed: ";

        /// <summary>
        /// Called once a grievance letter has been written and recorded: when the chronicle holds
        /// <see cref="GrievancesToDefy"/> grievances within <see cref="WindowDays"/> days, none of them before the last
        /// order lapsed, and the heaviest cause now comes from a standing order in force (<see cref="EdictWear.SourceOf"/>),
        /// that order lapses. The grievances need not all name the same order: in militarist seed 99 the call to arms,
        /// then the great works mandate, then industrial mobilization each weighed most in turn while two thirds of the
        /// town broke, and it is the order weighing most when patience runs out that stops being heeded. Returns the
        /// order that lapsed, or null.
        /// </summary>
        public static EdictDef? AfterGrievance(string town, string causeLabel, ThoughtDef topCause, int now)
        {
            if (topCause == null || Find.God == null || Find.Storyteller == null) return null;
            EdictDef? edict = EdictWear.SourceOf(topCause);
            if (edict == null || !EdictWear.Wears(edict)) return null;

            int since = Math.Max(now - WindowDays * GenDate.TicksPerDay, LastLapseTick() + 1);
            int count = GrievancesSince(since);
            if (count < GrievancesToDefy) return null;

            int stood = EdictWear.DaysInForce(edict);
            if (!Find.God.Lapse(edict, ChroniclePrefix + edict.LabelCap + ", the people of " + town + " no longer heed it.")) return null;

            Find.LetterStack?.ReceiveLetter("The people no longer heed " + EdictReview.OrderPhrase(edict), Text(edict, town, count, stood),
                LetterDefOf.NegativeEvent);
            return edict;
        }

        /// <summary>The grievance entries at or after <paramref name="sinceTick"/>.</summary>
        public static int GrievancesSince(int sinceTick)
        {
            IReadOnlyList<ChronicleEntry> chronicle = Find.Storyteller.Chronicle;
            int count = 0;
            for (int i = chronicle.Count - 1; i >= 0; i--)
            {
                if (chronicle[i].tick < sinceTick) break;
                if (chronicle[i].incidentDefName.StartsWith(EdictReview.GrievanceChroniclePrefix, StringComparison.Ordinal)) count++;
            }
            return count;
        }

        /// <summary>The tick of the last lapse the chronicle holds, or -1.</summary>
        public static int LastLapseTick()
        {
            IReadOnlyList<ChronicleEntry> chronicle = Find.Storyteller.Chronicle;
            for (int i = chronicle.Count - 1; i >= 0; i--)
            {
                if (chronicle[i].incidentDefName.StartsWith(ChroniclePrefix, StringComparison.Ordinal)) return chronicle[i].tick;
            }
            return -1;
        }

        /// <summary>"Three times in recent months a third or more of Bramblemarsh has been at breaking point, and what
        /// weighs on them most now is the order to take up arms, which has stood 466 days. They no longer heed it: it has
        /// lapsed. It can be given again, and starts fresh."</summary>
        public static string Text(EdictDef edict, string town, int grievances, int stood)
        {
            string text = Words(grievances) + " times in recent months a third or more of " + town + " has been at breaking point, and what weighs on them most now is "
                + EdictReview.OrderPhrase(edict) + (stood >= 0 ? ", which has stood " + stood.ToString(CultureInfo.InvariantCulture) + " days" : "")
                + ". They no longer heed it: it has lapsed.";
            int wait = edict.cooldownDays > 0f ? (int)Math.Ceiling(edict.cooldownDays) : 0;
            text += wait > 0
                ? " It can be given again in " + wait.ToString(CultureInfo.InvariantCulture) + (wait == 1 ? " day" : " days") + ", and starts fresh."
                : " It can be given again, and starts fresh.";
            return text;
        }

        private static string Words(int n) => n switch
        {
            3 => "Three",
            4 => "Four",
            5 => "Five",
            _ => n.ToString(CultureInfo.InvariantCulture),
        };
    }
}
