using System;
using System.Collections.Generic;
using System.Globalization;
using SimWorld.Sim;

namespace SimWorld.Factions
{
    /// <summary>What one people owes us in blood, and we them (see <see cref="BloodLedger"/>).</summary>
    public sealed class BloodDebt : IExposable
    {
        /// <summary>How many of the owed dead are named; the rest are counted.</summary>
        public const int NamesKept = 3;

        // The people is kept by its load id, not as a save reference: the ledger lives in the storyteller, which is
        // saved and loaded on its own as well as inside a game, and a debt must not make that load fail for want of
        // the faction list beside it. Looked up when first asked for (the faction manager is loaded by then).
        private string factionId = "";
        private Faction? factionCache;

        /// <summary>The people this debt is kept with.</summary>
        public Faction? faction
        {
            get
            {
                if (factionCache == null && factionId.Length > 0) factionCache = Lookup(factionId);
                return factionCache;
            }
            set
            {
                factionCache = value;
                factionId = value?.GetUniqueLoadID() ?? "";
            }
        }

        /// <summary>The load id of <see cref="faction"/>, kept even while the faction itself is not yet loaded.</summary>
        public string FactionId => factionId;

        private static Faction? Lookup(string id)
        {
            IReadOnlyList<Faction>? all = Find.FactionManager?.AllFactionsListForReading;
            if (all == null) return null;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].GetUniqueLoadID() == id) return all[i];
            }
            return null;
        }

        /// <summary>Our people they have killed, ever.</summary>
        public int ourDeadEver;

        /// <summary>Their fighters who fell against us, ever.</summary>
        public int theirDeadEver;

        /// <summary>Our dead not yet avenged.</summary>
        public int owed;

        /// <summary>Raids of theirs that reached one of our towns, ever.</summary>
        public int raidsEver;

        /// <summary>Raiders those raids brought, ever: with <see cref="raidsEver"/>, the size of the war parties they
        /// send against us (<see cref="PeaceOffers"/> weighs their losses against it).</summary>
        public int raidersSentEver;

        /// <summary>Raids of theirs we beat off, ever.</summary>
        public int raidsBeatenOffEver;

        /// <summary>The first of the unavenged dead, by name.</summary>
        public List<string> owedNames = new List<string>();

        /// <summary>The day they killed the most of ours: how many, when, and the first of them by name.</summary>
        public int worstDayDead;
        public int worstDayTick = -1;
        public string worstDayName = "";

        /// <summary>Times the debt was paid back.</summary>
        public int avengedTimes;
        public int lastAvengedTick = -1;

        // The day being counted toward the worst day.
        private int countingDay = -1;
        private int countingDayDead;
        private string countingDayName = "";
        private int countingDayTick = -1;

        internal void AddOurDead(int count, IReadOnlyList<string>? names, int tick)
        {
            if (count <= 0) return;
            ourDeadEver += count;
            owed += count;
            string first = "";
            if (names != null)
            {
                for (int i = 0; i < names.Count; i++)
                {
                    if (string.IsNullOrEmpty(names[i])) continue;
                    if (first.Length == 0) first = names[i];
                    if (owedNames.Count < NamesKept && !owedNames.Contains(names[i])) owedNames.Add(names[i]);
                }
            }

            int day = GenDate.DaysPassedAt(tick);
            if (day != countingDay)
            {
                countingDay = day;
                countingDayDead = 0;
                countingDayName = "";
                countingDayTick = tick;
            }
            countingDayDead += count;
            if (countingDayName.Length == 0) countingDayName = first;
            if (countingDayDead > worstDayDead)
            {
                worstDayDead = countingDayDead;
                worstDayTick = countingDayTick;
                worstDayName = countingDayName;
            }
        }

        internal void Settle(int tick)
        {
            owed = 0;
            owedNames.Clear();
            avengedTimes++;
            lastAvengedTick = tick;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref factionId, "faction", "");
            if (Scribe.mode == LoadSaveMode.LoadingVars) factionCache = null;
            Scribe_Values.Look(ref ourDeadEver, "ourDeadEver");
            Scribe_Values.Look(ref theirDeadEver, "theirDeadEver");
            Scribe_Values.Look(ref owed, "owed");
            Scribe_Values.Look(ref raidsEver, "raidsEver");
            Scribe_Values.Look(ref raidersSentEver, "raidersSentEver");
            Scribe_Values.Look(ref raidsBeatenOffEver, "raidsBeatenOffEver");
            List<string>? names = owedNames;
            Scribe_Collections.Look(ref names, "owedNames", LookMode.Value);
            owedNames = names ?? new List<string>();
            Scribe_Values.Look(ref worstDayDead, "worstDayDead");
            Scribe_Values.Look(ref worstDayTick, "worstDayTick", -1);
            Scribe_Values.Look(ref worstDayName, "worstDayName", "");
            Scribe_Values.Look(ref avengedTimes, "avengedTimes");
            Scribe_Values.Look(ref lastAvengedTick, "lastAvengedTick", -1);
            Scribe_Values.Look(ref countingDay, "countingDay", -1);
            Scribe_Values.Look(ref countingDayDead, "countingDayDead");
            Scribe_Values.Look(ref countingDayName, "countingDayName", "");
            Scribe_Values.Look(ref countingDayTick, "countingDayTick", -1);
        }
    }

    /// <summary>
    /// Blood debts between the town and each people that has raided it (lane L3, stories D).
    ///
    /// <para/><b>Why.</b> On chaotic-99 the Steel Vale band killed twenty of twenty-six on day 71, and the next
    /// raid letter from them still read "Steel Vale have always been enemies of your people", as if nothing had
    /// passed between the two. The raider who cut down half a town and one that never touched it read alike.
    ///
    /// <para/><b>The real-world shape.</b> Feuds kept count. The Icelandic sagas, the Albanian Kanun and the
    /// Hatfield-McCoy feud all turn on a tally of the dead on both sides, and on the act that pays it back: a
    /// burned farmstead, a victory on the field, a wergild. The count drove the next act; paying it closed the
    /// account until the next killing.
    ///
    /// <para/><b>What it does, and what it must not.</b> Per people: our dead it killed (credited by the raid's
    /// account, <see cref="Director.RaidAccounts"/>, the unwatched raid's outcome and the strike's), its fighters who
    /// fell against us, the worst day, and the dead not yet avenged. <see cref="Director.RaidCause.WhyHostile"/>
    /// names the debt. A strike that burns their camp, or a raid of theirs beaten off at a higher cost to them than
    /// to us, writes "Avenged" to the chronicle and settles the debt. <b>Text only</b>: nothing here sizes, times or
    /// aims a raid. A grudge that quietly grew the next war party would be a hidden lever, and the debt is shown so
    /// the player can act on it (a strike), not so the dice can.
    /// </summary>
    public sealed class BloodLedger : IExposable
    {
        private List<BloodDebt> debts = new List<BloodDebt>();

        public IReadOnlyList<BloodDebt> Debts => debts;

        /// <summary>The debt kept with <paramref name="faction"/>, or null when nothing has passed between us.</summary>
        public BloodDebt? Of(Faction? faction)
        {
            if (faction == null) return null;
            for (int i = 0; i < debts.Count; i++)
            {
                if (debts[i].FactionId == faction.GetUniqueLoadID()) return debts[i];
            }
            return null;
        }

        private BloodDebt Get(Faction faction)
        {
            BloodDebt? d = Of(faction);
            if (d != null) return d;
            d = new BloodDebt { faction = faction };
            debts.Add(d);
            return d;
        }

        /// <summary><paramref name="count"/> of our people killed by <paramref name="faction"/> at
        /// <paramref name="tick"/>; <paramref name="names"/> names as many of them as are known.</summary>
        public void CreditOurDead(Faction? faction, int count, IReadOnlyList<string>? names, int tick)
        {
            if (faction == null || count <= 0) return;
            Get(faction).AddOurDead(count, names, tick);
        }

        /// <summary><paramref name="count"/> of <paramref name="faction"/>'s fighters fell against us.</summary>
        public void CreditTheirDead(Faction? faction, int count)
        {
            if (faction == null || count <= 0) return;
            Get(faction).theirDeadEver += count;
        }

        /// <summary>A raid of <paramref name="faction"/>'s, <paramref name="came"/> strong, reached one of our towns and
        /// is over; <paramref name="beatenOff"/> when we beat it off.</summary>
        public void CreditRaid(Faction? faction, int came, bool beatenOff)
        {
            if (faction == null) return;
            BloodDebt d = Get(faction);
            d.raidsEver++;
            d.raidersSentEver += Math.Max(0, came);
            if (beatenOff) d.raidsBeatenOffEver++;
        }

        /// <summary>The unavenged dead owed by <paramref name="faction"/>.</summary>
        public int Owed(Faction? faction) => Of(faction)?.owed ?? 0;

        /// <summary>
        /// Settles <paramref name="faction"/>'s debt with the act <paramref name="how"/> (a clause such as "the
        /// burning of their camp at Fenfell"), writes the "Avenged" chronicle line, and returns the sentence for the
        /// letter that reports the act. Null, and nothing done, when nothing is owed.
        /// </summary>
        public string? Avenge(Faction? faction, string how, int tick)
        {
            BloodDebt? d = Of(faction);
            if (d == null || d.owed <= 0) return null;
            string sentence = "Avenged: " + how + " pays back " + faction!.name + " for " + DeadPhrase(d.owedNames, d.owed) + ".";
            d.Settle(tick);
            Find.Storyteller?.RecordChronicle(sentence);
            return sentence;
        }

        /// <summary>"Grimshaw", "Grimshaw and Tamsin", "Grimshaw, Tamsin and 18 others", "3 of our people".</summary>
        public static string DeadPhrase(IReadOnlyList<string> names, int count)
        {
            int named = Math.Min(names.Count, count);
            if (named == 0) return count == 1 ? "one of our people" : count.ToString(CultureInfo.InvariantCulture) + " of our people";
            int rest = count - named;
            var parts = new List<string>();
            for (int i = 0; i < named; i++) parts.Add(names[i]);
            if (rest > 0) parts.Add(rest == 1 ? "one other" : rest.ToString(CultureInfo.InvariantCulture) + " others");
            if (parts.Count == 1) return parts[0];
            return string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }

        /// <summary>"day 71", counting the first day as day 1.</summary>
        public static string DayOf(int tick) => "day " + GameDay.Of(tick);

        /// <summary>
        /// The clause <see cref="Director.RaidCause.WhyHostile"/> adds: " They owe us blood: they killed Grimshaw and
        /// 19 others on day 71, and 23 of ours in all." Empty when nothing is owed.
        /// </summary>
        public string DebtClause(Faction faction)
        {
            BloodDebt? d = Of(faction);
            if (d == null || d.owed <= 0) return "";
            string text;
            if (d.worstDayDead >= 2 && d.worstDayTick >= 0 && d.worstDayTick > d.lastAvengedTick)
            {
                string who = d.worstDayName.Length > 0
                    ? d.worstDayName + (d.worstDayDead > 1 ? " and " + (d.worstDayDead - 1) + (d.worstDayDead == 2 ? " other" : " others") : "")
                    : d.worstDayDead + " of our people";
                text = " They owe us blood: they killed " + who + " on " + DayOf(d.worstDayTick);
                if (d.owed > d.worstDayDead) text += ", and " + d.owed + " of ours in all";
                return text + ".";
            }
            return " They owe us blood for " + DeadPhrase(d.owedNames, d.owed) + ".";
        }

        public void ExposeData()
        {
            List<BloodDebt>? list = debts;
            Scribe_Collections.Look(ref list, "debts", LookMode.Deep);
            debts = list ?? new List<BloodDebt>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit) debts.RemoveAll(d => d == null || d.FactionId.Length == 0);
        }
    }
}
