using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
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
    /// A town short of an ore buys it from a caravan standing at its gate (<see cref="CaravanOreTrade"/>, backlog
    /// 41). Measured: seed 102 waited 41 days to cast bronze because its map had no tin, no caravan carried any,
    /// and nothing but the player ever bought from a caravan.
    /// </summary>
    public class CaravanOreTradeTests : ContentTestBase
    {
        public CaravanOreTradeTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Tin => Def("Tin");

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static void Learn(string project) =>
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(project));

        /// <summary>A plain with no rock: nothing to mine and nothing to prospect.</summary>
        private static CoreMap Plain() => new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);

        /// <summary>A solo world with our town on the first dry tile.</summary>
        private static (CoreWorld World, Settlement Town, Faction Home) PosedWorld(string seed)
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                seed, 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "OreWorld", 2, soloStart: true);
            Find.World = world;
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Faction home = Find.FactionManager.OfPlayer!;
            var town = new Settlement(WorldObjectDefOf.Settlement, tile, home, "Hearth", 0);
            world.worldObjects.Add(town);
            return (world, town, home);
        }

        /// <summary>Lands a caravan of <paramref name="seller"/> (a new neutral tribe when null) at the town.</summary>
        private static TraderCaravan LandCaravan(
            CoreWorld world, Settlement town, Faction home, Faction? seller, params (string DefName, int Count)[] stock)
        {
            if (seller == null)
            {
                seller = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Tinfolk", "F_Tinfolk");
                world.factions.Add(seller);
                Find.FactionManager.Add(seller);
                home.SetRelationDirect(seller, Faction.KindFromGoodwill(0), 0);
            }
            TraderCaravan? caravan = TraderArrival.Land(
                town, DefDatabase<TraderKindDef>.GetNamed("Caravan_Tribal_OreGoods"), seller,
                stock.Select(e => (Def(e.DefName), e.Count)).ToList(), new RandomStream(4242));
            Assert.NotNull(caravan);
            return caravan!;
        }

        private static int TinShort(Settlement town) =>
            ProspectingInitiative.OreShortfalls(town, Plain(), MetalImportTuning.LoadBatches).Single(s => s.Ore == Tin).Short;

        [Fact]
        public void A_town_short_of_tin_buys_it_from_a_caravan_at_its_gate_and_pays_in_silver()
        {
            (CoreWorld world, Settlement town, Faction home) = PosedWorld("caravan-tin");
            Learn("Bronze");
            town.AddStore(Silver, 2000);
            int wanted = TinShort(town);
            TraderCaravan caravan = LandCaravan(world, town, home, null, ("Tin", wanted + 10), ("Silver", 300));

            (ThingDef Ore, int Count)? bought = CaravanOreTrade.TryBuy(town, Plain(), caravan);

            Assert.NotNull(bought);
            Assert.Same(Tin, bought!.Value.Ore);
            // A load and no more: the shortfall, not the caravan's whole pack.
            Assert.Equal(wanted, bought.Value.Count);
            Assert.Equal(wanted, town.StoreCountOf(Tin));
            Assert.Equal(10, caravan.StockOf(Tin));
            // Paid at no less than the plain buy price, and the silver went into the caravan's purse.
            int paid = 2000 - town.StoreCountOf(Silver);
            Assert.True(paid >= wanted * TradeUtility.GetPricePlayerBuy(Tin) * 0.5f, "paid " + paid);
            Assert.Equal(300 + paid, caravan.StockOf(Silver));

            // Stocked now: it buys no more from the same caravan.
            Assert.Null(CaravanOreTrade.TryBuy(town, Plain(), caravan));
        }

        [Fact]
        public void With_no_silver_the_town_barters_surplus_food_and_keeps_its_reserve()
        {
            (CoreWorld world, Settlement town, Faction home) = PosedWorld("caravan-barter");
            Learn("Bronze");
            ThingDef rice = Def("RawRice");
            town.AddStatisticalPeople(20);
            float reserve = MetalImport.FoodReserve(town);
            int riceHeld = (int)((reserve + 2000f) / rice.ingestible!.nutrition);
            town.AddStore(rice, riceHeld);
            TraderCaravan caravan = LandCaravan(world, town, home, null, ("Tin", 40), ("Silver", 2000));

            (ThingDef Ore, int Count)? bought = CaravanOreTrade.TryBuy(town, Plain(), caravan);

            Assert.NotNull(bought);
            Assert.True(bought!.Value.Count > 0);
            Assert.True(town.StoreCountOf(rice) < riceHeld, "paid in food");
            Assert.True(caravan.StockOf(rice) > 0, "the caravan took the food");
            Assert.True(SettlementLarder.StoredNutrition(town) >= reserve - rice.ingestible.nutrition, "the reserve is kept");
        }

        [Fact]
        public void Nothing_is_bought_without_a_need_a_way_to_pay_or_a_foreign_seller()
        {
            // Knows no bronze: tin is no use to it.
            (CoreWorld w1, Settlement ignorant, Faction h1) = PosedWorld("caravan-no-need");
            ignorant.AddStore(Silver, 2000);
            TraderCaravan c1 = LandCaravan(w1, ignorant, h1, null, ("Tin", 40));
            Assert.Null(CaravanOreTrade.TryBuy(ignorant, Plain(), c1));
            Assert.Equal(2000, ignorant.StoreCountOf(Silver));

            // Knows bronze, has no silver and no food beyond its reserve.
            Learn("Bronze");
            (CoreWorld w2, Settlement poor, Faction h2) = PosedWorld("caravan-poor");
            poor.AddStatisticalPeople(20);
            TraderCaravan c2 = LandCaravan(w2, poor, h2, null, ("Tin", 40));
            Assert.Null(CaravanOreTrade.TryBuy(poor, Plain(), c2));
            Assert.Equal(40, c2.StockOf(Tin));

            // Its own people's caravan is not a seller.
            (CoreWorld w3, Settlement own, Faction h3) = PosedWorld("caravan-own");
            own.AddStore(Silver, 2000);
            TraderCaravan c3 = LandCaravan(w3, own, h3, h3, ("Tin", 40));
            Assert.Null(CaravanOreTrade.TryBuy(own, Plain(), c3));
            Assert.Equal(0, own.StoreCountOf(Tin));
        }

        [Fact]
        public void The_civilizations_that_send_caravans_include_ore_traders_that_carry_tin()
        {
            foreach (string faction in new[] { "TribalCivilization", "OutlanderCivilization" })
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamed(faction);
                Assert.Contains(def.caravanTraderKinds!, k => k.defName.EndsWith("_OreGoods"));
            }
            TraderKindDef tribal = DefDatabase<TraderKindDef>.GetNamed("Caravan_Tribal_OreGoods");
            var rand = new RandomStream(7);
            for (int i = 0; i < 20; i++)
            {
                List<(ThingDef def, int count)> stock = tribal.GenerateStock(rand);
                Assert.Contains(stock, s => s.def == Tin && s.count > 0);
            }
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_bought_tin_and_the_caravans_lighter_pack()
        {
            (CoreWorld world, Settlement town, Faction home) = PosedWorld("caravan-scribe");
            Learn("Bronze");
            town.AddStore(Silver, 2000);
            TraderCaravan caravan = LandCaravan(world, town, home, null, ("Tin", 40));
            (ThingDef Ore, int Count)? bought = CaravanOreTrade.TryBuy(town, Plain(), caravan);
            Assert.NotNull(bought);

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            Settlement loadedTown = loaded.Settlements.Single(s => s.name == "Hearth");
            TraderCaravan loadedCaravan = loaded.worldObjects.OfType<TraderCaravan>().Single();
            Assert.Equal(bought!.Value.Count, loadedTown.StoreCountOf(Tin));
            Assert.Equal(40 - bought.Value.Count, loadedCaravan.StockOf(Tin));
        }
    }
}
