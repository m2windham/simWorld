using System;
using System.Globalization;

namespace SimWorld.Sim
{
    /// <summary>The four 15-day quadrums of RimWorld's 60-day year (<c>RimWorld.Quadrum</c>).</summary>
    public enum Quadrum
    {
        Aprimay,
        Jugust,
        Septober,
        Decembary,
        Undefined,
    }

    /// <summary>Season as reported for a latitude (RimWorld: <c>RimWorld.Season</c>).</summary>
    public enum Season
    {
        Undefined,
        Spring,
        Summer,
        Fall,
        Winter,
        PermanentSummer,
        PermanentWinter,
    }

    /// <summary>
    /// Calendar math over absolute ticks (RimWorld: <c>RimWorld.GenDate</c>). A day is 60,000 ticks
    /// (24 h × 2,500), a year is 60 days in four quadrums. Local time shifts with longitude.
    /// </summary>
    public static class GenDate
    {
        public const int TicksPerDay = 60000;
        public const int HoursPerDay = 24;
        public const int DaysPerTwelfth = 5;
        public const int TwelfthsPerYear = 12;
        public const int DaysPerYear = 60;
        public const int DaysPerQuadrum = 15;
        public const int QuadrumsPerYear = 4;
        public const int TicksPerHour = TicksPerDay / HoursPerDay;
        public const int TicksPerTwelfth = TicksPerDay * DaysPerTwelfth;
        public const int TicksPerQuadrum = TicksPerDay * DaysPerQuadrum;
        public const int TicksPerYear = TicksPerDay * DaysPerYear;
        public const int DefaultStartingYear = 5500;

        /// <summary>Longitude shifts the local day: +180° is half a day ahead of the reference.</summary>
        public static long LocalTicksOffsetFromLongitude(float longitude) => (long)(longitude / 360f * TicksPerDay);

        public static long LocalTicks(long absTicks, float longitude) => absTicks + LocalTicksOffsetFromLongitude(longitude);

        public static int DaysPassedAt(long absTicks) => (int)GenMath.FloorDiv(absTicks, TicksPerDay);

        /// <summary>Ticks into the local day, 0 ≤ t &lt; 60000, for any tick including negative local times.</summary>
        public static int DayTick(long absTicks, float longitude) => (int)GenMath.PositiveMod(LocalTicks(absTicks, longitude), TicksPerDay);

        public static int HourOfDay(long absTicks, float longitude) => DayTick(absTicks, longitude) / TicksPerHour;

        public static float HourFloat(long absTicks, float longitude) => (float)DayTick(absTicks, longitude) / TicksPerHour;

        public static int DayOfYear(long absTicks, float longitude) =>
            (int)(GenMath.PositiveMod(LocalTicks(absTicks, longitude), TicksPerYear) / TicksPerDay);

        public static int DayOfQuadrum(long absTicks, float longitude) => DayOfYear(absTicks, longitude) % DaysPerQuadrum;

        public static Quadrum QuadrumAt(long absTicks, float longitude) => (Quadrum)(DayOfYear(absTicks, longitude) / DaysPerQuadrum);

        public static int Year(long absTicks, float longitude) =>
            DefaultStartingYear + (int)GenMath.FloorDiv(LocalTicks(absTicks, longitude), TicksPerYear);

        /// <summary>Fraction of the year elapsed, in [0, 1).</summary>
        public static float YearPercent(long absTicks, float longitude) =>
            (float)GenMath.PositiveMod(LocalTicks(absTicks, longitude), TicksPerYear) / TicksPerYear;

        public static Season SeasonAt(long absTicks, float longitude, float latitude) =>
            SeasonUtility.GetReportedSeason(YearPercent(absTicks, longitude), latitude);

        public static string QuadrumLabel(Quadrum quadrum) => QuadrumLabel(quadrum, 0f);

        /// <summary>
        /// The quarter's name where the town stands. The names say what the quarter is for (seed, sun, reaping,
        /// frost), so they follow the local seasons: south of the tropics the seasons run half a year behind the
        /// north's (<see cref="SeasonUtility.GetSeason"/>), and so do the names. Keeping the north's names there read
        /// "Winter" in Suntide at 27°C (play harness, seed 7, 2027-01-01). In the tropics there are no seasons to
        /// follow, so the names stay as they are.
        /// </summary>
        public static string QuadrumLabel(Quadrum quadrum, float latitude)
        {
            if (quadrum != Quadrum.Undefined && latitude <= -SeasonUtility.TropicalLatitude)
                quadrum = (Quadrum)(((int)quadrum + 2) % 4);
            // The enum keeps RimWorld's names (internal, and saves never store them); what a player reads is
            // simWorld's own calendar.
            switch (quadrum)
            {
                case Quadrum.Aprimay: return "Seedtide";
                case Quadrum.Jugust: return "Suntide";
                case Quadrum.Septober: return "Reaptide";
                case Quadrum.Decembary: return "Frosttide";
                default: return "Undefined";
            }
        }

