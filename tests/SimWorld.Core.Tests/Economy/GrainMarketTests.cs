using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// Backlog 137: from the Industrial age a town buys grain at the market as a matter of course
    /// (<see cref="GrainPurchase.MarketAge"/>), to keep its stores toward the food the age asks for, at a price that
    /// rises with scarcity toward the dearth's. Trader seed 99 on Dec 30 grew from 86 to 134 in the Industrial age while
    /// its stores fell to nothing and the age waited on "Food in store for 20 days", then sold its armoury for 8 days of
    /// grain at the dearth price. Pinned here: nothing changes before the Industrial age; it buys only toward the age's
    /// ask and from neighbours in reach; a small order against a full market pays the ordinary price and a large one
    /// against a thin market the dearth's; a town with no means or no seller still goes short; a routine top-up writes
    /// no letter and hands over nothing the town keeps back; the flag survives a save.
    /// </summary>
    [Collection("GlobalDefs")]
    public class GrainMarketTests : ContentTestBase
    {
        public GrainMarketTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
        }

        private static ThingDef Rice => DefDatabase<ThingDef>.GetNamed("RawRice");

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static void SeedForSetup(ResearchProjectDef project)
        {
            if (project.IsFinished) return;
            if (project.prerequisites != null) foreach (ResearchProjectDef p in project.prerequisites) SeedForSetup(p);
            if (project.hiddenPrerequisites != null) foreach (ResearchProjectDef p in project.hiddenPrerequisites) SeedForSetup(p);
            Find.ResearchManager.SetProjectFinishedForSetup(project);
        }

        /// <summary>History begins in the age named: every age before it is learned.</summary>
        private static void BeginIn(string era)
        {
            int order = DefDatabase<EraDef>.GetNamed(era).order;
            foreach (EraDef e in DefDatabase<EraDef>.AllDefsListForReading.Where(e => e.order < order).OrderBy(e => e.order))
            {
                foreach (ResearchProjectDef p in e.Projects) SeedForSetup(p);
            }
            Assert.Equal(era, Find.ResearchManager.CurrentEra!.defName);
            SeedForSetup(DefDatabase<ResearchProjectDef>.GetNamed("PackAnimals"));
        }

        private static CoreMap Plain() => new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);

        private static (CoreWorld World, Settlement Town) PosedWorld()
        {
            WorldGrid grid = WorldGrid.Generate(2);
            for (int i = 0; i < grid.TilesCount; i++)
            {
                grid.Tiles[i].elevation = 50f;
                grid.Tiles[i].biome = BiomeDefOf.TemperateForest;
            }
            var world = new CoreWorld(new WorldInfo { name = "Test", seedString = "market", seed = 12, subdivisionLevel = 2 }, grid);
            Find.World = world;
            Settlement town = Add(world, "Millbridge", 0, null);
            for (int i = 0; i < 5; i++) town.AddCitizen(NewHuman("Eater" + i));
            return (world, town);
        }

        private static Settlement Add(CoreWorld world, string name, int tile, Faction? faction)
        {
            var s = new Settlement(WorldObjectDefOf.Settlement, tile, faction, name, 0);
            world.worldObjects.Add(s);
            return s;
        }

        private static int Neighbour(WorldGrid grid) => grid.NeighborsOf(0).First();

        private static Settlement Granary(CoreWorld world, int tile, int rice, string name = "Barnham")
        {
            Settlement s = Add(world, name, tile, null);
            s.AddStore(Rice, rice);
            return s;
        }

        /// <summary>A town eating <paramref name="burn"/> a day with <paramref name="daysOfFood"/> put by, steady: not short,
        /// not a dearth.</summary>
        private static FoodForecast.Reading Held(float daysOfFood, float burn = 8f) =>
            new FoodForecast.Reading(burn * daysOfFood, burn, 0f, float.PositiveInfinity, hasTrend: true, stockThen: burn * daysOfFood);

        /// <summary>The same town in a dearth: nearly empty and falling.</summary>
        private static FoodForecast.Reading Dearth(float burn = 8f, float daysOfFood = 0.5f) =>
            new FoodForecast.Reading(burn * daysOfFood, burn, burn, float.PositiveInfinity, hasTrend: true, stockThen: burn * (daysOfFood + 5f));

        private static float PaidPerUnit(int silverBefore, Settlement town, GrainShipment load) =>
            (silverBefore - town.StoreCountOf(Silver)) / (float)load.Load.Sum(l => l.count);

        [Fact]
        public void Before_the_Industrial_age_a_town_with_days_in_hand_buys_nothing()
        {
            BeginIn("Medieval");
            (CoreWorld world, Settlement town) = PosedWorld();
            Granary(world, Neighbour(world.grid), 20000);
            town.AddStore(Silver, 5000);

            Assert.False(GrainPurchase.MarketAge());
            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Held(5f)));
            Assert.Equal(5000, town.StoreCountOf(Silver));
        }

        [Fact]
        public void An_Industrial_town_tops_its_stores_up_toward_the_age_s_ask_at_the_market_price_without_a_letter()
        {
            BeginIn("Industrial");
            (CoreWorld world, Settlement town) = PosedWorld();
            Settlement barn = Granary(world, Neighbour(world.grid), 200000);
            town.AddStore(Silver, 50000);
            float ask = GrainPurchase.MarketStockDays();
            Assert.True(ask > 4f, "the Industrial age asks for food in store");

            GrainShipment? load = GrainPurchase.TryOrder(town, Plain(), Held(5f));

            Assert.NotNull(load);
            Assert.True(load!.Routine);
            // Toward the ask and what the carts' journey eats, a day over, and no further.
            float travel = (load.ArrivalTick - load.OrderTick) / (float)GenDate.TicksPerDay;
            float most = ask + travel + GrainPurchaseTuning.MarketMarginDays - 5f;
            Assert.InRange(load.Nutrition / 8f, most * 0.9f, most + 0.01f);
            // A small order against a full market: under the dearth price over the same road.
            TradeRouteAccess route = TradeRouteUtility.Evaluate(world.grid, town.tile, barn.tile);
            float dearth = GrainPurchase.UnitPrice(Rice, route.PriceMultiplier * TradeTrust.BuyPriceFactor(TradeTrust.TierBetween(town.faction, barn.faction)));
            Assert.True(PaidPerUnit(50000, town, load) < 0.8f * dearth, "a routine buy paid near the dearth price");
            Assert.Empty(Find.LetterStack.LettersListForReading);

            Find.TickManager.DebugSetTicksGame(load.ArrivalTick);
            Assert.Equal(1, GrainPurchase.DeliverAndPrune());
            Assert.Empty(Find.LetterStack.LettersListForReading);
        }

        [Fact]
        public void A_town_holding_the_age_s_ask_and_the_carts_journey_over_buys_nothing()
        {
            BeginIn("Industrial");
            (CoreWorld world, Settlement town) = PosedWorld();
            Granary(world, Neighbour(world.grid), 200000);
            town.AddStore(Silver, 50000);

            // A neighbour next door: the carts take a day or two, so a season over the ask is well past the reorder point.
            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Held(GrainPurchase.MarketStockDays() + GenDate.DaysPerQuadrum)));
            Assert.Equal(50000, town.StoreCountOf(Silver));
        }

        [Fact]
        public void The_price_rises_with_scarcity_to_the_dearth_price()
        {
            Assert.Equal(1f, GrainPurchase.MarketPremium(0f, 1000f), 3);
            Assert.True(GrainPurchase.MarketPremium(100f, 1000f) < GrainPurchase.MarketPremium(500f, 1000f));
            Assert.Equal(GrainPurchaseTuning.DearthPriceFactor, GrainPurchase.MarketPremium(1000f, 1000f), 3);
            Assert.Equal(GrainPurchaseTuning.DearthPriceFactor, GrainPurchase.MarketPremium(5000f, 1000f), 3);
            Assert.Equal(GrainPurchaseTuning.DearthPriceFactor, GrainPurchase.MarketPremium(10f, 0f), 3);

            // In play: the same order from a thin market costs more a unit than from a full one.
            BeginIn("Industrial");
            (CoreWorld world, Settlement town) = PosedWorld();
            Granary(world, Neighbour(world.grid), 200000);
            town.AddStore(Silver, 50000);
            GrainShipment full = GrainPurchase.TryOrder(town, Plain(), Held(5f))!;
            float perUnitFull = PaidPerUnit(50000, town, full);

            (CoreWorld world2, Settlement town2) = PosedWorld();
            Granary(world2, Neighbour(world2.grid), 2000);
            town2.AddStore(Silver, 50000);
            GrainShipment thin = GrainPurchase.TryOrder(town2, Plain(), Held(5f))!;
            Assert.True(PaidPerUnit(50000, town2, thin) > perUnitFull, "scarcity did not raise the price");
        }

        [Fact]
        public void A_town_with_no_means_or_no_seller_still_runs_short()
        {
            BeginIn("Industrial");
            (CoreWorld world, Settlement poor) = PosedWorld();
            Granary(world, Neighbour(world.grid), 200000);
            Assert.Null(GrainPurchase.TryOrder(poor, Plain(), Held(2f)));

            (CoreWorld _, Settlement alone) = PosedWorld();
            alone.AddStore(Silver, 50000);
            Assert.Null(GrainPurchase.TryOrder(alone, Plain(), Held(2f)));
            Assert.Equal(50000, alone.StoreCountOf(Silver));
        }

        [Fact]
        public void A_dearth_in_the_Industrial_age_is_still_news()
        {
            BeginIn("Industrial");
            (CoreWorld world, Settlement town) = PosedWorld();
            Granary(world, Neighbour(world.grid), 200000);
            town.AddStore(Silver, 50000);

            GrainShipment? load = GrainPurchase.TryOrder(town, Plain(), Dearth());

            Assert.NotNull(load);
            Assert.False(load!.Routine);
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label.StartsWith("Grain bought", System.StringComparison.Ordinal));
        }

        [Fact]
        public void A_later_age_with_no_food_ask_keeps_the_stock_the_Industrial_age_asked_for()
        {
            BeginIn("Industrial");
            float industrial = GrainPurchase.MarketStockDays();
            Assert.True(industrial > TownIntake.WelcomeDays);
            BeginIn("Information");
            Assert.True(GrainPurchase.MarketAge());
            Assert.Equal(industrial, GrainPurchase.MarketStockDays());
        }

        [Fact]
        public void Day_by_day_the_top_ups_bring_the_stores_to_the_age_s_ask()
        {
            BeginIn("Industrial");
            (CoreWorld world, Settlement town) = PosedWorld();
            Granary(world, Neighbour(world.grid), 500000);
            town.AddStore(Silver, 100000);
            town.AddStore(Rice, (int)(8f * 5f / Rice.ingestible!.nutrition));
            float ask = GrainPurchase.MarketStockDays();
            CoreMap map = Plain();
            int firstIn = -1;
            float lowestAfter = float.MaxValue;
            for (int day = 1; day <= 40; day++)
            {
                Find.TickManager.DebugSetTicksGame(day * GenDate.TicksPerDay);
                if (GrainPurchase.DeliverAndPrune() > 0 && firstIn < 0) firstIn = day;
                float days = SettlementLarder.StoredNutrition(town) / 8f;
                if (firstIn >= 0) lowestAfter = System.Math.Min(lowestAfter, days);
                GrainPurchase.TryOrder(town, map, Held(days));
                town.AddStore(Rice, -(int)System.Math.Ceiling(8f / Rice.ingestible!.nutrition));   // a day's eating
            }

            Assert.True(firstIn > 0, "no load came in");
            Assert.True(lowestAfter >= ask, "the stores fell to " + lowestAfter + " days after the first load, under the " + ask + " asked");
            Assert.True(lowestAfter < ask + 15f, "bought far past the ask: " + lowestAfter);
        }

        [Fact]
        public void A_routine_top_up_pays_with_trade_goods_and_never_sells_the_armoury()
        {
            BeginIn("Industrial");
            (CoreWorld world, Settlement town) = PosedWorld();
            Granary(world, Neighbour(world.grid), 200000);
            ThingDef bow = DefDatabase<ThingDef>.GetNamed("Bow_Great");
            ThingDef cloth = DefDatabase<ThingDef>.GetNamed("Cloth");
            town.AddStore(bow, 40);

            // Arms alone buy nothing at the market.
            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Held(5f)));
            Assert.Equal(40, town.StoreCountOf(bow));

            // What its works make does.
            town.AddStore(cloth, 2000);
            GrainShipment? load = GrainPurchase.TryOrder(town, Plain(), Held(5f));
            Assert.NotNull(load);
            Assert.True(load!.Routine);
            Assert.True(town.StoreCountOf(cloth) < 2000, "paid nothing in cloth");
            Assert.Equal(40, town.StoreCountOf(bow));
        }

        [Fact]
        public void A_routine_top_up_never_pays_with_the_stock_of_the_town_s_works()
        {
            // An industrial town bought its bread with its wares and kept its iron, steel, ore, coal and wood for the mills:
            // paid for in steel, the trader and builder towns (seed 99, Dec 30) waited a month for their first generator.
            BeginIn("Industrial");
            ThingDef steel = DefDatabase<ThingDef>.GetNamed("Steel");
            ThingDef iron = DefDatabase<ThingDef>.GetNamed("Iron");
            ThingDef ore = DefDatabase<ThingDef>.GetNamed("IronOre");
            ThingDef cloth = DefDatabase<ThingDef>.GetNamed("Cloth");
            (CoreWorld world, Settlement town) = PosedWorld();
            Granary(world, Neighbour(world.grid), 200000);
            town.AddStore(steel, 3000);
            town.AddStore(iron, 3000);
            town.AddStore(ore, 3000);
            ThingDef wood = DefDatabase<ThingDef>.GetNamed("WoodLog");
            town.AddStore(wood, 3000);

            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Held(5f)));

            town.AddStore(cloth, 2000);
            Assert.NotNull(GrainPurchase.TryOrder(town, Plain(), Held(5f)));
            Assert.True(town.StoreCountOf(cloth) < 2000, "paid nothing in cloth");
            Assert.Equal(3000, town.StoreCountOf(steel));
            Assert.Equal(3000, town.StoreCountOf(iron));
            Assert.Equal(3000, town.StoreCountOf(ore));
            Assert.Equal(3000, town.StoreCountOf(wood));
        }

        [Fact]
        public void A_building_site_s_need_is_what_its_blueprint_still_wants()
        {
            ThingDef steel = DefDatabase<ThingDef>.GetNamed("Steel");
            CoreMap map = Plain();
            Assert.Empty(SettlementStockInitiative.ConstructionMaterialsStillNeeded(map));
            var bp = (SimWorld.Building.Blueprint)ThingMaker.MakeThing(SimWorld.Building.GenConstruct.BlueprintDefFor(SimWorld.Building.ConstructionThingDefOf.Bed)!);
            bp.stuffToUse = steel;
            GenSpawn.Spawn(bp, new SimWorld.Map.IntVec3(10, 0, 10), map);
            int need = bp.TotalMaterialCost().Where(c => c.thingDef == steel).Sum(c => c.count);
            Assert.True(need > 0);
            Assert.Equal(need, SettlementStockInitiative.ConstructionMaterialsStillNeeded(map)[steel]);
        }

        [Fact]
        public void A_town_whose_stores_are_rising_on_their_own_buys_nothing()
        {
            BeginIn("Industrial");
            (CoreWorld world, Settlement town) = PosedWorld();
            Granary(world, Neighbour(world.grid), 200000);
            town.AddStore(Silver, 50000);
            var rising = new FoodForecast.Reading(8f * 6f, 8f, 0f, float.PositiveInfinity, hasTrend: true, stockThen: 8f * 4f);

            Assert.Null(GrainPurchase.TryOrder(town, Plain(), rising));
            Assert.Equal(50000, town.StoreCountOf(Silver));
        }

        [Fact]
        public void Grain_the_carts_brought_in_is_not_the_stores_rising_on_their_own()
        {
            BeginIn("Industrial");
            (CoreWorld world, Settlement town) = PosedWorld();
            Settlement barn = Granary(world, Neighbour(world.grid), 200000);
            town.AddStore(Silver, 50000);
            // Delivered yesterday: 10 days of eating. The stores read rising only because of it.
            Find.TickManager.DebugSetTicksGame(10 * GenDate.TicksPerDay);
            var load = new GrainShipment(GrainWorldObjectDefOf.GrainShipment, town.tile, null, barn,
                8 * GenDate.TicksPerDay, 9 * GenDate.TicksPerDay, 0, 0f) { Routine = true };
            load.AddFood(Rice, (int)(80f / Rice.ingestible!.nutrition));
            world.worldObjects.Add(load);
            Find.TickManager.DebugSetTicksGame(9 * GenDate.TicksPerDay);
            Assert.Equal(1, GrainPurchase.DeliverAndPrune());
            Find.TickManager.DebugSetTicksGame(10 * GenDate.TicksPerDay);
            var afterDelivery = new FoodForecast.Reading(8f * 14f, 8f, 0f, float.PositiveInfinity, hasTrend: true, stockThen: 8f * 8f);

            Assert.NotNull(GrainPurchase.TryOrder(town, Plain(), afterDelivery));
        }

        [Fact]
        public void A_town_on_a_trickle_with_under_three_days_still_buys()
        {
            BeginIn("Industrial");
            (CoreWorld world, Settlement town) = PosedWorld();
            Granary(world, Neighbour(world.grid), 200000);
            town.AddStore(Silver, 50000);
            var trickle = new FoodForecast.Reading(8f * 2f, 8f, 0f, float.PositiveInfinity, hasTrend: true, stockThen: 8f * 1.8f);

            Assert.False(GrainPurchase.Wants(trickle), "not a dearth: the stores are not falling");
            Assert.NotNull(GrainPurchase.TryOrder(town, Plain(), trickle));
        }

        [Fact]
        public void In_a_dearth_a_town_sells_what_it_must()
        {
            BeginIn("Industrial");
            (CoreWorld world, Settlement town) = PosedWorld();
            Granary(world, Neighbour(world.grid), 200000);
            ThingDef bow = DefDatabase<ThingDef>.GetNamed("Bow_Great");
            town.AddStore(bow, 40);

            Assert.NotNull(GrainPurchase.TryOrder(town, Plain(), Dearth()));
            Assert.True(town.StoreCountOf(bow) < 40);
        }

        [Fact]
        public void A_routine_top_up_does_not_buy_from_the_town_s_own_people()
        {
            BeginIn("Industrial");
            WorldGrid grid = WorldGrid.Generate(2);
            for (int i = 0; i < grid.TilesCount; i++)
            {
                grid.Tiles[i].elevation = 50f;
                grid.Tiles[i].biome = BiomeDefOf.TemperateForest;
            }
            var world = new CoreWorld(new WorldInfo { name = "Test", seedString = "market", seed = 12, subdivisionLevel = 2 }, grid);
            Find.World = world;
            var people = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Ours", "F_Ours");
            Settlement town = Add(world, "Millbridge", 0, people);
            for (int i = 0; i < 5; i++) town.AddCitizen(NewHuman("Eater" + i));
            Settlement sister = Add(world, "Sisterton", Neighbour(grid), people);
            sister.AddStore(Rice, 200000);
            town.AddStore(Silver, 50000);
            Assert.True(GrainPurchase.SpareForSale(sister) > 0f, "the sister town has grain to spare");

            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Held(5f)));
            Assert.Equal(200000, sister.StoreCountOf(Rice));
        }

        [Fact]
        public void A_market_town_keeps_its_stock_back_from_selling()
        {
            BeginIn("Medieval");
            (CoreWorld _, Settlement town) = PosedWorld();
            CoreMap map = Plain();
            Assert.Equal(10f, GrainPurchase.MarketReserve(town, map, 10f));

            BeginIn("Industrial");
            float burn = HuntingInitiativeBurn(town, map);
            Assert.True(burn > 0f);
            Assert.Equal(burn * GrainPurchase.MarketStockDays(), GrainPurchase.MarketReserve(town, map, 10f), 3);
            Assert.Equal(1e9f, GrainPurchase.MarketReserve(town, map, 1e9f));
        }

        [Fact]
        public void A_market_town_pays_for_ore_out_of_the_food_it_would_not_give_away()
        {
            // The works come before the larder's top: food over the usual reserve still buys ore in a market age, and
            // the market refills the stock. Holding the whole stock back left the town short of iron ore and its first
            // generator a month late (4-seed arc and play styles, Dec 30).
            BeginIn("Industrial");
            (CoreWorld _, Settlement town) = PosedWorld();
            CoreMap map = Plain();
            float usual = MetalImport.FoodReserve(town, map);
            float stock = GrainPurchase.MarketReserve(town, map, usual);
            Assert.True(stock > usual + 2f * Rice.ingestible!.nutrition, "usual " + usual + ", stock " + stock);
            town.AddStore(Rice, (int)System.Math.Ceiling((usual + stock) / 2f / Rice.ingestible.nutrition));

            Assert.True(MetalImport.SpareNutrition(town, map) > 0f, "ore can be paid from food over the usual reserve");
            Assert.True(MetalImport.SpareOverStock(town, map) <= 0f, "nothing is given away from under the stock");
        }

        private static float HuntingInitiativeBurn(Settlement town, CoreMap map) =>
            SimWorld.AI.HuntingInitiative.NutritionEatenPerDay(town, map);

        [Theory]
        [InlineData(1.0f, "at the market price")]
        [InlineData(1.1f, "at the market price")]
        [InlineData(1.3f, "at a high market price")]
        [InlineData(1.5f, "at the dearth price")]
        public void A_letter_names_the_price_paid(float premium, string words)
        {
            Assert.Equal(words, GrainPurchase.PriceWords(premium));
        }

        [Fact]
        public void The_routine_flag_survives_a_save()
        {
            CoreWorld world = WorldGenerator.GenerateWorld("market-scribe", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "Market", 2, soloStart: true);
            Find.World = world;
            int[] land = Enumerable.Range(0, world.grid.TilesCount).Where(i => !world.grid.Tiles[i].WaterCovered).Take(2).ToArray();
            Settlement town = Add(world, "Millbridge", land[0], null);
            Settlement barn = Granary(world, land[1], 20000);
            var shipment = new GrainShipment(GrainWorldObjectDefOf.GrainShipment, town.tile, null, barn,
                0, 2 * GenDate.TicksPerDay, 10, 0f) { Routine = true };
            shipment.AddFood(Rice, 60);
            world.worldObjects.Add(shipment);

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);

            Assert.Empty(errors);
            Assert.True(loaded.worldObjects.OfType<GrainShipment>().Single().Routine);
        }
    }
}
