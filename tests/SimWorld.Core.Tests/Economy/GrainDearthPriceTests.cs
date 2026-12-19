using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Letters;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;
using Xunit.Abstractions;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// Why a poor town in dearth still bought no grain, and what a council short of coin did instead (backlog 122,
    /// second follow-up). A town of 58 with 702 silver (Dec 12 soak, seed 99) and a town of 39 with 332 silver and
    /// under 500 in all (Dec 14 builder run, seed 99, at no food from day 150) bought nothing. Pinned here: the dearth
    /// price is the neighbour's market price in a dearth plus the carriage, with no passing trader's markup on top;
    /// a town short of coin pays in its goods, at what the seller gives for them, and never in its food or medicine;
    /// a load under half a day of the town's eating is not sent, and the forecast says why; and the letters say what
    /// was handed over.
    /// </summary>
    [Collection("GlobalDefs")]
    public class GrainDearthPriceTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public GrainDearthPriceTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            Find.LetterStack = new LetterStack();
        }

        private static ThingDef Rice => DefDatabase<ThingDef>.GetNamed("RawRice");

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static ThingDef Cloth => DefDatabase<ThingDef>.GetNamed("Cloth");

        private static ThingDef Leather => DefDatabase<ThingDef>.GetNamed("Leather_Plain");

        private static ThingDef Herbal => DefDatabase<ThingDef>.GetNamed("MedicineHerbal");

        private static ThingDef Leg => DefDatabase<ThingDef>.GetNamed("SimpleProstheticLeg");

        /// <summary>What a person eats in a day (the forecast's own figure).</summary>
        private const float PersonDay = 1.6f;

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
            var world = new CoreWorld(new WorldInfo { name = "Test", seedString = "grain-dearth", seed = 14, subdivisionLevel = 2 }, grid);
            Find.World = world;
            Settlement town = Add(world, "Hungerford", 0);
            return (world, town);
        }

        private static Settlement Add(CoreWorld world, string name, int tile)
        {
            var s = new Settlement(WorldObjectDefOf.Settlement, tile, null, name, 0);
            world.worldObjects.Add(s);
            return s;
        }

        private static Settlement Granary(CoreWorld world, int hops, string name = "Barnham")
        {
            Settlement s = Add(world, name, TileHopsAway(world.grid, 0, hops));
            s.AddStore(Rice, 200000);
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

        /// <summary>A town of <paramref name="people"/> with half a day of food, falling, no harvest in sight.</summary>
        private static FoodForecast.Reading Dearth(int people)
        {
            float burn = people * PersonDay;
            return new FoodForecast.Reading(burn * 0.5f, burn, burn, float.PositiveInfinity, hasTrend: true, stockThen: burn * 5.5f);
        }

        private static float Bought(Settlement town) => GrainPurchase.AllOnTheRoad(town.tile).Sum(c => c.Nutrition);

        private static float RoutePrice(CoreWorld world, Settlement town, Settlement barn) =>
            TradeRouteUtility.Evaluate(world.grid, town.tile, barn.tile).PriceMultiplier;

        private static string F(float v) => v.ToString("0.0", CultureInfo.InvariantCulture);

        [Fact]
        public void The_dearth_price_is_the_neighbours_market_price_in_a_dearth_plus_the_road_with_no_traders_markup()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            foreach (int hops in new[] { 1, 2, 4 })
            {
                Settlement barn = Granary(world, hops, "Barn" + hops);
                float factor = RoutePrice(world, town, barn);
                float perNutrition = GrainPurchase.UnitPrice(Rice, factor) / Rice.ingestible!.nutrition;
                float market = TradeUtility.BaseMarketValue(Rice) / Rice.ingestible.nutrition * factor;
                float traderWithDearth = TradeUtility.GetPricePlayerBuy(Rice, PriceType.Normal, factor) / Rice.ingestible.nutrition
                    * GrainPurchaseTuning.DearthPriceFactor;
                output.WriteLine(hops + " hops (route x" + F(factor) + "): " + F(perNutrition * PersonDay) + " silver a person a day, was "
                    + F(traderWithDearth * PersonDay));

                // The dearth premium is paid over the ordinary market price on the same road...
                Assert.True(perNutrition > market * 1.2f, "no dearth premium: " + perNutrition + " vs " + market);
                // ...and the seller's margin is not paid twice: well under a trader's retail markup with the dearth on top.
                Assert.True(perNutrition < traderWithDearth * 0.8f, "still the trader's markup: " + perNutrition + " vs " + traderWithDearth);
                // A person's day of grain at the dearth price sits in the band history gives (ordinary price 1.5x to
                // 2x in a dearth, plus carriage), not at a merchant's retail price on top of it.
                float ordinaryDay = TradeUtility.BaseMarketValue(Rice) / Rice.ingestible.nutrition * PersonDay;
                Assert.InRange(perNutrition * PersonDay, ordinaryDay * 1.5f, ordinaryDay * 2.2f);
            }
        }

        /// <summary>The soak's town: 58 people with 702 silver and nothing else bought nothing. It now buys most of a
        /// day, every coin of which is accounted for at the seller.</summary>
        [Fact]
        public void A_town_of_58_with_702_silver_now_buys_part_of_a_day_where_it_bought_nothing()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            Settlement barn = Granary(world, 2);
            town.AddStore(Silver, 702);

            GrainShipment? sent = GrainPurchase.TryOrder(town, Plain(), Dearth(58));

            Assert.NotNull(sent);
            float days = Bought(town) / (58 * PersonDay);
            output.WriteLine("58 people, 702 silver: " + F(days) + " days of food; " + town.StoreCountOf(Silver) + " silver left");
            Assert.InRange(days, GrainPurchaseTuning.MinLoadDays, 1.5f);
            Assert.Equal(702, town.StoreCountOf(Silver) + barn.StoreCountOf(Silver));
            Assert.True(town.StoreCountOf(Silver) < 20, "the chest was not spent: " + town.StoreCountOf(Silver));
        }

        /// <summary>The builder run's town: 39 people, 332 silver and a little in goods. The goods go in kind after
        /// the silver; its food and medicine stay.</summary>
        [Fact]
        public void A_town_of_39_with_332_silver_pays_its_silver_then_goods_in_kind_and_keeps_its_food_and_medicine()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            Settlement barn = Granary(world, 2);
            town.AddStore(Silver, 332);
            town.AddStore(Cloth, 60);       // 90 at market value
            town.AddStore(Leather, 30);     // 60
            town.AddStore(Herbal, 3);
            float goodsWorth = GrainPurchase.GoodsInKind(town).Sum(g => g.count * g.price);
            Assert.True(goodsWorth > 0f);
            Assert.DoesNotContain(GrainPurchase.GoodsInKind(town), g => ReferenceEquals(g.def, Herbal) || ReferenceEquals(g.def, Silver));

            // What its silver alone would buy, in a twin world.
            (CoreWorld twin, Settlement coinOnly) = PosedWorld();
            Granary(twin, 2);
            coinOnly.AddStore(Silver, 332);
            GrainPurchase.TryOrder(coinOnly, Plain(), Dearth(39));
            float silverOnlyDays = Bought(coinOnly) / (39 * PersonDay);

            Find.World = world;
            Find.LetterStack = new LetterStack();
            GrainShipment? sent = GrainPurchase.TryOrder(town, Plain(), Dearth(39));

            Assert.NotNull(sent);
            float days = Bought(town) / (39 * PersonDay);
            output.WriteLine("39 people, 332 silver: " + F(silverOnlyDays) + " days on silver alone; with goods worth "
                + F(goodsWorth) + " in kind: " + F(days) + " days");
            Assert.True(days > silverOnlyDays, "the goods bought nothing more");
            Assert.True(days >= GrainPurchaseTuning.MinLoadDays);
            Assert.Equal(0, town.StoreCountOf(Silver));                 // coin first, all of it
            Assert.Equal(3, town.StoreCountOf(Herbal));                 // the physic stays
            Assert.True(sent!.GoodsPaid.Any(), "nothing was paid in kind");
            // Nothing from nothing: every good that left the town is in the seller's stores, at what it was taken for.
            foreach ((ThingDef def, int count) in sent.GoodsPaid)
            {
                Assert.Equal(count, barn.StoreCountOf(def));
            }
            Assert.Equal(60 - barn.StoreCountOf(Cloth), town.StoreCountOf(Cloth));
            Assert.Equal(30 - barn.StoreCountOf(Leather), town.StoreCountOf(Leather));
            // The seller is paid in full for what it sent, and not overpaid by more than one piece of goods.
            float cost = sent.Load.Sum(l => l.count * GrainPurchase.UnitPrice(l.def, RoutePrice(world, town, barn)));
            float handed = sent.SilverPaid + sent.GoodsValue;
            Assert.True(handed >= cost - 0.01f, "short-paid: " + handed + " for " + cost);
            Assert.True(handed - cost < TradeUtility.GetPricePlayerSell(Leather) + 1f, "overpaid: " + handed + " for " + cost);

            // The letter and the forecast say what was handed over, and with what.
            Letter letter = Find.LetterStack.LettersListForReading.Single(l => l.label.StartsWith("Grain bought", System.StringComparison.Ordinal));
            Assert.Contains("332 silver", letter.text);
            Assert.Contains("in kind", letter.text);
            string? line = GrainPurchase.LeverLine(town, 39 * PersonDay);
            Assert.NotNull(line);
            Assert.Contains("332 silver", line);
            Assert.True(line!.Contains("cloth") || line.Contains("leather"), line);
        }

        [Fact]
        public void A_town_with_no_silver_pays_in_goods_and_a_small_debt_is_not_paid_with_its_dearest_thing()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            Settlement barn = Add(world, "Barnham", TileHopsAway(world.grid, 0, 2));
            barn.AddStore(Rice, 200);       // 10 nutrition: a day and a bit for five, some 80 silver at the dearth price
            town.AddStore(Leg, 1);          // 180 silver to a buyer
            town.AddStore(Cloth, 200);      // 180 in all

            GrainShipment? sent = GrainPurchase.TryOrder(town, Plain(), Dearth(5));

            Assert.NotNull(sent);
            Assert.Equal(0, sent!.SilverPaid);
            Assert.Equal(1, town.StoreCountOf(Leg));    // a day of grain for five is far less than a leg is worth
            Assert.True(town.StoreCountOf(Cloth) < 200);
            Assert.Equal(200 - town.StoreCountOf(Cloth), barn.StoreCountOf(Cloth));
            Letter letter = Find.LetterStack.LettersListForReading.Single(l => l.label.StartsWith("Grain bought", System.StringComparison.Ordinal));
            Assert.Contains("cloth", letter.text);
            Assert.Contains("no silver", letter.text);
            Assert.DoesNotContain(" 0 silver", letter.text);
        }

        /// <summary>A town whose chest buys less than half a day sends nothing, moves nothing, and the forecast says
        /// that is why; one that can buy half a day sends.</summary>
        [Fact]
        public void Under_half_a_day_nothing_is_sent_and_the_forecast_says_it_is_too_little()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            Settlement barn = Granary(world, 2);
            float halfDay = 20 * PersonDay * GrainPurchaseTuning.MinLoadDays;
            float price = GrainPurchase.UnitPrice(Rice, RoutePrice(world, town, barn)) / Rice.ingestible!.nutrition;
            int tooLittle = (int)(halfDay * price * 0.8f);
            town.AddStore(Silver, tooLittle);

            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Dearth(20)));
            Assert.Equal(tooLittle, town.StoreCountOf(Silver));
            Assert.Equal(0, barn.StoreCountOf(Silver));
            string? line = GrainPurchase.LeverLine(town, 20 * PersonDay);
            Assert.NotNull(line);
            Assert.Contains(tooLittle + " silver", line);
            Assert.Contains("too little to send carts for", line);

            town.AddStore(Silver, (int)(halfDay * price * 0.4f) + 2);
            Assert.NotNull(GrainPurchase.TryOrder(town, Plain(), Dearth(20)));
        }

        [Fact]
        public void Goods_paid_in_kind_survive_a_save()
        {
            CoreWorld world = WorldGenerator.GenerateWorld("grain-kind-scribe", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "Grain", 2, soloStart: true);
            Find.World = world;
            int[] land = Enumerable.Range(0, world.grid.TilesCount).Where(i => !world.grid.Tiles[i].WaterCovered).Take(2).ToArray();
            Settlement town = Add(world, "Hungerford", land[0]);
            Settlement barn = Add(world, "Barnham", land[1]);
            var shipment = new GrainShipment(GrainWorldObjectDefOf.GrainShipment, town.tile, null, barn, 0, 2 * GenDate.TicksPerDay, 40, 0f);
            shipment.AddFood(Rice, 600);
            shipment.AddGoodsPaid(Cloth, 12, 10.8f);
            shipment.AddGoodsPaid(Leather, 3, 3.6f);
            world.worldObjects.Add(shipment);

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            GrainShipment back = loaded.worldObjects.OfType<GrainShipment>().Single();
            Assert.Equal(40, back.SilverPaid);
            Assert.Equal(12, back.GoodsPaid.Single(g => g.def == Cloth).count);
            Assert.Equal(3, back.GoodsPaid.Single(g => g.def == Leather).count);
            Assert.Equal(14.4f, back.GoodsValue, 3);
        }
    }
}
