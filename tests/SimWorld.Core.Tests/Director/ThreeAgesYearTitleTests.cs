using SimWorld.Director;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>Round 5, militarist seed 101: Agrarian opened on day 7, Bronze on 40 and Classical on 84, and year 1 was
    /// "the year the Agrarian and Classical ages began", leaving out Bronze. Every age opened in the year is named.</summary>
    public class ThreeAgesYearTitleTests
    {
        [Fact]
        public void Three_ages_opening_in_one_year_are_all_named_in_order()
        {
            var moments = new[]
            {
                new ChronicleEntry(84, "Era reached: Classical, after Bronze age.", "", 0f) { isMoment = true },
                new ChronicleEntry(7, "Era reached: Agrarian, after Sticks and stones.", "", 0f) { isMoment = true },
                new ChronicleEntry(40, "Era reached: Bronze age, after Agrarian.", "", 0f) { isMoment = true },
            };
            Assert.Equal("the year the Agrarian, Bronze and Classical ages began", YearReckoning.NameOfYear(moments, 0, 100, 0, 0));
        }
    }
}
