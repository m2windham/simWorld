using SimWorld.Defs;

namespace SimWorld.Letters
{
    /// <summary>Letter kinds for news told over a span of time, and for a caravan's arrival
    /// (<c>Letters_Calendar.xml</c>). Its own class so no shared DefOf file is edited.</summary>
    [DefOf]
    public static class CalendarLetterDefOf
    {
        /// <summary>A season's dispatch (<see cref="SeasonDispatch"/>).</summary>
        public static LetterDef SeasonDispatch = null!;

        /// <summary>The year's reckoning (<see cref="Director.YearReckoning"/>).</summary>
        public static LetterDef YearReckoning = null!;

        /// <summary>A trade caravan has arrived (<see cref="Director.IncidentWorker_TraderCaravanArrival"/>).</summary>
        public static LetterDef CaravanArrival = null!;
    }
}
