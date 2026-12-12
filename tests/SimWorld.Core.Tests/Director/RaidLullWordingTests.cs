using System.Linq;

using SimWorld.Director;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Weather;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Lane L7, onboarding C4: the raiding lull is worded by what closes the roads at the seat, and says how long.
    /// A playtest told a hot seat "Snow is on the passes" two days before a heat wave.
    /// </summary>
    public class RaidLullWordingTests : ContentTestBase
    {
        public RaidLullWordingTests(CoreContentFixture content) : base(content)
        {
        }

        private static MapClimate Climate(float latitude, float mean) =>
            new MapClimate { latitude = latitude, longitude = 0f, averageTemperature = mean };

        /// <summary>The start of the northern or southern winter quadrum.</summary>
        private static long WinterStart(float latitude) =>
            (long)((latitude >= 0 ? 0.75f : 0.25f) * GenDate.TicksPerYear);

        [Fact]
        public void A_seat_whose_winter_freezes_is_closed_by_snow()
        {
            MapClimate cold = Climate(50f, 5f);
            Assert.Equal(RaidingSeason.LullKind.Snow, RaidingSeason.KindAt(cold, WinterStart(50f), GenDate.TicksPerQuadrum));
        }

        [Fact]
        public void A_hot_seat_and_the_tropics_are_closed_by_the_rains_never_by_snow()
        {
            MapClimate hot = Climate(25f, 30f);
            Assert.Equal(RaidingSeason.LullKind.Rains, RaidingSeason.KindAt(hot, WinterStart(25f), GenDate.TicksPerQuadrum));
            MapClimate tropic = Climate(3f, 26f);
            Assert.Equal(RaidingSeason.LullKind.Rains, RaidingSeason.KindAt(tropic, WinterStart(3f), GenDate.TicksPerQuadrum));
        }

        [Fact]
        public void A_mild_coast_is_closed_by_the_hard_months_and_the_far_north_by_the_polar_night()
        {
            MapClimate mild = Climate(-35f, 16f);
            Assert.Equal(RaidingSeason.LullKind.HardMonths, RaidingSeason.KindAt(mild, WinterStart(-35f), GenDate.TicksPerQuadrum));
            MapClimate polar = Climate(75f, -15f);
            Assert.Equal(RaidingSeason.LullKind.PolarNight, RaidingSeason.KindAt(polar, WinterStart(75f), GenDate.TicksPerQuadrum));
        }

        [Fact]
        public void The_closing_letter_gives_the_length_in_days_and_no_snow_where_there_is_none()
        {
            (string label, string text) = RaidingSeason.ClosingLetter(RaidingSeason.LullKind.Rains, 15);
            Assert.Contains("15 days", text);
            Assert.DoesNotContain("snow", text.ToLowerInvariant());
            Assert.DoesNotContain("spring", text.ToLowerInvariant());
            Assert.Contains(label, RaidingSeason.LullLetterLabels);
            Assert.Contains("Snow", RaidingSeason.ClosingLetter(RaidingSeason.LullKind.Snow, 15).Text);
        }

        [Fact]
        public void The_opening_letter_names_what_lifted_and_survives_a_save()
        {
            var season = new RaidingSeason();
            season.SeasonTick(true, RaidingSeason.LullKind.Rains, 15);
            RaidingSeason read = Scribe.Load<RaidingSeason>(Scribe.SaveToString(season, "season"), "season");
            read.SeasonTick(false, RaidingSeason.LullKind.Snow, 0);

            global::SimWorld.Letters.Letter opening = Find.LetterStack.LettersListForReading.Last();
            Assert.Equal("The raiding season opens", opening.label);
            Assert.Contains("rains", opening.text.ToLowerInvariant());
            Assert.DoesNotContain("snow", opening.text.ToLowerInvariant());
        }
    }
}
