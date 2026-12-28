using System;

using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// Outlaws left loose grow bolder (round 6 blind review: Tension, Decisions, Boredom).
    ///
    /// <para/><b>What was wrong.</b> Outlaws keep to the roads when a town is too strong to rob at home
    /// (<see cref="OutlawRoads"/>), and the town is offered a posse. But the band that robbed the carts was the same
    /// handful every time, whatever the town did: on round 6's trader seed 101 a town of 129 was robbed thirteen times
    /// in 600 days by seven to ten outlaws who each took less than a day's eating, and that was the only danger it met.
    /// Turning the posse down cost nothing, so the choice weighed nothing, and the blind reviewers named the stretch
    /// as flat ("no raid in 600 days").
    ///
    /// <para/><b>The real-world shape.</b> Banditry grew where it went unpunished. A band that robbed the roads and
    /// got away with it drew in deserters, debtors and the hungry; one that beat off the militia drew more. The
    /// brigand bands of the Kingdom of Naples ran from a handful to several dozen, and the ones nobody broke grew
    /// bold enough to fall on villages and small towns; the bushranger gangs grew the same way until a determined
    /// pursuit broke them. So every robbery the band gets away with, and every posse it beats off, adds a quarter of
    /// a band to the next one (<see cref="GrowthPerTurn"/>), up to <see cref="MaxFactor"/> times; a posse that breaks
    /// the band, or a band that spends itself on the town's walls, starts the count again. A big enough band no
    /// longer keeps to the roads (<see cref="OutlawRoads.KeepToTheRoads"/> asks the same question it always did), so a
    /// town that lets its outlaws be will in time have to fight them at home.
    ///
    /// <para/>Only the largest towns are touched: a band is still held to a fifth of the town's people
    /// (<see cref="OutlawBand.ShareOfTown"/>); what grows is the dozen a big town's band was capped at
    /// (<see cref="OutlawBand.MaxBand"/>). SimWorld's own rule; the numbers are judgement (UNSOURCED), pinned by
    /// tests on behaviour. No draw.
    /// </summary>
    public sealed class OutlawBoldness : IExposable
    {
        /// <summary>What each robbery got away with, or each posse beaten off, adds to the next band's size.</summary>
        public const float GrowthPerTurn = 0.25f;

        /// <summary>The most a band left loose grows to, against the band it started as.</summary>
        public const float MaxFactor = 2.5f;

        private int looseTurns;
        private int firstBand;
        private int lastBand;
        private int townTile = -1;
        private int timesPaid;
        private int quietUntilTick = -1;
        private bool quietPaid;
        private int lastPardonTick = -1;

        /// <summary>Robberies got away with and posses beaten off since the band was last broken.</summary>
        public int LooseTurns => looseTurns;

        /// <summary>The band's size the first time it robbed since it was last broken; 0 before.</summary>
        public int FirstBand => firstBand;

        /// <summary>The band's size the last time it robbed; 0 when no band is loose (never robbed, or broken since).</summary>
        public int LastBand => lastBand;

        /// <summary>The tile of the town the band last robbed; -1 before.</summary>
        public int TownTile => townTile;

        /// <summary>How many times the town has paid the outlaws to stay away. Not cleared when a band is broken: word
        /// that a town pays outlives the band that was paid (<see cref="OutlawDealings.Toll"/>).</summary>
        public int TimesPaid => timesPaid;

        /// <summary>The tick until which the outlaws stay off the roads, paid or broken by a pardon; -1 when none.</summary>
        public int QuietUntilTick => quietUntilTick;

        /// <summary>Whether the quiet now was bought with a toll rather than won by a pardon.</summary>
        public bool QuietPaid => quietPaid;

        /// <summary>The tick a pardon was last offered; -1 when never.</summary>
        public int LastPardonTick => lastPardonTick;

        /// <summary>Whether a band has robbed the roads and nobody has broken it since.</summary>
        public bool BandLoose => lastBand > 0;

        /// <summary>How big the band is now, as the town would reckon it: the band that first robbed, grown by
        /// <see cref="Factor"/>, and never less than the band that robbed last. 0 when no band is loose.</summary>
        public int BandNow => lastBand <= 0 ? 0 : Math.Max(lastBand, (int)Math.Round(Math.Max(1, firstBand) * Factor));

        /// <summary>How much bigger the next band comes than a fresh one: 1 for a fresh band.</summary>
        public float Factor => Math.Min(MaxFactor, 1f + GrowthPerTurn * looseTurns);

        /// <summary>A band of <paramref name="band"/> robbed the carts and got away with it.</summary>
        public void Notify_Robbed(int band) => Notify_Robbed(band, -1);

        /// <summary>The same, naming the tile of the town it robbed.</summary>
        public void Notify_Robbed(int band, int tile)
        {
            if (looseTurns == 0 || firstBand <= 0) firstBand = band;
            looseTurns++;
            lastBand = Math.Max(1, band);
            if (tile >= 0) townTile = tile;
        }

        /// <summary>The town paid the band to stay away until <paramref name="untilTick"/>. The band is fed and paid,
        /// and word of it draws more to it: it counts as another turn got away with (Danegeld: "once you have paid him
        /// the Danegeld you never get rid of the Dane").</summary>
        public void Notify_Paid(int untilTick)
        {
            timesPaid++;
            looseTurns++;
            quietUntilTick = Math.Max(quietUntilTick, untilTick);
            quietPaid = true;
        }

        /// <summary>A pardon was offered at <paramref name="tick"/>, and <paramref name="takers"/> of a band of
        /// <paramref name="band"/> took it. Those who took it are gone from the band, so its growth shrinks with it;
        /// a band left fewer than <see cref="OutlawBand.MinBand"/> is broken, and the roads are quiet until
        /// <paramref name="quietIfBrokenUntil"/>. Nobody taking it is a pardon scorned: the band reads it as weakness.
        /// Returns whether the band was broken.</summary>
        public bool Notify_Pardon(int tick, int band, int takers, int quietIfBrokenUntil)
        {
            lastPardonTick = tick;
            if (takers <= 0)
            {
                looseTurns++;
                return false;
            }
            int remaining = band - takers;
            if (remaining < OutlawBand.MinBand)
            {
                Reset();
                quietUntilTick = Math.Max(quietUntilTick, quietIfBrokenUntil);
                quietPaid = false;
                return true;
            }
            float factor = Factor * remaining / Math.Max(1, band);
            looseTurns = Math.Max(0, (int)Math.Floor((factor - 1f) / GrowthPerTurn + 1e-4f));
            lastBand = remaining;
            if (looseTurns == 0 || firstBand > remaining) firstBand = Math.Min(Math.Max(1, firstBand), remaining);
            return false;
        }

        /// <summary>A posse came home: one that broke the band starts the count again, one it beat off adds to it.</summary>
        public void Notify_PosseBack(bool broke, bool beatenOff)
        {
            if (broke) Reset();
            else if (beatenOff) looseTurns++;
        }

        /// <summary>The road watch turned the band back before it could rob (<see cref="RoadWatch"/>): it got away with
        /// nothing, and outlaws who come home empty-handed draw fewer to them, so one turn of growth is undone.</summary>
        public void Notify_TurnedBack()
        {
            if (looseTurns > 0) looseTurns--;
        }

        /// <summary>The band came at the town itself: it spends itself on the walls, win or lose, and what comes next is
        /// a new band.</summary>
        public void Notify_CameAtTown() => Reset();

        private void Reset()
        {
            looseTurns = 0;
            firstBand = 0;
            lastBand = 0;
        }

        /// <summary>" The band has grown since it first robbed the carts, from about 6 to about 11: nobody has broken it,
        /// and outlaws who get away with it draw in the desperate." when <paramref name="band"/> is bigger than the band
        /// that first robbed; "" otherwise.</summary>
        public string GrownSentence(int band)
        {
            if (firstBand <= 0 || band <= firstBand) return "";
            // A band the town has paid was not merely left alone: the silver is what drew the newcomers, and the
            // letter says so rather than blaming nobody breaking it.
            return " The band has grown since it first robbed the carts, from about "
                + firstBand.ToString(System.Globalization.CultureInfo.InvariantCulture) + " to about "
                + band.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + (timesPaid > 0
                    ? ": word of the town's silver has drawn others to it."
                    : ": nobody has broken it, and outlaws who get away with it draw in the desperate.");
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref looseTurns, "looseTurns");
            Scribe_Values.Look(ref firstBand, "firstBand");
            Scribe_Values.Look(ref lastBand, "lastBand");
            Scribe_Values.Look(ref townTile, "townTile", -1);
            Scribe_Values.Look(ref timesPaid, "timesPaid");
            Scribe_Values.Look(ref quietUntilTick, "quietUntilTick", -1);
            Scribe_Values.Look(ref quietPaid, "quietPaid");
            Scribe_Values.Look(ref lastPardonTick, "lastPardonTick", -1);
        }
    }
}
