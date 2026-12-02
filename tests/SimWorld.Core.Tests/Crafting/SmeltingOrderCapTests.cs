using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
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
    /// Backlog item 10: a smith does not take an order for thousands of bars with no ore in town. A furnace's bill
    /// holds open what its inputs on hand make and one batch more, and grows as the ore comes in
    /// (<see cref="SmeltingOrderCap"/>).
    /// </summary>
    [Collection("GlobalDefs")]
    public class SmeltingOrderCapTests : ContentTestBase
    {
        public SmeltingOrderCapTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static CoreRecipeDef Recipe(string name) => DefDatabase<CoreRecipeDef>.GetNamed(name);

        private static Thing Spawn(CoreMap map, string def, int x, int z, int count = 1, string? stuff = null)
        {
            Thing t = ThingMaker.MakeThing(Def(def), stuff == null ? null : Def(stuff));
            t.stackCount = count;
            return GenSpawn.Spawn(t, new IntVec3(x, 0, z), map);
        }

        private static Bill_Production? BillOn(Thing bench, string recipe) =>
            ((ThingWithComps)bench).GetComp<CompBillGiver>()!.BillStack.Bills.OfType<Bill_Production>().SingleOrDefault(b => b.recipe.defName == recipe);

        private static int Open(CoreMap map, Bill_Production bill, string product) => bill.targetCount - MaterialLadder.OnMap(map, Def(product));

        /// <summary>A town of spearmen that wants steel swords for all of them, with a bloomery and no iron.</summary>
        private CoreMap SteelHungryTown(out Thing bloomery)
        {
            foreach (string p in new[] { "StoneTools", "Iron", "Steel", "SteelWeapons" })
                Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
            var map = new CoreMap(50, 50, TerrainDefOf.Soil);
            Spawn(map, "Smithy", 20, 20);
            bloomery = Spawn(map, "Bloomery", 22, 20);
            Spawn(map, "MineableSteel", 45, 45);
            for (int i = 0; i < 30; i++)
            {
                Pawn p = NewHuman("Spearman" + i);
                GenSpawn.Spawn(p, new IntVec3(2 + i, 0, 2), map);
                p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def("MeleeWeapon_Spear"), Def("Bronze")));
            }
            return map;
        }

        [Fact]
        public void With_no_iron_in_town_the_bloomery_holds_one_batch_and_takes_more_as_iron_comes_in()
        {
            CoreMap map = SteelHungryTown(out Thing bloomery);
            OutfittingInitiative.Run(map);
            CoreRecipeDef cementation = Recipe("Make_Steel_Cementation");
            int per = MaterialLadder.ProductCount(cementation, Def("Steel"));
            int wanted = SmeltingInitiative.Plan(map)[cementation];
            Assert.True(wanted > (SmeltingOrderCap.OpenBatchIterations + 10) * per, "the comparison is empty: the town wants only " + wanted + " steel");

            SmeltingInitiative.Run(map);
            Bill_Production steel = BillOn(bloomery, "Make_Steel_Cementation")!;
            Assert.Equal(SmeltingOrderCap.OpenBatchIterations * per, Open(map, steel, "Steel"));
            // The iron step under it is a batch too, so the miners are sent for a batch of ore, not a mountain.
            Bill_Production iron = BillOn(bloomery, "Smelt_Iron")!;
            Assert.True(Open(map, iron, "Iron") <= SmeltingOrderCap.OpenBatchIterations * MaterialLadder.ProductCount(Recipe("Smelt_Iron"), Def("Iron")));
            Assert.True(Open(map, iron, "Iron") > 0, "the batch sends nobody for ore");

            // A hundred iron comes in: ten cementations' worth is taken on, still a batch past it.
            int ironPer = (int)cementation.ingredients!.Single(i => i.filter.Allows(Def("Iron"))).count;
            Spawn(map, "Iron", 24, 24, 10 * ironPer);
            SmeltingInitiative.Run(map);
            Assert.Equal((10 + SmeltingOrderCap.OpenBatchIterations) * per, Open(map, steel, "Steel"));
        }

        [Fact]
        public void The_cap_never_raises_a_target_and_leaves_a_met_one_alone()
        {
            CoreMap map = SteelHungryTown(out _);
            CoreRecipeDef cementation = Recipe("Make_Steel_Cementation");
            Spawn(map, "Steel", 25, 25, 40);
            Assert.Equal(30, SmeltingOrderCap.Capped(map, cementation, 30));
            Assert.Equal(41, SmeltingOrderCap.Capped(map, cementation, 41));
            Assert.Equal(40 + SmeltingOrderCap.OpenBatchIterations * MaterialLadder.ProductCount(cementation, Def("Steel")),
                SmeltingOrderCap.Capped(map, cementation, 100000));
        }

        [Fact]
        public void A_capped_bill_round_trips_through_Scribe()
        {
            CoreMap map = SteelHungryTown(out Thing bloomery);
            OutfittingInitiative.Run(map);
            SmeltingInitiative.Run(map);
            int target = BillOn(bloomery, "Make_Steel_Cementation")!.targetCount;

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Thing again = loaded.listerThings.ThingsOfDef(Def("Bloomery")).Single();
            Assert.Equal(target, BillOn(again, "Make_Steel_Cementation")!.targetCount);
        }
    }
}
