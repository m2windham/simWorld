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

        private List<int> lossTicks = new List<int>();
        private int seenRaidDeaths = -1;
        private int respiteUntilTick = -1;
        private int respitesGranted;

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
            int raidDeaths = deaths.AttributedTo(IncidentDefOf.RaidEnemy?.defName);
            if (seenRaidDeaths < 0 || raidDeaths < seenRaidDeaths) seenRaidDeaths = raidDeaths;
            for (; seenRaidDeaths < raidDeaths; seenRaidDeaths++) lossTicks.Add(now);
            lossTicks.RemoveAll(t => now - t > WindowTicks);

            if (InRespite(now) || lossTicks.Count == 0) return false;
            int before = Math.Max(0, living()) + lossTicks.Count;
            if (lossTicks.Count < CatastropheDeaths(before)) return false;

            respiteUntilTick = now + RespiteTicks;
            respitesGranted++;
            int lost = lossTicks.Count;
            // These losses have bought their lull; the next one needs a fresh catastrophe.
            lossTicks.Clear();
            Announce(lost, before);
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
        }
    }
}
