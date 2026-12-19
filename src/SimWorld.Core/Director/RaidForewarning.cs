using System;
using System.Collections.Generic;
using System.Globalization;
using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.Director
{
    /// <summary>A war party seen on its way to a watched town, and the raid queued for when it gets there.</summary>
    public sealed class PendingWarParty : IExposable
    {
        public Faction? faction;
        public int sightedTick;
        public int arriveTick;

        /// <summary>When the watch said they would come: the estimate the town was given, which <see cref="arriveTick"/>
        /// (the true arrival) may beat or trail. 0 for a party saved before this was kept; read
        /// <see cref="ToldArriveTick"/>.</summary>
        public int toldArriveTick;

        /// <summary>The arrival the town was told, falling back to the true one for a party saved before it was kept.</summary>
        public int ToldArriveTick => toldArriveTick > 0 ? toldArriveTick : arriveTick;
        public int settlementTile = -1;
        public string settlementName = "";

        /// <summary>The map edge they were seen coming from: 0 west, 1 east, 2 south, 3 north, -1 not known.</summary>
        public int side = -1;

        /// <summary>The head count the scouts gave, which is an estimate, not the true count.</summary>
        public int toldSize;

        /// <summary>The true head count of the band that was seen, which is the band that arrives
        /// (<see cref="RaidForewarning.HoldToSighted"/>); 0 for a party saved before this was kept.</summary>
        public int bandSize;

        /// <summary>A people at war with us on campaign, rather than a band out for plunder (<see cref="WarCampaign"/>).</summary>
        public bool campaign;

        public void ExposeData()
        {
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref sightedTick, "sightedTick");
            Scribe_Values.Look(ref arriveTick, "arriveTick");
            Scribe_Values.Look(ref toldArriveTick, "toldArriveTick");
            Scribe_Values.Look(ref settlementTile, "settlementTile", -1);
            Scribe_Values.Look(ref settlementName, "settlementName", "");
            Scribe_Values.Look(ref side, "side", -1);
            Scribe_Values.Look(ref toldSize, "toldSize");
            Scribe_Values.Look(ref bandSize, "bandSize");
            Scribe_Values.Look(ref campaign, "campaign");
        }
    }

    /// <summary>
    /// War party sighted: a raid on the watched town is seen coming before it lands (lane L3, tension C1).
    ///
    /// <para/><b>Why.</b> On the Dec 11 playtests every raid letter arrived on the tick the raiders spawned. On
    /// chaotic-99 the storyteller's roll sent 27 raiders against 26 people with no word beforehand, and twenty died
    /// the next day: a blow the player had no chance to answer reads as unfair, however fair the dice were.
    ///
    /// <para/><b>The real-world shape.</b> Towns watched the roads. A band on the march is seen: by hunters and
    /// runners in the stone age, by watchtowers and beacon chains from the bronze age on (the Byzantine beacon line
    /// from the Taurus to Constantinople, the English Armada beacons of 1588, the Ugarit tablets reporting enemy
    /// ships on the way), by the telegraph and then the radio in the industrial and information ages. A big host
    /// cannot hide; a handful of riders sometimes slips past the watch. The reports were rough: "about thirty,
    /// maybe more", from the west, by tomorrow.
    ///
    /// <para/><b>What it does.</b> When the storyteller sends a raid at the watched town, the band is mustered as
    /// before but does not spawn. A "War party sighted" letter gives a rough size, the side they come from and an
    /// arrival time, and the same faction's raid is queued through <see cref="IncidentQueue"/> for that time. The
    /// lead time grows with the era (<see cref="LeadHours"/>). A band of <see cref="MustWarnShare"/> of the town's
    /// fighters or more is always seen, at least a day out; smaller bands are sometimes missed
    /// (<see cref="MissChance"/>), less often under arms. The estimate and the arrival time are both a little off,
    /// on purpose: certainty would remove the tension. If the band is bound not to raid by the time it arrives (a
    /// truce bought meanwhile, peace made) it turns back, and the town is told.
    ///
    /// <para/>Only an unforced raid, or a war campaign's, is forewarned: a raid someone already aimed (a reprisal the
    /// player was told about when refusing) keeps its own timing. A raid on a town nobody is watching resolves at
    /// once as before; there is nothing there for the player to prepare.
    /// </summary>
    public sealed class RaidForewarning : IExposable
    {
        /// <summary>A band this share of the town's fighters or larger is always seen, and at least a day out.</summary>
        public const float MustWarnShare = 0.6f;

        /// <summary>The shortest warning a band of <see cref="MustWarnShare"/> or more ever gets: a day.</summary>
        public const int MinBigWarningTicks = GenDate.TicksPerDay;

        /// <summary>How far the told arrival can be from the true one, either way.</summary>
        public const float ArrivalSpread = 0.2f;

        /// <summary>How far the scouts' head count can be from the true one, either way.</summary>
        public const float CountSpread = 0.25f;

        /// <summary>A pending entry nobody claimed (the raid was refused on arrival) is dropped this long after it
        /// was due, so the town is not kept waiting on a band that is never coming.</summary>
        public const int StaleAfterTicks = GenDate.TicksPerDay;

        private List<PendingWarParty> pending = new List<PendingWarParty>();

        /// <summary>War parties seen and not yet arrived.</summary>
        public IReadOnlyList<PendingWarParty> Pending => pending;

        /// <summary>Warnings sent this game.</summary>
        public int WarningsSent { get; private set; }

        /// <summary>Whether a war party is on the road now: while one is, ordinary raids wait for it.</summary>
        public bool AnyOnTheRoad(int now)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                if (now <= pending[i].arriveTick + StaleAfterTicks) return true;
            }
            return false;
        }

        /// <summary>Whether <paramref name="faction"/> has a war party on the road now.</summary>
        public bool OnTheRoad(Faction faction)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                if (ReferenceEquals(pending[i].faction, faction)) return true;
            }
            return false;
        }

        /// <summary>The war party of <paramref name="faction"/> that is due by <paramref name="now"/>, taken off the
        /// road; null when none is (an ordinary forced raid of the same people).</summary>
        public PendingWarParty? ClaimArrival(Faction faction, int now)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                PendingWarParty p = pending[i];
                if (!ReferenceEquals(p.faction, faction) || p.arriveTick > now) continue;
                pending.RemoveAt(i);
                return p;
            }
            return null;
        }

        /// <summary>
        /// The war party that arrives is the one that was seen (backlog 129). The raid is mustered afresh when the
        /// queued incident fires, and a fresh muster drew 25 where the watch had seen 8 ("about 8, maybe more ... a band
        /// of 25 raiders (the scouts said about 8)", militarist seed 101, day 151): scouts that are out by a factor of
        /// three are not scouts. A band on the march does not triple; so the arriving muster is held to the head count
        /// that was sighted. It can come in smaller (the fresh muster drew fewer), never larger. Returns how many were
        /// sent home.
        /// </summary>
        public static int HoldToSighted(List<Pawn> pawns, PendingWarParty? arriving)
        {
            if (pawns == null) throw new ArgumentNullException(nameof(pawns));
            if (arriving == null || arriving.bandSize <= 0 || pawns.Count <= arriving.bandSize) return 0;
            int dropped = pawns.Count - arriving.bandSize;
            pawns.RemoveRange(arriving.bandSize, dropped);
            return dropped;
        }

        /// <summary>Whether <paramref name="faction"/> has fighters out against us now: a war party seen on the road,
        /// or a raid of theirs still on one of our towns.</summary>
        public static bool WarPartyOut(Faction? faction)
        {
            if (faction == null) return false;
            RaidAftermath? aftermath = Find.Storyteller?.raidAftermath;
            if (aftermath == null) return false;
            if (aftermath.Forewarning.OnTheRoad(faction)) return true;
            IReadOnlyList<RaidAccount> open = aftermath.Accounts.Open;
            for (int i = 0; i < open.Count; i++)
            {
                if (ReferenceEquals(open[i].faction, faction)) return true;
            }
            return false;
        }

        /// <summary>
        /// What a camp broken up means for the raids it sent (backlog 129). "No more raids will come from there" was
        /// written the day after that camp's war party of 25 fell on the town: a party already on the march does not
        /// turn round because its camp burned behind it. Nothing new can set out from a camp that is gone, which is the
        /// honest promise; when fighters are out, the letter says they still are.
        /// </summary>
        public static string NoMoreRaidsLine(string scattered, bool partyOut) =>
            partyOut
                ? scattered + ", and no new war party will set out from there; but the fighters they had already sent against us were out when the camp fell, and fighters already out do not turn back for that."
                : scattered + ", and no more raids will come from there.";

        /// <summary>Drops entries long past due (see <see cref="StaleAfterTicks"/>).</summary>
        public void ForgetStale(int now) => pending.RemoveAll(p => p.faction == null || now > p.arriveTick + StaleAfterTicks);

        // ---- the watch ----

        /// <summary>
        /// Hours of warning the town gets of a band, by era: runners and smoke in the stone age, half a day; three
        /// quarters in the first farming age; watchtowers and beacon chains from bronze to the middle ages, a day;
        /// the industrial age a day and a half, two with the telegraph; radio after that, two and a half. Judgement
        /// from the analogues in the class doc, pinned by tests on the trend rather than the numbers.
        /// </summary>
        public static float LeadHours(int eraOrder, bool telegraph)
        {
            if (eraOrder <= 0) return 12f;
            if (eraOrder == 1) return 18f;
            if (eraOrder <= 4) return 24f;
            if (eraOrder == 5) return telegraph ? 48f : 36f;
            return 60f;
        }

        /// <summary>
        /// The chance a band below <see cref="MustWarnShare"/> slips past the watch unseen: a third in the stone age,
        /// falling as watch posts and then wires spread, halved while the town is under arms (sentries are out).
        /// </summary>
        public static float MissChance(int eraOrder, bool underArms)
        {
            float miss = eraOrder <= 0 ? 0.35f : eraOrder == 1 ? 0.25f : eraOrder <= 4 ? 0.15f : 0.05f;
            return underArms ? miss * 0.5f : miss;
        }

        /// <summary>Who saw them, in the words of the age.</summary>
        internal static string Watchers(int eraOrder, bool telegraph)
        {
            if (eraOrder <= 0) return "Hunters running in from the far side of the valley report";
            if (eraOrder == 1) return "Herders coming in from the outer fields report";
            if (eraOrder <= 4) return "Beacon fires on the ridge, and the riders after them, report";
            if (eraOrder == 5) return telegraph ? "The telegraph from the border post reports" : "Riders from the border post report";
            return "The radio from the border posts reports";
        }

        /// <summary>The town's people who can fight: humanlike, alive, up and at least fourteen.</summary>
        public static int AbleBodied(CoreSettlement settlement)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            int n = 0;
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn p = citizens[i];
                if (p == null || p.Dead || !p.RaceProps.Humanlike || p.Downed) continue;
                if ((p.ageTracker?.AgeBiologicalYears ?? 20) < 14) continue;
                n++;
            }
            return n;
        }

        private static int EraOrder() => Find.ResearchManager?.CurrentEra?.order ?? 0;

        private static bool TelegraphKnown()
        {
            ResearchProjectDef? telegraph = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("Telegraphy");
            return telegraph != null && Find.ResearchManager.IsFinished(telegraph);
        }

        internal static bool UnderArms()
        {
            SimWorld.God.EdictDef? arms = CombatAIDefOf.TakeUpArms;
            return arms != null && Find.God.IsActive(arms);
        }

        /// <summary>
        /// Sights the band and queues its arrival, or returns false when it slips past the watch (and should land now).
        /// <paramref name="bandSize"/> is the true head count, <paramref name="side"/> the map edge it will come in by.
        /// </summary>
        public bool TryWarn(IncidentDef raidDef, IncidentParms parms, Faction faction, CoreSettlement settlement,
            int bandSize, int side, string why, bool campaign, RandomStream rand)
        {
            if (raidDef == null) throw new ArgumentNullException(nameof(raidDef));
            if (parms == null) throw new ArgumentNullException(nameof(parms));
            if (faction == null) throw new ArgumentNullException(nameof(faction));
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (rand == null) throw new ArgumentNullException(nameof(rand));
            if (bandSize <= 0) return false;

            int era = EraOrder();
            bool telegraph = era >= 5 && TelegraphKnown();
            bool underArms = UnderArms();
            int fighters = AbleBodied(settlement);
            bool big = bandSize >= MustWarnShare * fighters;
            // A big host cannot hide; a handful sometimes slips past. A people at war marches openly.
            if (!big && !campaign && rand.Chance(MissChance(era, underArms))) return false;

            float toldHours = LeadHours(era, telegraph);
            int toldTicks = (int)(toldHours * GenDate.TicksPerHour);
            int trueTicks = (int)(toldTicks * rand.Range(1f - ArrivalSpread, 1f + ArrivalSpread));
            if (big)
            {
                toldTicks = Math.Max(toldTicks, MinBigWarningTicks);
                trueTicks = Math.Max(trueTicks, MinBigWarningTicks);
            }
            int toldSize = Math.Max(1, (int)Math.Round(bandSize * rand.Range(1f - CountSpread, 1f + CountSpread)));

            int now = Find.TickManager.TicksGame;
            var party = new PendingWarParty
            {
                faction = faction,
                sightedTick = now,
                arriveTick = now + Math.Max(GenDate.TicksPerHour, trueTicks),
                toldArriveTick = now + Math.Max(GenDate.TicksPerHour, toldTicks),
                settlementTile = settlement.tile,
                settlementName = settlement.name ?? "",
                side = side,
                toldSize = toldSize,
                bandSize = bandSize,
                campaign = campaign,
            };
            pending.Add(party);
            WarningsSent++;

            var queued = new IncidentParms { target = parms.target, points = parms.points, forced = true, faction = faction };
            Find.Storyteller.incidentQueue.Add(new FiringIncident(raidDef, null, queued), party.arriveTick);

            string text = WarningText(party, faction, era, telegraph, fighters, toldTicks, big, underArms, why);
            Find.Storyteller.RecordChronicle("War party sighted: " + faction.name + ", about " + toldSize
                + ", coming for " + WhereOf(party) + " from the " + SideName(side) + ".");
            Letter? letter = Find.LetterStack?.ReceiveLetter("War party sighted: " + WhereOf(party), text, LetterDefOf.ThreatBig);
            if (letter != null) letter.location = new EventLocation(settlement.tile);
            return true;
        }

        private static string WhereOf(PendingWarParty p) => string.IsNullOrEmpty(p.settlementName) ? "the town" : p.settlementName;

        /// <summary>The map edge a cell is on: 0 west, 1 east, 2 south, 3 north (the order
        /// <see cref="IncidentWorker_RaidEnemy"/> draws edges in), -1 for none.</summary>
        public static int SideOf(IntVec3 cell, Map.Map map)
        {
            if (map == null) return -1;
            if (cell.x <= 0) return 0;
            if (cell.x >= map.Size.x - 1) return 1;
            if (cell.z <= 0) return 2;
            if (cell.z >= map.Size.z - 1) return 3;
            return -1;
        }

        /// <summary>The middle cell of a map edge (0 west, 1 east, 2 south, 3 north), the spot to point at when the
        /// watch says only which side a band comes from; null for an unknown side or no map.</summary>
        public static IntVec3? EdgeMiddle(int side, Map.Map? map)
        {
            if (map == null) return null;
            int maxX = map.Size.x - 1, maxZ = map.Size.z - 1;
            switch (side)
            {
                case 0: return new IntVec3(0, 0, maxZ / 2);
                case 1: return new IntVec3(maxX, 0, maxZ / 2);
                case 2: return new IntVec3(maxX / 2, 0, 0);
                case 3: return new IntVec3(maxX / 2, 0, maxZ);
                default: return null;
            }
        }

        public static string SideName(int side)
        {
            switch (side)
            {
                case 0: return "west";
                case 1: return "east";
                case 2: return "south";
                case 3: return "north";
                default: return "hills";
            }
        }

        /// <summary>"about 25, maybe more", "a handful, perhaps 4", "one or two".</summary>
        public static string RoughSize(int told)
        {
            if (told <= 2) return "one or two";
            if (told <= 6) return "a handful, perhaps " + told;
            int rounded = told > 20 ? (int)Math.Round(told / 5f) * 5 : told;
            return "about " + rounded + ", maybe more";
        }

        /// <summary>"within about 12 hours", "in about a day", "in about 2 days".</summary>
        public static string WhenText(int ticks)
        {
            float hours = ticks / (float)GenDate.TicksPerHour;
            if (hours <= 20f) return "within about " + Math.Max(1, (int)Math.Round(hours)) + " hours";
            if (hours <= 32f) return "in about a day";
            float days = hours / GenDate.HoursPerDay;
            return "in about " + days.ToString("0.#", CultureInfo.InvariantCulture) + " days";
        }

        private static string WarningText(PendingWarParty p, Faction faction, int era, bool telegraph, int fighters,
            int toldTicks, bool big, bool underArms, string why)
        {
            string who = string.IsNullOrEmpty(faction.name) ? "raiders" : faction.name;
            string kind = p.campaign ? "an army of " + who + " on campaign" : "a war party of " + who;
            string text = Watchers(era, telegraph) + " " + kind + " coming from the " + SideName(p.side) + ": "
                + RoughSize(p.toldSize) + ", against our " + fighters + " who can fight. They should reach "
                + WhereOf(p) + " " + WhenText(toldTicks) + ".";
            if (big) text += " They are as many as our fighters, or near it.";
            text += underArms
                ? " The town is already under arms."
                : " Take up arms would put a weapon in every hand before they come.";
            Faction? player = Find.FactionManager?.OfPlayer;
            if (player != null && faction.WarWith(player) && !faction.IsPermanentEnemy)
                text += " Peace with " + who + ", if they will take it, would turn them back.";
            if (!string.IsNullOrEmpty(why)) text += "\n\n" + why;
            return text;
        }

        /// <summary>Why a band that was seen coming now turns back, or null when it still comes: it is bound by a
        /// truce or a pact made since, or it is no longer hostile to us.</summary>
        public static string? WhyTurnedBack(Faction faction)
        {
            Faction? player = Find.FactionManager?.OfPlayer;
            if (player == null) return null;
            if (IncidentWorker_RaidEnemy.Sworn(faction)) return "they are bound by the truce made since they set out";
            if (!faction.HostileTo(player)) return "they are no longer our enemies";
            // The band seen coming is the band a posse broke since (round 5 blind review, builder seed 101, day 132: the
            // posse "broke the outlaws, roads clear for 120 days" and the outlaws sighted that same day raided the next).
            if (OutlawBand.Is(faction) && OutlawRoads.Cleared(Find.TickManager.TicksGame))
                return "the posse broke their band on the roads";
            return null;
        }

        /// <summary>The town is told the band it was warned of is not coming after all.</summary>
        public static void TellTurnedBack(PendingWarParty party, Faction faction, string why)
        {
            string who = string.IsNullOrEmpty(faction.name) ? "The war party" : "The war party of " + faction.name;
            Find.Storyteller.RecordChronicle("War party turned back: " + who + " turned for home before reaching " + WhereOf(party) + ".");
            Find.LetterStack?.ReceiveLetter("War party turned back",
                who + " that was seen coming for " + WhereOf(party) + " has turned for home: " + why + ".",
                LetterDefOf.PositiveEvent);
        }

        public void ExposeData()
        {
            List<PendingWarParty>? list = pending;
            Scribe_Collections.Look(ref list, "pending", LookMode.Deep);
            pending = list ?? new List<PendingWarParty>();
            pending.RemoveAll(p => p == null);
            int sent = WarningsSent;
            Scribe_Values.Look(ref sent, "warningsSent");
            WarningsSent = sent;
        }
    }
}
