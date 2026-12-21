using System.Collections.Generic;
using System.Linq;

using SimWorld.Crafting;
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
    /// An ore caravan at the gate takes a town's spare logs when its silver does not cover the ore
    /// (<see cref="CaravanOreTrade.TryTrade"/>). PR 217 let the town's own ore caravans pay in timber
    /// (<see cref="TimberPayment"/>); the caravan standing at the gate still took only silver and food, so a town with
    /// hundreds of logs and no silver watched a load of copper ore leave again.
    /// </summary>
    public class CaravanOreTimberTests : ContentTestBase
    {
        public CaravanOreTimberTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Wood => StuffDefOf.WoodLog;

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static void LearnBronze() =>
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed("Bronze"));

        /// <summary>A plain with no rock and no fires or building sites, so nothing holds the woodpile back.</summary>
        private static CoreMap Plain() => new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);

        private static (CoreWorld World, Settlement Town, Faction Home) PosedWorld(string seed)
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                seed, 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "TimberWorld", 2, soloStart: true);
            Find.World = world;
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Faction home = Find.FactionManager.OfPlayer!;
            var town = new Settlement(WorldObjectDefOf.Settlement, tile, home, "Hartglen", 0);
            world.worldObjects.Add(town);
            return (world, town, home);
        }

        private static TraderCaravan LandCaravan(CoreWorld world, Settlement town, Faction home, params (string DefName, int Count)[] stock)
        {
            var seller = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Red Tribe", "F_RedTribe");
            world.factions.Add(seller);
            Find.FactionManager.Add(seller);
            home.SetRelationDirect(seller, Faction.KindFromGoodwill(0), 0);
            TraderCaravan? caravan = TraderArrival.Land(
                town, DefDatabase<TraderKindDef>.GetNamed("Caravan_Tribal_OreGoods"), seller,
                stock.Select(e => (Def(e.DefName), e.Count)).ToList(), new RandomStream(4242));
            Assert.NotNull(caravan);
            return caravan!;
        }

        [Fact]
        public void A_town_with_no_silver_pays_for_copper_ore_in_spare_logs()
        {
            (CoreWorld world, Settlement town, Faction home) = PosedWorld("gate-timber");
            LearnBronze();
            town.AddStore(Wood, 600);
            CoreMap map = Plain();
            int spare = TimberPayment.Spare(town, map);
            TraderCaravan caravan = LandCaravan(world, town, home, ("CopperOre", 100), ("Silver", 300));

            CaravanOreTrade.Purchase? bought = CaravanOreTrade.TryTrade(town, map, caravan);

            Assert.NotNull(bought);
            Assert.Same(Def("CopperOre"), bought!.Ore);
            Assert.True(bought.Count > 0);
            Assert.Equal(bought.Count, town.StoreCountOf(Def("CopperOre")));
            // Paid in logs, from the spare and no more than the caravan's pack has room for.
            Assert.True(bought.Logs > 0, "paid in logs");
            Assert.True(bought.Logs <= spare, "only spare logs");
            Assert.True(CaravanOreTrade.Carried(caravan) <= CaravanOreTrade.PackCapacity(caravan.TraderKind),
                "the caravan leaves no heavier than its pack: " + CaravanOreTrade.Carried(caravan));
            Assert.Equal(600 - bought.Logs, town.StoreCountOf(Wood));
            Assert.Equal(bought.Logs, caravan.StockOf(Wood));
            // No silver was spent; at most the caravan paid back change on the last log.
            Assert.True(bought.SilverPaid <= 0, "silver paid " + bought.SilverPaid);
            Assert.Equal(-bought.SilverPaid, town.StoreCountOf(Silver));
            Assert.Empty(bought.Food);
        }

        [Fact]
        public void A_full_pack_takes_no_logs_and_a_light_one_does()
        {
            // A caravan loaded to its pack (tin and cloth) frees only the tin's room, and a log fetches less than a
            // unit of tin costs: the logs alone cannot pay for any.
            (CoreWorld w0, Settlement poor, Faction h0) = PosedWorld("gate-full-pack");
            LearnBronze();
            poor.AddStore(Wood, 1000);
            TraderCaravan full = LandCaravan(w0, poor, h0, ("Tin", 30), ("Cloth", 140));
            Assert.Equal(CaravanOreTrade.PackCapacity(full.TraderKind), CaravanOreTrade.Carried(full));
            Assert.Null(CaravanOreTrade.TryTrade(poor, Plain(), full));
            Assert.Equal(1000, poor.StoreCountOf(Wood));
            Assert.Equal(30, full.StockOf(Def("Tin")));

            // The same tin on a caravan with room to spare: the logs pay for it.
            (CoreWorld w1, Settlement town, Faction h1) = PosedWorld("gate-light-pack");
            town.AddStore(Wood, 1000);
            TraderCaravan light = LandCaravan(w1, town, h1, ("Tin", 30));
            CaravanOreTrade.Purchase? bought = CaravanOreTrade.TryTrade(town, Plain(), light);
            Assert.NotNull(bought);
            Assert.Same(Def("Tin"), bought!.Ore);
            Assert.True(bought.Logs > 0);
            Assert.Equal(1000 - bought.Logs, town.StoreCountOf(Wood));
            Assert.True(CaravanOreTrade.Carried(light) <= CaravanOreTrade.PackCapacity(light.TraderKind));
        }

        [Fact]
        public void On_a_full_pack_logs_stretch_a_little_silver_no_further_than_the_room_the_tin_frees()
        {
            (CoreWorld w1, Settlement coinOnly, Faction h1) = PosedWorld("gate-tin-coin");
            LearnBronze();
            coinOnly.AddStore(Silver, 12);
            TraderCaravan c1 = LandCaravan(w1, coinOnly, h1, ("Tin", 30), ("Cloth", 140));
            int withCoin = CaravanOreTrade.TryTrade(coinOnly, Plain(), c1)?.Count ?? 0;

            (CoreWorld w2, Settlement both, Faction h2) = PosedWorld("gate-tin-coin-logs");
            both.AddStore(Silver, 12);
            both.AddStore(Wood, 1000);
            TraderCaravan c2 = LandCaravan(w2, both, h2, ("Tin", 30), ("Cloth", 140));
            CaravanOreTrade.Purchase? stretched = CaravanOreTrade.TryTrade(both, Plain(), c2);

            Assert.NotNull(stretched);
            Assert.True(stretched!.Count > withCoin, withCoin + " tin on silver alone, " + stretched.Count + " with logs");
            Assert.True(stretched.Logs > 0);
            Assert.True(stretched.Logs <= stretched.Count, stretched.Logs + " logs for " + stretched.Count + " tin");
        }

        [Fact]
        public void No_caravan_sets_out_with_more_than_its_pack()
        {
            var rand = new RandomStream(11);
            foreach (TraderKindDef kind in DefDatabase<TraderKindDef>.AllDefsListForReading)
            {
                int pack = CaravanOreTrade.PackCapacity(kind);
                for (int i = 0; i < 20; i++)
                {
                    int carried = kind.GenerateStock(rand).Where(e => e.def != Silver).Sum(e => e.count);
                    Assert.True(carried <= pack, kind.defName + " set out with " + carried + " over a pack of " + pack);
                }
                if (kind.defName.EndsWith("_OreGoods")) Assert.True(pack > 0, kind.defName);
            }
        }

        [Fact]
        public void Silver_that_covers_the_ore_leaves_the_woodpile_alone()
        {
            (CoreWorld world, Settlement town, Faction home) = PosedWorld("gate-rich");
            LearnBronze();
            town.AddStore(Silver, 2000);
            town.AddStore(Wood, 600);
            TraderCaravan caravan = LandCaravan(world, town, home, ("CopperOre", 100));

            CaravanOreTrade.Purchase? bought = CaravanOreTrade.TryTrade(town, Plain(), caravan);

            Assert.NotNull(bought);
            Assert.Equal(0, bought!.Logs);
            Assert.Equal(600, town.StoreCountOf(Wood));
            Assert.Equal(0, caravan.StockOf(Wood));
            Assert.True(bought.SilverPaid > 0);
        }

        /// <summary>A caravan the town buys from hour after hour is one line a day, its counts and payments summed
        /// (round 6 review, hands-off seed 101: fourteen "bought 1 tin" lines on days 181 and 182).</summary>
        [Fact]
        public void A_day_of_purchases_from_one_caravan_is_one_chronicle_line()
        {
            (CoreWorld world, Settlement town, Faction home) = PosedWorld("gate-fold");
            TraderCaravan caravan = LandCaravan(world, town, home, ("CopperOre", 100));
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            ThingDef ore = Def("CopperOre");
            ThingDef meal = Def("MealSimple");
            int Lines() => Find.Storyteller.Chronicle.Count(e => (e.incidentDefName ?? "").StartsWith("Trade at the gate: ", System.StringComparison.Ordinal));

            Find.TickManager.DebugSetTicksGame(10 * GenDate.TicksPerDay + GenDate.TicksPerHour);
            CaravanTradeLine.Record(town, caravan, new CaravanOreTrade.Purchase(ore, 1, 0, new[] { (meal, 4) }, 0));
            Find.TickManager.DebugSetTicksGame(10 * GenDate.TicksPerDay + 2 * GenDate.TicksPerHour);
            CaravanTradeLine.Record(town, caravan, new CaravanOreTrade.Purchase(ore, 2, 3, new[] { (meal, 7) }, 0));

            Assert.Equal(1, Lines());
            string line = Find.Storyteller.Chronicle.Last().incidentDefName;
            Assert.Contains("bought 3 " + ore.label, line);
            Assert.Contains("3 silver", line);
            Assert.Contains("11 " + meal.label, line);

            Find.TickManager.DebugSetTicksGame(11 * GenDate.TicksPerDay + GenDate.TicksPerHour);
            CaravanTradeLine.Record(town, caravan, new CaravanOreTrade.Purchase(ore, 1, 0, new[] { (meal, 4) }, 0));
            Assert.Equal(2, Lines());
        }

        [Fact]
        public void The_chronicle_line_names_every_good_the_ore_was_paid_with()
        {
            (CoreWorld world, Settlement town, Faction home) = PosedWorld("gate-line");
            LearnBronze();
            town.AddStore(Silver, 5);
            town.AddStore(Wood, 600);
            TraderCaravan caravan = LandCaravan(world, town, home, ("CopperOre", 100));

            CaravanOreTrade.Purchase? bought = CaravanOreTrade.TryTrade(town, Plain(), caravan);
            Assert.NotNull(bought);
            string line = bought!.Describe(town, caravan);

            Assert.StartsWith("Trade at the gate: Hartglen bought " + bought.Count + " " + Def("CopperOre").label, line);
            Assert.Contains("Red Tribe's caravan", line);
            Assert.Contains(bought.Logs + " " + Wood.label, line);
            if (bought.SilverPaid > 0) Assert.Contains(bought.SilverPaid + " silver", line);
            else if (bought.SilverPaid < 0) Assert.Contains("taking " + (-bought.SilverPaid) + " silver back", line);
            Assert.DoesNotContain("WoodLog", line);

            // Silver alone: the line says silver and no wood.
            var coinOnly = new CaravanOreTrade.Purchase(Def("CopperOre"), 10, 9, new List<(ThingDef, int)>(), 0);
            string coin = coinOnly.Describe(town, caravan);
            Assert.EndsWith("paying 9 silver.", coin);
            Assert.DoesNotContain(Wood.label!, coin);
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_logs_the_caravan_took()
        {
            (CoreWorld world, Settlement town, Faction home) = PosedWorld("gate-scribe");
            LearnBronze();
            town.AddStore(Wood, 600);
            TraderCaravan caravan = LandCaravan(world, town, home, ("CopperOre", 100));
            CaravanOreTrade.Purchase? bought = CaravanOreTrade.TryTrade(town, Plain(), caravan);
            Assert.NotNull(bought);
            Assert.True(bought!.Logs > 0);

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            Settlement loadedTown = loaded.Settlements.Single(s => s.name == "Hartglen");
            TraderCaravan loadedCaravan = loaded.worldObjects.OfType<TraderCaravan>().Single();
            Assert.Equal(600 - bought.Logs, loadedTown.StoreCountOf(Wood));
            Assert.Equal(bought.Logs, loadedCaravan.StockOf(Wood));
            Assert.Equal(bought.Count, loadedTown.StoreCountOf(Def("CopperOre")));
        }
    }
}
