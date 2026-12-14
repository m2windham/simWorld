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
    /// Stateless: the ledgers on both sides are the record, and they round-trip with their settlements.
    /// </summary>
    public class TimberPaymentTests : ContentTestBase
    {
        public TimberPaymentTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Wood => StuffDefOf.WoodLog;

        private static void Learn(string project) =>
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(project));

        private static CoreMap Plain() => new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);

        /// <summary>A forest world: our town on tile 0 with no silver, and a neighbour three steps off with
        /// iron ore underfoot.</summary>
        private static (CoreWorld World, Settlement Town, Settlement Mine) Posed()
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
            int far = FarTile(grid, 3);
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
            // Paid for at no less than the plain buy price of the ore, not given away.
            Assert.True(paid * TradeUtility.GetPricePlayerSell(Wood) >= bought.Value.Count * TradeUtility.GetPricePlayerBuy(bought.Value.Ore),
                "paid " + paid + " logs for " + bought.Value.Count + " ore");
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
            Assert.Equal(0f, TimberPayment.SpareValue(town, null));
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