        /// <summary>"Day 3 of Seedtide, 5500" (RimWorld's date readout, 1-based day).</summary>
        public static string DateReadoutStringAt(long absTicks, float longitude, float latitude = 0f)
        {
            int day = DayOfQuadrum(absTicks, longitude) + 1;
            return "Day " + day.ToString(CultureInfo.InvariantCulture) + " of " + QuadrumLabel(QuadrumAt(absTicks, longitude), latitude) + ", " + Year(absTicks, longitude).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The date as a status bar or a letter's corner reads it: "15 Frosttide, 18h". The year is left out
        /// because a run lives inside a handful of them and the long form (<see cref="DateFullStringAt"/>)
        /// already carries it for a tooltip; "Day … of" is left out because a number before a month name reads
        /// as a day on any calendar, the way "15 March" does.
        /// </summary>
        public static string DateShortStringAt(long absTicks, float longitude, float latitude = 0f)
        {
            int day = DayOfQuadrum(absTicks, longitude) + 1;
            return day.ToString(CultureInfo.InvariantCulture) + " " + QuadrumLabel(QuadrumAt(absTicks, longitude), latitude) + ", "
                + HourOfDay(absTicks, longitude).ToString(CultureInfo.InvariantCulture) + "h";
        }

        /// <summary>"13h" appended to the date readout.</summary>
        public static string DateFullStringAt(long absTicks, float longitude, float latitude = 0f) =>
            DateReadoutStringAt(absTicks, longitude, latitude) + ", " + HourOfDay(absTicks, longitude).ToString(CultureInfo.InvariantCulture) + "h";

        /// <summary>
        /// A span of game time in words — "less than an hour", "5 hours", "2.3 days", "1.5 years" — for a
        /// countdown somebody reads (RimWorld: <c>GenDate.ToStringTicksToPeriod</c>). The largest unit that
        /// fits, to one decimal place, so the text is never more than a twentieth of a unit away from the
        /// tick count it was made from.
        ///
        /// <para/><b>Not a 1:1 port, and the thresholds are not sourced.</b> RimWorld's version was recalled
        /// rather than read, so only its shape is kept (hours below a day, days below a year, years above);
        /// <c>GodViewSeamFieldsTests</c> pins that shape and the round-trip, not a literal. One branch is
        /// deliberately absent: RimWorld counts anything under an hour in <i>real</i> seconds at 1x speed,
        /// which means nothing to a host that paces its own ticks, so a span that short just says so.
        /// </summary>
        public static string ToStringTicksToPeriod(int numTicks)
        {
            if (numTicks < TicksPerHour) return "less than an hour";
            if (numTicks < TicksPerDay) return PeriodString((float)numTicks / TicksPerHour, "hour");
            if (numTicks < TicksPerYear) return PeriodString((float)numTicks / TicksPerDay, "day");
            return PeriodString((float)numTicks / TicksPerYear, "year");
        }

        private static string PeriodString(float amount, string unit)
        {
            string number = amount.ToString("0.#", CultureInfo.InvariantCulture);
            return number == "1" ? "1 " + unit : number + " " + unit + "s";
        }
    }

    /// <summary>Season lookup by latitude band (RimWorld: <c>RimWorld.SeasonUtility</c>).</summary>
    public static class SeasonUtility
    {
        /// <summary>Below this |latitude| there are no seasons: permanent summer.</summary>
        public const float TropicalLatitude = 8f;

        /// <summary>Above this |latitude| there are no seasons: permanent winter.</summary>
        public const float PolarLatitude = 68f;

        public static Season GetReportedSeason(float yearPct, float latitude)
        {
            float abs = Math.Abs(latitude);
            if (abs < TropicalLatitude) return Season.PermanentSummer;
            if (abs > PolarLatitude) return Season.PermanentWinter;
            return GetSeason(yearPct, latitude);
        }

        /// <summary>Northern hemisphere: spring starts the year; southern hemisphere is offset half a year.</summary>
        public static Season GetSeason(float yearPct, float latitude)
        {
            if (yearPct < 0f || yearPct >= 1f)
            {
                yearPct -= (float)Math.Floor(yearPct);
            }
            if (latitude < 0f)
            {
                yearPct = (yearPct + 0.5f) % 1f;
            }
            if (yearPct < 0.25f) return Season.Spring;
            if (yearPct < 0.5f) return Season.Summer;
            if (yearPct < 0.75f) return Season.Fall;
            return Season.Winter;
        }

        public static string Label(Season season)
        {
            switch (season)
            {
                case Season.Spring: return "Spring";
                case Season.Summer: return "Summer";
                case Season.Fall: return "Fall";
                case Season.Winter: return "Winter";
                case Season.PermanentSummer: return "Permanent summer";
                case Season.PermanentWinter: return "Permanent winter";
                default: return "Undefined";
            }
        }
    }
}
