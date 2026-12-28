using System;
using System.Collections.Generic;
using System.Globalization;
using SimWorld.AI.Group;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.Director
{
    /// <summary>How a band that came for the town ended its raid.</summary>
    public enum RaidEnding
    {
        /// <summary>Not over yet, or it went some way nobody saw.</summary>
        Unknown,

        /// <summary>Lost half and broke and ran.</summary>
        Broke,

        /// <summary>Held the field until it gave up and went home in good order.</summary>
        GaveUp,

        /// <summary>Every one of them fell.</summary>
        AllFell,

        /// <summary>Did what it came for (a raid shape: the herd, a straggler, the fields) and left in good order.</summary>
        Withdrew,
    }

    /// <summary>One raid on the watched town, from the moment it lands until its account is written.</summary>
    public sealed class RaidAccount : IExposable
    {
        public Faction? faction;
        public int lordLoadId = -1;
        public int tile = -1;
        public string settlementName = "";
        public int openTick;
        public int came;
        public bool forewarned;

        /// <summary>Citizens alive when the raid landed, still alive; each is dropped as it dies.</summary>
        public List<Pawn> watched = new List<Pawn>();

        public List<string> deadNames = new List<string>();
        public int deadCount;
        public int lastDeathTick = -1;

        public bool bandGone;
        public int bandGoneTick = -1;
        public RaidEnding ending;
        public int raidersFell;
        public int livestock;
        public bool beatenOff;
        public string renown = "";

        /// <summary>What a raid shape took or burned, as a sentence (RaidShapes, backlog 82); empty for an assault.</summary>
        public string taken = "";

        public void ExposeData()
        {
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref lordLoadId, "lordLoadId", -1);
            Scribe_Values.Look(ref tile, "tile", -1);
            Scribe_Values.Look(ref settlementName, "settlementName", "");
            Scribe_Values.Look(ref openTick, "openTick");
            Scribe_Values.Look(ref came, "came");
            Scribe_Values.Look(ref forewarned, "forewarned");
            // Only the living are written: a citizen who has died is already in deadNames and saved nowhere to point at.
            List<Pawn>? list = Scribe.mode == LoadSaveMode.Saving ? watched.FindAll(p => p != null && !p.Dead) : watched;
            Scribe_Collections.Look(ref list, "watched", LookMode.Reference);
            watched = list ?? new List<Pawn>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit) watched.RemoveAll(p => p == null);
            List<string>? names = deadNames;
            Scribe_Collections.Look(ref names, "deadNames", LookMode.Value);
            deadNames = names ?? new List<string>();
            Scribe_Values.Look(ref deadCount, "deadCount");
            Scribe_Values.Look(ref lastDeathTick, "lastDeathTick", -1);
            Scribe_Values.Look(ref bandGone, "bandGone");
            Scribe_Values.Look(ref bandGoneTick, "bandGoneTick", -1);
            Scribe_Values.Look(ref ending, "ending", RaidEnding.Unknown);
            Scribe_Values.Look(ref raidersFell, "raidersFell");
            Scribe_Values.Look(ref livestock, "livestock");
            Scribe_Values.Look(ref beatenOff, "beatenOff");
            Scribe_Values.Look(ref renown, "renown", "");
            Scribe_Values.Look(ref taken, "taken", "");
        }
    }

    /// <summary>
    /// One account letter per raid on the watched town (lane L3, feedback C, boredom C5).
    ///
    /// <para/><b>Why.</b> A raid used to be told in fragments that never added up: "Raiders leaving", "Raiders
    /// fleeing", "Livestock driven off", "Word of the defence spreads", each its own letter, and on chaotic-99 day 71
    /// twenty death letters besides, with no letter saying who came, who was lost, or why the band left. The 154
    /// "Raiders fleeing" letters on the Dec 11 runs never once said what had made them flee.
    ///
    /// <para/><b>The real-world shape.</b> Annals record a raid as one entry: the Anglo-Saxon Chronicle for 991 gives
    /// who came, who fell, what was paid. A garrison sent one report per action. That report came after the fighting
    /// was over and the wounded had been counted, not while the enemy was still in the fields.
    ///
    /// <para/><b>What it does.</b> An account opens when a raid lands on a watched settlement
    /// (<see cref="IncidentWorker_RaidEnemy"/>) and takes the band's leaving from its lord
    /// (<see cref="LordJob_AssaultColony.Notify_LordDissolving"/>): how it ended, how many of them fell, what they
    /// drove off, and any renown the defence earned (<see cref="RaidReputation"/>). It waits until nobody has died of
    /// the raid for <see cref="QuietTicks"/>, as <see cref="RaidAftermath"/> does, then sends one letter: who came, how
    /// many fell, what broke them, our dead by count and up to three names, our wounded, the livestock taken. The
    /// flight and the giving up go to the chronicle only. Death letters are untouched: this states the losses, it does
    /// not stand in for them. Each closed account settles into the <see cref="BloodLedger"/>.
    /// </summary>
    public sealed class RaidAccounts : IExposable
    {
        /// <summary>The dying must stop this long after the band leaves before the account is written: the wounded of
        /// a raid bleed out over the following hours, and the account should hold the whole count. A quarter day.</summary>
        public const int QuietTicks = GenDate.TicksPerDay / 4;

        /// <summary>An account still open this long after the raid landed is written anyway, whatever became of the band.</summary>
        public const int MaxOpenTicks = GenDate.TicksPerDay * 3;

        /// <summary>A raid death with no open account is still charged to the last people that raided, for this long:
        /// a wound that festers for a fortnight was still their doing.</summary>
        public const int LateCreditTicks = GenDate.TicksPerDay * 30;

        /// <summary>How many of the dead an account names; the rest are counted.</summary>
        public const int NamesInLetter = 3;

        private List<RaidAccount> open = new List<RaidAccount>();
        private int seenRaidDeaths = -1;
        private Faction? lastFaction;
        private int lastClosedTick = -1;
        // The living citizens of the last raid written, kept so a late death of its wounds is charged by name.
        private List<Pawn> lateWatched = new List<Pawn>();

        // Citizens whose raid wounds a written account has already counted (backlog 97), so a second raid open over
        // the same hours does not count the same people wounded again.
        private List<WoundsTold> woundsTold = new List<WoundsTold>();

        public IReadOnlyList<RaidAccount> Open => open;

        /// <summary>Citizens whose raid wounds are held as already told (for tests).</summary>
        internal int WoundsToldCount => woundsTold.Count;

        /// <summary>Accounts written this game.</summary>
        public int Written { get; private set; }

        private static string? RaidDefName => IncidentDefOf.RaidEnemy?.defName;

        /// <summary>Opens the account of a raid that has just landed on <paramref name="settlement"/>.</summary>
        public RaidAccount OpenFor(Faction faction, Lord lord, CoreSettlement settlement, int came, bool forewarned)
        {
            if (faction == null) throw new ArgumentNullException(nameof(faction));
            if (lord == null) throw new ArgumentNullException(nameof(lord));
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            var account = new RaidAccount
            {
                faction = faction,
                lordLoadId = lord.loadID,
                tile = settlement.tile,
                settlementName = settlement.name ?? "",
                openTick = Find.TickManager.TicksGame,
                came = came,
                forewarned = forewarned,
            };
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn p = citizens[i];
                if (p != null && !p.Dead && p.RaceProps.Humanlike) account.watched.Add(p);
            }
            open.Add(account);
            return account;
        }

        /// <summary>The open account of the raid <paramref name="lord"/> runs, or null.</summary>
        public RaidAccount? For(Lord lord)
        {
            if (lord == null) return null;
            for (int i = 0; i < open.Count; i++)
            {
                if (open[i].lordLoadId == lord.loadID && !open[i].bandGone) return open[i];
            }
            return null;
        }

        /// <summary>
        /// The band of <paramref name="lord"/> has left the map, or fallen to the last man. Returns false when no
        /// account is open for it (a raid posed without a settlement), so the caller tells the town itself.
        /// </summary>
        public bool Notify_BandGone(Lord lord, RaidEnding ending, int fell, int livestock, bool beatenOff, string? renown, string? taken = null)
        {
            RaidAccount? account = For(lord);
            if (account == null) return false;
            account.bandGone = true;
            account.bandGoneTick = Find.TickManager.TicksGame;
            account.ending = ending;
            account.raidersFell = fell;
            account.livestock = livestock;
            account.beatenOff = beatenOff;
            account.renown = renown ?? "";
            account.taken = taken ?? "";
            return true;
        }

        /// <summary>Raid deaths an unwatched raid has already credited itself, so they are not charged again here.</summary>
        public void Absorb(int deaths)
        {
            if (deaths > 0 && seenRaidDeaths >= 0) seenRaidDeaths += deaths;
        }

        /// <summary>Called once per storyteller interval (from <see cref="RaidAftermath.AftermathTick"/>).</summary>
        public void AccountsTick(int now, DeathLedger deaths, BloodLedger blood)
        {
            if (deaths == null) throw new ArgumentNullException(nameof(deaths));
            if (blood == null) throw new ArgumentNullException(nameof(blood));
            int raidDeaths = deaths.AttributedTo(RaidDefName);
            if (seenRaidDeaths < 0 || raidDeaths < seenRaidDeaths) seenRaidDeaths = raidDeaths;
            int newDeaths = raidDeaths - seenRaidDeaths;
            seenRaidDeaths = raidDeaths;

            int named = 0;
            for (int i = 0; i < open.Count; i++) named += TakeTheDead(open, i, now);
            List<string> lateNames = TakeTheLateDead();

            int unnamed = newDeaths - named;
            if (unnamed > 0)
            {
                if (open.Count > 0)
                {
                    open[0].deadCount += unnamed;
                    open[0].lastDeathTick = now;
                }
                else if (lastFaction != null && lastClosedTick >= 0 && now - lastClosedTick <= LateCreditTicks)
                {
                    blood.CreditOurDead(lastFaction, unnamed, lateNames, now);
                }
            }

            for (int i = open.Count - 1; i >= 0; i--)
            {
                RaidAccount a = open[i];
                int quietSince = Math.Max(a.bandGoneTick, a.lastDeathTick);
                bool settled = a.bandGone && now - quietSince >= QuietTicks;
                if (!settled && now - a.openTick < MaxOpenTicks) continue;
                open.RemoveAt(i);
                Close(a, now, blood);
            }
        }

        /// <summary>
        /// Moves the watched citizens who have died of the raid into account <paramref name="index"/>'s dead, and off
        /// every other open account's watch, so each death is told and charged once. Returns how many.
        /// <para/>
        /// Every account watches every citizen alive when its raid landed, so two raids on the town at once watch the
        /// same people. Before, each took the same dead: on handsoff-99 day 555 two "After the raid" letters both said
        /// "We lost Iris and Ottilie", the blood ledger charged Grey Keep four lives for two, and the vengeance a week
        /// later paid back "Iris, Ottilie and 2 others". A wound carries the raid, not the band (<see
        /// cref="Hediff.sourceIncident"/>), so which of two raids at once struck the blow is not known: the death goes
        /// to the raid that landed first, as an annal enters one action under the first band that came.
        /// </para>
        /// </summary>
        private static int TakeTheDead(List<RaidAccount> accounts, int index, int now)
        {
            RaidAccount a = accounts[index];
            int taken = 0;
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
                if (!CarriesRaidWound(p)) continue;
                a.deadNames.Add(p.Label);
                a.deadCount++;
                a.lastDeathTick = now;
                taken++;
                for (int k = 0; k < accounts.Count; k++)
                {
                    if (k != index) accounts[k].watched.Remove(p);
                }
            }
            return taken;
        }

        /// <summary>The last raid's citizens who have died of its wounds since it was written, by name, taken off the
        /// watch (each is named once, here or by an open account that watches them too).</summary>
        private List<string> TakeTheLateDead()
        {
            var names = new List<string>();
            for (int i = lateWatched.Count - 1; i >= 0; i--)
            {
                Pawn p = lateWatched[i];
                if (p != null && !p.Dead) continue;
                lateWatched.RemoveAt(i);
                if (p != null && CarriesRaidWound(p)) names.Add(p.Label);
            }
            return names;
        }

        /// <summary>Whether <paramref name="pawn"/> carries a wound a raid gave them (<see cref="Hediff.sourceIncident"/>).</summary>
        internal static bool CarriesRaidWound(Pawn pawn)
        {
            string? raid = RaidDefName;
            List<Hediff>? hediffs = pawn.health?.hediffSet?.hediffs;
            if (raid == null || hediffs == null) return false;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i].sourceIncident == raid) return true;
            }
            return false;
        }

        /// <summary>The raid wounds <paramref name="pawn"/> carries now.</summary>
        private static int RaidWounds(Pawn pawn)
        {
            int n = 0;
            string? raid = RaidDefName;
            List<Hediff>? hediffs = pawn.health?.hediffSet?.hediffs;
            if (raid == null || hediffs == null) return 0;
            for (int j = 0; j < hediffs.Count; j++)
            {
                if (hediffs[j] is Hediff_Injury && hediffs[j].sourceIncident == raid) n++;
            }
            return n;
        }

        /// <summary>
        /// Our wounded for account <paramref name="a"/>, counted once across raids open at the same time (backlog 97),
        /// and noted as told. Every open account watches every citizen, so when two bands were on the town over the
        /// same hours both letters used to count the same hurt people: "3 are wounded" twice for three people. As with
        /// the dead (<see cref="TakeTheDead"/>), which band struck a wound is not known, so the first account written
        /// tells it; a later account skips a citizen already told while it was open, unless they have taken a fresh
        /// raid wound since. A garrison's second report does not list again the wounded the first one sent home.
        /// </summary>
        private int Wounded(RaidAccount a, int now)
        {
            int n = 0;
            for (int i = 0; i < a.watched.Count; i++)
            {
                Pawn p = a.watched[i];
                if (p == null || p.Dead) continue;
                int wounds = RaidWounds(p);
                if (wounds <= 0) continue;
                WoundsTold? told = woundsTold.Find(w => ReferenceEquals(w.pawn, p));
                if (told != null && told.tick >= a.openTick && wounds <= told.wounds) continue;
                n++;
                if (told == null)
                {
                    told = new WoundsTold { pawn = p };
                    woundsTold.Add(told);
                }
                told.tick = now;
                told.wounds = wounds;
            }
            return n;
        }

        /// <summary>Forgets wounds told before any account still open had landed: no open account can be asked about them.</summary>
        private void ForgetOldWounds(int now)
        {
            int oldest = now;
            for (int i = 0; i < open.Count; i++) oldest = Math.Min(oldest, open[i].openTick);
            woundsTold.RemoveAll(w => w.pawn == null || w.pawn.Dead || w.tick < oldest);
        }

        private void Close(RaidAccount a, int now, BloodLedger blood)
        {
            Faction? faction = a.faction;
            int owedBefore = blood.Owed(faction);
            blood.CreditOurDead(faction, a.deadCount, a.deadNames, a.deadCount > 0 ? Math.Max(a.lastDeathTick, a.openTick) : now);
            blood.CreditTheirDead(faction, a.raidersFell);
            blood.CreditRaid(faction, a.came, a.beatenOff);
            string? avenged = null;
            // A raid beaten off at a higher cost to them than to us pays back what they owed from before.
            if (a.beatenOff && owedBefore > 0 && a.raidersFell > a.deadCount)
                avenged = blood.Avenge(faction, "beating off their raid on " + Where(a) + ", where " + a.raidersFell + " of them fell,", now);

            int wounded = Wounded(a, now);
            ForgetOldWounds(now);
            string text = Compose(a, wounded, blood, avenged);
            // A raid held at a cost of one life or none is a close call worth remembering (CloseCalls decides
            // whether it beats every one before it). Citizens alive when it landed stood against it.
            CloseCalls.NoteRaidHeld(Name(faction), a.came, a.watched.Count + a.deadCount, wounded + a.deadCount, a.deadCount, now);
            Written++;
            lastFaction = faction;
            lastClosedTick = now;
            lateWatched = a.watched.FindAll(p => p != null && !p.Dead);
            LetterDef def = a.deadCount > 0 || a.livestock > 0 || a.taken.Length > 0
                ? LetterDefOf.NegativeEvent
                : a.beatenOff ? LetterDefOf.PositiveEvent : LetterDefOf.NeutralEvent;
            ChronicleEntry? line = Find.Storyteller?.RecordChronicle("Raid ended: " + Name(faction) + " at " + Where(a) + ", " + a.came + " came, "
                + a.raidersFell + " fell; we lost " + a.deadCount + ".");
            // The line is written for every raid, however it went; whether the town beat it off goes beside it, in
            // the entry's own field, for whoever reads the line later (the run's recap titles its first raid by it).
            if (a.beatenOff)
            {
                if (line != null) line.reason = BeatenOffReason;
                Find.CurrentGame?.RunStory.NoteRaidBeatenOff();
            }
            Letter? letter = Find.LetterStack?.ReceiveLetter("After the raid: " + Where(a), text, def);
            if (letter != null && a.tile >= 0) letter.location = new EventLocation(a.tile);
            // A raid's account is the story of a threat: read on its own, never grouped with other news.
            if (letter != null) letter.alone = true;
        }

        /// <summary>The reason a "Raid ended" chronicle line carries when the town beat the raid off: the band broke
        /// and ran or fell to the last man. A raid that took what it came for and went carries none.</summary>
        public const string BeatenOffReason = "They were beaten off.";

        private static string Name(Faction? f) => f == null || string.IsNullOrEmpty(f.name) ? "the raiders" : f.name;

        private static string Where(RaidAccount a) => string.IsNullOrEmpty(a.settlementName) ? "the town" : a.settlementName;

        /// <summary>The account's text, facts first (the bench clips at 220 characters).</summary>
        internal static string Compose(RaidAccount a, int wounded, BloodLedger? blood, string? avenged)
        {
            string who = Name(a.faction);
            var sb = new System.Text.StringBuilder();
            sb.Append("The ").Append(OutlawWording.RaidOwner(a.faction, who)).Append(" raid on ").Append(Where(a)).Append(": ").Append(a.came).Append(" came");
            if (a.forewarned) sb.Append(", and we saw them coming");
            sb.Append(". ").Append(EndingSentence(a)).Append(' ');

            if (a.deadCount <= 0) sb.Append("We lost nobody");
            else sb.Append("We lost ").Append(BloodLedger.DeadPhrase(a.deadNames.GetRange(0, Math.Min(NamesInLetter, a.deadNames.Count)), a.deadCount));
            if (wounded > 0) sb.Append(wounded == 1 ? "; one is wounded" : "; " + wounded + " are wounded");
            sb.Append('.');

            if (a.livestock > 0)
                sb.Append(" They drove off ").Append(a.livestock == 1 ? "one head" : a.livestock + " head").Append(" of livestock as they went.");
            if (!string.IsNullOrEmpty(a.taken)) sb.Append(' ').Append(a.taken);
            if (!string.IsNullOrEmpty(a.renown)) sb.Append(' ').Append(a.renown);
            if (!string.IsNullOrEmpty(avenged)) sb.Append(' ').Append(avenged);
            else if (blood != null && a.faction != null && a.deadCount > 0)
            {
                BloodDebt? d = blood.Of(a.faction);
                if (d != null && d.ourDeadEver > a.deadCount)
                    sb.Append(" That makes ").Append(d.ourDeadEver.ToString(CultureInfo.InvariantCulture)).Append(" of ours ").Append(who).Append(" have killed.");
            }
            return sb.ToString();
        }

        private static string EndingSentence(RaidAccount a)
        {
            string fell = a.raidersFell == 1 ? "one of them fell" : a.raidersFell + " of them fell";
            switch (a.ending)
            {
                case RaidEnding.Broke:
                    return Capital(fell) + " and the rest broke and ran.";
                case RaidEnding.AllFell:
                    return a.came == 1 ? "The raider fell." : "Every one of them fell.";
                case RaidEnding.Withdrew:
                    int gone = Math.Max(1, (a.bandGoneTick - a.openTick) / GenDate.TicksPerHour);
                    return "They were in and gone within " + gone + (gone == 1 ? " hour" : " hours") + ", and "
                        + (a.raidersFell <= 0 ? "none of them fell." : (a.raidersFell == 1 ? "one" : a.raidersFell.ToString(CultureInfo.InvariantCulture)) + " of them fell.");
                case RaidEnding.GaveUp:
                    int hours = Math.Max(1, (a.bandGoneTick - a.openTick) / GenDate.TicksPerHour);
                    return "They held the field for " + hours + (hours == 1 ? " hour" : " hours") + ", lost "
                        + (a.raidersFell == 1 ? "one" : a.raidersFell.ToString(CultureInfo.InvariantCulture)) + ", and gave up and went home.";
                default:
                    if (a.raidersFell <= 0) return a.bandGone ? "None of them fell before they left." : "They are still about.";
                    return a.bandGone ? Capital(fell) + " before they left." : Capital(fell) + " and the rest are still about.";
            }
        }

        private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        public void ExposeData()
        {
            List<RaidAccount>? list = open;
            Scribe_Collections.Look(ref list, "open", LookMode.Deep);
            open = list ?? new List<RaidAccount>();
            open.RemoveAll(a => a == null);
            Scribe_Values.Look(ref seenRaidDeaths, "seenRaidDeaths", -1);
            Scribe_References.Look(ref lastFaction, "lastFaction");
            Scribe_Values.Look(ref lastClosedTick, "lastClosedTick", -1);
            if (Scribe.mode == LoadSaveMode.Saving) lateWatched.RemoveAll(p => p == null || p.Dead);
            List<Pawn>? late = lateWatched;
            Scribe_Collections.Look(ref late, "lateWatched", LookMode.Reference);
            lateWatched = late ?? new List<Pawn>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit) lateWatched.RemoveAll(p => p == null);
            int written = Written;
            Scribe_Values.Look(ref written, "written");
            Written = written;
            if (Scribe.mode == LoadSaveMode.Saving) woundsTold.RemoveAll(w => w.pawn == null || w.pawn.Dead);
            List<WoundsTold>? told = woundsTold;
            Scribe_Collections.Look(ref told, "woundsTold", LookMode.Deep);
            woundsTold = told ?? new List<WoundsTold>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit) woundsTold.RemoveAll(w => w == null || w.pawn == null);
        }
    }

    /// <summary>A citizen whose raid wounds an account counted, when, and how many they carried then (backlog 97).</summary>
    internal sealed class WoundsTold : IExposable
    {
        public Pawn? pawn;
        public int tick;
        public int wounds;

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref tick, "tick");
            Scribe_Values.Look(ref wounds, "wounds");
        }
    }
}
