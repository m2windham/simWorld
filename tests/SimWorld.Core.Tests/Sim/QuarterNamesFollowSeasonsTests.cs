using SimWorld.Sim;
using Xunit;

namespace SimWorld.Tests.Sim
{
    /// <summary>
    /// The quarter names say what the quarter is for (seed, sun, reaping, frost), so they follow the local seasons.
    /// South of the tropics the seasons run half a year behind the north's; with the north's names a southern town
    /// read "Winter" in Suntide at 27°C (play harness, seed 7, 2027-01-01).
    /// </summary>
    public class QuarterNamesFollowSeasonsTests
    {
        [Theory]
        [InlineData(40f)]
        [InlineData(-40f)]
        [InlineData(-20f)]
        public void Each_quarter_is_named_for_the_season_the_town_is_in(float latitude)
        {
            for (int q = 0; q < 4; q++)
            {
                float yearPct = q * 0.25f + 0.125f;
                Season season = SeasonUtility.GetSeason(yearPct, latitude);
                string name = GenDate.QuadrumLabel((Quadrum)q, latitude);
                string expected = season switch
                {
                    Season.Spring => "Seedtide",
                    Season.Summer => "Suntide",
                    Season.Fall => "Reaptide",
                    _ => "Frosttide",
                };
                Assert.Equal(expected, name);
            }
        }

        [Fact]
        public void In_the_tropics_and_with_no_latitude_the_names_stay_as_they_are()
        {
            Assert.Equal("Seedtide", GenDate.QuadrumLabel(Quadrum.Aprimay));
            Assert.Equal("Seedtide", GenDate.QuadrumLabel(Quadrum.Aprimay, -5f));
            Assert.Equal("Seedtide", GenDate.QuadrumLabel(Quadrum.Aprimay, 30f));
            Assert.Equal("Reaptide", GenDate.QuadrumLabel(Quadrum.Aprimay, -30f));
        }

        [Fact]
        public void A_southern_date_names_the_southern_quarter()
        {
            Assert.Contains("Seedtide", GenDate.DateShortStringAt(0, 0f));
            Assert.Contains("Reaptide", GenDate.DateShortStringAt(0, 0f, -35f));
        }
    }
}
