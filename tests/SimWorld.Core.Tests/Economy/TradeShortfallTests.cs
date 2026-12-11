using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreWorld = SimWorld.World.World;
using EconomyThingDefOf = global::SimWorld.Economy.EconomyThingDefOf;
using TraderArrival = global::SimWorld.Economy.TraderArrival;
using TraderKindDef = global::SimWorld.Economy.TraderKindDef;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// A deal too big for one side's purse is refused, and the refusal says how much that side can manage — the
    /// way a merchant short of coin answers "I can take forty of them", not just "no". The number has to be
    /// exact: offering it straight back must go through, and one more must not.
    /// </summary>
    public class TradeShortfallTests : ContentTestBase
    {
        public TradeShortfallTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Thing(string defName) => DefDatabase<ThingDef>.GetNamed(defName);

        private static readonly Regex CanPay = new Regex(@"It can pay for ([\d,]+) ");

        private static Settlement TownWithCaravan(string seed, int caravanSilver, int townSilver)
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "trade-shortfall-" + seed, 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "ShortfallWorld", 2, soloStart: true);
            Find.World = world;
            var taken = new HashSet<int>(world.worldObjects.Select(o => o.tile));
            int tile = Enumerable.Range(0, world.grid.TilesCount)
                .First(i => !world.grid.Tiles[i].WaterCovered && !taken.Contains(i));
            Faction home = Find.FactionManager.OfPlayer!;
            var town = new Settlement(WorldObjectDefOf.Settlement, tile, home, "Hearth", 0);
            world.worldObjects.Add(town);

            var seller = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Riverfolk", "F_Riverfolk");
            world.factions.Add(seller);
            Find.FactionManager.Add(seller);
            home.SetRelationDirect(seller, Faction.KindFromGoodwill(80), 80);
            Assert.NotNull(TraderArrival.Land(
                town, DefDatabase<TraderKindDef>.GetNamed("Caravan_Outlander_BulkGoods"), seller,
                new List<(ThingDef, int)> { (Thing("Steel"), 5000), (Thing("Silver"), caravanSilver) }, new RandomStream(4242)));
            town.SetStoreCount(EconomyThingDefOf.Silver, townSilver);
            town.SetStoreCount(Thing("Cloth"), 5000);
            return town;
        }

        private static int Offered(GodCommandResult refusal)
        {
            Match m = CanPay.Match(refusal.Reason ?? "");
            Assert.True(m.Success, "the refusal names a count: " + refusal.Reason);
            return int.Parse(m.Groups[1].Value, NumberStyles.AllowThousands, CultureInfo.InvariantCulture);
        }

        [Fact]
        public void A_caravan_short_of_silver_says_how_much_it_can_buy_and_that_much_goes_through()
        {
            Settlement town = TownWithCaravan("sell", caravanSilver: 300, townSilver: 0);

            GodCommandResult tooMuch = GodCommands.SellToTrader(town.tile, "Cloth", 5000);
            Assert.Equal(GodCommandOutcome.Refused, tooMuch.Outcome);
            int n = Offered(tooMuch);
            Assert.InRange(n, 1, 4999);

            Assert.Equal(GodCommandOutcome.Refused, GodCommands.SellToTrader(town.tile, "Cloth", n + 1).Outcome);
            GodCommandResult fits = GodCommands.SellToTrader(town.tile, "Cloth", n);
            Assert.Equal(GodCommandOutcome.Done, fits.Outcome);
        }

        [Fact]
        public void A_town_short_of_silver_is_told_how_much_it_can_afford_and_that_much_goes_through()
        {
            Settlement town = TownWithCaravan("buy", caravanSilver: 1000, townSilver: 250);

            GodCommandResult tooMuch = GodCommands.BuyFromTrader(town.tile, "Steel", 5000);
            Assert.Equal(GodCommandOutcome.Refused, tooMuch.Outcome);
            int n = Offered(tooMuch);
            Assert.InRange(n, 1, 4999);

            Assert.Equal(GodCommandOutcome.Refused, GodCommands.BuyFromTrader(town.tile, "Steel", n + 1).Outcome);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.BuyFromTrader(town.tile, "Steel", n).Outcome);
        }

        [Fact]
        public void A_purse_too_small_for_even_one_says_so()
        {
            Settlement town = TownWithCaravan("broke", caravanSilver: 0, townSilver: 0);

            GodCommandResult sell = GodCommands.SellToTrader(town.tile, "Cloth", 10);
            Assert.Equal(GodCommandOutcome.Refused, sell.Outcome);
            Assert.Contains("cannot pay for even one", sell.Reason);
        }
    }
}
