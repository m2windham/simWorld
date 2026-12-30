using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Research;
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
            // Toward the ask, not past it: the 5 days held plus the load make the age's days.
            Assert.InRange(load.Nutrition / 8f, (ask - 5f) * 0.9f, ask - 5f + 0.01f);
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
        public void A_town_holding_what_the_age_asks_buys_nothing()
        {
            BeginIn("Industrial");
            (CoreWorld world, Settlement town) = PosedWorld();
            Granary(world, Neighbour(world.grid), 200000);
            town.AddStore(Silver, 50000);

            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Held(GrainPurchase.MarketStockDays())));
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
        public void An_age_with_no_food_ask_keeps_the_larder_every_town_wants()
        {
            BeginIn("Information");
            Assert.True(GrainPurchase.MarketAge());
            Assert.Equal(TownIntake.WelcomeDays, GrainPurchase.MarketStockDays());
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
