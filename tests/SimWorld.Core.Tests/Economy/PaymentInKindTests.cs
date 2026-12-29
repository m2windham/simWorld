using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Caravans;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Health;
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
    /// What a neighbour takes in kind for grain, and what a town keeps back (<see cref="PaymentInKind"/>). Measured:
    /// on the Dec 14 builder run, seed 99, a town of 42 in the Agrarian age, bronze learned, paid a neighbour a day's
    /// journey off 374 coal and the 8 tin its bronze needed for a day of grain (day 171), and some five hundred stone
    /// blocks for less than a day (day 179). Pinned here: a heavy, cheap good is taken at its price less the carting,
    /// next door at a discount and a day off not at all, while metal and worked goods go anywhere; a town keeps the
    /// reserve its smelting needs and gives it up only when its people are close to starving to death; and the
    /// letter and the forecast say both.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PaymentInKindTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public PaymentInKindTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            Find.LetterStack = new LetterStack();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Rice => Def("RawRice");

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static readonly string[] Bulky = { "BlocksLimestone", "BlocksSandstone", "BlocksGranite", "Coal", "WoodLog", "CopperOre" };

        private static readonly string[] Portable = { "Tin", "Copper", "Bronze", "Cloth", "Leather_Plain", "MeleeWeapon_Knife" };

        private const float PersonDay = 1.6f;

        private static void Learn(params string[] projects)
        {
            foreach (string p in projects) Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
        }

        private static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        /// <summary>A road with <paramref name="routeCost"/> of movement, priced as every trade road is.</summary>
        private static TradeRouteAccess Road(float routeCost) =>
            TradeRouteAccess.Connected(routeCost, 1f + routeCost * TradeRouteUtility.RoutePremiumPerMovementCost);

        /// <summary>A road a caravan takes a day to go down: the round trip is two.</summary>
        private static TradeRouteAccess ADayOff() => Road(GenDate.TicksPerDay / (float)CaravanTicksPerMoveUtility.DefaultTicksPerMove);

        private static FoodForecast.Reading Dearth(int people)
        {
            float burn = people * PersonDay;
            return new FoodForecast.Reading(burn * 0.5f, burn, burn, float.PositiveInfinity, hasTrend: true, stockThen: burn * 5.5f);
        }

        private static float Bought(Settlement town) => GrainPurchase.AllOnTheRoad(town.tile).Sum(c => c.Nutrition);

        private static Letter? OrderLetter() =>
            Find.LetterStack.LettersListForReading.SingleOrDefault(l => l.label.StartsWith("Grain bought", System.StringComparison.Ordinal));

        // ----- What a seller takes -----

        [Fact]
        public void Next_door_a_seller_takes_stone_at_a_discount_a_day_off_it_takes_none_and_metal_and_cloth_go_anywhere()
        {
            TradeRouteAccess door = TradeRouteAccess.Connected(0f, 1f);
            TradeRouteAccess near = Road(1f);
            TradeRouteAccess dayOff = ADayOff();
            Assert.InRange(GrainPurchase.TravelTicks(dayOff), 2 * GenDate.TicksPerDay - 100, 2 * GenDate.TicksPerDay + 100);

            foreach (string name in Bulky)
            {
                ThingDef def = Def(name);
                float full = TradeUtility.GetPricePlayerSell(def);
                output.WriteLine(name + ": door " + F(PaymentInKind.Price(def, door)) + ", near " + F(PaymentInKind.Price(def, near))
                    + ", a day off " + F(PaymentInKind.Price(def, dayOff)) + " (sells at " + F(full) + ")");
                Assert.True(PaymentInKind.IsBulk(def), name + " is not counted as bulk");
                Assert.Equal(full, PaymentInKind.Price(def, door), 3);
                // Next door: taken, but at a discount for the carting, and never under the floor.
                Assert.InRange(PaymentInKind.Price(def, near), full * PaymentInKindTuning.LeastNetShare - 0.001f, full * 0.95f);
                // A day's journey off: the carting eats it, and the seller will not take it.
                Assert.Equal(0f, PaymentInKind.Price(def, dayOff));
                Assert.Equal(0f, PaymentInKind.Price(def, null));
            }
            foreach (string name in Portable)
            {
                ThingDef def = Def(name);
                float full = TradeUtility.GetPricePlayerSell(def);
                Assert.False(PaymentInKind.IsBulk(def), name + " is counted as bulk");
                Assert.Equal(full, PaymentInKind.Price(def, dayOff), 3);
                Assert.Equal(full, PaymentInKind.Price(def, Road(200f)), 3);
            }
        }

        /// <summary>The farther the road, the less a bulky good fetches, down to nothing.</summary>
        [Fact]
        public void A_bulky_goods_price_falls_with_the_road_and_stops_at_the_floor()
        {
            ThingDef stone = Def("BlocksLimestone");
            float full = TradeUtility.GetPricePlayerSell(stone);
            float last = full + 1f;
            bool refused = false;
            for (float cost = 0f; cost <= 20f; cost += 0.5f)
            {
                float price = PaymentInKind.Price(stone, Road(cost));
                Assert.True(price <= last + 0.0001f, "dearer farther off at " + cost);
                if (price == 0f) refused = true;
                else Assert.False(refused, "taken again farther off at " + cost);
                if (price > 0f) Assert.True(price >= full * PaymentInKindTuning.LeastNetShare - 0.001f, "taken under the floor at " + cost);
                last = price;
            }
            Assert.True(refused, "never refused within a day's road");
        }

        // ----- The order -----

        private static (CoreWorld World, Settlement Town) PosedWorld()
        {
            WorldGrid grid = WorldGrid.Generate(2);
            for (int i = 0; i < grid.TilesCount; i++)
            {
                grid.Tiles[i].elevation = 50f;
                grid.Tiles[i].biome = BiomeDefOf.TemperateForest;
            }
            var world = new CoreWorld(new WorldInfo { name = "Test", seedString = "grain-kind", seed = 15, subdivisionLevel = 2 }, grid);
            Find.World = world;
            return (world, Add(world, "Bramblemarsh", 0));
        }

        private static Settlement Add(CoreWorld world, string name, int tile)
        {
            var s = new Settlement(WorldObjectDefOf.Settlement, tile, null, name, 0);
            world.worldObjects.Add(s);
            return s;
        }

        /// <summary>The nearest land tile far enough from <paramref name="from"/> that a seller there will not take
        /// building stone in kind. (A test world is small, and a real day's road, some eighteen of movement, is more
        /// than many of its islands hold; the rule is the same from the first tile on which stone is refused.)</summary>
        private static int TooFarForStone(CoreWorld world, int from)
        {
            ThingDef stone = Def("BlocksLimestone");
            int best = -1;
            float bestCost = float.MaxValue;
            for (int i = 0; i < world.grid.TilesCount; i++)
            {
                if (i == from || world.grid.Tiles[i].WaterCovered) continue;
                TradeRouteAccess r = TradeRouteUtility.Evaluate(world.grid, from, i);
                if (!r.HasRoute || PaymentInKind.NetShare(stone, r) > 0f || r.RouteCost >= bestCost) continue;
                best = i;
                bestCost = r.RouteCost;
            }
            Assert.True(best >= 0, "no land too far for stone");
            return best;
        }

        private static CoreMap Plain() => new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);

        /// <summary>Day 171 as it should have gone, for a town of twenty: a neighbour too far off to want them takes the
        /// silver and the knives and none of the coal or the stone, and the letter says it would not.</summary>
        [Fact]
        public void A_neighbour_farther_off_takes_silver_and_knives_and_none_of_the_coal_or_stone_and_the_letter_says_so()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            Settlement barn = Add(world, "Whitemoor", TooFarForStone(world, 0));
            barn.AddStore(Rice, 200000);
            Assert.Equal(0f, PaymentInKind.NetShare(Def("Coal"), TradeRouteUtility.Evaluate(world.grid, town.tile, barn.tile)));

            town.AddStore(Silver, 159);
            town.AddStore(Def("Coal"), 374);
            town.AddStore(Def("BlocksLimestone"), 200);
            town.AddStore(Def("MeleeWeapon_Knife"), 4);

            GrainShipment? sent = GrainPurchase.TryOrder(town, Plain(), Dearth(20));

            Assert.NotNull(sent);
            output.WriteLine(OrderLetter()!.text);
            Assert.Equal(374, town.StoreCountOf(Def("Coal")));
            Assert.Equal(200, town.StoreCountOf(Def("BlocksLimestone")));
            Assert.Equal(0, barn.StoreCountOf(Def("Coal")));
            Assert.Equal(0, barn.StoreCountOf(Def("BlocksLimestone")));
            Assert.True(town.StoreCountOf(Def("MeleeWeapon_Knife")) < 4, "the knives were not taken");
            Assert.True(Bought(town) / (20 * PersonDay) >= GrainPurchaseTuning.MinLoadDays);

            string text = OrderLetter()!.text;
            int knivesPaid = 4 - town.StoreCountOf(Def("MeleeWeapon_Knife"));
            Assert.Contains(Def("MeleeWeapon_Knife").CountedLabel(knivesPaid), text);
            Assert.DoesNotContain("374 coal", text);
            Assert.Contains("would not take its limestone blocks and coal", text);
            Assert.Contains("not worth the carting", text);
        }

        /// <summary>Day 179 as it should have gone: a town with no silver and only stone buys nothing from a neighbour too
        /// far off to want it, keeps its stone, and the forecast says why.</summary>
        [Fact]
        public void A_town_with_only_stone_buys_nothing_from_afar_and_the_forecast_says_its_stone_is_not_worth_the_carting()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            Settlement barn = Add(world, "Whitemoor", TooFarForStone(world, 0));
            barn.AddStore(Rice, 200000);
            town.AddStore(Def("BlocksLimestone"), 200);
            town.AddStore(Def("BlocksSandstone"), 200);

            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Dearth(42)));
            Assert.Equal(200, town.StoreCountOf(Def("BlocksLimestone")));
            Assert.Equal(0, barn.StoreCountOf(Def("BlocksSandstone")));
            string? line = GrainPurchase.LeverLine(town, 42 * PersonDay);
            output.WriteLine(line ?? "(null)");
            Assert.NotNull(line);
            Assert.Contains("no neighbour would take its limestone blocks and sandstone blocks", line);
            Assert.Contains("not worth the carting", line);
        }

        /// <summary>
        /// A neighbour next door takes stone at a discount, and only as much as the carts that brought the grain carry
        /// home. Before the cap, a town of five with 3,000 limestone blocks and nothing else bought fifteen days of grain
        /// next door with 2,245 of them. Now the stone pays a little alongside the town's coin, and the letter says it
        /// went cheap and that the seller would take no more than its carts could carry.
        /// </summary>
        [Fact]
        public void A_neighbour_next_door_takes_stone_only_as_far_as_its_grain_carts_carry_it_home_and_the_letter_says_so()
        {
            ThingDef stone = Def("BlocksLimestone");
            TradeRouteAccess near = Road(1f);

            // The coin alone, in a twin world.
            (CoreWorld twin, Settlement coinOnly) = PosedWorld();
            Learn("PackAnimals");
            Settlement twinBarn = Add(twin, "Nextdoor", twin.grid.NeighborsOf(0)[0]);
            twinBarn.AddStore(Rice, 200000);
            coinOnly.AddStore(Silver, 100);
            GrainShipment? coinLoad = GrainPurchase.Buy(coinOnly, twinBarn, near, near.PriceMultiplier, 5 * PersonDay);
            Assert.NotNull(coinLoad);

            Find.LetterStack = new LetterStack();
            (CoreWorld world, Settlement town) = PosedWorld();
            Settlement barn = Add(world, "Nextdoor", world.grid.NeighborsOf(0)[0]);
            barn.AddStore(Rice, 200000);
            town.AddStore(Silver, 100);
            town.AddStore(stone, 3000);

            GrainShipment? sent = GrainPurchase.Buy(town, barn, near, near.PriceMultiplier, 5 * PersonDay);

            Assert.NotNull(sent);
            output.WriteLine(OrderLetter()!.text);
            int given = 3000 - town.StoreCountOf(stone);
            float room = PaymentInKind.GrainCartRoom(sent!.Nutrition);
            output.WriteLine("coin alone: " + F(coinLoad!.Nutrition / (5 * PersonDay)) + " days; with the stone: "
                + F(sent.Nutrition / (5 * PersonDay)) + " days for " + given + " blocks (room for " + F(room / PaymentInKind.RoomPerUnit(stone)) + ")");
            Assert.True(given > 0, "the stone bought nothing");
            Assert.True(given * PaymentInKind.RoomPerUnit(stone) <= room + 0.001f, "more stone than the carts carry home");
            Assert.True(given < 300, "a heap of stone went: " + given);
            Assert.Equal(given, barn.StoreCountOf(stone));
            Assert.True(sent.Nutrition > coinLoad.Nutrition, "the stone bought nothing beyond the coin");
            // Credited at the seller's discounted price, not at what the stone would fetch at the door.
            Assert.Equal(given * PaymentInKind.Price(stone, near), sent.GoodsValue, 1);
            // Paid in full, and the coin went first.
            Assert.Equal(0, town.StoreCountOf(Silver));
            float cost = sent.Load.Sum(l => l.count * GrainPurchase.UnitPrice(l.def, near.PriceMultiplier));
            Assert.True(sent.SilverPaid + sent.GoodsValue >= cost - 0.01f, "short-paid");

            string text = OrderLetter()!.text;
            Assert.Contains("took its limestone blocks at a discount, for the carting", text);
            Assert.Contains("Nextdoor would take only as much of its limestone blocks as the carts that brought the grain could carry home", text);
            Assert.DoesNotContain("would not take", text);
        }

        /// <summary>Stone alone buys no grain from anybody, next door included: a back load is too little to pay for a
        /// load on its own. The town keeps its stone and the forecast says why.</summary>
        [Fact]
        public void Stone_alone_buys_no_grain_even_next_door_and_the_forecast_says_the_carts_carry_too_little_of_it()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            Settlement barn = Add(world, "Nextdoor", world.grid.NeighborsOf(0)[0]);
            barn.AddStore(Rice, 200000);
            ThingDef stone = Def("BlocksLimestone");
            Assert.True(PaymentInKind.NetShare(stone, TradeRouteUtility.Evaluate(world.grid, town.tile, barn.tile)) > 0f, "next door refuses stone");
            town.AddStore(stone, 3000);

            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Dearth(5)));
            Assert.Equal(3000, town.StoreCountOf(stone));
            Assert.Equal(0, barn.StoreCountOf(stone));
            string? line = GrainPurchase.LeverLine(town, 5 * PersonDay);
            output.WriteLine(line ?? "(null)");
            Assert.NotNull(line);
            Assert.Contains("no silver", line);
            Assert.Contains("neighbours would take its limestone blocks only as far as the carts that bring the grain can carry them home", line);
            Assert.Contains("too little to pay for grain on its own", line);
        }

        // ----- What the town keeps back -----

        /// <summary>A founded town of twenty that has learned bronze, with 100 silver, 150 cloth, 8 tin and 300 stone
        /// blocks, a neighbour with grain too far off to want stone; <paramref name="starving"/> puts one of its people near death
        /// of hunger.</summary>
        private static (Settlement Town, CoreMap Map, Settlement Barn) BronzeTown(string seed, bool starving)
        {
            CoreWorld world = WorldGenerator.GenerateWorld(seed, 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "Kind", 3, soloStart: true);   // room for a neighbour more than two thirds of a day off
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(43), "Bramblemarsh");
            CoreMap map = town.EnterMap(world);
            Learn("PackAnimals", "Copper", "Bronze");

            foreach (KeyValuePair<ThingDef, int> entry in town.Stores.ToList())
            {
                if (GrainPurchase.TakenInKind(entry.Key) || ReferenceEquals(entry.Key, Silver)) town.AddStore(entry.Key, -entry.Value);
            }
            town.AddStore(Silver, 100);
            town.AddStore(Def("Cloth"), 150);
            town.AddStore(Def("Tin"), 8);
            town.AddStore(Def("BlocksLimestone"), 300);

            int barnTile = TooFarForStone(world, tile);
            var barn = new Settlement(WorldObjectDefOf.Settlement, barnTile, null, "Whitemoor", 0);
            world.worldObjects.Add(barn);
            barn.AddStore(Rice, 200000);

            if (starving)
            {
                SimWorld.Pawns.Pawn p = town.Citizens.First(c => !c.Dead);
                p.health.AddHediff(HediffDefOf.Malnutrition).Severity = 0.7f;
            }
            return (town, map, barn);
        }

        [Fact]
        public void A_town_keeps_back_the_tin_its_bronze_needs_and_gives_it_up_only_when_its_people_are_starving_to_death()
        {
            ThingDef tin = Def("Tin");

            // Going hungry, not yet starving: the tin its bronze needs stays, the rest of the tin goes.
            (Settlement town, CoreMap map, Settlement _) = BronzeTown("grain-kind-keep", starving: false);
            int kept = PaymentInKind.KeptBack(town, map).TryGetValue(tin, out int k) ? k : 0;
            Assert.Equal(global::SimWorld.AI.ProspectingTuning.ReserveBatches, kept);   // the prospectors' reserve: a batch of bronze takes one tin
            Assert.False(PaymentInKind.InLastExtremity(town));
            Assert.Equal(8 - kept, GrainPurchase.GoodsInKind(town, map, TradeRouteAccess.Connected(0f, 1f)).Single(g => g.def == tin).count);

            Assert.NotNull(GrainPurchase.TryOrder(town, map, Dearth(20)));
            string text = OrderLetter()!.text;
            output.WriteLine("hungry: " + text);
            Assert.Equal(kept, town.StoreCountOf(tin));
            Assert.Equal(300, town.StoreCountOf(Def("BlocksLimestone")));
            Assert.DoesNotContain("kept back", text);
            Assert.Contains("limestone blocks", text);   // refused, and said so

            // Close to starving to death: the kept tin goes too, last, and the letter says the town gave it up.
            Find.LetterStack = new LetterStack();
            (Settlement starved, CoreMap starvedMap, Settlement _) = BronzeTown("grain-kind-keep", starving: true);
            Assert.True(PaymentInKind.InLastExtremity(starved));
            Assert.Equal(8, GrainPurchase.GoodsInKind(starved, starvedMap, TradeRouteAccess.Connected(0f, 1f)).Where(g => g.def == tin).Sum(g => g.count));

            Assert.NotNull(GrainPurchase.TryOrder(starved, starvedMap, Dearth(20)));
            string starvedText = OrderLetter()!.text;
            output.WriteLine("starving: " + starvedText);
            Assert.Equal(0, starved.StoreCountOf(tin));
            Assert.Contains("gave up what it had kept back for its own use: " + kept + " tin", starvedText);
        }

        /// <summary>A town whose silver and free goods buy too little sends nothing, and the forecast names the goods no
        /// neighbour would take and the tin it keeps back.</summary>
        [Fact]
        public void When_too_little_is_left_the_forecast_names_the_goods_refused_and_the_goods_kept_back()
        {
            (Settlement town, CoreMap map, Settlement _) = BronzeTown("grain-kind-line", starving: false);
            town.AddStore(Silver, -100);
            town.AddStore(Def("Cloth"), -150);

            Assert.Null(GrainPurchase.TryOrder(town, map, Dearth(20)));
            Assert.Equal(8, town.StoreCountOf(Def("Tin")));
            string? line = GrainPurchase.LeverLine(town, 20 * PersonDay);
            output.WriteLine(line ?? "(null)");
            Assert.NotNull(line);
            Assert.Contains("too little to send carts for", line);
            Assert.Contains("No neighbour would take its limestone blocks", line);
            Assert.Contains("keeps back " + global::SimWorld.AI.ProspectingTuning.ReserveBatches + " tin", line);
        }
    }
}
