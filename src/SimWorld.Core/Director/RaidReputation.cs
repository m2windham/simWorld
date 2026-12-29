using System;
using System.Collections.Generic;
using SimWorld.Letters;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// A people that beats raiders off gets a name for it, and raiders look elsewhere (backlog 46).
    ///
    /// <para/><b>Why it exists.</b> RimWorld's answer to a strong defence is adaptation: the next raid is sized
    /// to the town's wealth and to how it has been doing, so a town that wins is sent bigger raids, as often as
    /// ever. On the Dec 2 arc runs a town that had driven off five raids in a month met the sixth a few days
    /// later, and up to five raids landed in 27 days late in a game. How well a town defended itself changed the
    /// size of the next raid and never whether it came.
    ///
    /// <para/><b>The real-world shape.</b> Raiders wanted plunder, not a fight. They chose the weak and the
    /// unready and left alone a place known to bloody whoever tried it: a walled town with a watch, a valley
    /// whose men had turned out and broken the last band. Word travelled; a band that came home with half its
    /// men missing told everyone why. A name like that wore off as memories faded and new bands came up who had
    /// not heard it, and a town that kept winning kept it.
    ///
    /// <para/><b>What it does.</b> Each raid beaten off (<see cref="Notify_RaidRepulsed"/>: on a watched map the
    /// band broke and ran or fell to the last man; elsewhere the settlement held) is remembered for a year
    /// (<see cref="MemoryTicks"/>). After each one no ordinary raid comes for <see cref="DeterredDaysPerRepulse"/>
    /// days for every repulse still remembered, up to <see cref="MaxDeterredDays"/>: the first victory buys a few
    /// days, a town that has beaten off five in a season buys most of one. A raid that simply gave up and went home
    /// is not a repulse; it held the field for half a day. Forced raids still come: a war party already seen on the
    /// road, a reprisal for refused tribute and a war campaign, and the word of the defence says so
    /// (<see cref="StillComes"/>). SimWorld's own rule, not
    /// RimWorld's; the day counts are judgement, pinned by tests on behaviour.
    /// </summary>
    public sealed class RaidReputation : IExposable
    {
        /// <summary>A victory is remembered this long: a year.</summary>
        public const int MemoryTicks = GenDate.TicksPerYear;

        /// <summary>Days of quiet each remembered victory adds after a new one.</summary>
        public const float DeterredDaysPerRepulse = 3f;

        /// <summary>The longest quiet a name can buy: a third of a year. It never shuts raiding off for good.</summary>
        public const float MaxDeterredDays = 20f;

        /// <summary>Remembered victories at which the player is told the word has spread.</summary>
        public const int RenownedAt = 3;

        private List<int> repulseTicks = new List<int>();
        private int deterredUntilTick = -1;
        private int repulsesEver;

        /// <summary>Raids beaten off still remembered at <paramref name="now"/>.</summary>
        public int Remembered(int now)
        {
            int n = 0;
            for (int i = 0; i < repulseTicks.Count; i++) if (now - repulseTicks[i] <= MemoryTicks) n++;
            return n;
        }

        /// <summary>Raids beaten off this game.</summary>
        public int RepulsesEver => repulsesEver;

        /// <summary>The tick the current quiet ends, or -1 if there has never been one.</summary>
        public int DeterredUntilTick => deterredUntilTick;

        /// <summary>Whether raiders are giving the people a wide berth at <paramref name="tick"/>.</summary>
        public bool Deters(int tick) => deterredUntilTick >= 0 && tick < deterredUntilTick;

        /// <summary>The quiet, in days, a victory buys when <paramref name="remembered"/> victories (this one
        /// included) are remembered.</summary>
        public static float DeterredDays(int remembered) =>
            Math.Min(MaxDeterredDays, DeterredDaysPerRepulse * Math.Max(0, remembered));

        /// <summary>The quiet <paramref name="remembered"/> victories buy now: <see cref="DeterredDays"/> times the
        /// era path's <see cref="God.EraPathDef.raidDeterrenceFactor"/> (a people known for its warriors is let
        /// alone longer). Applied after the cap, so a warrior path can stretch the longest quiet too.</summary>
        public static float QuietDays(int remembered) =>
            DeterredDays(remembered) * Find.God.EraPaths.RaidDeterrenceFactor;

        /// <summary>
        /// A raid was beaten off at <paramref name="now"/> by <paramref name="from"/>'s band. When the word spreads, the
        /// sentence saying so is returned, and sent as its own letter only when <paramref name="sendLetter"/> holds: a
        /// raid with an account (<see cref="RaidAccounts"/>) or an unwatched raid's own letter carries it instead (lane
        /// L3, boredom C5), as a garrison put its standing in the one report of the action. Null when no word spreads.
        /// </summary>
        public string? Notify_RaidRepulsed(int now, string? from, bool sendLetter = true)
        {
            string? told = null;
            repulseTicks.RemoveAll(t => now - t > MemoryTicks);
            repulseTicks.Add(now);
            repulsesEver++;
            int remembered = repulseTicks.Count;
            int until = now + (int)(QuietDays(remembered) * GenDate.TicksPerDay);
            if (until > deterredUntilTick) deterredUntilTick = until;
            if (remembered >= RenownedAt && (remembered > lastAnnounced || lastAnnouncedTick < 0 || now - lastAnnouncedTick > MemoryTicks))
            {
                told = Announce(remembered, from, sendLetter);
                lastAnnounced = remembered;
                lastAnnouncedTick = now;
            }
            return told;
        }

        /// <summary>
        /// The count the last word of the defence gave, and when. The tally rolls with the year, so an old victory
        /// can drop off the back as a new one comes in and the count stands still; a playtest town was told it
        /// had beaten off "the third in the past year" on day 394 and again on day 407. Word spreads when the
        /// tally climbs, or when a year has passed since the last time it was told; in between the quiet is still
        /// bought, without a second letter saying the same thing.
        /// </summary>
        private int lastAnnounced;
        private int lastAnnouncedTick = -1;

        private static string Announce(int remembered, string? from, bool sendLetter)
        {
            string band = string.IsNullOrEmpty(from) ? "The band" : "The band from " + from;
            string days = QuietDays(remembered).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            // An army at war with us is not out for plunder and is not put off by our name (WarCampaign sends it
            // regardless), so the promise names who it covers. Round 4 review, chaotic seed 99: "nobody will try
            // us" for nine days, and a people at war with us came on the third.
            string? atWar = AnyWarFoe();
            string text = band + " went home beaten, the " + Ordinal(remembered) + " in the past year, and they will tell everyone "
                + "why. Raiders look for easier taking: for about " + days + " days no band out for plunder will try us. "
                + StillComes + (atWar == null ? "." : ", and " + atWar + ", at war with us, may still send an army.");
            // Recorded as this raid ends, so it says it is the outcome of this raid and not news of a quiet that
            // the same day's raid contradicts (round 4 review, builder seed 101). It names the days and who still
            // comes: "keep away for a while" was followed by a raid two days later in the Dec 28 audit runs, a people
            // paying back a refused tribute (seed 2025) and a war party at war with us (seed 102), both of which
            // this quiet never held back.
            Find.Storyteller?.RecordChronicle("Renown: with this raid, " + remembered + " beaten off in the past year; for about "
                + days + " days no band out for plunder will try us, but " + StillComesShort + " still come.");
            if (sendLetter) Find.LetterStack?.ReceiveLetter("Word of the defence spreads", text, LetterDefOf.PositiveEvent);
            return text;
        }

        /// <summary>
        /// What the quiet does not hold back, for the letter: the raids that are not a band choosing where to go for
        /// plunder (<see cref="IncidentWorker_RaidEnemy.InLull"/> holds back only those). A war party already seen on
        /// the road (<see cref="RaidForewarning"/>) set out before the word did; a people we refused tribute
        /// (<c>Quests.QuestPart_Tribute</c>) comes to punish the refusal, not to plunder.
        /// </summary>
        public const string StillComes = "A war party already on the road still comes, and so does a people paying us back for refused tribute";

        /// <summary>The same, short, for the chronicle line, which has room for a clause only.</summary>
        public const string StillComesShort = "a war party already on the road, a people paying us back for refused tribute, and an army at war with us";

        /// <summary>The name of a people at war with the player and hostile to them, which a war campaign could come
        /// from; null when there is none.</summary>
        private static string? AnyWarFoe()
        {
            Factions.Faction? player = Find.FactionManager?.OfPlayer;
            if (player == null) return null;
            IReadOnlyList<Factions.Faction> all = Find.FactionManager!.AllFactionsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                Factions.Faction f = all[i];
                if (ReferenceEquals(f, player) || f.defeated || f.IsPermanentEnemy) continue;
                if (f.WarWith(player) && f.HostileTo(player)) return f.name;
            }
            return null;
        }

        private static string Ordinal(int n)
        {
            switch (n)
            {
                case 3: return "third";
                case 4: return "fourth";
                case 5: return "fifth";
                case 6: return "sixth";
                case 7: return "seventh";
                default: return n + "th";
            }
        }

        public void ExposeData()
        {
            List<int>? ticks = repulseTicks;
            Scribe_Collections.Look(ref ticks, "repulseTicks", LookMode.Value);
            repulseTicks = ticks ?? new List<int>();
            Scribe_Values.Look(ref deterredUntilTick, "deterredUntilTick", -1);
            Scribe_Values.Look(ref repulsesEver, "repulsesEver");
            Scribe_Values.Look(ref lastAnnounced, "lastAnnounced");
            Scribe_Values.Look(ref lastAnnouncedTick, "lastAnnouncedTick", -1);
        }
    }
}
