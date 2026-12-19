using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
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
    /// Backlog 122: a town in dearth with silver sends to its neighbours for grain (<see cref="GrainPurchase"/>).
    /// The Dec 12 soak had a militarist town on seed 99 at no food from day 250 with 702 silver, and a trader town
    /// with 3,000, and nothing let either spend it on bread. Pinned here: it costs silver (more than an ordinary
    /// buy), takes the carts' journey, is limited by what the neighbour can spare and the buyer can pay, never
    /// comes from a neighbour at war, and survives a save.
    /// </summary>
    [Collection("GlobalDefs")]
    public class GrainPurchaseTests : ContentTestBase
    {
        public GrainPurchaseTests(CoreContentFixture content) : base(content)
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
            var world = new CoreWorld(new WorldInfo { name = "Test", seedString = "grain", seed = 12, subdivisionLevel = 2 }, grid);
            Find.World = world;
            Settlement town = Add(world, "Hungerford", 0, null);
            for (int i = 0; i < 5; i++) town.AddCitizen(NewHuman("Eater" + i));
            return (world, town);
        }

        private static Settlement Add(CoreWorld world, string name, int tile, Faction? faction)
        {
            var s = new Settlement(WorldObjectDefOf.Settlement, tile, faction, name, 0);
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

        /// <summary>A town that eats <paramref name="burn"/> a day, with <paramref name="daysOfFood"/> in store and
        /// falling: the forecast's reading of a dearth.</summary>
        private static FoodForecast.Reading Dearth(float burn = 8f, float daysOfFood = 0.5f) =>
            new FoodForecast.Reading(burn * daysOfFood, burn, burn, float.PositiveInfinity, hasTrend: true, stockThen: burn * (daysOfFood + 5f));

        /// <summary>A neighbour with nobody to feed and <paramref name="rice"/> rice in its barns: all of it spare.</summary>
        private static Settlement Granary(CoreWorld world, int tile, int rice, string name = "Barnham")
        {
            Settlement s = Add(world, name, tile, null);
            s.AddStore(Rice, rice);
            return s;
        }

        private static void Day(float day) => Find.TickManager.DebugSetTicksGame((int)(day * GenDate.TicksPerDay));

        private static float StoredNutrition(Settlement s) => SettlementLarder.StoredNutrition(s);

        [Fact]
        public void A_town_in_dearth_buys_grain_from_a_neighbour_pays_silver_at_a_dearth_price_and_waits_for_the_carts()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            int far = TileHopsAway(world.grid, 0, 3);
            Settlement barn = Granary(world, far, 20000);
            town.AddStore(Silver, 3000);
            Day(10);

            GrainShipment? sent = GrainPurchase.TryOrder(town, Plain(), Dearth());

            Assert.NotNull(sent);
            // Paid at once, to the seller, and the grain left the seller's barns.
            int paid = 3000 - town.StoreCountOf(Silver);
            Assert.True(paid > 0);
            Assert.Equal(paid, barn.StoreCountOf(Silver));
            int units = sent!.Load.Single().count;
            Assert.Equal(20000 - units, barn.StoreCountOf(Rice));
            // Dearer than grain's ordinary market price over the same road would be: the dearth premium is paid
            // (GrainDearthPriceTests pins that a passing trader's markup is not paid on top of it).
            TradeRouteAccess route = TradeRouteUtility.Evaluate(world.grid, town.tile, barn.tile);
            Assert.True(paid > 1.2f * units * TradeUtility.BaseMarketValue(Rice) * route.PriceMultiplier,
                "paid " + paid + " for " + units + ": no dearer than the ordinary market price");
            // Not here yet: nothing in the buyer's stores until the carts come.
            Assert.Equal(0f, StoredNutrition(town));
            Assert.True(sent.ArrivalTick - sent.OrderTick >= GenDate.TicksPerDay, "the carts take at least a day");

            // One load on the road at a time.
            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Dearth()));

            Find.TickManager.DebugSetTicksGame(sent.ArrivalTick - 1);
            Assert.Equal(0, GrainPurchase.DeliverAndPrune());
            Assert.Equal(0f, StoredNutrition(town));
            Find.TickManager.DebugSetTicksGame(sent.ArrivalTick);
            Assert.Equal(1, GrainPurchase.DeliverAndPrune());
            Assert.Equal(units, town.StoreCountOf(Rice));
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label.StartsWith("Grain arrives", System.StringComparison.Ordinal));
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label.StartsWith("Grain bought", System.StringComparison.Ordinal));
            // Delivered once only.
            Assert.Equal(0, GrainPurchase.DeliverAndPrune());
            Assert.Equal(units, town.StoreCountOf(Rice));
        }

        [Fact]
        public void A_farther_neighbour_means_a_longer_wait_and_a_dearer_load()
        {
            (CoreWorld world, Settlement near) = PosedWorld();
            Learn("PackAnimals");
            Granary(world, TileHopsAway(world.grid, 0, 2), 20000);
            near.AddStore(Silver, 1000);
            GrainShipment nearLoad = GrainPurchase.TryOrder(near, Plain(), Dearth())!;

            (CoreWorld world2, Settlement far) = PosedWorld();
            Granary(world2, TileHopsAway(world2.grid, 0, 6), 20000);
            far.AddStore(Silver, 1000);
            GrainShipment farLoad = GrainPurchase.TryOrder(far, Plain(), Dearth())!;

            Assert.True(farLoad.ArrivalTick - farLoad.OrderTick > nearLoad.ArrivalTick - nearLoad.OrderTick);
            Assert.True(farLoad.Nutrition < nearLoad.Nutrition, "the same silver buys less over a longer road");
        }

        [Fact]
        public void The_load_is_cut_by_what_the_buyer_can_pay_and_what_the_neighbour_can_spare()
        {
            (CoreWorld world, Settlement poor) = PosedWorld();
            Learn("PackAnimals");
            Settlement barn = Granary(world, TileHopsAway(world.grid, 0, 2), 20000);
            poor.AddStore(Silver, 400);
            GrainShipment? bought = GrainPurchase.TryOrder(poor, Plain(), Dearth(burn: 4f));
            Assert.NotNull(bought);
            Assert.True(poor.StoreCountOf(Silver) < GrainPurchase.UnitPrice(Rice, TradeRouteUtility.Evaluate(world.grid, 0, barn.tile).PriceMultiplier) + 1f,
                "a poor town spends what it has");
            Assert.True(bought!.Nutrition < 4f * GrainPurchaseTuning.LoadDays, "the silver did not stretch to a season");

            (CoreWorld world2, Settlement rich) = PosedWorld();
            Settlement small = Granary(world2, TileHopsAway(world2.grid, 0, 2), 200);   // 10 nutrition spare
            rich.AddStore(Silver, 100000);
            GrainShipment? little = GrainPurchase.TryOrder(rich, Plain(), Dearth(burn: 4f));
            Assert.NotNull(little);
            Assert.True(little!.Nutrition <= 10f + 0.001f, "sold more than its barns held: " + little.Nutrition);
            Assert.Equal(0, small.StoreCountOf(Rice));
            Assert.True(rich.StoreCountOf(Silver) > 90000, "paid only for what came");
        }

        [Fact]
        public void Nothing_is_sent_without_dearth_silver_pack_animals_or_a_neighbour_at_peace_with_grain()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            int far = TileHopsAway(world.grid, 0, 3);
            Granary(world, far, 20000);
            town.AddStore(Silver, 3000);

            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Dearth()));   // no pack animals
            Learn("PackAnimals");
            // Stores that hold, or a dip with days in hand: not a dearth.
            Assert.Null(GrainPurchase.TryOrder(town, Plain(), new FoodForecast.Reading(80f, 8f, 0f, float.PositiveInfinity, true, 80f)));
            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Dearth(daysOfFood: 6f)));
            town.SetStoreCount(Silver, 0);
            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Dearth()));   // no silver
            Assert.Contains("silver", GrainPurchase.LeverLine(town, 8f) ?? "silver");

            // A neighbour at war sells nothing, and the forecast says why.
            (CoreWorld world2, Settlement warring) = PosedWorld();
            Faction ours = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Us", "F_Us");
            Faction theirs = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Them", "F_Them");
            warring.faction = ours;
            Settlement enemyBarn = Granary(world2, TileHopsAway(world2.grid, 0, 3), 20000);
            enemyBarn.faction = theirs;
            Assert.True(ours.DeclareWar(theirs));
            warring.AddStore(Silver, 3000);
            Assert.Null(GrainPurchase.TryOrder(warring, Plain(), Dearth()));
            Assert.Equal(3000, warring.StoreCountOf(Silver));
            Assert.Contains("no neighbour at peace", GrainPurchase.LeverLine(warring, 8f));

            // A neighbour with nothing over its own needs sells nothing either.
            (CoreWorld world3, Settlement lonely) = PosedWorld();
            Add(world3, "Bare", TileHopsAway(world3.grid, 0, 3), null);
            lonely.AddStore(Silver, 3000);
            Assert.Null(GrainPurchase.TryOrder(lonely, Plain(), Dearth()));
            Assert.Equal(3000, lonely.StoreCountOf(Silver));
        }

        /// <summary>A neighbour's fields grow beyond its own eating, and it sells half of a season's surplus, once
        /// per season to all comers: never more than its land grows.</summary>
        [Fact]
        public void A_neighbour_sells_its_lands_surplus_once_a_season_and_a_drought_land_sells_none()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            BiomeDef best = DefDatabase<BiomeDef>.AllDefsListForReading.OrderByDescending(b => b.forageability).First();
            int tile = TileHopsAway(world.grid, 0, 2);
            world.grid.Tiles[tile].biome = best;
            Settlement farm = Add(world, "Fieldhome", tile, null);
            for (int i = 0; i < 10; i++) farm.AddCitizen(NewHuman("Farmer" + i));

            float surplus = GrainPurchase.SurplusForSale(farm);
            float perDay = SettlementSubsistence.NutritionPerDay(farm) - SettlementSubsistence.BurnPerDay(farm);
            Assert.True(perDay > 0f);
            Assert.True(surplus > 0f && surplus < perDay * GrainPurchaseTuning.SellingWindowDays, "sells part of its surplus, not all");

            town.AddStore(Silver, 1000000);
            GrainShipment first = GrainPurchase.TryOrder(town, Plain(), Dearth(burn: 100f))!;
            Assert.True(first.Nutrition <= surplus + 0.01f, first.Nutrition + " > " + surplus);
            Assert.Equal(0f, StoredNutrition(farm));   // nothing left its barns: it was grown for the sale

            // Delivered, and the town still starving: the same neighbour has nothing left this season.
            Find.TickManager.DebugSetTicksGame(first.ArrivalTick);
            GrainPurchase.DeliverAndPrune();
            town.SetStoreCount(Rice, 0);
            Assert.Null(GrainPurchase.TryOrder(town, Plain(), Dearth(burn: 100f)));

            // A season on, it sells again.
            Day(GrainPurchaseTuning.SellingWindowDays + 1f + first.OrderTick / (float)GenDate.TicksPerDay);
            GrainPurchase.DeliverAndPrune();
            Assert.NotNull(GrainPurchase.TryOrder(town, Plain(), Dearth(burn: 100f)));

            // Desert land feeds its own and no more.
            (CoreWorld dry, Settlement thirsty) = PosedWorld();
            int desert = TileHopsAway(dry.grid, 0, 2);
            dry.grid.Tiles[desert].biome = DefDatabase<BiomeDef>.GetNamed("ExtremeDesert");
            Settlement sand = Add(dry, "Sandholm", desert, null);
            for (int i = 0; i < 10; i++) sand.AddCitizen(NewHuman("Nomad" + i));
            Assert.Equal(0f, GrainPurchase.SurplusForSale(sand));
            thirsty.AddStore(Silver, 3000);
            Assert.Null(GrainPurchase.TryOrder(thirsty, Plain(), Dearth()));
        }

        /// <summary>The forecast's daily loop, end to end: a town at no food with silver gets grain into its stores
        /// within days, where before it sat on its silver and starved.</summary>
        [Fact]
        public void A_starving_town_with_silver_has_grain_in_its_stores_within_days()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Learn("PackAnimals");
            Granary(world, TileHopsAway(world.grid, 0, 3), 50000);
            town.AddStore(Silver, 3000);
            CoreMap map = Plain();
            int start = 50;
            for (int d = start; d < start + 20; d++)
            {
                Day(d);
                GrainPurchase.DeliverAndPrune();
                FoodForecast.Reading r = FoodForecast.RunDay(town, map);
                GrainPurchase.TryOrder(town, map, r);
            }
            Assert.True(town.StoreCountOf(Rice) > 0, "no grain came in twenty days of famine");
            Assert.True(town.StoreCountOf(Silver) < 3000);
        }

        [Fact]
        public void A_load_on_the_road_survives_a_save_and_comes_in_after_it()
        {
            CoreWorld world = WorldGenerator.GenerateWorld("grain-scribe", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "Grain", 2, soloStart: true);
            Find.World = world;
            int[] land = Enumerable.Range(0, world.grid.TilesCount).Where(i => !world.grid.Tiles[i].WaterCovered).Take(2).ToArray();
            Settlement town = Add(world, "Hungerford", land[0], null);
            Settlement barn = Granary(world, land[1], 20000);
            Day(3);
            var shipment = new GrainShipment(GrainWorldObjectDefOf.GrainShipment, town.tile, null, barn,
                Find.TickManager.TicksGame, Find.TickManager.TicksGame + 2 * GenDate.TicksPerDay, 321, 4.5f);
            shipment.AddFood(Rice, 600);
            world.worldObjects.Add(shipment);

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Find.World = loaded;

            GrainShipment back = loaded.worldObjects.OfType<GrainShipment>().Single();
            Assert.Equal(shipment.BuyerTile, back.BuyerTile);
            Assert.Equal(barn.tile, back.SupplierTile);
            Assert.Equal("Barnham", back.SupplierName);
            Assert.Equal(shipment.OrderTick, back.OrderTick);
            Assert.Equal(shipment.ArrivalTick, back.ArrivalTick);
            Assert.Equal(321, back.SilverPaid);
            Assert.Equal(4.5f, back.FromSurplus, 3);
            Assert.False(back.Delivered);
            Assert.Equal(600, back.Load.Single(l => l.def == Rice).count);

            Find.TickManager.DebugSetTicksGame(back.ArrivalTick);
            Assert.Equal(1, GrainPurchase.DeliverAndPrune());
            Settlement reloadedTown = loaded.worldObjects.OfType<Settlement>().Single(s => s.name == "Hungerford");
            Assert.Equal(600, reloadedTown.StoreCountOf(Rice));
        }
    }
}
