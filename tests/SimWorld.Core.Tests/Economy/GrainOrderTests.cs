using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Letters;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// Why a town with silver bought so little grain in a dearth, and what a town in dearth does instead (backlog 122
    /// follow-up). A town council in a dearth year sent to every market that would sell, for enough to see the town to
    /// the harvest, and spent its treasury doing it (the London aldermen in the 1520s and 1590s, the Book of Orders,
    /// Rome's annona). Pinned here: a neighbour whose people are counted rather than named sells its land's surplus
    /// (every settlement a world is generated with is such a neighbour, so none sold anything before); an order goes
    /// on to the next neighbour when the cheapest runs out; an order is sized to the harvest; and it is still bounded
    /// by the silver, the neighbours' surplus and a year.
    /// </summary>
    [Collection("GlobalDefs")]
    public class GrainOrderTests : ContentTestBase
    {
        public GrainOrderTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
        }

        private static ThingDef Rice => DefDatabase<ThingDef>.GetNamed("RawRice");

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static void Learn(string project) =>
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(project));

        private static CoreMap Plain() => new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);

        private static (CoreWorld World, Settlement Town) PosedWorld()
        {
            WorldGrid grid = WorldGrid.Generate(2);
            for (int i = 0; i < grid.TilesCount; i++)
            {
                grid.Tiles[i].elevation = 50f;
                grid.Tiles[i].biome = BiomeDefOf.TemperateForest;
            }
            var world = new CoreWorld(new WorldInfo { name = "Test", seedString = "grain-order", seed = 13, subdivisionLevel = 2 }, grid);
            Find.World = world;
            Settlement town = Add(world, "Hungerford", 0);
            for (int i = 0; i < 5; i++) town.AddCitizen(NewHuman("Eater" + i));
            return (world, town);
        }

        private static Settlement Add(CoreWorld world, string name, int tile)
        {
            var s = new Settlement(WorldObjectDefOf.Settlement, tile, null, name, 0);
            world.worldObjects.Add(s);
            return s;
        }

        private static int TileHopsAway(WorldGrid grid, int start, int hops)
        {
            var distance = new Dictionary<int, int> { [start] = 0 };
            var frontier = new Queue<int>();
            frontier.Enqueue(start);
            while (frontier.Count > 0)
            {
                int current = frontier.Dequeue();
                if (distance[current] >= hops) return current;
                foreach (int n in grid.NeighborsOf(current))
                {
                    if (distance.ContainsKey(n)) continue;
                    distance[n] = distance[current] + 1;
                    frontier.Enqueue(n);
                }
            }
            throw new System.InvalidOperationException("grid too small");
        }

        /// <summary>The forecast's reading of a town eating <paramref name="burn"/> a day with half a day in store,
        /// falling, the harvest <paramref name="toHarvest"/> days off.</summary>
        private static FoodForecast.Reading Dearth(float burn = 4f, float toHarvest = float.PositiveInfinity) =>
            new FoodForecast.Reading(burn * 0.5f, burn, burn, toHarvest, hasTrend: true, stockThen: burn * 5.5f);

        [Fact]
        public void A_neighbour_whose_people_are_counted_not_named_sells_its_lands_surplus()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            Settlement village = Add(world, "Countham", TileHopsAway(world.grid, 0, 2));
            village.AddStatisticalPeople(200);
            Assert.Empty(village.Citizens);

            float surplus = GrainPurchase.SurplusForSale(village);
            Assert.True(surplus > 0f, "two hundred farmers on good land and nothing over their own eating");
            // Never more than a season of what its people eat: it keeps the rest against its own bad year.
            Assert.True(surplus < GrainPurchase.FarmersEatPerDay(village) * GrainPurchaseTuning.SellingWindowDays);

            town.AddStore(Silver, 100000);
            GrainShipment? sent = GrainPurchase.TryOrder(town, Plain(), Dearth());
            Assert.NotNull(sent);
            Assert.True(sent!.Nutrition <= surplus + 0.01f);
            Assert.True(village.StoreCountOf(Silver) > 0, "the village was paid");

            // The same people on desert land grow nothing to spare.
            (CoreWorld dry, Settlement thirsty) = PosedWorld();
            int desert = TileHopsAway(dry.grid, 0, 2);
            dry.grid.Tiles[desert].biome = DefDatabase<BiomeDef>.GetNamed("ExtremeDesert");
            Add(dry, "Sandholm", desert).AddStatisticalPeople(200);
            thirsty.AddStore(Silver, 100000);
            Assert.Null(GrainPurchase.TryOrder(thirsty, Plain(), Dearth()));
        }

        [Fact]
        public void When_the_cheapest_neighbour_runs_out_the_order_goes_on_to_the_next_in_one_letter()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            Settlement near = Add(world, "Nearby", TileHopsAway(world.grid, 0, 1));
            near.AddStore(Rice, 300);   // 15 nutrition, all spare: it feeds nobody
            Settlement far = Add(world, "Faraway", TileHopsAway(world.grid, 0, 4));
            far.AddStore(Rice, 20000);
            town.AddStore(Silver, 100000);

            GrainShipment? first = GrainPurchase.TryOrder(town, Plain(), Dearth());

            Assert.NotNull(first);
            Assert.Equal(near.tile, first!.SupplierTile);
            List<GrainShipment> coming = GrainPurchase.AllOnTheRoad(town.tile);
            Assert.Equal(2, coming.Count);
            Assert.Equal(0, near.StoreCountOf(Rice));
            Assert.True(far.StoreCountOf(Silver) > 0, "the farther neighbour was asked too");
            float bought = coming.Sum(c => c.Nutrition);
            Assert.True(bought > 15f, "the order stopped at the first neighbour's barns");
            Assert.True(bought <= 4f * GrainPurchaseTuning.LoadDays + 0.01f, "more than the order asked for: " + bought);
            Assert.Equal(100000 - near.StoreCountOf(Silver) - far.StoreCountOf(Silver), town.StoreCountOf(Silver));

            Letter[] orders = Find.LetterStack.LettersListForReading.Where(l => l.label.StartsWith("Grain bought", System.StringComparison.Ordinal)).ToArray();
            Assert.Single(orders);
            Assert.Contains("Nearby", orders[0].text);
            Assert.Contains("Faraway", orders[0].text);
            Assert.Contains("Nearby and Faraway", GrainPurchase.LeverLine(town, 4f));

            // Nothing more is sent until every cart is in.
            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Dearth()));
            Find.TickManager.DebugSetTicksGame(coming.Max(c => c.ArrivalTick));
            Assert.Equal(2, GrainPurchase.DeliverAndPrune());
            Assert.Equal((int)System.Math.Round(bought / Rice.ingestible!.nutrition), town.StoreCountOf(Rice));
        }

        [Fact]
        public void An_order_is_sized_to_the_harvest_and_never_past_a_year()
        {
            Assert.Equal(GrainPurchaseTuning.LoadDays, GrainPurchase.DaysWanted(Dearth()), 3);
            float far = GrainPurchase.DaysWanted(Dearth(toHarvest: 40f));
            float near = GrainPurchase.DaysWanted(Dearth(toHarvest: 2f));
            Assert.True(far > GrainPurchaseTuning.LoadDays, "a harvest forty days off wants more than a season");
            Assert.True(near < GrainPurchaseTuning.LoadDays, "a harvest two days off wants less than a season");
            Assert.True(near >= GrainPurchaseTuning.MinLoadDays);
            Assert.Equal(GrainPurchaseTuning.MaxOrderDays, GrainPurchase.DaysWanted(Dearth(toHarvest: 500f)), 3);

            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            Add(world, "Barnham", TileHopsAway(world.grid, 0, 2)).AddStore(Rice, 100000);
            town.AddStore(Silver, 1000000);
            GrainShipment winter = GrainPurchase.TryOrder(town, Plain(), Dearth(toHarvest: 40f))!;
            Assert.True(winter.Nutrition > 4f * GrainPurchaseTuning.LoadDays, "bought only a season against a harvest forty days off");
            Assert.True(winter.Nutrition <= 4f * far + 0.01f);
        }

        [Fact]
        public void The_silver_still_bounds_it_and_a_poor_town_spends_what_it_has()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            Add(world, "Barnham", TileHopsAway(world.grid, 0, 2)).AddStore(Rice, 100000);
            Add(world, "Granford", TileHopsAway(world.grid, 0, 3)).AddStore(Rice, 100000);
            town.AddStore(Silver, 600);
            GrainPurchase.TryOrder(town, Plain(), Dearth(toHarvest: 40f));
            float bought = GrainPurchase.AllOnTheRoad(town.tile).Sum(c => c.Nutrition);
            Assert.True(bought > 0f);
            Assert.True(bought < 4f * GrainPurchase.DaysWanted(Dearth(toHarvest: 40f)), "600 silver bought the whole order");
            Assert.True(town.StoreCountOf(Silver) < 20, "the treasury was not spent: " + town.StoreCountOf(Silver) + " left");
        }

        /// <summary>The probe that found it: in a world as a new game generates it, every neighbour is counted
        /// people and none sold a grain, so a starving town's silver bought nothing at all.</summary>
        [Fact]
        public void In_a_generated_world_a_starving_town_with_silver_gets_grain_from_its_neighbours()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "101", subdivisionOverride: 3, bandSize: 25);
            Settlement home = game.CivilizationTarget.Seat!;
            Find.LetterStack = new LetterStack();
            Learn("PackAnimals");
            Assert.Contains(game.World!.Settlements, s => !ReferenceEquals(s, home) && s.Citizens.Count == 0 && s.StatisticalPopulation > 0);
            home.AddStore(Silver, 3000);

            GrainShipment? sent = GrainPurchase.TryOrder(home, Plain(), Dearth(burn: 40f));

            Assert.NotNull(sent);
            Assert.True(home.StoreCountOf(Silver) < 3000);
            Assert.True(GrainPurchase.AllOnTheRoad(home.tile).Sum(c => c.Nutrition) >= 40f * GrainPurchaseTuning.MinLoadDays);
        }
    }
}
