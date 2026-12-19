using System.Globalization;

namespace SimWorld.Sim
{
    /// <summary>
    /// The day of the game as the player counts it: the first day is day 1 (backlog item 132).
    ///
    /// <para/><b>Why one place.</b> Letters named days two ways: some as the days passed since the start (the first day
    /// was "day 0"), some as the day it was (the first day was "day 1"). Side by side they read as the game getting its
    /// own dates wrong: a death the player was told of on day 200 was "on day 199" in the next birth's naming, and wounds
    /// from the earthquake of day 122 were "taken in the earthquake of day 121" (handsoff-101, builder-101). A calendar
    /// counts from one, as every date on a gravestone or in a parish register does, and every "day N" a player reads now
    /// comes from here.
    /// </summary>
    public static class GameDay
    {
        /// <summary>The day <paramref name="ticksGame"/> falls on, counted from 1.</summary>
        public static int Number(long ticksGame) => GenDate.DaysPassedAt(ticksGame) + 1;

        /// <summary>"121": <see cref="Number"/> as text.</summary>
        public static string Of(long ticksGame) => Number(ticksGame).ToString(CultureInfo.InvariantCulture);
    }
}
