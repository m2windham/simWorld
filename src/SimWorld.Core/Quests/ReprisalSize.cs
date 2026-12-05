using System;

using SimWorld.Director;

namespace SimWorld.Quests
{
    /// <summary>
    /// How large a reprisal raid for a refused tribute may be (backlog 69).
    ///
    /// <para/><b>What was wrong.</b> A reprisal was sized to the threat the demand was priced at, times the
    /// demander's <see cref="TributeDemanders.DemandFactor"/> (up to one and a half times), with nothing tying it to
    /// the town as it stood when it refused. On populated seed 555 (lane X, PR 145) a town of 28 refused an
    /// 841-silver demand on day 151, and the reprisal two days later brought 21 raiders, 0.75 to a head where the
    /// storyteller's own raids run 0.30, and killed 20. The town ended the run with 11 people, still in Bronze.
    ///
    /// <para/><b>The rule now, from history.</b> A people that takes tribute wants the town to go on paying it. A
    /// refusal is answered with the force the demander usually raids with, sent in anger, not with a host that
    /// leaves nobody to tax: the Danes answered a refused gafol by ravaging with the fleet they had come with,
    /// steppe riders burned a frontier district that stopped paying and came back for tribute the next year, and
    /// a Roman or Chinese punitive column was sized to the tribe that had defaulted, not to destroy it. So a
    /// reprisal may be at most <see cref="MaxThreatFactor"/> times the threat this civilization faces now
    /// (<see cref="StorytellerUtility.DefaultThreatPointsNow"/>, the figure the storyteller sizes every raid
    /// from), read when the refusal is made. Below that cap nothing changes: a weaker demander still brings less
    /// (<see cref="TributeDemanders.DemandFactor"/>), and the raid is still the demander's own war party
    /// (<see cref="Factions.WarBand"/>).
    ///
    /// <para/><see cref="MaxThreatFactor"/> is this port's own figure. The storyteller's ordinary raids run 0.9 to
    /// 1.1 times the threat; a quarter more than an ordinary raid is a punishment a town feels and survives. The
    /// tests pin the band (larger than an ordinary raid can be, never past the cap), not the literal.
    /// </summary>
    public static class ReprisalSize
    {
        /// <summary>The most a reprisal may be against the threat the civilization faces now: one and a
        /// quarter times. This port's own number.</summary>
        public const float MaxThreatFactor = 1.25f;

        /// <summary>
        /// The points a reprisal raid on <paramref name="target"/> is sent at: <paramref name="priced"/> (what the
        /// demand was priced at, <see cref="QuestPart_Tribute.ReprisalPoints"/>), held to
        /// <see cref="MaxThreatFactor"/> times <paramref name="target"/>'s threat points now. Rounded away from zero.
        /// </summary>
        public static int Points(float priced, IIncidentTarget target)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (priced <= 0f) return 0;
            float cap = MaxThreatFactor * StorytellerUtility.DefaultThreatPointsNow(target);
            return (int)Math.Round(Math.Min(priced, cap), MidpointRounding.AwayFromZero);
        }
    }
}
