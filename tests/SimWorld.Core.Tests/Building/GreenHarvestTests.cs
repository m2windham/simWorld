using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// A short town cuts its crop green only to bridge the gap to the harvest, the ripest plants first
    /// (<see cref="GreenHarvest"/>): one whose larder carries it to the ripening waits, and one that would go hungry
    /// first cuts only what it must. Before, every unripe food plant past 65 percent was cut the moment the larder fell
    /// below four days, and a short town threw a third of its field away days before it ripened.
    /// </summary>
    [Collection("GlobalDefs")]
    public class GreenHarvestTests : ContentTestBase
    {
        public GreenHarvestTests(CoreContentFixture content) : base(content)
        {
        }

        private static CoreMap NewMap() => new CoreMap(16, 16, SimWorld.Map.TerrainDefOf.Soil);

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static WorkGiver_GrowerHarvest Giver =>
            (WorkGiver_GrowerHarvest)DefDatabase<WorkGiverDef>.GetNamed("GrowerHarvest").Worker;

        private static Zone_Growing Field(CoreMap map)
        {
            var field = new Zone_Growing { label = "field", plantDefToGrow = Def("Plant_Rice") };
            map.zoneManager.RegisterZone(field);
            return field;
        }

        private static Plant Sow(CoreMap map, Zone_Growing field, IntVec3 cell, float growth)
        {
            map.zoneManager.AddCell(field, cell);
            var plant = (Plant)ThingMaker.MakeThing(Def("Plant_Rice"));
            GenSpawn.Spawn(plant, cell, map);
            plant.Growth = growth;
            return plant;
        }

        private static Pawn SpawnGrower(CoreMap map)
        {
            Pawn p = NewHuman("Grower");
            GenSpawn.Spawn(p, new IntVec3(1, 0, 1), map);
            return p;
        }

        private static float DaysToRipe(CoreMap map, Plant plant) =>
            HarvestCalendar.DaysToGrow(1f - plant.Growth, map.terrainGrid.TerrainAt(plant.Position).fertility,
                plant.def.plant!.growDays, map.weatherManager?.Climate, Find.TickManager.TicksAbs);

        /// <summary>Lays <paramref name="days"/> of the people's food on the map in simple meals (at least that much).</summary>
        private static void Stock(CoreMap map, float days)
        {
            float perDay = HuntingInitiative.NutritionEatenPerDay(null, map);
            Thing meals = ThingMaker.MakeThing(Def("MealSimple"));
            meals.stackCount = (int)System.Math.Ceiling(perDay * days / meals.def.ingestible!.nutrition);
            GenSpawn.Spawn(meals, new IntVec3(14, 0, 14), map);
        }

        [Fact]
        public void A_short_town_whose_larder_lasts_to_the_ripening_waits()
        {
            CoreMap map = NewMap();
            Pawn grower = SpawnGrower(map);
            Zone_Growing field = Field(map);
            var plants = new List<Plant>();
            for (int i = 0; i < 6; i++) plants.Add(Sow(map, field, new IntVec3(4 + i, 0, 6), 0.95f));
            float days = DaysToRipe(map, plants[0]);
            Assert.True(days < 1.5f, "precondition: the crop is a day or so from ripe, measured " + days);

            Stock(map, days + 1f);
            Assert.True(HuntingInitiative.ShortOfFood(map), "precondition: the larder is below four days");

            Assert.Equal(0f, GreenHarvest.Shortfall(map));
            foreach (Plant p in plants)
            {
                Assert.True(p.HarvestableNow);
                Assert.False(Giver.HasJobOnThing(grower, p), "the larder carries the town to the harvest: the field waits");
            }
        }

        [Fact]
        public void A_town_that_would_go_hungry_first_cuts_only_enough_and_the_ripest()
        {
            CoreMap map = NewMap();
            Pawn grower = SpawnGrower(map);
            Zone_Growing field = Field(map);
            var plants = new List<Plant>();
            // Twenty plants from 70 to 89 percent grown, laid out of growth order so position cannot stand in for it.
            for (int i = 0; i < 20; i++)
            {
                float growth = 0.70f + ((i * 7) % 20) * 0.01f;
                plants.Add(Sow(map, field, new IntVec3(2 + i % 10, 0, 4 + i / 10), growth));
            }

            float shortfall = GreenHarvest.Shortfall(map);
            Assert.True(shortfall > 0f, "precondition: nothing in hand, so the town goes hungry before the field ripens");

            List<Plant> wanted = plants.Where(p => Giver.HasJobOnThing(grower, p)).ToList();
            List<Plant> waiting = plants.Except(wanted).ToList();
            Assert.NotEmpty(wanted);
            Assert.NotEmpty(waiting);
            Assert.True(wanted.Min(p => p.Growth) >= waiting.Max(p => p.Growth), "the ripest plants are cut green first");

            // Only enough: the plants it cuts, less the last one, fall short of what it needs.
            float quota = System.Math.Min(shortfall,
                HuntingInitiative.NutritionWanted(null, map) - HuntingInitiative.NutritionAvailable(null, map));
            float perPlant = GreenHarvest.RipeYield(plants[0].def.plant!);
            float greenYield = wanted.Sum(p => perPlant * p.Growth);
            float lastGreen = wanted.Min(p => perPlant * p.Growth);
            Assert.True(greenYield >= quota, "what it cuts covers the gap");
            Assert.True(greenYield - lastGreen < quota, "and no more than it must");
        }

        [Fact]
        public void Ripe_plants_standing_are_counted_before_any_is_cut_green()
        {
            CoreMap map = NewMap();
            Pawn grower = SpawnGrower(map);
            Zone_Growing field = Field(map);
            // A whole larder's worth of ripe rice waiting to be brought in.
            float wantedFood = HuntingInitiative.NutritionWanted(null, map);
            int ripeCount = (int)System.Math.Ceiling(wantedFood / GreenHarvest.RipeYield(Def("Plant_Rice").plant!)) + 1;
            for (int i = 0; i < ripeCount; i++) Sow(map, field, new IntVec3(i % 14 + 1, 0, 3 + i / 14), 1f);
            Plant green = Sow(map, field, new IntVec3(8, 0, 12), 0.85f);

            Assert.True(HuntingInitiative.ShortOfFood(map));
            Assert.False(Giver.HasJobOnThing(grower, green), "the ripe crop is brought in, not the green one");
        }

        [Fact]
        public void The_choice_is_the_same_on_every_read()
        {
            CoreMap map = NewMap();
            Pawn grower = SpawnGrower(map);
            Zone_Growing field = Field(map);
            var plants = new List<Plant>();
            for (int i = 0; i < 12; i++) plants.Add(Sow(map, field, new IntVec3(2 + i, 0, 5), 0.8f));

            bool[] first = plants.Select(p => Giver.HasJobOnThing(grower, p)).ToArray();
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 1);
            bool[] second = plants.Select(p => Giver.HasJobOnThing(grower, p)).ToArray();
            Assert.Equal(first, second);
            Assert.Contains(true, first);
            Assert.Contains(false, first);
        }
    }
}
