using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreRecipeDef = SimWorld.Crafting.RecipeDef;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// Backlog item 10, part 3: "bill queues balloon with no ingredients" (seed 99, Dec 1 arc: a bloomery holding
    /// 3,072 steel and 3,840 iron orders with no ore in town). The settlement re-plans its furnace bills every rare
    /// tick, so the thing to pin is the repeated pass, not one call: run the planners that queue a furnace's bills
    /// (<see cref="OutfittingInitiative"/> for the want, <see cref="SmeltingInitiative"/> for the bills) many times
    /// over, with no ore and no metal in town, and the order book must neither grow nor duplicate. A smith takes
    /// the order the metal on hand fills and one batch to send the miners for (<see cref="SmeltingOrderCap"/>).
    /// The other half: with ore in town the same passes open the bill to what the ore makes, and a smith takes it up.
    /// </summary>
    [Collection("GlobalDefs")]
    public class BillQueueBoundTests : ContentTestBase
    {
        /// <summary>Passes of the planners: a rare tick each, so 60 is about a day of re-planning.</summary>
        private const int Passes = 60;

        public BillQueueBoundTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static CoreRecipeDef Recipe(string name) => DefDatabase<CoreRecipeDef>.GetNamed(name);

        private static Thing Spawn(CoreMap map, string def, int x, int z, int count = 1)
        {
            Thing t = ThingMaker.MakeThing(Def(def));
            t.stackCount = count;
            return GenSpawn.Spawn(t, new IntVec3(x, 0, z), map);
        }

        private static BillStack Stack(Thing bench) => ((ThingWithComps)bench).GetComp<CompBillGiver>()!.BillStack;

        private static Bill_Production? BillOn(Thing bench, string recipe) =>
            Stack(bench).Bills.OfType<Bill_Production>().SingleOrDefault(b => b.recipe.defName == recipe);

        /// <summary>What a bill still has to make: its target less what is on the map.</summary>
        private static int Open(CoreMap map, Bill_Production bill) =>
            bill.targetCount - MaterialLadder.OnMap(map, bill.recipe.products![0].thingDef);

        private static int Per(Bill_Production bill) =>
            MaterialLadder.ProductCount(bill.recipe, bill.recipe.products![0].thingDef);

        private static void Pass(CoreMap map)
        {
            OutfittingInitiative.Run(map);
            SmeltingInitiative.Run(map);
        }

        /// <summary>Thirty spearmen whose town knows steel swords, with a smithy, a bloomery, and no iron, no
        /// iron ore and no steel anywhere: the shape of seed 99's Information-age town.</summary>
        private CoreMap SteelHungryTown(out Thing bloomery, out List<Pawn> citizens)
        {
            foreach (string p in new[] { "StoneTools", "Iron", "Steel", "SteelWeapons" })
                Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
            var map = new CoreMap(50, 50, TerrainDefOf.Soil);
            Spawn(map, "Smithy", 20, 20);
            bloomery = Spawn(map, "Bloomery", 22, 20);
            Spawn(map, "MineableSteel", 45, 45);
            citizens = new List<Pawn>();
            for (int i = 0; i < 30; i++)
            {
                Pawn p = NewHuman("Spearman" + i);
                GenSpawn.Spawn(p, new IntVec3(2 + i, 0, 2), map);
                p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def("MeleeWeapon_Spear"), Def("Bronze")));
                citizens.Add(p);
            }
            return map;
        }

        [Fact]
        public void Re_planning_with_no_ore_in_town_never_grows_or_duplicates_the_furnace_orders()
        {
            CoreMap map = SteelHungryTown(out Thing bloomery, out _);
            OutfittingInitiative.Run(map);

            // The comparison is not empty: the town's whole want is many times what one batch would hold.
            Dictionary<CoreRecipeDef, int> plan = SmeltingInitiative.Plan(map);
            CoreRecipeDef cementation = Recipe("Make_Steel_Cementation");
            int steelPer = MaterialLadder.ProductCount(cementation, Def("Steel"));
            Assert.True(plan[cementation] > 10 * SmeltingOrderCap.OpenBatchIterations * steelPer,
                "the town wants only " + plan[cementation] + " steel; the test would prove nothing");

            Pass(map);
            List<string> first = Stack(bloomery).Bills.Select(b => b.recipe.defName + "=" + ((Bill_Production)b).targetCount).ToList();
            Assert.NotEmpty(first);

            for (int pass = 1; pass < Passes; pass++)
            {
                Pass(map);
                IReadOnlyList<Bill> bills = Stack(bloomery).Bills;
                // One bill per recipe: the pass updates the standing order, it never adds a second.
                Assert.Equal(bills.Count, bills.Select(b => b.recipe).Distinct().Count());
                foreach (Bill bill in bills)
                {
                    var production = (Bill_Production)bill;
                    Assert.Equal(BillRepeatMode.TargetCount, production.repeatMode);
                    Assert.True(Open(map, production) <= SmeltingOrderCap.OpenBatchIterations * Per(production),
                        bill.recipe.defName + " holds " + Open(map, production) + " open on pass " + pass + " with nothing to make it from");
                }
            }

            // And the book after a day of re-planning is the book after the first pass, to the bar.
            Assert.Equal(first, Stack(bloomery).Bills.Select(b => b.recipe.defName + "=" + ((Bill_Production)b).targetCount).ToList());
        }

        [Fact]
        public void With_ore_in_town_the_same_passes_open_the_iron_order_to_the_ore_and_a_smith_takes_it_up()
        {
            CoreMap map = SteelHungryTown(out Thing bloomery, out List<Pawn> citizens);
            CoreRecipeDef smeltIron = Recipe("Smelt_Iron");
            int orePer = (int)smeltIron.ingredients!.Single().count;
            const int Batches = 10;
            int ore = Batches * orePer;
            for (int placed = 0, x = 23; placed < ore; x++)
            {
                int stack = System.Math.Min(Def("IronOre").stackLimit, ore - placed);
                Spawn(map, "IronOre", x, 22, stack);
                placed += stack;
            }

            OutfittingInitiative.Run(map);
            int ironPer = MaterialLadder.ProductCount(smeltIron, Def("Iron"));
            int wanted = SmeltingInitiative.Plan(map)[smeltIron] - MaterialLadder.OnMap(map, Def("Iron"));
            Assert.True(wanted > (Batches + SmeltingOrderCap.OpenBatchIterations) * ironPer,
                "the town wants only " + wanted + " iron; the cap would not bind");

            for (int pass = 0; pass < Passes; pass++) Pass(map);

            Bill_Production iron = BillOn(bloomery, "Smelt_Iron")!;
            // Every batch the ore makes, and one more for the miners: no less (the ore is worked) and no more.
            Assert.Equal((Batches + SmeltingOrderCap.OpenBatchIterations) * ironPer, Open(map, iron));
            Assert.True(iron.ShouldDoNow(), "the iron order is paused with its ore beside the furnace");
            Assert.Equal("Smelt_Iron", WorkGiver_DoBill.FindBill(citizens[0], ((ThingWithComps)bloomery).GetComp<CompBillGiver>()!)?.recipe.defName);
        }

        [Fact]
        public void A_re_planned_order_book_round_trips_through_Scribe()
        {
            CoreMap map = SteelHungryTown(out _, out _);
            for (int pass = 0; pass < 5; pass++) Pass(map);
            Thing bloomery = map.listerThings.ThingsOfDef(Def("Bloomery")).Single();
            List<string> before = Stack(bloomery).Bills.Select(b => b.recipe.defName + "=" + ((Bill_Production)b).targetCount).ToList();

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Thing again = loaded.listerThings.ThingsOfDef(Def("Bloomery")).Single();
            Assert.Equal(before, Stack(again).Bills.Select(b => b.recipe.defName + "=" + ((Bill_Production)b).targetCount).ToList());
        }
    }
}
