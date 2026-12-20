using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreRecipeDef = SimWorld.Crafting.RecipeDef;
using CoreWorld = SimWorld.World.World;
using IntVec3 = SimWorld.Map.IntVec3;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// Bronze lane: a town that can make a metal keeps a store of it and casts to fill it (<see cref="MetalStore"/>),
    /// and the era line says what the furnace actually waits on (<see cref="EraConditionBlockers"/>). Measured: the
    /// Dec 13 hands-off run on seed 99 read "nothing calls for bronze" from day 157 to day 600; the builder run on
    /// seed 102 stood at "40 made so far" for 87 days with the furnace's bill up and nine copper ore in the ledger,
    /// a batch taking twenty-five, and the line named nothing. MetalStore holds no state (the target is read off the
    /// roster, the map and the ledger), so its only saved effect is the furnace bill, which round-trips with its bench.
    /// </summary>
    [Collection("GlobalDefs")]
    public class MetalStoreTests : ContentTestBase
    {
        public MetalStoreTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Bronze => Def("Bronze");

        private static void Learn(params string[] projects)
        {
            foreach (string p in projects) Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
        }

        private static readonly string[] Ores = { "CopperOre", "Tin", "IronOre" };

        /// <summary>A founded town on a generated map with no copper, tin or iron in its ground or lying loose, no
        /// building sites, and nothing on any bench.</summary>
        private static (CoreWorld World, Settlement Town, CoreMap Map) OrelessTown()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "metal-store", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "MetalStore", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(41), "Tinless");
            CoreMap map = town.EnterMap(world);

            var ores = new HashSet<ThingDef>(Ores.Select(Def));
            foreach (Thing t in map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.Building).ToList())
            {
                if (t.def.mineableThing != null && ores.Contains(t.def.mineableThing)) t.Destroy();
            }
            foreach (ThingDef ore in ores)
            {
                foreach (Thing t in map.listerThings.ThingsOfDef(ore).ToList()) t.Destroy();
            }
            foreach (Thing site in map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.Blueprint)
                .Concat(map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.BuildingFrame)).ToList()) site.Destroy();
            return (world, town, map);
        }

        private static int Citizens(Settlement town) => town.Citizens.Count(p => !p.Dead);

        private static int Wanted(CoreMap map, ThingDef metal) => MaterialLadder.MetalWanted(map).TryGetValue(metal, out int n) ? n : 0;

        private static EraCondition_Made FiftyBronze() =>
            new EraCondition_Made { things = new List<ThingDef> { Bronze }, count = 50, verb = "cast" };

        // ---- the store ----

        [Fact]
        public void A_town_that_can_cast_bronze_keeps_a_store_of_it_and_orders_the_furnace_with_nobody_to_arm()
        {
            (CoreWorld _, Settlement town, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze");
            Assert.Empty(MetalStore.Kept(map));
            Assert.Empty(MaterialLadder.MetalWanted(map));

            town.AddStore(Def("CopperOre"), 500);

            // Bronze is kept; copper only goes into it.
            Assert.Equal(new[] { Bronze }, MetalStore.Kept(map));
            int target = MetalStore.Target(map, Bronze);
            Assert.Equal(Citizens(town) * MetalStore.UnitsPerCitizen, target);
            Assert.True(target > 0);
            Assert.Equal(0, MetalStore.Target(map, Def("Copper")));
            Assert.Equal(target, Wanted(map, Bronze));
            // No bench holds a bill and no site waits on metal, yet the furnace has a standing order for bronze.
            Assert.Contains(SmeltingInitiative.Plan(map).Keys, r => MaterialLadder.ProductCount(r, Bronze) > 0);
        }

        [Fact]
        public void While_the_age_asks_for_a_metal_made_the_store_grows_by_what_is_still_asked_and_drops_back_once_made()
        {
            // Dec 19, hands-off seed 99: the industrial age's 500 steel stood at 360 for 240 days once the household
            // store was full, though the town kept buying ore.
            (CoreWorld _, Settlement town, CoreMap map) = OrelessTown();
            ResearchManager research = Find.ResearchManager;
            foreach (EraDef era in DefDatabase<EraDef>.AllDefsListForReading.Where(e => e.order < DefDatabase<EraDef>.GetNamed("Bronze").order))
            {
                foreach (ResearchProjectDef p in era.Projects) research.SetProjectFinishedForSetup(p);
            }
            Assert.Same(DefDatabase<EraDef>.GetNamed("Bronze"), research.CurrentEra);
            Learn("Copper", "Bronze");
            town.AddStore(Def("CopperOre"), 500);

            int household = Citizens(town) * MetalStore.UnitsPerCitizen;
            int asked = research.CurrentEra!.conditions.OfType<EraCondition_Made>().Single(c => c.things.Contains(Bronze)).count;
            Assert.Equal(asked, MetalStore.AgeStillAsks(Bronze));
            Assert.Equal(household + asked, MetalStore.Target(map, Bronze));
            Assert.Equal(0, MetalStore.AgeStillAsks(Def("Iron")));

            research.Industry.Notify_Made(Bronze, asked - 10);
            Assert.Equal(household + 10, MetalStore.Target(map, Bronze));
            research.Industry.Notify_Made(Bronze, 20);
            Assert.Equal(household, MetalStore.Target(map, Bronze));
        }

        [Fact]
        public void The_store_grows_with_the_town_and_stops_when_full()
        {
            (CoreWorld _, Settlement town, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze");
            town.AddStore(Def("CopperOre"), 500);
            int target = MetalStore.Target(map, Bronze);

            // Bars in the ledger and on the map both count.
            town.AddStore(Bronze, target / 2);
            Thing bars = ThingMaker.MakeThing(Bronze);
            bars.stackCount = target - target / 2;
            GenSpawn.Spawn(bars, SettlementReach.BandCell(map)!.Value, map);
            Assert.Equal(0, Wanted(map, Bronze));
            Assert.DoesNotContain(SmeltingInitiative.Plan(map).Keys, r => MaterialLadder.ProductCount(r, Bronze) > 0);

            // A newcomer: the store wants a newcomer's share, and the furnace is ordered again.
            Pawn newcomer = NewHuman("Newcomer");
            town.AddCitizen(newcomer);
            Assert.Equal(MetalStore.UnitsPerCitizen, Wanted(map, Bronze));
        }

        [Fact]
        public void Nothing_is_kept_of_a_metal_the_town_cannot_get_so_the_ore_is_still_its_to_secure()
        {
            (CoreWorld _, Settlement _, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze", "Iron");
            Assert.Empty(MetalStore.Kept(map));
            Assert.Equal(0, MetalStore.Target(map, Bronze));
            Assert.Empty(SmeltingInitiative.Plan(map));
        }

        [Fact]
        public void Bronze_is_kept_beside_iron_and_iron_goes_into_steel_once_the_town_can_make_it()
        {
            (CoreWorld _, Settlement town, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze", "Iron");
            town.AddStore(Def("CopperOre"), 500);
            town.AddStore(Def("IronOre"), 500);
            Assert.Equal(new[] { Bronze, Def("Iron") }, MetalStore.Kept(map));

            Learn("Steel");
            Assert.Equal(new[] { Bronze, Def("Steel") }, MetalStore.Kept(map));
            // The steel is resolved back through the iron it is cemented from.
            Assert.Contains(SmeltingInitiative.Plan(map).Keys, r => MaterialLadder.ProductCount(r, Def("Iron")) > 0);
        }

        [Fact]
        public void A_door_is_not_made_of_the_store_only_of_what_lies_over_it()
        {
            (CoreWorld _, Settlement town, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze");
            town.AddStore(Def("CopperOre"), 500);
            ThingDef door = DefDatabase<ThingDef>.GetNamed("Door");
            int target = MetalStore.Target(map, Bronze);
            int doorCost = door.CostListCountFor(Bronze, Bronze);

            town.AddStore(Bronze, target);
            Assert.NotSame(Bronze, MaterialLadder.BestBuildingMetal(map, door));

            town.AddStore(Bronze, doorCost);
            Assert.Same(Bronze, MaterialLadder.BestBuildingMetal(map, door));
        }

        // ---- the era line ----

        [Fact]
        public void A_furnace_order_that_cannot_make_a_batch_is_not_work_under_way_and_the_line_names_the_ore()
        {
            (CoreWorld _, Settlement town, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze");
            // Seed 102, day 95: nine copper ore in the ledger, a batch takes more.
            town.AddStore(Def("CopperOre"), 9);
            Assert.Contains(SmeltingInitiative.Plan(map).Keys, r => MaterialLadder.ProductCount(r, Bronze) > 0);

            EraConditionBlocker blocker = EraConditionBlockers.Explain(FiftyBronze(), EraConditionContext.Now());
            Assert.Equal("ore", blocker.Key);
            Assert.StartsWith("too little ", blocker.Blocker);
            Assert.Contains("copper ore", blocker.Blocker);
            Assert.Contains("lies within the town's reach to make a batch of it", blocker.Blocker);
            // Before the town can send caravans, the research that lets it is the lever.
            Assert.Contains("Pack animals research", blocker.Lever);

            // With none at all, the line reads as it always did.
            town.SetStoreCount(Def("CopperOre"), 0);
            blocker = EraConditionBlockers.Explain(FiftyBronze(), EraConditionContext.Now());
            Assert.StartsWith("no ", blocker.Blocker);
            Assert.Contains("lies within the town's reach to make it from", blocker.Blocker);
        }

        /// <summary>Round 5 blind review, militarist seed 99: at war with everyone, the stall letter said only that no
        /// town had ore to sell. With every people hostile no ore caravan comes either, and peace is the lever.</summary>
        [Fact]
        public void With_every_people_hostile_and_no_seller_the_ore_line_names_peace_as_the_lever()
        {
            (CoreWorld world, Settlement town, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze", "PackAnimals");
            if (MetalImport.CheapestSupplier(world.grid, town, Def("CopperOre"), out _) != null
                || MetalImport.CheapestSupplier(world.grid, town, Def("Tin"), out _) != null) return;
            Faction player = Find.FactionManager.OfPlayer!;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (!ReferenceEquals(f, player) && !f.defeated && f.def.humanlikeFaction && !f.def.hidden)
                    player.SetRelationDirect(f, FactionRelationKind.Hostile, -100);
            }
            EraConditionBlocker hostile = EraConditionBlockers.Explain(FiftyBronze(), EraConditionContext.Now());
            Assert.Contains("no ore caravan comes to sell it", hostile.Blocker);
            Assert.Contains("a neighbour not at war may sell a batch", hostile.Blocker);
            Assert.Contains("Peace", hostile.Lever ?? "");
            // At war, the camps of a people whose caravans carry the ore are the other way to it (Director.Plunder).
            bool held = world.Settlements.Any(s => s.faction != null && !ReferenceEquals(s.faction, player) && !s.faction.defeated
                && s.faction.HostileTo(player)
                && (global::SimWorld.Director.Plunder.Trades(s.faction.def, Def("CopperOre")) || global::SimWorld.Director.Plunder.Trades(s.faction.def, Def("Tin"))));
            Assert.Equal(held, (hostile.Lever ?? "").Contains("burns one of", System.StringComparison.Ordinal));

            var friend = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Friends", "F_Friends");
            Find.FactionManager.Add(friend);
            player.SetRelationDirect(friend, FactionRelationKind.Neutral, 0);
            EraConditionBlocker atPeace = EraConditionBlockers.Explain(FiftyBronze(), EraConditionContext.Now());
            Assert.Contains("an ore caravan may still bring some", atPeace.Blocker);
        }

        [Fact]
        public void With_caravans_the_ore_line_says_whether_the_town_can_pay_for_a_batch()
        {
            (CoreWorld world, Settlement town, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze", "PackAnimals");
            town.SetStoreCount(EconomyThingDefOf.Silver, 0);

            // No one in reach sells ore.
            EraConditionBlocker alone = EraConditionBlockers.Explain(FiftyBronze(), EraConditionContext.Now());
            if (MetalImport.CheapestSupplier(world.grid, town, Def("CopperOre"), out _) == null
                && MetalImport.CheapestSupplier(world.grid, town, Def("Tin"), out _) == null)
            {
                Assert.Contains("and no town within trading reach has it to sell just now", alone.Blocker);
            }

            // A neighbour with ore, and nothing to pay it with.
            int next = world.grid.NeighborsOf(town.tile).First(t => !world.grid.Tiles[t].WaterCovered);
            world.grid.Tiles[next].deposits.Add(new TileDeposit(DepositDefOf.Ore, 0.6f));
            world.worldObjects.Add(new Settlement(WorldObjectDefOf.Settlement, next, null, "Orehold", 0));
            Assert.NotNull(MetalImport.CheapestSupplier(world.grid, town, Def("CopperOre"), out _));
            foreach ((ThingDef food, int _) in MetalImport.FoodsByDefName(town)) town.SetStoreCount(food, 0);
            town.SetStoreCount(StuffDefOf.WoodLog, 0);
            EraConditionBlocker broke = EraConditionBlockers.Explain(FiftyBronze(), EraConditionContext.Now());
            Assert.Equal("ore", broke.Key);
            Assert.EndsWith("and the town has no silver, food or timber to spare to buy a batch from its neighbours", broke.Blocker);

            // Silver enough for a batch: the town buys its ore by caravan, so ore is no longer what holds the age
            // back (round 6, builder seed 99: 300 iron ore bought every 30 days while the line said none was in reach).
            town.AddStore(EconomyThingDefOf.Silver, 5000);
            EraConditionBlocker rich = EraConditionBlockers.Explain(FiftyBronze(), EraConditionContext.Now());
            Assert.NotEqual("ore", rich.Key);
            Assert.DoesNotContain("within the town's reach", rich.Blocker ?? "");
        }

        [Fact]
        public void With_ore_in_reach_the_order_is_work_under_way_and_with_the_store_full_the_line_says_so()
        {
            (CoreWorld _, Settlement town, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze");
            town.AddStore(Def("CopperOre"), 500);
            Assert.Null(EraConditionBlockers.Explain(FiftyBronze(), EraConditionContext.Now()).Blocker);

            town.AddStore(Bronze, MetalStore.Target(map, Bronze));
            EraConditionBlocker full = EraConditionBlockers.Explain(FiftyBronze(), EraConditionContext.Now());
            Assert.Equal("demand", full.Key);
            Assert.Equal("nothing calls for bronze: it is cast for arms, armour, buildings and the town's own store of it, and none wants more now",
                full.Blocker);
        }

        [Fact]
        public void The_furnace_bill_the_store_orders_round_trips_through_Scribe()
        {
            (CoreWorld world, Settlement town, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze");
            town.AddStore(Def("CopperOre"), 500);
            CoreRecipeDef step = SmeltingInitiative.Plan(map).Keys.First(r => MaterialLadder.ProductCount(r, Bronze) > 0);
            ThingDef furnace = SmeltingInitiative.UsersNewestFirst(step).First();
            Thing built = ThingMaker.MakeThing(furnace, GenStuff.DefaultStuffFor(furnace));
            GenSpawn.Spawn(built, SettlementReach.BandCell(map)!.Value + new IntVec3(2, 0, 2), map);
            SmeltingInitiative.Run(map);
            Bill_Production bill = ((ThingWithComps)built).GetComp<CompBillGiver>()!.BillStack.Bills.OfType<Bill_Production>().Single(b => ReferenceEquals(b.recipe, step));

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Find.World = loaded;
            CoreMap back = loaded.Settlements.Single(s => s.name == "Tinless").InteriorMap!;
            Thing again = back.listerThings.ThingsOfDef(furnace).Single();
            Bill_Production reloaded = ((ThingWithComps)again).GetComp<CompBillGiver>()!.BillStack.Bills.OfType<Bill_Production>().Single(b => ReferenceEquals(b.recipe, step));
            Assert.Equal(bill.targetCount, reloaded.targetCount);
        }
    }
}
