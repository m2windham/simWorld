using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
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
    /// A town short of an ore it knows how to smelt buys a load from a neighbour that has some, over an open
    /// trade route, paying in silver and then in surplus food (<see cref="MetalImport"/>). Measured: every arc
    /// run on the power merge ended its ten years with no steel, and one with "IronOre 0 (no source)".
    /// </summary>
    public class MetalImportTests : ContentTestBase
    {
        public MetalImportTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef IronOre => Def("IronOre");

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static void Learn(string project) =>
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(project));

        /// <summary>A plain with no rock: nothing to mine and nothing to prospect.</summary>
        private static CoreMap Plain() => new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);

        /// <summary>A world of passable forest, our town on tile 0 and nothing else yet.</summary>
        private static (CoreWorld World, Settlement Town) PosedWorld()
        {
            WorldGrid grid = WorldGrid.Generate(2);
            for (int i = 0; i < grid.TilesCount; i++)
            {
                grid.Tiles[i].elevation = 50f;
                grid.Tiles[i].biome = BiomeDefOf.TemperateForest;
            }
            var world = new CoreWorld(new WorldInfo { name = "Test", seedString = "metal", seed = 11, subdivisionLevel = 2 }, grid);
            Find.World = world;
            Settlement town = Add(world, "Plainstead", 0, null);
            return (world, town);
        }

        private static Settlement Add(CoreWorld world, string name, int tile, Faction? faction)
        {
            var s = new Settlement(WorldObjectDefOf.Settlement, tile, faction, name, 0);
            world.worldObjects.Add(s);
            return s;
        }

        /// <summary>A tile at least <paramref name="hops"/> steps from <paramref name="start"/>, by breadth-first search.</summary>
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

        private static void OreUnder(WorldGrid grid, int tile) => grid.Tiles[tile].deposits.Add(new TileDeposit(DepositDefOf.Ore, 0.6f));

        [Fact]
        public void A_town_short_of_iron_buys_a_load_from_a_neighbour_with_ore_and_pays_in_silver()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            int far = TileHopsAway(world.grid, 0, 3);
            OreUnder(world.grid, far);
            Settlement mine = Add(world, "Orehold", far, null);
            Learn("Iron");
            Learn("PackAnimals");
            town.AddStore(Silver, 5000);

            (ThingDef Ore, int Count)? bought = MetalImport.TryImport(town, Plain());

            Assert.NotNull(bought);
            Assert.Same(IronOre, bought!.Value.Ore);
            Assert.Equal(bought.Value.Count, town.StoreCountOf(IronOre));
            // A season's smelting, not a mountain: the prospectors' reserve is less than a load.
            int shortBefore = ProspectingInitiative.OreShortfalls(new Settlement(WorldObjectDefOf.Settlement, 0, null, "x", 0), Plain(), MetalImportTuning.LoadBatches)
                .Single(s => s.Ore == IronOre).Short;
            Assert.Equal(shortBefore, bought.Value.Count);
            // Paid for, over the route, above the plain buy price, and the silver went to the seller.
            int paid = 5000 - town.StoreCountOf(Silver);
            Assert.Equal(paid, mine.StoreCountOf(Silver));
            Assert.True(paid >= bought.Value.Count * TradeUtility.GetPricePlayerBuy(IronOre), "paid " + paid);

            // Now stocked: the next caravan stays home.
            Assert.Null(MetalImport.TryImport(town, Plain()));
        }

        [Fact]
        public void No_caravan_goes_without_pack_animals_a_known_metal_a_seller_or_a_way_to_pay()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            int far = TileHopsAway(world.grid, 0, 3);
            town.AddStore(Silver, 5000);

            Learn("Iron");
            OreUnder(world.grid, far);
            Add(world, "Orehold", far, null);
            Assert.Null(MetalImport.TryImport(town, Plain()));   // no pack animals

            Learn("PackAnimals");
            town.SetStoreCount(Silver, 0);
            Assert.Null(MetalImport.TryImport(town, Plain()));   // nothing to pay with
            Assert.Equal(0, town.StoreCountOf(IronOre));

            (CoreWorld bare, Settlement lonely) = PosedWorld();
            lonely.AddStore(Silver, 5000);
            Add(bare, "Barren", TileHopsAway(bare.grid, 0, 3), null);
            Assert.Null(MetalImport.TryImport(lonely, Plain()));   // nobody has ore
            Assert.Equal(5000, lonely.StoreCountOf(Silver));
        }

        [Fact]
        public void A_town_that_knows_no_metal_sends_for_none()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            int far = TileHopsAway(world.grid, 0, 3);
            OreUnder(world.grid, far);
            Add(world, "Orehold", far, null);
            Learn("PackAnimals");
            town.AddStore(Silver, 5000);

            Assert.Null(MetalImport.TryImport(town, Plain()));
            Assert.Equal(5000, town.StoreCountOf(Silver));
        }

        [Fact]
        public void War_closes_the_road_to_a_supplier_and_the_nearest_open_one_is_used()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Ours", "F_Ours");
            var near = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Near", "F_Near");
            var farF = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Far", "F_Far");
            town.faction = ours;
            int nearTile = TileHopsAway(world.grid, 0, 2);
            int farTile = TileHopsAway(world.grid, 0, 5);
            OreUnder(world.grid, nearTile);
            OreUnder(world.grid, farTile);
            Settlement nearTown = Add(world, "Nearby", nearTile, near);
            Settlement farTown = Add(world, "Faraway", farTile, farF);
            Learn("Iron");

            Assert.Same(nearTown, MetalImport.CheapestSupplier(world.grid, town, IronOre, out TradeRouteAccess nearRoute));

            Assert.True(ours.DeclareWar(near));
            Assert.Same(farTown, MetalImport.CheapestSupplier(world.grid, town, IronOre, out TradeRouteAccess farRoute));
            Assert.True(farRoute.PriceMultiplier > nearRoute.PriceMultiplier, "the long road costs more");

            Assert.True(ours.DeclareWar(farF));
            Assert.Null(MetalImport.CheapestSupplier(world.grid, town, IronOre, out _));
        }

        [Fact]
        public void With_no_silver_the_town_pays_in_food_and_keeps_its_reserve()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            int far = TileHopsAway(world.grid, 0, 3);
            OreUnder(world.grid, far);
            Settlement mine = Add(world, "Orehold", far, null);
            Learn("Iron");
            Learn("PackAnimals");
            ThingDef rice = Def("RawRice");
            town.AddStatisticalPeople(20);
            float reserve = MetalImport.FoodReserve(town);
            int riceHeld = (int)((reserve + 2000f) / rice.ingestible!.nutrition);
            town.AddStore(rice, riceHeld);

            (ThingDef Ore, int Count)? bought = MetalImport.TryImport(town, Plain());

            Assert.NotNull(bought);
            Assert.True(bought!.Value.Count > 0);
            Assert.True(town.StoreCountOf(rice) < riceHeld, "paid in food");
            Assert.Equal(riceHeld - town.StoreCountOf(rice), mine.StoreCountOf(rice));
            Assert.True(reserve > 0f);
            Assert.True(SettlementLarder.StoredNutrition(town) >= reserve - rice.ingestible.nutrition, "the reserve is kept");

            // Food at or under the reserve buys nothing.
            (CoreWorld w2, Settlement lean) = PosedWorld();
            OreUnder(w2.grid, far);
            Add(w2, "Orehold", far, null);
            lean.AddStatisticalPeople(20);
            lean.AddStore(rice, (int)(MetalImport.FoodReserve(lean) / rice.ingestible.nutrition));
            Assert.Equal(0f, MetalImport.SurplusFoodValue(lean));
        }

        /// <summary>A town of <paramref name="people"/> citizens with a map of plain soil, short of iron, with a
        /// neighbour three hops off that has ore, and no silver.</summary>
        private (Settlement Town, Settlement Mine, CoreMap Map) TownWithFields(int people)
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            int far = TileHopsAway(world.grid, 0, 3);
            OreUnder(world.grid, far);
            Settlement mine = Add(world, "Orehold", far, null);
            Learn("Iron");
            Learn("PackAnimals");
            for (int i = 0; i < people; i++) town.AddCitizen(NewHuman("Citizen" + i));
            return (town, mine, Plain());
        }

        [Fact]
        public void A_town_with_fields_trades_the_food_above_what_its_fields_are_sown_to_hold()
        {
            (Settlement town, Settlement mine, CoreMap map) = TownWithFields(20);
            ThingDef rice = Def("RawRice");
            float target = SimWorld.Building.FarmingInitiative.StoreTarget(town, map);
            float flat = MetalImport.FoodReserve(town);
            // The measured stall (arc, seed 101): a town holding its season's store, which is less than the flat
            // thirty days, had nothing to spare under the flat reserve and bought no ore for the rest of the run.
            Assert.True(target > 0f && target < flat, "store target " + target + ", flat reserve " + flat);
            int riceHeld = (int)System.Math.Ceiling((target + 200f) / rice.ingestible!.nutrition);
            town.AddStore(rice, riceHeld);
            Assert.Equal(0f, MetalImport.SurplusFoodValue(town));

            Assert.Equal(MetalImport.FoodReserve(town, map), target);
            Assert.True(MetalImport.SurplusFoodValue(town, map) > 0f);
            (ThingDef Ore, int Count)? bought = MetalImport.TryImport(town, map);

            Assert.NotNull(bought);
            Assert.True(bought!.Value.Count > 0);
            Assert.True(town.StoreCountOf(rice) < riceHeld, "paid in food");
            Assert.Equal(riceHeld - town.StoreCountOf(rice), mine.StoreCountOf(rice));
            Assert.True(HuntingInitiative.NutritionAvailable(town, map) >= target - rice.ingestible.nutrition,
                "what carries the town to its next harvest is kept");
        }

        [Fact]
        public void A_town_holding_no_more_than_its_fields_are_sown_to_hold_sells_no_food()
        {
            (Settlement town, Settlement _, CoreMap map) = TownWithFields(20);
            ThingDef rice = Def("RawRice");
            float target = SimWorld.Building.FarmingInitiative.StoreTarget(town, map);
            town.AddStore(rice, (int)(target / rice.ingestible!.nutrition));

            Assert.True(MetalImport.SpareNutrition(town, map) <= 0f);
            Assert.Equal(0f, MetalImport.SurplusFoodValue(town, map));
            Assert.Null(MetalImport.TryImport(town, map));
            Assert.Equal(0, town.StoreCountOf(IronOre));
        }

        [Fact]
        public void A_town_buys_only_what_it_can_afford()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            int far = TileHopsAway(world.grid, 0, 3);
            OreUnder(world.grid, far);
            Settlement mine = Add(world, "Orehold", far, null);
            MetalImport.CheapestSupplier(world.grid, town, IronOre, out TradeRouteAccess route);
            float unit = route.UnitCostFor(IronOre);
            int silver = (int)System.Math.Ceiling(unit * 10f);
            Assert.True(silver < unit * 11f, "ten loads affordable, eleven not, at unit " + unit);
            town.AddStore(Silver, silver);

            int bought = MetalImport.Buy(town, mine, IronOre, 1000, unit);

            Assert.Equal(10, bought);
            Assert.InRange(town.StoreCountOf(Silver), 0, silver - 1);
            Assert.Equal(silver, town.StoreCountOf(Silver) + mine.StoreCountOf(Silver));
        }

        [Fact]
        public void A_supplier_sells_from_its_own_stock_before_its_ground()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            Settlement trader = Add(world, "Smithy", TileHopsAway(world.grid, 0, 2), null);   // no ore underfoot
            trader.AddStore(IronOre, 40);
            town.AddStore(Silver, 5000);

            Assert.Same(trader, MetalImport.CheapestSupplier(world.grid, town, IronOre, out TradeRouteAccess route));
            int bought = MetalImport.Buy(town, trader, IronOre, 100, route.UnitCostFor(IronOre));

            Assert.Equal(100, bought);
            Assert.Equal(0, trader.StoreCountOf(IronOre));
            Assert.Equal(100, town.StoreCountOf(IronOre));
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_bought_ore_in_the_ledger()
        {
            (CoreWorld world, Settlement town) = PosedWorld();
            int far = TileHopsAway(world.grid, 0, 3);
            OreUnder(world.grid, far);
            Add(world, "Orehold", far, null);
            Learn("Iron");
            Learn("PackAnimals");
            town.AddStore(Silver, 5000);
            (ThingDef Ore, int Count)? bought = MetalImport.TryImport(town, Plain());
            Assert.NotNull(bought);

            string xml = Scribe.SaveToString(town, "settlement");
            Settlement loaded = Scribe.Load<Settlement>(xml, "settlement", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Equal(bought!.Value.Count, loaded.StoreCountOf(IronOre));
            Assert.Equal(town.StoreCountOf(Silver), loaded.StoreCountOf(Silver));
        }
    }
}
