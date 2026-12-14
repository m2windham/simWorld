using SimWorld.AI;
using SimWorld.Conditions;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Tests.Content;
using SimWorld.Weather;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// The field is sown for a <b>normal surplus</b> over what the town eats, counted against the growth its crop
    /// really makes on that ground, in that light, through those seasons
    /// (<see cref="FarmingInitiative.RealisedGrowthShare"/>, <see cref="FarmingTuning.NormalSurplus"/>).
    ///
    /// <para/><b>What it closes.</b> Builder seed 99, a desert town on gravel (fertility 0.7): the field was sized at
    /// three times the crop's break-even on perfect ground in full sun, and the daylight (a half) and the gravel took
    /// all of that, so it brought in about 44 nutrition a day against 41.6 eaten. The store never rose above five days,
    /// the first drought emptied it, and the town starved for a hundred and fifty days. A subsistence farmer plants for
    /// the bad year (William Allan's "normal surplus"); these pin that the field does, on any ground, and that a town on
    /// ordinary soil keeps the field it had. Bands and orderings, not the unsourced figure.
    /// </summary>
    public class FarmingNormalSurplusTests : ContentTestBase
    {
        public FarmingNormalSurplusTests(CoreContentFixture content) : base(content)
        {
        }

        private static CoreMap NewMap(TerrainDef ground) => new CoreMap(40, 40, ground);

        private static Settlement SettlementWith(CoreMap map, int citizens)
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Farmtown", 0);
            for (int i = 0; i < citizens; i++)
            {
                Pawn p = new Pawn(Human, "Farmer" + i);
                settlement.AddCitizen(p);
                GenSpawn.Spawn(p, new IntVec3(i % map.Size.x, 0, 0), map);
            }
            return settlement;
        }

        private static float BurnedPerDay(Settlement settlement, CoreMap map) =>
            HuntingInitiative.NutritionWanted(settlement, map) / HuntingTuning.DaysOfFoodWanted;

        /// <summary>What the wanted field really brings in, over what the town eats.</summary>
        private static float Surplus(Settlement settlement, CoreMap map)
        {
            ThingDef crop = FarmingInitiative.CropFor(map)!;
            int cells = FarmingInitiative.FieldCellsWantedFor(settlement, map);
            float realised = cells * FarmingInitiative.NutritionPerCellPerDay(crop) * FarmingInitiative.RealisedGrowthShare(map, crop);
            return realised / BurnedPerDay(settlement, map);
        }

        [Fact]
        public void The_field_brings_in_about_half_again_what_the_town_eats_on_soil_and_on_gravel()
        {
            foreach (TerrainDef ground in new[] { TerrainDefOf.Soil, TerrainDefOf.Gravel })
            {
                CoreMap map = NewMap(ground);
                Settlement town = SettlementWith(map, 12);
                // Paint the field first, so the reckoning reads the ground it actually stands on.
                FarmingInitiative.Run(map);

                float surplus = Surplus(town, map);
                Assert.True(surplus > 1.25f, ground.defName + ": the field brings in only " + surplus + " times what the town eats");
                Assert.True(surplus < 2f, ground.defName + ": the field brings in " + surplus + " times what the town eats, a pile not a larder");
            }
        }

        [Fact]
        public void Poorer_ground_wants_more_of_it_in_proportion_to_its_fertility()
        {
            CoreMap soil = NewMap(TerrainDefOf.Soil);
            Settlement onSoil = SettlementWith(soil, 12);
            FarmingInitiative.Run(soil);
            CoreMap gravel = NewMap(TerrainDefOf.Gravel);
            Settlement onGravel = SettlementWith(gravel, 12);
            FarmingInitiative.Run(gravel);

            float ratio = (float)FarmingInitiative.FieldCellsWantedFor(onGravel, gravel) / FarmingInitiative.FieldCellsWantedFor(onSoil, soil);
            float fertility = TerrainDefOf.Soil.fertility / TerrainDefOf.Gravel.fertility;
            Assert.True(ratio > 1f, "a town on gravel wanted no more field than one on soil");
            Assert.InRange(ratio, fertility * 0.9f, fertility * 1.1f);
        }

        /// <summary>A town on ordinary soil in a land that grows all year keeps the field the old margin gave it: the
        /// change is for the ground and the seasons the old margin did not see, not a new size for every town.</summary>
        [Fact]
        public void A_town_on_ordinary_soil_keeps_the_field_it_had()
        {
            CoreMap map = NewMap(TerrainDefOf.Soil);
            Settlement town = SettlementWith(map, 12);
            FarmingInitiative.Run(map);
            ThingDef crop = FarmingInitiative.CropFor(map)!;

            float oldField = (float)System.Math.Ceiling(BurnedPerDay(town, map) / FarmingInitiative.NutritionPerCellPerDay(crop))
                * FarmingTuning.FieldSizeMargin;
            Assert.InRange(FarmingInitiative.FieldCellsWantedFor(town, map), oldField * 0.95f, oldField * 1.05f);
        }

        /// <summary>
        /// The store a town waits on before it sows again counts a drought in force: what is sown under it grows
        /// slower, so the barn has to carry the town further. On seed 99 a fallow field was sown again as the store
        /// fell to its mark, and a drought stretched the crop past what the mark held in hand.
        /// </summary>
        [Fact]
        public void A_drought_in_force_raises_the_store_a_town_waits_on_before_sowing_again()
        {
            CoreMap map = NewMap(TerrainDefOf.Soil);
            SettlementWith(map, 6);
            FarmingInitiative.Run(map);
            float clear = FarmingInitiative.DaysOfFoodWantedNow(map);

            var drought = (GameCondition_Drought)GameConditionMaker.MakeConditionForDays(DroughtGameConditionDefOf.Drought, 10f);
            drought.Severity = 0.5f;
            map.gameConditionManager.RegisterCondition(drought);
            float dry = FarmingInitiative.DaysOfFoodWantedNow(map);

            Assert.True(dry > clear, "a drought left the sowing mark where it was: " + clear + " -> " + dry);
            Assert.True(dry <= FarmingTuning.DaysOfFoodStored, "never more than a year");
        }

        [Fact]
        public void The_year_temperature_share_is_one_where_it_is_always_warm_less_with_a_winter_and_bounded()
        {
            Assert.Equal(1f, FarmingInitiative.YearTemperatureShare(null));
            float warm = FarmingInitiative.YearTemperatureShare(new MapClimate { averageTemperature = 25f, latitude = 0f, longitude = 0f });
            float wintry = FarmingInitiative.YearTemperatureShare(new MapClimate { averageTemperature = 8f, latitude = 50f, longitude = 0f });
            float frozen = FarmingInitiative.YearTemperatureShare(new MapClimate { averageTemperature = -15f, latitude = 0f, longitude = 0f });

            Assert.Equal(1f, warm, 3);
            Assert.True(wintry < warm, "a land with a winter grows less over its year");
            Assert.True(frozen <= wintry);
            Assert.Equal(1f / FarmingTuning.MaxColdFieldFactor, frozen, 3);
        }
    }
}
