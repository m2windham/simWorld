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
    /// is not a repulse; it held the field for half a day. Forced raids still come. SimWorld's own rule, not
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
            string text = band + " went home beaten, the " + Ordinal(remembered) + " in the past year, and they will tell everyone "
                + "why. Raiders look for easier taking: for about " + days + " days nobody will try us.";
            Find.Storyteller?.RecordChronicle("Renown: " + remembered + " raids beaten off in the past year; raiders keep away.");
            if (sendLetter) Find.LetterStack?.ReceiveLetter("Word of the defence spreads", text, LetterDefOf.PositiveEvent);
            return text;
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
