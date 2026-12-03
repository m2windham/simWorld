using System.Collections.Generic;

using SimWorld.Caravans;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// Trade by water (<see cref="SeaLanes"/>): an island town that has learned to sail trades along the coast,
    /// and one that can navigate trades across open water. Measured: seed 99's arc town stood on a one-tile
    /// island, reached none of 36 settlements, and spent 270 days with its bloomery idle for want of iron ore.
    /// SeaLanes holds no state of its own (the reach is read from research each call), so it has no Scribe
    /// round-trip of its own; the research it reads is saved by <see cref="ResearchManager"/>.
    /// </summary>
    public class SeaLanesTests : ContentTestBase
    {
        public SeaLanesTests(CoreContentFixture content) : base(content)
        {
        }

        private static void Learn(string project) =>
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(project));

        private static ThingDef IronOre => DefDatabase<ThingDef>.GetNamed("IronOre");

        /// <summary>
        /// A world of sea with three islands: home on tile 0, <c>Strait</c> two steps away across one tile of
        /// coastal water, and <c>Overseas</c> four steps away, whose crossing has a tile out of sight of land.
        /// </summary>
        private static (CoreWorld World, int Strait, int Overseas) Archipelago()
        {
            WorldGrid grid = WorldGrid.Generate(2);
            for (int i = 0; i < grid.TilesCount; i++)
            {
                grid.Tiles[i].elevation = -10f;
                grid.Tiles[i].biome = BiomeDefOf.Ocean;
            }
            Dictionary<int, int> hops = Hops(grid, 0);
            int strait = -1, overseas = -1;
            foreach (KeyValuePair<int, int> kv in hops)
            {
                if (kv.Value == 2 && strait < 0) strait = kv.Key;
            }
            // Overseas: four steps from home and at least three from the strait island, so no coast runs between.
            Dictionary<int, int> fromStrait = Hops(grid, strait);
            foreach (KeyValuePair<int, int> kv in hops)
            {
                if (kv.Value == 4 && fromStrait[kv.Key] >= 4 && overseas < 0) overseas = kv.Key;
            }
            Assert.True(strait > 0 && overseas > 0, "grid too small for the archipelago");
            foreach (int land in new[] { 0, strait, overseas })
            {
                grid.Tiles[land].elevation = 50f;
                grid.Tiles[land].biome = BiomeDefOf.TemperateForest;
            }
            var world = new CoreWorld(new WorldInfo { name = "Test", seedString = "sea", seed = 13, subdivisionLevel = 2 }, grid);
            Find.World = world;
            return (world, strait, overseas);
        }

        private static Dictionary<int, int> Hops(WorldGrid grid, int start)
        {
            var distance = new Dictionary<int, int> { [start] = 0 };
            var frontier = new Queue<int>();
            frontier.Enqueue(start);
            while (frontier.Count > 0)
            {
                int current = frontier.Dequeue();
                foreach (int n in grid.NeighborsOf(current))
                {
                    if (distance.ContainsKey(n)) continue;
                    distance[n] = distance[current] + 1;
                    frontier.Enqueue(n);
                }
            }
            return distance;
        }

        private static Settlement Add(CoreWorld world, string name, int tile, Faction? faction = null)
        {
            var s = new Settlement(WorldObjectDefOf.Settlement, tile, faction, name, 0);
            world.worldObjects.Add(s);
            return s;
        }

        [Fact]
        public void An_island_town_that_cannot_sail_trades_with_no_one()
        {
            (CoreWorld world, int strait, int overseas) = Archipelago();

            Assert.Equal(SeaReach.None, SeaLanes.ReachNow());
            Assert.False(TradeRouteUtility.Evaluate(world.grid, 0, strait).HasRoute);
            Assert.False(TradeRouteUtility.Evaluate(world.grid, 0, overseas).HasRoute);
        }

        [Fact]
        public void Sailing_opens_the_coast_and_Navigation_the_open_sea()
        {
            (CoreWorld world, int strait, int overseas) = Archipelago();

            Learn("Sailing");
            Assert.Equal(SeaReach.Coastal, SeaLanes.ReachNow());
            Assert.True(TradeRouteUtility.Evaluate(world.grid, 0, strait).HasRoute, "a strait is a coast");
            Assert.False(TradeRouteUtility.Evaluate(world.grid, 0, overseas).HasRoute, "a coasting ship keeps land in sight");

            Learn("Navigation");
            Assert.Equal(SeaReach.Open, SeaLanes.ReachNow());
            TradeRouteAccess near = TradeRouteUtility.Evaluate(world.grid, 0, strait);
            TradeRouteAccess far = TradeRouteUtility.Evaluate(world.grid, 0, overseas);
            Assert.True(far.HasRoute);
            Assert.True(far.PriceMultiplier > near.PriceMultiplier, "a longer voyage still costs more");
        }

        [Fact]
        public void A_tile_of_sea_carries_goods_more_cheaply_than_a_tile_of_land()
        {
            // The same two-step trip, once over a strait and once over a forest.
            (CoreWorld world, int strait, _) = Archipelago();
            Learn("Sailing");
            float bySea = TradeRouteUtility.Evaluate(world.grid, 0, strait).RouteCost;

            foreach (int n in world.grid.NeighborsOf(0))
            {
                world.grid.Tiles[n].elevation = 50f;
                world.grid.Tiles[n].biome = BiomeDefOf.TemperateForest;
            }
            float byLand = TradeRouteUtility.Evaluate(world.grid, 0, strait, SeaReach.None).RouteCost;

            Assert.True(bySea > 0f);
            Assert.True(bySea < byLand, $"sea {bySea} should be cheaper than land {byLand}");
        }

        [Fact]
        public void Sea_routes_are_for_goods_and_nobody_keeps_a_market_on_the_water()
        {
            (CoreWorld world, int strait, _) = Archipelago();
            Learn("Navigation");

            // A caravan on foot still cannot walk across.
            Assert.False(WorldPathFinder.FindPath(world.grid, 0, strait, out _));
            // And a route never ends on the water itself.
            int water = world.grid.NeighborsOf(0)[0];
            Assert.False(TradeRouteUtility.Evaluate(world.grid, 0, water).HasRoute);
        }

        [Fact]
        public void War_still_closes_a_sea_route()
        {
            (CoreWorld world, int strait, _) = Archipelago();
            Learn("Navigation");
            Faction a = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "SeaA", "F_SeaA");
            Faction b = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "SeaB", "F_SeaB");
            Settlement home = Add(world, "Home", 0, a);
            Settlement other = Add(world, "Across", strait, b);

            Assert.True(TradeRouteUtility.RouteOpen(world.grid, home, other));
            Assert.True(a.DeclareWar(b));
            Assert.False(TradeRouteUtility.RouteOpen(world.grid, home, other));
        }

        [Fact]
        public void An_island_town_short_of_iron_buys_ore_by_sea_once_it_can_sail()
        {
            (CoreWorld world, int strait, _) = Archipelago();
            world.grid.Tiles[strait].deposits.Add(new TileDeposit(DepositDefOf.Ore, 0.6f));
            Settlement town = Add(world, "Isle", 0);
            Add(world, "Orehold", strait);
            Learn("Iron");
            Learn("PackAnimals");
            town.AddStore(EconomyThingDefOf.Silver, 5000);
            var plain = new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);

            Assert.Null(MetalImport.TryImport(town, plain));

            Learn("Sailing");
            (ThingDef Ore, int Count)? bought = MetalImport.TryImport(town, plain);

            Assert.NotNull(bought);
            Assert.Same(IronOre, bought!.Value.Ore);
            Assert.Equal(bought.Value.Count, town.StoreCountOf(IronOre));
        }

        [Fact]
        public void Coal_comes_by_sea_too()
        {
            (CoreWorld world, int strait, _) = Archipelago();
            world.grid.Tiles[strait].deposits.Add(new TileDeposit(DepositDefOf.Coal, 0.6f));

            Assert.False(CoalSupply.Evaluate(world.grid, 0, new List<int> { strait }).HasAccess);

            Learn("Sailing");
            CoalAccess access = CoalSupply.Evaluate(world.grid, 0, new List<int> { strait });
            Assert.True(access.HasAccess);
            Assert.Equal(strait, access.SourceTile);
        }
    }
}
