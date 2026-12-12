using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using FoodWatch = global::SimWorld.Economy.FoodWatch;
using SettlementLarder = global::SimWorld.Economy.SettlementLarder;
using StoreShrinkage = global::SimWorld.Economy.StoreShrinkage;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// Food does not keep for ever (<see cref="StoreShrinkage"/>): fresh meat goes off within days unless it is
    /// freezing, faster in the heat; grain loses a little a season, less once there is a store to keep it in; a dried
    /// ration keeps; and the town eats what will not keep first. Pinned as behaviour (within days, more than, less
    /// than, ordering), never as the content's literals.
    /// </summary>
    [Collection("GlobalDefs")]
    public class StoreShrinkageTests : ContentTestBase
    {
        public StoreShrinkageTests(CoreContentFixture content) : base(content) { }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static (Settlement Town, CoreMap Map) Town(float temperature)
        {
            var map = new CoreMap(20, 20, TerrainDefOf.Soil) { outdoorTemperature = temperature };
            var town = new Settlement(WorldObjectDefOf.Settlement, 11, null, "Coldwater", 0);
            town.AddCitizen(new Pawn(Def("Human"), "Keeper"));
            return (town, map);
        }

        private static int DaysUntilHalfGone(Settlement town, CoreMap map, ThingDef food, int start, int maxDays)
        {
            town.AddStore(food, start - town.StoreCountOf(food));
            for (int d = 1; d <= maxDays; d++)
            {
                StoreShrinkage.RunDay(town, map);
                if (town.StoreCountOf(food) <= start / 2) return d;
            }
            return int.MaxValue;
        }

        [Fact]
        public void Fresh_meat_goes_off_within_days_and_faster_in_the_heat()
        {
            (Settlement mild, CoreMap mildMap) = Town(12f);
            (Settlement hot, CoreMap hotMap) = Town(32f);

            int mildDays = DaysUntilHalfGone(mild, mildMap, Def("Meat_Generic"), 200, 30);
            int hotDays = DaysUntilHalfGone(hot, hotMap, Def("Meat_Generic"), 200, 30);

            Assert.InRange(mildDays, 1, 7);  // "within days"
            Assert.True(hotDays < mildDays, $"hot {hotDays} days, mild {mildDays} days");
        }

        [Fact]
        public void Frozen_meat_keeps()
        {
            (Settlement town, CoreMap map) = Town(-5f);
            Assert.Equal(int.MaxValue, DaysUntilHalfGone(town, map, Def("Meat_Generic"), 200, 30));
            Assert.Equal(200, town.StoreCountOf(Def("Meat_Generic")));
        }

        [Fact]
        public void Grain_loses_a_little_a_season_and_less_inside_a_store_building()
        {
            ThingDef rice = Def("RawRice");
            (Settlement open, CoreMap openMap) = Town(20f);
            (Settlement kept, CoreMap keptMap) = Town(20f);
            GenSpawn.Spawn(ThingMaker.MakeThing(Def("StorageHut")), new IntVec3(5, 0, 5), keptMap);
            Assert.True(StoreShrinkage.HasStoreBuilding(keptMap));
            Assert.False(StoreShrinkage.HasStoreBuilding(openMap));

            open.AddStore(rice, 2000);
            kept.AddStore(rice, 2000);
            for (int d = 0; d < GenDate.DaysPerQuadrum; d++)
            {
                StoreShrinkage.RunDay(open, openMap);
                StoreShrinkage.RunDay(kept, keptMap);
            }

            int openLost = 2000 - open.StoreCountOf(rice);
            int keptLost = 2000 - kept.StoreCountOf(rice);
            Assert.True(openLost > 0, "grain heaped in the open loses something in a season");
            Assert.True(openLost < 2000 * 0.15f, $"a few percent a season, not {openLost} of 2000");
            Assert.True(keptLost < openLost / 2, $"inside a store {keptLost}, in the open {openLost}");
        }

        [Fact]
        public void A_dried_ration_outlasts_fresh_meat_by_far()
        {
            (Settlement town, CoreMap map) = Town(20f);
            town.AddStore(Def("Pemmican"), 200);
            town.AddStore(Def("Meat_Generic"), 200);
            for (int d = 0; d < GenDate.DaysPerQuadrum; d++) StoreShrinkage.RunDay(town, map);

            Assert.True(town.StoreCountOf(Def("Pemmican")) >= 180);
            Assert.True(town.StoreCountOf(Def("Meat_Generic")) < 20);
        }

        [Fact]
        public void Warmth_speeds_spoilage_and_freezing_stops_it()
        {
            Assert.Equal(0f, StoreShrinkage.WarmthFactor(-10f));
            Assert.Equal(0f, StoreShrinkage.WarmthFactor(0f));
            Assert.True(StoreShrinkage.WarmthFactor(5f) < StoreShrinkage.WarmthFactor(10f));
            Assert.True(StoreShrinkage.WarmthFactor(10f) < StoreShrinkage.WarmthFactor(25f));
            Assert.True(StoreShrinkage.WarmthFactor(60f) <= 4f, "capped, so heat never empties a store in an hour");
        }

        [Fact]
        public void The_town_eats_the_food_that_will_not_keep_first()
        {
            (Settlement town, CoreMap map) = Town(20f);
            town.AddStore(Def("RawRice"), 100);
            town.AddStore(Def("Meat_Generic"), 100);
            Assert.Equal(Def("RawRice").ingestible!.preferability, Def("Meat_Generic").ingestible!.preferability);
            Assert.Same(Def("Meat_Generic"), SettlementLarder.BestStoredFood(town));
        }

        [Fact]
        public void What_spoiled_is_handed_to_the_food_forecast()
        {
            (Settlement town, CoreMap map) = Town(20f);
            town.AddStore(Def("Meat_Generic"), 100);
            float before = FoodWatch.Current.For(town.tile).spoiledSinceReading;
            float lost = StoreShrinkage.RunDay(town, map);
            Assert.True(lost > 0f);
            Assert.Equal(before + lost, FoodWatch.Current.For(town.tile).spoiledSinceReading, 3);
        }

        [Fact]
        public void Every_food_the_keeping_names_is_food()
        {
            foreach (global::SimWorld.Economy.FoodKeepingDef k in DefDatabase<global::SimWorld.Economy.FoodKeepingDef>.AllDefsListForReading)
            {
                foreach (ThingDef t in k.things) Assert.True(t.IsNutritionGivingIngestible, $"{k.defName} names {t.defName}");
            }
        }
    }
}
