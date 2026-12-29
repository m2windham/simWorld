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

        /// <summary>
        /// What closes the roads is the weather, not the latitude. A tropical seat whose lull freezes (a cold world, a
        /// high plateau) is snowbound, one that is cold without freezing has hard months, and only a mild or warm one
        /// has the rains. A bench run on a cold world used to be told "The rains close the roads" every year on a
        /// tropical seat, whatever the cold.
        /// </summary>
        [Fact]
        public void A_cold_lull_in_the_tropics_is_snow_or_hard_months_never_the_rains()
        {
            const float lat = 4f;
            long start = WinterStart(lat);
            int lull = GenDate.TicksPerQuadrum;
            // Scan the annual mean from bitter to hot: the kind only ever warms Snow -> HardMonths -> Rains, each
            // shows up, and no lull that freezes on any day is called the rains.
            int stage = 0;
            var seen = new System.Collections.Generic.HashSet<RaidingSeason.LullKind>();
            for (float mean = -20f; mean <= 32f; mean += 0.5f)
            {
                MapClimate climate = Climate(lat, mean);
                RaidingSeason.LullKind kind = RaidingSeason.KindAt(climate, start, lull);
                seen.Add(kind);
                int s = kind == RaidingSeason.LullKind.Snow ? 0 : kind == RaidingSeason.LullKind.HardMonths ? 1 : 2;
                Assert.NotEqual(RaidingSeason.LullKind.PolarNight, kind);
                Assert.True(s >= stage, "a warmer tropical lull was worded colder at mean " + mean);
                stage = s;
                if (Coldest(climate, start, lull) < RaidingSeason.FreezingC)
                {
                    Assert.Equal(RaidingSeason.LullKind.Snow, kind);
                }
            }
            Assert.Contains(RaidingSeason.LullKind.Snow, seen);
            Assert.Contains(RaidingSeason.LullKind.HardMonths, seen);
            Assert.Contains(RaidingSeason.LullKind.Rains, seen);
            // A cool tropical highland keeps its rains: the latitude still counts once the lull is mild.
            Assert.Equal(RaidingSeason.LullKind.Rains, RaidingSeason.KindAt(Climate(lat, 15f), start, lull));
            Assert.Equal(RaidingSeason.LullKind.HardMonths, RaidingSeason.KindAt(Climate(30f, 15f), WinterStart(30f), lull));
        }

        private static float Coldest(MapClimate climate, long start, int span)
        {
            float coldest = float.MaxValue;
            for (int t = 0; t <= span; t += GenDate.TicksPerDay / 2)
            {
                coldest = System.Math.Min(coldest, global::SimWorld.Weather.GenTemperature.SeasonalTemperatureAt(climate, start + t));
            }
            return coldest;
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
