using System;
using System.Collections.Generic;
using System.Globalization;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.Director
{
    /// <summary>One maddened pack on the watched town, from the moment it turns until its account is written.</summary>
    public sealed class PackAccount : IExposable
    {
        public int tile = -1;
        public string settlementName = "";

        /// <summary>The incident that sent the pack: what its wounds carry (<see cref="Hediff.sourceIncident"/>).</summary>
        public string source = "";

        /// <summary>The beasts' kind, counted for the pack ("huskies", "husky").</summary>
        public string beasts = "";

        public int openTick;
        public int came;

        /// <summary>Pack animals still alive and on the map; each is dropped as it dies or leaves.</summary>
        public List<Pawn> pack = new List<Pawn>();

        /// <summary>Pack animals that died.</summary>
        public int killed;

        /// <summary>Citizens alive when the pack turned, still alive; each is dropped as it dies.</summary>
        public List<Pawn> watched = new List<Pawn>();

        public List<string> deadNames = new List<string>();
        public int deadCount;
        public int lastDeathTick = -1;

        /// <summary>The tick no beast of the pack was left mad and on the map, or -1 while one is.</summary>
        public int overTick = -1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref tile, "tile", -1);
            Scribe_Values.Look(ref settlementName, "settlementName", "");
            Scribe_Values.Look(ref source, "source", "");
            Scribe_Values.Look(ref beasts, "beasts", "");
            Scribe_Values.Look(ref openTick, "openTick");
            Scribe_Values.Look(ref came, "came");
            // Only the living on the map are written: the dead are already counted and saved nowhere to point at.
            List<Pawn>? p = Scribe.mode == LoadSaveMode.Saving ? pack.FindAll(a => a != null && !a.Dead && a.Spawned) : pack;
            Scribe_Collections.Look(ref p, "pack", LookMode.Reference);
            pack = p ?? new List<Pawn>();
            Scribe_Values.Look(ref killed, "killed");
            List<Pawn>? w = Scribe.mode == LoadSaveMode.Saving ? watched.FindAll(c => c != null && !c.Dead) : watched;
            Scribe_Collections.Look(ref w, "watched", LookMode.Reference);
            watched = w ?? new List<Pawn>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                pack.RemoveAll(a => a == null);
                watched.RemoveAll(c => c == null);
            }
            List<string>? names = deadNames;
            Scribe_Collections.Look(ref names, "deadNames", LookMode.Value);
            deadNames = names ?? new List<string>();
            Scribe_Values.Look(ref deadCount, "deadCount");
            Scribe_Values.Look(ref lastDeathTick, "lastDeathTick", -1);
            Scribe_Values.Look(ref overTick, "overTick", -1);
        }
    }

    /// <summary>
    /// One account letter per maddened pack on the watched town (round 4 blind review: "'maddened beasts' letters
    /// never report an outcome").
    ///
    /// <para/><b>Why.</b> A pack turned on the town with one letter, "A pack of 12 huskies has been driven mad at
    /// Windcombe", and then nothing: no letter said how it ended, how many beasts were killed or whether anyone was
    /// hurt. On the chaotic-101 run a pack of twelve huskies and later twelve woolly oxen came and went and the player
    /// could not tell whether the town had won, lost or simply been lucky.
    ///
    /// <para/><b>The real-world shape.</b> A village that met a rabid dog or a bolting herd told it afterwards as one
    /// story: how many beasts there were, how many were put down, who was bitten or trampled, and that it was over. A
    /// parish register or a game warden's report gives the same three facts. The report waits until the beasts are dead
    /// or gone and the hurt have been counted, as a raid's account does (<see cref="RaidAccounts"/>).
    ///
    /// <para/><b>What it does.</b> An account opens when a pack turns on a watched settlement
    /// (<see cref="IncidentWorker_ManhunterPack"/>). The pack is over once no beast of it is still mad and on the map.
    /// After nobody has died of its wounds for <see cref="QuietTicks"/>, one letter says how many beasts were killed,
    /// how many calmed and wandered off, and who was lost or wounded. Death letters are untouched: this states the
    /// losses, it does not stand in for them. The lengths are SimWorld's own judgement, the same as the raid account's.
    /// </summary>
    public sealed class PackAccounts : IExposable
    {
        /// <summary>The dying must stop this long after the pack is done before the account is written. A quarter day,
        /// as for a raid.</summary>
        public const int QuietTicks = GenDate.TicksPerDay / 4;

        /// <summary>An account still open this long after the pack turned is written anyway.</summary>
        public const int MaxOpenTicks = GenDate.TicksPerDay * 3;

        /// <summary>How many of the dead an account names; the rest are counted.</summary>
        public const int NamesInLetter = 3;

        private List<PackAccount> open = new List<PackAccount>();

        public IReadOnlyList<PackAccount> Open => open;

        /// <summary>Accounts written this game.</summary>
        public int Written { get; private set; }

        /// <summary>Opens the account of a pack that has just turned on <paramref name="settlement"/>.</summary>
        public PackAccount OpenFor(CoreSettlement? settlement, string? source, string beasts, IReadOnlyList<Pawn> pack, int now)
        {
            if (pack == null) throw new ArgumentNullException(nameof(pack));
            var account = new PackAccount
            {
                tile = settlement?.tile ?? -1,
                settlementName = settlement?.name ?? "",
                source = source ?? "",
                beasts = beasts ?? "",
                openTick = now,
                came = pack.Count,
            };
            for (int i = 0; i < pack.Count; i++)
            {
                if (pack[i] != null) account.pack.Add(pack[i]);
            }
            if (settlement != null)
            {
                IReadOnlyList<Pawn> citizens = settlement.Citizens;
                for (int i = 0; i < citizens.Count; i++)
                {
                    Pawn c = citizens[i];
                    if (c != null && !c.Dead && c.RaceProps.Humanlike) account.watched.Add(c);
                }
            }
            open.Add(account);
            return account;
        }

        /// <summary>Called once per storyteller interval (from <see cref="RaidAftermath.AftermathTick"/>).</summary>
        public void PacksTick(int now)
        {
            for (int i = open.Count - 1; i >= 0; i--)
            {
                PackAccount a = open[i];
                TakeTheFallen(a);
                TakeTheDead(a, now);
                if (a.overTick < 0 && !StillMad(a, now)) a.overTick = now;
                bool settled = a.overTick >= 0 && now - Math.Max(a.overTick, a.lastDeathTick) >= QuietTicks;
                if (!settled && now - a.openTick < MaxOpenTicks) continue;
                open.RemoveAt(i);
                Close(a, now);
            }
        }

        /// <summary>Drops the beasts that have died or left, counting the dead.</summary>
        private static void TakeTheFallen(PackAccount a)
        {
            for (int i = a.pack.Count - 1; i >= 0; i--)
            {
                Pawn b = a.pack[i];
                if (b == null)
                {
                    a.pack.RemoveAt(i);
                    continue;
                }
                if (b.Dead)
                {
                    a.killed++;
                    a.pack.RemoveAt(i);
                }
                else if (!b.Spawned)
                {
                    a.pack.RemoveAt(i);
                }
            }
        }

        /// <summary>Whether any beast of the pack is still mad and on the map.</summary>
        private static bool StillMad(PackAccount a, int now)
        {
            for (int i = 0; i < a.pack.Count; i++)
            {
                Pawn b = a.pack[i];
                if (b != null && !b.Dead && b.Spawned && b.mindState != null && b.mindState.manhunterUntilTick > now) return true;
            }
            return false;
        }

        private static void TakeTheDead(PackAccount a, int now)
        {
            for (int i = a.watched.Count - 1; i >= 0; i--)
            {
                Pawn p = a.watched[i];
                if (p == null)
                {
                    a.watched.RemoveAt(i);
                    continue;
                }
                if (!p.Dead) continue;
                a.watched.RemoveAt(i);
                if (!CarriesWound(p, a.source, injuryOnly: false)) continue;
                a.deadNames.Add(p.Label);
                a.deadCount++;
                a.lastDeathTick = now;
            }
        }

        /// <summary>Whether <paramref name="pawn"/> carries a wound the pack gave them.</summary>
        internal static bool CarriesWound(Pawn pawn, string source, bool injuryOnly)
        {
            if (string.IsNullOrEmpty(source)) return false;
            List<Hediff>? hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs == null) return false;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i].sourceIncident != source) continue;
                if (!injuryOnly || hediffs[i] is Hediff_Injury) return true;
            }
            return false;
        }

        private static int Wounded(PackAccount a)
        {
            int n = 0;
            for (int i = 0; i < a.watched.Count; i++)
            {
                Pawn p = a.watched[i];
                if (p != null && !p.Dead && CarriesWound(p, a.source, injuryOnly: true)) n++;
            }
            return n;
        }

        private void Close(PackAccount a, int now)
        {
            int wounded = Wounded(a);
            string text = Compose(a, wounded, now);
            Written++;
            LetterDef def = a.deadCount > 0 ? LetterDefOf.NegativeEvent
                : a.killed >= a.came && a.came > 0 ? LetterDefOf.PositiveEvent
                : LetterDefOf.NeutralEvent;
            Find.Storyteller?.RecordChronicle("Beasts gone: " + Num(a.came) + " " + a.beasts + " at " + Where(a) + ", " + a.killed
                + " killed; we lost " + a.deadCount + ".");
            Letter? letter = Find.LetterStack?.ReceiveLetter("Beasts gone: " + Where(a), text, def);
            if (letter != null && a.tile >= 0) letter.location = new EventLocation(a.tile);
        }

        private static string Where(PackAccount a) => string.IsNullOrEmpty(a.settlementName) ? "the town" : a.settlementName;

        /// <summary>The account's text, facts first (the bench clips at 220 characters).</summary>
        internal static string Compose(PackAccount a, int wounded, int now)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(a.came == 1 ? "The maddened " : "The " + Num(a.came) + " maddened ").Append(a.beasts).Append(" at ").Append(Where(a)).Append(": ");
            int calmed = Math.Max(0, a.came - a.killed);
            if (a.came > 0 && a.killed >= a.came) sb.Append(a.came == 1 ? "it was killed" : (a.came == 2 ? "both were killed" : "all " + Num(a.came) + " were killed"));
            else if (a.killed <= 0) sb.Append(a.came == 1 ? "it calmed and wandered off" : "none was killed; the madness passed and they wandered off");
            else sb.Append(Num(a.killed)).Append(a.killed == 1 ? " was killed and " : " were killed and ")
                .Append(Num(calmed)).Append(" calmed and wandered off");
            int end = a.overTick >= 0 ? a.overTick : now;
            int hours = Math.Max(1, (end - a.openTick) / GenDate.TicksPerHour);
            sb.Append(", ").Append(Num(hours)).Append(hours == 1 ? " hour" : " hours").Append(a.came == 1 ? " after it turned. " : " after they turned. ");

            if (a.deadCount <= 0) sb.Append("We lost nobody");
            else sb.Append("We lost ").Append(Factions.BloodLedger.DeadPhrase(a.deadNames.GetRange(0, Math.Min(NamesInLetter, a.deadNames.Count)), a.deadCount));
            if (wounded > 0) sb.Append(wounded == 1 ? "; one is hurt" : "; " + Num(wounded) + " are hurt");
            sb.Append('.');
            return sb.ToString();
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        public void ExposeData()
        {
            List<PackAccount>? list = open;
            Scribe_Collections.Look(ref list, "open", LookMode.Deep);
            open = list ?? new List<PackAccount>();
            open.RemoveAll(a => a == null);
            int written = Written;
            Scribe_Values.Look(ref written, "written");
            Written = written;
        }
    }
}
