using System;
using System.Collections.Generic;
using SimWorld.Letters;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// What happens after a raid that guts a town: the raiders who stripped it move on, and for a season nobody
    /// comes to strip it again.
    ///
    /// <para/><b>Why it exists.</b> A raid that kills a fifth of a settlement leaves it with fewer hands, less
    /// food in the fields and the same raid cycle as before. Adaptation (<see cref="StoryWatcher_Adaptation"/>)
    /// makes the next raid smaller, which is RimWorld's whole answer, but not rarer. On the Dec 1 runs seed 2025
    /// lost 15 of 31 people in 150 days, kept being raided every week at 484-1,343 points and never recovered.
    ///
    /// <para/><b>The real-world shape.</b> Raiders went where the taking was good. A village that had just been
    /// sacked had nothing left worth the march: its stores were gone, its men dead or wounded, its next harvest
    /// not yet in. Bands moved on to fresh targets and came back, if at all, once there was something to take
    /// again; the survivors used the lull to bury their dead, mend the walls and bring the crop in. That lull is
    /// what this models, and nothing more: no raid is sent while it lasts, it never stops a raid already promised
    /// (a refused tribute's reprisal is queued and still comes), and it is granted once per catastrophe, so a
    /// town cannot shelter behind it by losing people.
    ///
    /// <para/><b>What counts as a catastrophe.</b> Citizens killed by raids (<see cref="DeathLedger.AttributedTo"/>,
    /// which both the fought and the unwatched raid paths credit) within one season
    /// (<see cref="WindowTicks"/>), reaching <see cref="CatastropheShare"/> of the people the town had before
    /// those deaths, and at least <see cref="CatastropheMinDeaths"/>. A fifth of a village killed in a few
    /// weeks is a massacre by any measure; one or two dead in a skirmish is the ordinary cost of the raid cycle
    /// and changes nothing here. SimWorld's own rule, not RimWorld's; the shares and lengths are judgement, pinned
    /// by tests on their behaviour.
    /// </summary>
    public sealed class RaidAftermath : IExposable
    {
        /// <summary>Losses that make a catastrophe: this share of the people alive before them.</summary>
        public const float CatastropheShare = 0.2f;

        /// <summary>A catastrophe needs at least this many dead, so a band of four losing one is not one.</summary>
        public const int CatastropheMinDeaths = 3;

        /// <summary>Raid deaths count toward a catastrophe for one season.</summary>
        public const int WindowTicks = GenDate.TicksPerQuadrum;

        /// <summary>The lull: one season, the time it takes to bring the next crop in and have something worth taking again.</summary>
        public const int RespiteTicks = GenDate.TicksPerQuadrum;

        /// <summary>
        /// The rest of a raid's life, kept here because this class already holds what happens around raids and is
        /// saved and ticked by the storyteller (lane L3): war parties seen on their way (<see cref="RaidForewarning"/>),
        /// the open raid accounts (<see cref="RaidAccounts"/>), the blood owed between the town and each people
        /// (<see cref="Factions.BloodLedger"/>), and the campaigns of peoples at war with us (<see cref="WarCampaign"/>).
        /// Held here rather than as new <see cref="Storyteller"/> fields so no file another lane is editing has to change.
        /// </summary>
        public RaidForewarning Forewarning { get; private set; } = new RaidForewarning();

        /// <summary>See <see cref="Forewarning"/>.</summary>
        public RaidAccounts Accounts { get; private set; } = new RaidAccounts();

        /// <summary>See <see cref="Forewarning"/>.</summary>
        public Factions.BloodLedger Blood { get; private set; } = new Factions.BloodLedger();

        /// <summary>See <see cref="Forewarning"/>.</summary>
        public WarCampaign Campaign { get; private set; } = new WarCampaign();

        /// <summary>See <see cref="Forewarning"/>.</summary>
        public WarBandRestraint Restraint { get; private set; } = new WarBandRestraint();

        /// <summary>The open accounts of maddened packs on the watched town (<see cref="PackAccounts"/>). Held here for the
        /// same reason as <see cref="Forewarning"/>: saved and ticked already, and no new storyteller field.</summary>
        public PackAccounts Packs { get; private set; } = new PackAccounts();

        /// <summary>How bold the outlaws have grown for being left loose (<see cref="OutlawBoldness"/>). Held here for the
        /// same reason as the rest: the raid director reads and saves it with the raid state.</summary>
        public OutlawBoldness Outlaws { get; private set; } = new OutlawBoldness();

        /// <summary>The town's watch on the roads against the outlaws (<see cref="RoadWatch"/>), if one is posted. Held
        /// here beside <see cref="Outlaws"/>: saved and ticked with the raid state.</summary>
        public RoadWatch Watch { get; private set; } = new RoadWatch();

        /// <summary>Rivals worn down by a long war with us, and the peace they offer (<see cref="Factions.PeaceOffers"/>).
        /// Held here beside <see cref="Blood"/>, whose dead it reads: saved and ticked with the raid state.</summary>
        public Factions.PeaceOffers Peace { get; private set; } = new Factions.PeaceOffers();

        private List<int> lossTicks = new List<int>();
        private int seenRaidDeaths = -1;
        private int respiteUntilTick = -1;
        private int respitesGranted;
        private bool announcePending;
        private int pendingLost;
        private int pendingBefore;
        private int lastPendingLossTick = -1;

        /// <summary>
        /// How long the dying has to stop before the lull is announced. The lull itself opens the moment the losses
        /// make a catastrophe, so no raid slips in; the letter waits until the count is settled. A raid's wounded
        /// bleed out over the following hours, and a letter written at the seventh death of twenty-one ("the raids
        /// have cost 7 of 26") was the playtest's own example of the game contradicting itself.
        /// </summary>
        public const int AnnounceAfterQuietTicks = GenDate.TicksPerDay;

        /// <summary>The tick the current lull ends, or -1 if there has never been one.</summary>
        public int RespiteUntilTick => respiteUntilTick;

        /// <summary>How many lulls this game has granted.</summary>
        public int RespitesGranted => respitesGranted;

        /// <summary>Raid deaths still inside the counting window.</summary>
        public int RecentRaidDeaths => lossTicks.Count;

        /// <summary>Whether raiders are staying away at <paramref name="tick"/>.</summary>
        public bool InRespite(int tick) => respiteUntilTick >= 0 && tick < respiteUntilTick;

        /// <summary>The raid deaths needed to make a catastrophe of a town that had <paramref name="populationBefore"/>.</summary>
        public static int CatastropheDeaths(int populationBefore) =>
            Math.Max(CatastropheMinDeaths, (int)Math.Ceiling(CatastropheShare * populationBefore - 0.0001f));

        /// <summary>
        /// Called once per storyteller interval: picks up raid deaths since the last call, forgets those older
        /// than a season, and opens a lull when they make a catastrophe. Returns whether one opened.
        /// <paramref name="living"/> is asked only when there are recent raid deaths to weigh.
        /// </summary>
        public bool AftermathTick(int now, DeathLedger deaths, Func<int> living)
        {
            if (deaths == null) throw new ArgumentNullException(nameof(deaths));
            if (living == null) throw new ArgumentNullException(nameof(living));
            // Lane L3: the raid accounts read the same ledger and must see this interval's deaths too, so they tick
            // first; then the war campaigns, then stale warnings are dropped.
            Accounts.AccountsTick(now, deaths, Blood);
            Campaign.CampaignTick(now, Forewarning, this);
            Packs.PacksTick(now);
            Watch.WatchTick(now);
            Peace.PeaceTick(now, Blood);
            Forewarning.ForgetStale(now);

            int raidDeaths = deaths.AttributedTo(IncidentDefOf.RaidEnemy?.defName);
            if (seenRaidDeaths < 0 || raidDeaths < seenRaidDeaths) seenRaidDeaths = raidDeaths;
            for (; seenRaidDeaths < raidDeaths; seenRaidDeaths++)
            {
                // A death while the catastrophe's letter is still waiting belongs to that catastrophe: the wounded
                // of the same raid, bleeding out. It is counted there, not toward the next lull.
                if (announcePending)
                {
                    pendingLost++;
                    lastPendingLossTick = now;
                }
                else
                {
                    lossTicks.Add(now);
                }
            }
            lossTicks.RemoveAll(t => now - t > WindowTicks);

            if (announcePending && now - lastPendingLossTick >= AnnounceAfterQuietTicks)
            {
                announcePending = false;
                Announce(pendingLost, pendingBefore);
            }

            if (InRespite(now) || lossTicks.Count == 0) return false;
            int before = Math.Max(0, living()) + lossTicks.Count;
            if (lossTicks.Count < CatastropheDeaths(before)) return false;

            respiteUntilTick = now + RespiteTicks;
            respitesGranted++;
            // These losses have bought their lull; the next one needs a fresh catastrophe. The letter waits for
            // the dying to stop (AnnounceAfterQuietTicks), so it gives the whole count.
            pendingLost = lossTicks.Count;
            pendingBefore = before;
            lastPendingLossTick = now;
            announcePending = true;
            lossTicks.Clear();
            return true;
        }

        /// <summary>The player is told, because a lull nobody notices relieves nothing, and told what it is for.</summary>
        private static void Announce(int lost, int before)
        {
            string text = "The raids have cost " + lost + " of " + before + " people this season. There is little left here "
                + "worth the march, and the raiders have moved on to richer places. For a season, nobody will come: time "
                + "to bury the dead, mend the walls and bring the harvest in.";
            Find.Storyteller?.RecordChronicle("Lull: the raiders move on after " + lost + " deaths.");
            Find.LetterStack?.ReceiveLetter("The raiders move on", text, LetterDefOf.NeutralEvent);
        }

        public void ExposeData()
        {
            List<int>? ticks = lossTicks;
            Scribe_Collections.Look(ref ticks, "lossTicks", LookMode.Value);
            lossTicks = ticks ?? new List<int>();
            Scribe_Values.Look(ref seenRaidDeaths, "seenRaidDeaths", -1);
            Scribe_Values.Look(ref respiteUntilTick, "respiteUntilTick", -1);
            Scribe_Values.Look(ref respitesGranted, "respitesGranted");
            Scribe_Values.Look(ref announcePending, "announcePending");
            Scribe_Values.Look(ref pendingLost, "pendingLost");
            Scribe_Values.Look(ref pendingBefore, "pendingBefore");
            Scribe_Values.Look(ref lastPendingLossTick, "lastPendingLossTick", -1);

            RaidForewarning? fw = Forewarning;
            Scribe_Deep.Look(ref fw, "forewarning");
            Forewarning = fw ?? new RaidForewarning();
            RaidAccounts? acc = Accounts;
            Scribe_Deep.Look(ref acc, "accounts");
            Accounts = acc ?? new RaidAccounts();
            Factions.BloodLedger? blood = Blood;
            Scribe_Deep.Look(ref blood, "blood");
            Blood = blood ?? new Factions.BloodLedger();
            WarCampaign? camp = Campaign;
            Scribe_Deep.Look(ref camp, "campaign");
            Campaign = camp ?? new WarCampaign();
            WarBandRestraint? restraint = Restraint;
            Scribe_Deep.Look(ref restraint, "restraint");
            Restraint = restraint ?? new WarBandRestraint();
            PackAccounts? packs = Packs;
            Scribe_Deep.Look(ref packs, "packs");
            Packs = packs ?? new PackAccounts();
            OutlawBoldness? outlaws = Outlaws;
            Scribe_Deep.Look(ref outlaws, "outlaws");
            Outlaws = outlaws ?? new OutlawBoldness();
            RoadWatch? watch = Watch;
            Scribe_Deep.Look(ref watch, "roadWatch");
            Watch = watch ?? new RoadWatch();
            Factions.PeaceOffers? peace = Peace;
            Scribe_Deep.Look(ref peace, "peaceOffers");
            Peace = peace ?? new Factions.PeaceOffers();
        }
    }
}
