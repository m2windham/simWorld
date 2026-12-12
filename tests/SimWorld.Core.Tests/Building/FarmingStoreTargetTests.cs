using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Weather;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// How much food a town puts by before it stops sowing (<see cref="FarmingInitiative.DaysOfFoodWantedNow"/>):
    /// enough to reach the harvest after the next winter and a lean month over, never more than a year. Pinned as
    /// behaviour (more before a winter than in a land without one, more in autumn than just after spring sowing,
    /// bounded by a lean month and a year), never as day counts.
    /// </summary>
    [Collection("GlobalDefs")]
    public class FarmingStoreTargetTests : ContentTestBase
    {
        public FarmingStoreTargetTests(CoreContentFixture content) : base(content) { }

        private static ThingDef Rice => DefDatabase<ThingDef>.GetNamed("Plant_Rice");

        private static MapClimate Tropics => new MapClimate { averageTemperature = 27f, latitude = 3f };
        private static MapClimate Steppe => new MapClimate { averageTemperature = 4f, latitude = 55f };

        [Fact]
        public void A_town_with_no_winter_wants_a_crops_growing_time_and_a_lean_month()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil); // no world: a climate where something always grows
            float wanted = FarmingInitiative.DaysOfFoodWantedNow(map);
            Assert.True(wanted > FarmingTuning.LeanMonthDays, $"{wanted}");
            Assert.True(wanted < FarmingTuning.DaysOfFoodStored, $"{wanted}: a town where something always grows wants less than a year");
        }

        [Fact]
        public void A_cold_land_must_carry_its_stores_further_than_a_warm_one()
        {
            for (int twelfth = 0; twelfth < GenDate.TwelfthsPerYear; twelfth++)
            {
                long at = (long)twelfth * GenDate.TicksPerTwelfth;
                float tropics = HarvestCalendar.DaysToHarvestAfterNextGap(Tropics, Rice, 1f, at);
                float steppe = HarvestCalendar.DaysToHarvestAfterNextGap(Steppe, Rice, 1f, at);
                Assert.True(steppe > tropics, $"twelfth {twelfth}: steppe {steppe}, tropics {tropics}");
            }
        }

        [Fact]
        public void A_cold_land_wants_more_put_by_as_its_winter_draws_near()
        {
            // Somewhere in the year a steppe town is about to stop growing: its next harvest is a winter away,
            // more than it is anywhere in the tropics' year.
            float steppeMax = 0f, tropicsMax = 0f;
            for (int twelfth = 0; twelfth < GenDate.TwelfthsPerYear; twelfth++)
            {
                long at = (long)twelfth * GenDate.TicksPerTwelfth;
                steppeMax = System.Math.Max(steppeMax, HarvestCalendar.DaysToHarvestAfterNextGap(Steppe, Rice, 1f, at));
                tropicsMax = System.Math.Max(tropicsMax, HarvestCalendar.DaysToHarvestAfterNextGap(Tropics, Rice, 1f, at));
            }
            Assert.True(steppeMax > GenDate.DaysPerQuadrum, $"a steppe winter is longer than a season: {steppeMax}");
            Assert.True(steppeMax > 2f * tropicsMax, $"steppe {steppeMax}, tropics {tropicsMax}");
        }
    }
}
