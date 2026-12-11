using System.Linq;

using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A playtest opened on winter's last day with "No raiders will come until spring" and "The raiding season
    /// opens" both on day one, the second contradicting the first within hours. A game that opens on winter's
    /// last day says nothing of winter; one that opens deep in winter still says so.
    /// </summary>
    public class RaidSeasonOpeningTests : ContentTestBase
    {
        private const int Day = GenDate.TicksPerDay;

        public RaidSeasonOpeningTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            NameUseChecker.Clear();
        }

        private static CivilizationTarget Seat()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "raid-season-opening", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "RaidSeasonOpening", 2, soloStart: true);
            Find.World = world;
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i =>
                !world.grid.Tiles[i].WaterCovered && System.Math.Abs(world.grid.LongLatOf(i).latitude) > 15);
            Settlement town = SettlementFounder.Found(world, tile, world.factions.First(), 20, new RandomStream(5), "Firstfrost");
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { town });
            return target;
        }

        /// <summary>The closing letter, whatever closes the roads at this seat (snow, rains, the hard months).</summary>
        private static int WinterLetters() => Find.LetterStack.LettersListForReading.Count(l => RaidingSeason.LullLetterLabels.Contains(l.label));

        /// <summary>The first tick, stepping by a twelfth of a day through two years, at which
        /// <paramref name="pick"/> holds.</summary>
        private static int FirstTick(System.Func<bool> pick)
        {
            for (int t = 0; t < 2 * GenDate.TicksPerYear; t += Day / 12)
            {
                Find.TickManager.DebugSetTicksGame(t);
                if (pick()) return t;
            }
            throw new Xunit.Sdk.XunitException("no such moment in two years");
        }

        [Fact]
        public void A_game_that_opens_on_winters_last_day_says_nothing_of_winter()
        {
            CivilizationTarget seat = Seat();
            int lastHours = FirstTick(() => RaidingSeason.InLull(seat) && !RaidingSeason.InLull(seat, Day));
            int before = WinterLetters();

            var season = new RaidingSeason();
            Find.TickManager.DebugSetTicksGame(lastHours);
            season.SeasonTick(seat);
            Find.TickManager.DebugSetTicksGame(lastHours + Day);
            season.SeasonTick(seat);

            Assert.Equal(before, WinterLetters());
        }

        [Fact]
        public void A_game_that_opens_deep_in_winter_still_says_so()
        {
            CivilizationTarget seat = Seat();
            int deep = FirstTick(() => RaidingSeason.InLull(seat) && RaidingSeason.InLull(seat, 5 * Day));
            int before = WinterLetters();

            var season = new RaidingSeason();
            Find.TickManager.DebugSetTicksGame(deep);
            season.SeasonTick(seat);

            Assert.Equal(before + 1, WinterLetters());
        }
    }
}
