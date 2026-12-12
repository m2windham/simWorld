using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// Watches the shape of a run rather than its catalogue (engagement lane L4, stories blueprint E): who
    /// founded the town, and whether it has fallen by a third from its peak and climbed back. Owned by
    /// <see cref="MomentCurator"/> (<see cref="MomentCurator.Arc"/>) and saved with it.
    ///
    /// <para/><b>Why.</b> The curator's three rules (first of a kind, every era, records) counted the content
    /// catalogue: every 200-day run came out at 41 to 46 moments, a quiet run and a wipe alike. Annals record
    /// turning points, and a town that lost two thirds of itself in a day and grew back is the turning point a
    /// player tells somebody about.
    ///
    /// <para/><b>Comeback.</b> When the living count falls to two thirds of the highest it has been, the fall
    /// is remembered (its day, the peak, the low); when the count later reaches that peak again, one line:
    /// "Comeback: your people are 26 again, as before the losses of day 71; they fell to 6." One line per fall,
    /// and a fall needs a third of the town, so the count is bounded by the run's disasters, not its length.
    /// Below <see cref="MinPeak"/> people the rule does not watch: a band of four losing two is a tragedy the
    /// death letters already tell, not an arc.
    ///
    /// <para/><b>Founders.</b> The first time the curator sees a living population it keeps their ids: the band
    /// that walked here. <see cref="IsFounder"/> answers for a eulogy, and <see cref="FoundersLiving"/> lets
    /// the death path say when the last of them is gone.
    /// </summary>
    public sealed class ArcWatch : IExposable
    {
        /// <summary>The share of the peak the town must fall to before a recovery counts as a comeback: two
        /// thirds, a fall of a third. This port's own number (the blueprint's "a third").</summary>
        public const float FallShare = 2f / 3f;

        /// <summary>The smallest peak the rule watches.</summary>
        public const int MinPeak = 6;

        private int peak;
        private bool fallen;
        private int fallPeak;
        private int fallTick = -1;
        private int low;
        private int comebacks;
        private bool foundersRecorded;
        private List<int> founders = new List<int>();

        /// <summary>The most people the town has held at once.</summary>
        public int Peak => peak;

        /// <summary>Whether the town is down by a third and has not yet climbed back.</summary>
        public bool Fallen => fallen;

        /// <summary>How many comebacks this run has had.</summary>
        public int Comebacks => comebacks;

        /// <summary>The ids of the band that founded the town.</summary>
        public IReadOnlyList<int> Founders => founders;

        /// <summary>Whether <paramref name="thingId"/> was one of the founding band.</summary>
        public bool IsFounder(int thingId) => founders.Contains(thingId);

        /// <summary>Keeps <paramref name="ids"/> as the founders, once: later calls change nothing.</summary>
        public void RecordFounders(IEnumerable<int> ids)
        {
            if (foundersRecorded || ids == null) return;
            founders = new List<int>(ids);
            if (founders.Count > 0) foundersRecorded = true;
        }

        /// <summary>How many founders are alive, by the test given.</summary>
        public int FoundersLiving(Func<int, bool> isAlive)
        {
            int n = 0;
            for (int i = 0; i < founders.Count; i++) if (isAlive(founders[i])) n++;
            return n;
        }

        /// <summary>
        /// Takes one reading of the living count at <paramref name="tick"/>. Returns the comeback line when this
        /// reading completes one, else null. A reading of 0 is ignored (nobody is registered yet, or the town is
        /// gone and nothing will come back).
        /// </summary>
        public string? Observe(int tick, int living)
        {
            if (living <= 0) return null;

            if (fallen)
            {
                if (living < low) low = living;
                if (living >= fallPeak)
                {
                    fallen = false;
                    comebacks++;
                    if (living > peak) peak = living;
                    return "Comeback: your people are " + Num(living) + " again, as many as before the losses of day "
                        + Num(GenDate.DaysPassedAt(fallTick)) + "; they had fallen to " + Num(low) + ".";
                }
                return null;
            }

            if (living > peak)
            {
                peak = living;
                return null;
            }

            if (peak >= MinPeak && living <= peak * FallShare)
            {
                fallen = true;
                fallPeak = peak;
                fallTick = tick;
                low = living;
            }
            return null;
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        public void ExposeData()
        {
            Scribe_Values.Look(ref peak, "peak");
            Scribe_Values.Look(ref fallen, "fallen");
            Scribe_Values.Look(ref fallPeak, "fallPeak");
            Scribe_Values.Look(ref fallTick, "fallTick", -1);
            Scribe_Values.Look(ref low, "low");
            Scribe_Values.Look(ref comebacks, "comebacks");
            Scribe_Values.Look(ref foundersRecorded, "foundersRecorded");
            List<int>? ids = founders;
            Scribe_Collections.Look(ref ids, "founders", LookMode.Value);
            founders = ids ?? new List<int>();
        }
    }
}
