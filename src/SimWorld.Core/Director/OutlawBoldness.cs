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

        /// <summary>Robberies got away with and posses beaten off since the band was last broken.</summary>
        public int LooseTurns => looseTurns;

        /// <summary>The band's size the first time it robbed since it was last broken; 0 before.</summary>
        public int FirstBand => firstBand;

        /// <summary>How much bigger the next band comes than a fresh one: 1 for a fresh band.</summary>
        public float Factor => Math.Min(MaxFactor, 1f + GrowthPerTurn * looseTurns);

        /// <summary>A band of <paramref name="band"/> robbed the carts and got away with it.</summary>
        public void Notify_Robbed(int band)
        {
            if (looseTurns == 0 || firstBand <= 0) firstBand = band;
            looseTurns++;
        }

        /// <summary>A posse came home: one that broke the band starts the count again, one it beat off adds to it.</summary>
        public void Notify_PosseBack(bool broke, bool beatenOff)
        {
            if (broke) Reset();
            else if (beatenOff) looseTurns++;
        }

        /// <summary>The band came at the town itself: it spends itself on the walls, win or lose, and what comes next is
        /// a new band.</summary>
        public void Notify_CameAtTown() => Reset();

        private void Reset()
        {
            looseTurns = 0;
            firstBand = 0;
        }

        /// <summary>" The band has grown since it first robbed the carts, from about 6 to about 11: nobody has broken it,
        /// and outlaws who get away with it draw in the desperate." when <paramref name="band"/> is bigger than the band
        /// that first robbed; "" otherwise.</summary>
        public string GrownSentence(int band)
        {
            if (firstBand <= 0 || band <= firstBand) return "";
            return " The band has grown since it first robbed the carts, from about "
                + firstBand.ToString(System.Globalization.CultureInfo.InvariantCulture) + " to about "
                + band.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ": nobody has broken it, and outlaws who get away with it draw in the desperate.";
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref looseTurns, "looseTurns");
            Scribe_Values.Look(ref firstBand, "firstBand");
        }
    }
}
