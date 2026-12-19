using System;
using System.Collections.Generic;
using System.Globalization;
using SimWorld.Letters;
using SimWorld.Sim;

namespace SimWorld.Factions
{
    /// <summary>
    /// Tells the player when one of their treaties with a fixed term is about to run out, and when it has (simWorld's
    /// own; RimWorld has no treaties). Before this a 60-day non-aggression pact ended in silence, and a player who
    /// signed it again read three "Treaty signed" lines for the same pact and no word in between (engagement round 4,
    /// builder seed 101, days 50, 110 and 170).
    /// <para/>
    /// A term running out is a decision: sign again or let it go. Real treaties were watched the same way; the Thirty
    /// Years' Peace of 446 BC was renegotiated as its term ran, and truces in medieval Iberia were renewed season by
    /// season by envoys who knew the date. The warning comes <see cref="WarnDays"/> ahead so there is time to act.
    /// <para/>
    /// Stateless: each letter is sent on the one daily check whose day holds its moment (the warning day, the day it
    /// runs out), so nothing needs saving and a load cannot send one twice.
    /// </summary>
    public static class TreatyLapse
    {
        /// <summary>Days of warning before a term ends. UNSOURCED: long enough to answer before it runs out.</summary>
        public const int WarnDays = 5;

        /// <summary>A treaty signed again within this many days of the last one of its kind ending (or before it
        /// ended) is a renewal, and the chronicle says so.</summary>
        public const int RenewalDays = 30;

        /// <summary>Call once per game tick (from <see cref="FactionManager.FactionManagerTick"/>); acts once a day.</summary>
        public static void Tick(FactionManager manager)
        {
            if (manager == null) throw new ArgumentNullException(nameof(manager));
            int now = Find.TickManager.TicksGame;
            if (now <= 0 || now % GenDate.TicksPerDay != 0) return;
            Faction? player = manager.OfPlayer;
            if (player == null) return;

            IReadOnlyList<Faction> all = manager.AllFactionsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                Faction them = all[i];
                if (ReferenceEquals(them, player) || them.defeated) continue;
                FactionRelation? rel = player.RelationWith(them, allowNull: true);
                if (rel == null) continue;
                for (int j = 0; j < rel.treaties.Count; j++)
                {
                    Treaty t = rel.treaties[j];
                    if (t.def == null || t.def.durationDays <= 0 || t.endTick >= 0) continue;
                    if (Outlasted(rel.treaties, t)) continue;
                    int warnAt = t.ExpiresAtTick - WarnDays * GenDate.TicksPerDay;
                    if (warnAt > now - GenDate.TicksPerDay && warnAt <= now)
                    {
                        Find.LetterStack?.ReceiveLetter(Cap(t.def.label) + " with " + them.name + " runs out soon",
                            WarningText(t, them), LetterDefOf.NeutralEvent);
                    }
                    else if (t.ExpiresAtTick > now - GenDate.TicksPerDay && t.ExpiresAtTick <= now)
                    {
                        Find.LetterStack?.ReceiveLetter(Cap(t.def.label) + " with " + them.name + " has run out",
                            LapsedText(t, them), LetterDefOf.NeutralEvent);
                        Find.Storyteller?.RecordChronicle("Treaty lapsed: " + Cap(t.def.label) + " (" + player.name + " and " + them.name + ").");
                    }
                }
            }
        }

        /// <summary>Whether a later treaty of the same kind already runs past <paramref name="t"/>'s end: signed again
        /// before it lapsed, so there is nothing to warn about.</summary>
        private static bool Outlasted(List<Treaty> treaties, Treaty t)
        {
            for (int i = 0; i < treaties.Count; i++)
            {
                Treaty other = treaties[i];
                if (ReferenceEquals(other, t) || other.def != t.def || other.endTick >= 0) continue;
                if (other.startTick > t.startTick) return true;
            }
            return false;
        }

        /// <summary>Whether a treaty of <paramref name="def"/> between <paramref name="a"/> and <paramref name="b"/> is
        /// in force now or ran out within <see cref="RenewalDays"/>: signing it again is a renewal.</summary>
        public static bool WouldRenew(Faction a, Faction b, TreatyDef def)
        {
            if (a == null || b == null || def == null) return false;
            FactionRelation? rel = a.RelationWith(b, allowNull: true);
            if (rel == null) return false;
            int now = Find.TickManager.TicksGame;
            for (int i = 0; i < rel.treaties.Count; i++)
            {
                Treaty t = rel.treaties[i];
                if (t.def != def || t.endTick >= 0) continue;
                if (t.IsActive(now)) return true;
                if (def.durationDays > 0 && now - t.ExpiresAtTick <= RenewalDays * GenDate.TicksPerDay) return true;
            }
            return false;
        }

        internal static string WarningText(Treaty t, Faction them)
        {
            int day = GenDate.DaysPassedAt(t.ExpiresAtTick);
            return "The " + t.def.label + " with " + them.name + " runs out on day " + day.ToString(CultureInfo.InvariantCulture)
                + ", in " + WarnDays.ToString(CultureInfo.InvariantCulture) + " days. Signed again before then, it holds for another "
                + t.def.durationDays.ToString(CultureInfo.InvariantCulture) + " days. " + WhatEnds(t.def, them);
        }

        internal static string LapsedText(Treaty t, Faction them) =>
            "The " + t.def.label + " with " + them.name + " has run out and nobody signed it again. " + WhatEnds(t.def, them)
            + " It can still be signed again while they will have it.";

        private static string WhatEnds(TreatyDef def, Faction them)
        {
            if (def.nonAggression && def.tradeAccess)
                return "Without it, nothing stops " + them.name + " from making war on us, and their traders go back to an ordinary caravan's prices.";
            if (def.nonAggression) return "Without it, nothing stops " + them.name + " from making war on us.";
            if (def.tradeAccess) return "Without it, their traders go back to an ordinary caravan's prices.";
            return "";
        }

        private static string Cap(string? s) => string.IsNullOrEmpty(s) ? "Treaty" : char.ToUpperInvariant(s![0]) + s.Substring(1);
    }
}
