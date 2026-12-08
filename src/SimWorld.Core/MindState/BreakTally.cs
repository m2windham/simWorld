using System.Threading;

namespace SimWorld.MindState
{
    /// <summary>
    /// A running count of mental breaks brought on by mood, for the instruments (backlog 23: a change to what lifts
    /// or lowers mood could not be checked against the breaks it was meant to change, because <c>tools/bench</c>
    /// read the town's mean mood and nothing about who reached breaking point).
    /// <para/>
    /// Process-wide and never saved, like <see cref="Social.SocialTally"/>: a reader takes the difference between
    /// two readings. Nothing in the simulation reads it, so it cannot change a run; it draws nothing from
    /// <see cref="Sim.Rand"/>.
    /// </summary>
    public static class BreakTally
    {
        private static long moodBreaks;

        /// <summary>Mental breaks started by mood (<see cref="MentalBreaker.TryDoRandomMoodCausedMentalBreak"/>).</summary>
        public static long MoodBreaks => Interlocked.Read(ref moodBreaks);

        internal static void MoodBreakStarted() => Interlocked.Increment(ref moodBreaks);
    }
}
