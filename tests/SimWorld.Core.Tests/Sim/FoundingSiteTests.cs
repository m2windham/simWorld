using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Sim
{
    /// <summary>
    /// The founding seat is drawn by its winter (<see cref="FoundingSite.Pick(SimWorld.World.World, RandomStream, FoundingSite.Tuning)"/>).
    /// It used to be the single best-scored site on the whole world, and warm land always scores a little higher, so
    /// 40 Normal seeds out of 40 founded in the tropics and normal play never had a winter. Real first towns rose
    /// from the tropics to lands with frost; about half the places farming began on its own knew frost.
    /// </summary>
    [Collection("GlobalDefs")]
    public class FoundingSiteTests : ContentTestBase
    {
        public FoundingSiteTests(CoreContentFixture content) : base(content)
        {
        }

        private static Game Found(string seed, bool solo = true, OverallTemperature temperature = OverallTemperature.Normal) =>
            Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, temperature: temperature, subdivisionOverride: 3,
                soloStart: solo, bandSize: 20);

        private static FoundingSite.Candidate SeatOf(Game game)
        {
            int seat = game.CivilizationTarget.Tile;
            return FoundingSite.Survey(game.World!, ignoreTile: seat).First(c => c.Tile == seat);
        }

        [Fact]
        public void Across_Normal_worlds_some_towns_found_under_frost_and_some_in_frost_free_land_and_all_on_farmland()
        {
            var winters = new List<FoundingSite.Winter>();
            for (int i = 1; i <= 24; i++)
            {
                string seed = i.ToString(CultureInfo.InvariantCulture);
                FoundingSite.Candidate seat = SeatOf(Found(seed));
                Assert.True(seat.Farms, "seed " + seed + ": the band was founded where no food crop can be sown");
                Assert.True(seat.GrowsLongEnough, "seed " + seed + ": the band was founded where its first crop cannot ripen");
                Assert.True(seat.Spaced, "seed " + seed + ": the band was founded beside another town");
                winters.Add(FoundingSite.WinterOf(seat));
            }

            int frost = winters.Count(w => w != FoundingSite.Winter.None);
            Assert.True(frost >= 4, "only " + frost + " of 24 Normal worlds founded where winter brings frost");
            Assert.True(frost <= 20, frost + " of 24 Normal worlds founded under frost: the frost-free belt has gone");
            Assert.Contains(FoundingSite.Winter.Hard, winters);
        }

        [Fact]
        public void A_seed_founds_on_the_same_tile_every_time()
        {
            int first = Found("31").CivilizationTarget.Tile;
            int second = Found("31").CivilizationTarget.Tile;
            Assert.Equal(first, second);
        }

        /// <summary>A cold populated world whose farmland is all within reach of other towns once set its band on a
        /// tundra with a 4 C summer, the best-scored tile that kept its distance. Founding beside a neighbour on
        /// farmland is the better of the two.</summary>
        [Fact]
        public void A_crowded_cold_world_still_founds_on_farmland_whose_crop_ripens()
        {
            FoundingSite.Candidate seat = SeatOf(Found("102", solo: false, temperature: OverallTemperature.Cold));
            Assert.True(seat.Farms && seat.GrowsLongEnough,
                "founded at " + seat.Latitude.ToString("0", CultureInfo.InvariantCulture) + " with "
                + seat.GrowingTwelfths + " growing twelfths");
        }

        // ---- the draw itself, over a made-up world ----

        private static FoundingSite.Candidate Site(int tile, float score, float coldestC, bool farms = true,
            bool grows = true, float clearance = float.PositiveInfinity, int minDistance = 2) =>
            new FoundingSite.Candidate(tile, score, farms, grows, clearance >= minDistance, clearance,
                latitude: coldestC < 0f ? 45f : 5f, coldestTwelfthC: coldestC, warmestTwelfthC: coldestC + 15f,
                growingTwelfths: grows ? 8 : 2);

        private static double FrostShare(List<FoundingSite.Candidate> survey, OverallTemperature temperature, int draws = 400)
        {
            int frost = 0;
            for (int i = 0; i < draws; i++)
            {
                int tile = FoundingSite.Pick(survey, new RandomStream(1000 + i), FoundingSite.Tuning.Default, temperature);
                if (FoundingSite.WinterOf(survey.First(c => c.Tile == tile)) != FoundingSite.Winter.None) frost++;
            }
            return frost / (double)draws;
        }

        [Fact]
        public void With_good_land_both_ways_about_half_the_towns_found_under_frost()
        {
            var survey = new List<FoundingSite.Candidate> { Site(0, 10f, 22f), Site(1, 4f, -5f), Site(2, 3f, 3f) };
            double share = FrostShare(survey, OverallTemperature.Normal);
            Assert.InRange(share, 0.35, 0.65);
        }

        [Fact]
        public void A_colder_world_founds_under_frost_more_often_and_a_hotter_one_less()
        {
            var survey = new List<FoundingSite.Candidate> { Site(0, 10f, 22f), Site(1, 4f, -5f) };
            double normal = FrostShare(survey, OverallTemperature.Normal);
            Assert.True(FrostShare(survey, OverallTemperature.Cold) > normal + 0.1);
            Assert.True(FrostShare(survey, OverallTemperature.Hot) < normal - 0.1);
        }

        /// <summary>The first frost-free towns rose where the year has a season, a cool month or a dry one: the
        /// Nile, the Indus, the Sahel. An everwet equatorial site that scores a little higher on game and timber is
        /// drawn less often than a seasonal one.</summary>
        [Fact]
        public void In_frost_free_land_a_seasonal_site_is_drawn_ahead_of_a_seasonless_one_that_scores_a_little_higher()
        {
            var survey = new List<FoundingSite.Candidate>
            {
                new FoundingSite.Candidate(0, 10f, true, true, true, float.PositiveInfinity, latitude: 2f,
                    coldestTwelfthC: 24f, warmestTwelfthC: 28f, growingTwelfths: 12),
                new FoundingSite.Candidate(1, 7f, true, true, true, float.PositiveInfinity, latitude: 26f,
                    coldestTwelfthC: 15f, warmestTwelfthC: 31f, growingTwelfths: 12),
            };
            int seasonal = 0;
            for (int i = 0; i < 400; i++)
            {
                if (FoundingSite.Pick(survey, new RandomStream(2000 + i), FoundingSite.Tuning.Default) == 1) seasonal++;
            }
            Assert.True(seasonal > 200, "the seasonal site was drawn " + seasonal + " times in 400");
            Assert.True(seasonal < 400, "the seasonless site, still good land, was never drawn");
        }

        [Fact]
        public void A_belt_of_scrap_land_is_not_drawn_when_the_world_offers_good_land()
        {
            float scrap = FoundingSite.Tuning.Default.BeltFloorShareOfBest * 10f * 0.5f;
            var survey = new List<FoundingSite.Candidate> { Site(0, 10f, 22f), Site(1, scrap, -5f) };
            Assert.Equal(0.0, FrostShare(survey, OverallTemperature.VeryCold));
        }

        [Fact]
        public void Ground_that_cannot_feed_the_band_is_never_drawn_while_farmland_is_open()
        {
            var survey = new List<FoundingSite.Candidate>
            {
                Site(0, 2f, 22f),
                Site(1, 50f, 22f, farms: false),
                Site(2, 50f, -5f, grows: false),
            };
            for (int i = 0; i < 50; i++)
            {
                Assert.Equal(0, FoundingSite.Pick(survey, new RandomStream(i), FoundingSite.Tuning.Default));
            }
        }

        [Fact]
        public void When_every_farmland_site_is_crowded_the_band_takes_the_widest_gap_on_farmland()
        {
            var survey = new List<FoundingSite.Candidate>
            {
                Site(0, 9f, 22f, clearance: 0f),
                Site(1, 3f, 22f, clearance: 1.5f),
                Site(2, 50f, -20f, grows: false, clearance: 9f),
            };
            Assert.Equal(1, FoundingSite.Pick(survey, new RandomStream(7), FoundingSite.Tuning.Default));
        }

        [Fact]
        public void The_survey_reads_winters_the_way_a_farmer_feels_them()
        {
            Assert.Equal(FoundingSite.Winter.None, FoundingSite.WinterOf(Site(0, 1f, 15f)));
            Assert.Equal(FoundingSite.Winter.Frost, FoundingSite.WinterOf(Site(0, 1f, 3f)));
            Assert.Equal(FoundingSite.Winter.Hard, FoundingSite.WinterOf(Site(0, 1f, -2f)));
        }

        /// <summary>The draw leaves nothing to save: the seat is the settlement's tile, and a loaded game keeps it.</summary>
        [Fact]
        public void A_saved_game_keeps_the_founding_seat()
        {
            Game game = Found("14");
            int seat = game.CivilizationTarget.Tile;
            string saved = Scribe.SaveToString(game, "game");
            Game loaded = Scribe.Load<Game>(saved, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Assert.Equal(seat, loaded.CivilizationTarget.Tile);
        }
    }
}
