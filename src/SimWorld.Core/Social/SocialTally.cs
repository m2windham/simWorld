using System.Threading;

namespace SimWorld.Social
{
    /// <summary>
    /// A running count of the town's harsh words and the scuffles they start, for the instruments (backlog item 24:
    /// <c>tools/bench</c> could not say how often people insulted or fought each other, so a change to opinion or mood
    /// could not be checked against the quarrels it was meant to change). RimWorld keeps the same in its play log and
    /// its records; this port keeps only the totals.
    /// <para/>
    /// Process-wide and never saved: a reader takes the difference between two readings. Nothing in the simulation
    /// reads it, so it cannot change a run; it draws nothing from <see cref="Sim.Rand"/>.
    /// </summary>
    public static class SocialTally
    {
        private static long insults, slights, fightsStarted;

        /// <summary>Insults given (<see cref="InteractionWorker_Insult"/>).</summary>
        public static long Insults => Interlocked.Read(ref insults);

        /// <summary>Slights given (<see cref="InteractionWorker_Slight"/>).</summary>
        public static long Slights => Interlocked.Read(ref slights);

        /// <summary>Social fights started (<see cref="SocialFightUtility.TryStartSocialFight"/>), one per pair.</summary>
        public static long FightsStarted => Interlocked.Read(ref fightsStarted);

        internal static void Insulted() => Interlocked.Increment(ref insults);

        internal static void Slighted() => Interlocked.Increment(ref slights);

        internal static void FightStarted() => Interlocked.Increment(ref fightsStarted);
    }
}
