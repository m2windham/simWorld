using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;
using IntVec3 = SimWorld.Map.IntVec3;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// Bronze lane: a town with no silver and no food to spare pays for ore in the timber it holds beyond what its
    /// woodpile is kept for (<see cref="TimberPayment"/>). Measured: seed 102's builder town bought nothing at its
    /// day-120 and day-150 caravans with 436 to 954 logs in its ledger, and its bronze stood at 40 of 50 for 87 days.
    /// A log is worth to the ore seller what it is worth to a grain seller over the same road
    /// (<see cref="PaymentInKind.Price"/>): its price less the carting near, nothing far off.
    /// Stateless: the ledgers on both sides are the record, and they round-trip with their settlements.
    /// </summary>
    public class TimberPaymentTests : ContentTestBase
    {
        public TimberPaymentTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Wood => StuffDefOf.WoodLog;

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static void Learn(string project) =>
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(project));

        private static CoreMap Plain() => new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);

        /// <summary>A forest world: our town on tile 0 with no silver, and a neighbour <paramref name="hops"/> steps off
        /// with iron ore underfoot (one step: near enough that a log is worth carting to it).</summary>
        private static (CoreWorld World, Settlement Town, Settlement Mine) Posed(int hops = 1)
        {
            WorldGrid grid = WorldGrid.Generate(2);
            for (int i = 0; i < grid.TilesCount; i++)
            {
                grid.Tiles[i].elevation = 50f;
                grid.Tiles[i].biome = BiomeDefOf.TemperateForest;
            }
            var world = new CoreWorld(new WorldInfo { name = "Test", seedString = "timber", seed = 17, subdivisionLevel = 2 }, grid);
            Find.World = world;
            var town = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Hartglen", 0);
            world.worldObjects.Add(town);
            int far = FarTile(grid, hops);
            grid.Tiles[far].deposits.Add(new TileDeposit(DepositDefOf.Ore, 0.6f));
            var mine = new Settlement(WorldObjectDefOf.Settlement, far, null, "Orehold", 0);
            world.worldObjects.Add(mine);
            Learn("Iron");
            Learn("PackAnimals");
            return (world, town, mine);
        }

        private static int FarTile(WorldGrid grid, int hops)
        {
            var distance = new Dictionary<int, int> { [0] = 0 };
            var frontier = new Queue<int>();
            frontier.Enqueue(0);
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

        [Fact]
        public void With_no_silver_or_food_to_spare_the_town_pays_for_ore_in_timber()
        {
            (CoreWorld _, Settlement town, Settlement mine) = Posed();
            CoreMap map = Plain();
            Assert.Null(MetalImport.TryImport(town, map));

            town.AddStore(Wood, 2000);
            Assert.Equal(2000, TimberPayment.Spare(town, map));
            (ThingDef Ore, int Count)? bought = MetalImport.TryImport(town, map);

            Assert.NotNull(bought);
            Assert.True(bought!.Value.Count > 0);
            int paid = 2000 - town.StoreCountOf(Wood);
            Assert.True(paid > 0, "paid nothing");
            Assert.Equal(paid, mine.StoreCountOf(Wood));
            // Paid for at no less than the plain buy price of the ore, not given away, at the log's price less the
            // carting to the mine: more logs than at the door.
            TradeRouteAccess route = TradeRouteUtility.Evaluate(Find.World!.grid, town.tile, mine.tile);
            float perLog = TimberPayment.PriceOver(route);
            Assert.InRange(perLog, TradeUtility.GetPricePlayerSell(Wood) * PaymentInKindTuning.LeastNetShare, TradeUtility.GetPricePlayerSell(Wood) * 0.999f);
            Assert.True(paid * perLog >= bought.Value.Count * TradeUtility.GetPricePlayerBuy(bought.Value.Ore),
                "paid " + paid + " logs for " + bought.Value.Count + " ore");
            float owed = bought.Value.Count * route.UnitCostFor(bought.Value.Ore) * Find.God.EraPaths.ImportCostFactor;
            Assert.True(paid > (int)System.Math.Ceiling(owed / TradeUtility.GetPricePlayerSell(Wood)),
                "the logs went at their price at the door, with no carting: " + paid + " for " + owed + " owed");
            // The chronicle says what was paid, and that the wood went at a discount for the carting.
            string line = Find.Storyteller.Chronicle.Select(e => e.incidentDefName).Single(l => l.StartsWith("Ore bought:", System.StringComparison.Ordinal));
            Assert.Contains(paid + " wood", line);
            Assert.Contains("took the wood at a discount, for the carting", line);
        }

        /// <summary>One rule for a log: what an ore seller gives for one over a road is what a grain seller over the
        /// same road gives, full price at the door, less the carting farther off, nothing a day's road off.</summary>
        [Fact]
        public void A_log_is_worth_the_same_to_an_ore_seller_as_to_a_grain_seller_over_the_same_road()
        {
            float full = TradeUtility.GetPricePlayerSell(Wood);
            float last = full + 1f;
            for (float cost = 0f; cost <= 20f; cost += 0.5f)
            {
                var road = TradeRouteAccess.Connected(cost, 1f + cost * TradeRouteUtility.RoutePremiumPerMovementCost);
                float log = TimberPayment.PriceOver(road);
                Assert.Equal(PaymentInKind.Price(Wood, road), log, 4);
                Assert.True(log <= last + 0.0001f, "dearer farther off at " + cost);
                last = log;
            }
            Assert.Equal(full, TimberPayment.PriceOver(TradeRouteAccess.Connected(0f, 1f)), 4);
            Assert.Equal(0f, last);

            // Half a day's road (seed 102's only neighbour, an ore seller, stood at 8.6 movement): a log goes, at
            // about half its price; a whole day's road: none.
            float day = GenDate.TicksPerDay / (float)SimWorld.Caravans.CaravanTicksPerMoveUtility.DefaultTicksPerMove;
            float half = TimberPayment.PriceOver(TradeRouteAccess.Connected(day / 2f, 1f + day / 2f * TradeRouteUtility.RoutePremiumPerMovementCost));
            Assert.InRange(half, full * PaymentInKindTuning.LeastNetShare, full * 0.75f);
            Assert.Equal(0f, TimberPayment.PriceOver(TradeRouteAccess.Connected(day, 1f + day * TradeRouteUtility.RoutePremiumPerMovementCost)));
            Assert.Equal(0f, TimberPayment.PriceOver(null));
        }

        /// <summary>Overland, timber stayed local: an ore seller too far off for a log to be worth the carting takes
        /// none, the town keeps its logs, and with nothing else to pay it buys nothing.</summary>
        [Fact]
        public void An_ore_seller_too_far_off_takes_no_timber_and_the_town_keeps_its_logs()
        {
            int hops = 1;
            CoreWorld world;
            Settlement town, mine;
            while (true)
            {
                (world, town, mine) = Posed(hops);
                if (TimberPayment.PriceOver(TradeRouteUtility.Evaluate(world.grid, town.tile, mine.tile)) <= 0f) break;
                Assert.True(++hops < 12, "no tile too far for a log");
            }
            CoreMap map = Plain();
            town.AddStore(Wood, 2000);
            Assert.Equal(2000, TimberPayment.Spare(town, map));

            Assert.Null(MetalImport.TryImport(town, map));
            Assert.Equal(2000, town.StoreCountOf(Wood));
            Assert.Equal(0, mine.StoreCountOf(Wood));

            // A little silver buys what it buys, and the line says the wood was not wanted.
            town.AddStore(Silver, 5);
            (ThingDef Ore, int Count)? bought = MetalImport.TryImport(town, map);
            Assert.NotNull(bought);
            Assert.Equal(2000, town.StoreCountOf(Wood));
            string line = Find.Storyteller.Chronicle.Select(e => e.incidentDefName).Single(l => l.StartsWith("Ore bought:", System.StringComparison.Ordinal));
            Assert.Contains("paying 5 silver.", line);
            Assert.Contains("would not take the town's spare wood: not worth the carting that far", line);
        }

        [Fact]
        public void The_town_never_sells_the_wood_its_sites_and_fires_are_kept_for()
        {
            (CoreWorld _, Settlement town, Settlement mine) = Posed();
            CoreMap map = Plain();
            // A building site that lacks wood: what it lacks is kept.
            var bp = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(ResearchWorkDefOf.ResearchBench)!);
            bp.stuffToUse = Wood;
            GenSpawn.Spawn(bp, new IntVec3(10, 0, 10), map);
            int keep = WoodStock.SitesLack(map, Wood);
            Assert.True(keep > 0);

            town.AddStore(Wood, keep);
            Assert.Equal(0, TimberPayment.Spare(town, map));
            Assert.Null(MetalImport.TryImport(town, map));
            Assert.Equal(keep, town.StoreCountOf(Wood));
            Assert.Equal(0, mine.StoreCountOf(Wood));

            // Over the keep, the surplus pays, and the keep stays.
            town.AddStore(Wood, 5000);
            Assert.NotNull(MetalImport.TryImport(town, map));
            Assert.True(town.StoreCountOf(Wood) >= keep);
        }

        [Fact]
        public void Without_a_map_no_timber_is_counted_spare()
        {
            (CoreWorld _, Settlement town, Settlement _) = Posed();
            town.AddStore(Wood, 2000);
            Assert.Equal(0, TimberPayment.Spare(town, null));
            Assert.Equal(0f, TimberPayment.SpareValue(town, null, TradeRouteAccess.Connected(0f, 1f)));
        }

        [Fact]
        public void A_town_paid_in_timber_round_trips_through_Scribe()
        {
            (CoreWorld world, Settlement town, Settlement _) = Posed();
            town.AddStore(Wood, 2000);
            (ThingDef Ore, int Count)? bought = MetalImport.TryImport(town, Plain());
            Assert.NotNull(bought);
            int wood = town.StoreCountOf(Wood);

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Settlement back = loaded.Settlements.Single(s => s.name == "Hartglen");
            Assert.Equal(wood, back.StoreCountOf(Wood));
            Assert.Equal(bought!.Value.Count, back.StoreCountOf(bought.Value.Ore));
        }
    }
}
