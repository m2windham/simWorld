using System.Collections.Generic;
using System.Globalization;
using System.Text;

using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Conditions
{
    /// <summary>
    /// A spell of cold or heat that is hurting our people is told while it lasts, and its dead are named when it ends
    /// (backlog item 128; simWorld's own: RimWorld leaves this to its hypothermia alert and a letter per death).
    ///
    /// <para/><b>The problem.</b> On trader-99 a cold snap took nineteen small children and babies to serious hypothermia
    /// on its first day (day 474) and killed seven on its third, and the only word the player had before the death
    /// letters was the snap's own opening line about crops. A town knows when its children are freezing: the mothers
    /// are carrying them to the fire, and the elders are saying so.
    ///
    /// <para/><b>Real-life analogue.</b> In the great frost of 1709 parish clergy wrote to their bishops while it lasted,
    /// of the poor and the infants dying of it; in the 1995 Chicago heat the alarm went up from the morgue and the
    /// hospitals within days, before the heat had broken. Who was dying, and how many, was the news; the weather itself
    /// was background.
    ///
    /// <para/><b>What it does.</b> Every hour while a spell of cold or heat lasts
    /// (<see cref="GameCondition.HarmHediff"/> not null) it counts the town's living people at the
    /// <see cref="TemperatureInjuryStage.Serious"/> stage or worse of that harm. The first time there are any it sends
    /// one letter saying how many, how many of them are small children or babies, and how many can no longer stand.
    /// It keeps the people it saw in danger, and when one of them dies it notes the name and whether a child, so the
    /// spell's end can name its dead (<see cref="GameCondition.End"/>). One warning per spell: the death letters and the
    /// end of the spell carry what follows.
    /// </summary>
    public static class WeatherHarmWatch
    {
        /// <summary>How often a spell looks at its people: once an hour, well inside the days a serious case takes to
        /// kill.</summary>
        public const int IntervalTicks = GenDate.TicksPerHour;

        /// <summary>Names a spell's end letter lists before "and N more".</summary>
        public const int NamesShown = 4;

        /// <summary>Who is in danger from <paramref name="harm"/> among <paramref name="people"/>: alive, and at its serious
        /// stage or worse.</summary>
        public static List<Pawn> InDanger(IEnumerable<Pawn> people, HediffDef harm)
        {
            var found = new List<Pawn>();
            foreach (Pawn p in people)
            {
                if (p == null || p.Dead || p.health?.hediffSet == null) continue;
                Hediff? h = p.health.hediffSet.GetFirstHediffOfDef(harm);
                if (h != null && h.CurStageIndex >= (int)TemperatureInjuryStage.Serious) found.Add(p);
            }
            return found;
        }

        /// <summary>A baby or a small child (under 13): a small body loses its warmth, or its water, far faster. The one
        /// definition the raiders and the cold-work rule use too (<see cref="AI.SparedChildren.IsSmallChild"/>); a
        /// teenager, whose life stage the content also files as a child's, is not called one in a letter.</summary>
        public static bool IsSmallChild(Pawn p) => p != null && AI.SparedChildren.IsSmallChild(p);

        /// <summary>The living citizens of every town the spell reaches that has a map (<see cref="Research.EraConditionContext.MeasuredSettlements"/>).</summary>
        public static List<Pawn> OurPeople()
        {
            var people = new List<Pawn>();
            List<World.Settlement> towns = Research.EraConditionContext.MeasuredSettlements();
            for (int t = 0; t < towns.Count; t++)
            {
                IReadOnlyList<Pawn> citizens = towns[t].Citizens;
                for (int i = 0; i < citizens.Count; i++)
                {
                    if (citizens[i] != null && !citizens[i].Dead) people.Add(citizens[i]);
                }
            }
            return people;
        }

        /// <summary>
        /// One look for <paramref name="condition"/> over <paramref name="people"/>: notes the dead among those it saw in
        /// danger, adds the newly endangered, and sends the warning the first time anyone is. Public so a test can drive
        /// it without a map.
        /// </summary>
        public static void Sample(GameCondition condition, IEnumerable<Pawn> people)
        {
            HediffDef? harm = condition.HarmHediff;
            if (harm == null) return;
            condition.NoteHarmDead();
            List<Pawn> danger = InDanger(people, harm);
            for (int i = 0; i < danger.Count; i++) condition.Endanger(danger[i]);
            if (danger.Count == 0 || condition.harmWarned) return;
            condition.harmWarned = true;
            Find.LetterStack?.ReceiveLetter(WarningLabel(harm), WarningText(condition, danger, harm), LetterDefOf.ThreatBig);
        }

        /// <summary>"The cold is killing" / "The heat is killing".</summary>
        public static string WarningLabel(HediffDef harm) =>
            harm == TemperatureDefOf.Hypothermia ? "The cold is killing" : "The heat is killing";

        /// <summary>The warning: who is in danger, how many are children and how many are down, and how long the spell
        /// has to run.</summary>
        public static string WarningText(GameCondition condition, IReadOnlyList<Pawn> danger, HediffDef harm)
        {
            bool cold = harm == TemperatureDefOf.Hypothermia;
            int children = 0, down = 0;
            for (int i = 0; i < danger.Count; i++)
            {
                if (IsSmallChild(danger[i])) children++;
                if (danger[i].Downed) down++;
            }
            string label = condition.def?.label ?? (cold ? "cold" : "heat");
            var text = new StringBuilder();
            text.Append("The ").Append(label).Append(" has ").Append(Count(danger.Count, "of our people"))
                .Append(cold ? " freezing: " : " struck down by the heat: ")
                .Append(Names(danger)).Append('.');
            if (children > 0)
            {
                text.Append(' ').Append(children == danger.Count
                    ? (danger.Count == 1 ? "It is a small child." : "All of them are small children or babies.")
                    : Num(children) + " of them " + (children == 1 ? "is a small child or a baby." : "are small children or babies."));
                text.Append(cold
                    ? " A small body loses its warmth far faster than a grown one."
                    : " A small body overheats far faster than a grown one.");
            }
            if (down > 0) text.Append(' ').Append(down == danger.Count ? "None of them can stand." : Num(down) + " can no longer stand.");
            text.Append(cold
                ? " Without a fire and a roof over them some will die of it"
                : " Without shade, water and rest some will die of it");
            int left = condition.TicksLeft;
            text.Append(condition.Permanent || left == int.MaxValue
                ? "."
                : ", and the " + label + " has about " + Days(left / (float)GenDate.TicksPerDay) + " still to run.");
            return text.ToString();
        }

        /// <summary>"Hester, Verity, Yorick, Persephone and 3 more".</summary>
        public static string Names(IReadOnlyList<Pawn> pawns)
        {
            var names = new List<string>();
            for (int i = 0; i < pawns.Count; i++) names.Add(pawns[i].Label);
            return Letters.SeasonDispatch.ListOf(names, NamesShown);
        }

        /// <summary>", all of them small children: Hester, Verity and Yorick" for the spell's dead, or "" when it saw none
        /// of them die. <paramref name="killed"/> is the ledger's count, which may be more than the names seen.</summary>
        public static string DeadDetail(int killed, IReadOnlyList<string> names, int children)
        {
            if (killed <= 0 || names.Count == 0) return "";
            return ChildrenClause(killed, children) + ": " + Letters.SeasonDispatch.ListOf(names, NamesShown);
        }

        /// <summary>", all of them small children or babies", ", 3 of them small children or babies", or "" with none.</summary>
        public static string ChildrenClause(int killed, int children)
        {
            if (killed <= 0 || children <= 0) return "";
            if (children >= killed) return killed == 1 ? ", a small child" : ", all of them small children or babies";
            return ", " + Num(children) + " of them " + (children == 1 ? "a small child" : "small children or babies");
        }

        private static string Count(int n, string what) => (n == 1 ? "one" : Num(n)) + " " + what;

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        private static string Days(float days)
        {
            if (days < 1f) return "less than a day";
            string n = days.ToString(days < 10f ? "0.#" : "0", CultureInfo.InvariantCulture);
            return n == "1" ? "a day" : n + " days";
        }
    }
}
