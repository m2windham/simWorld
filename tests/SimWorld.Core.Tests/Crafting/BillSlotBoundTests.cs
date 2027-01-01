using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// <see cref="WorkGiver_DoBill.SomeSlotCannotBeFilled"/> lets a bill check stop before gathering ingredients when
    /// some slot's whole stock on the map is short. These tests hold <see cref="WorkGiver_DoBill.TryFindBestBillIngredients"/>
    /// to the gather-and-choose it shortcuts, written out here, over random stock (meat and vegetables a piece either side
    /// of a slot's count, some of it claimed by someone else), on mixing and unmixed recipes; and check the shortcut is
    /// never taken when that path would have succeeded.
    /// </summary>
    [Collection("GlobalDefs")]
    public class BillSlotBoundTests : ContentTestBase
    {
        public BillSlotBoundTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static readonly string[] Stock = { "Meat_Generic", "RawPotatoes", "RawRice" };

        /// <summary>The check before the shortcut: every usable stack gathered, then chosen from.</summary>
        private static bool Plain(Bill_Production bill, Pawn pawn, Thing bench, out List<(Thing thing, int count)> takes)
        {
            takes = new List<(Thing, int)>();
            if (bill.recipe.ingredients == null || bill.recipe.ingredients.Count == 0) return true;
            CoreMap map = bench.Map!;
            List<Thing> candidates = WorkGiver_DoBill.IngredientCandidates(bill, bench, t =>
                map.reservationManager.CanReserve(pawn, t) && Reachability.CanReach(pawn, t, PathEndMode.ClosestTouch));
            return WorkGiver_DoBill.ChooseIngredients(bill, candidates, takes);
        }

        private static RecipeDef AdHoc(bool allowMixing, float meat, float veg)
        {
            var meatFilter = new ThingFilter();
            meatFilter.SetAllow(Def("Meat_Generic"), true);
            var vegFilter = new ThingFilter();
            vegFilter.SetAllow(Def("RawPotatoes"), true);
            vegFilter.SetAllow(Def("RawRice"), true);
            var recipe = new RecipeDef
            {
                defName = "TestBound_" + Guid.NewGuid().ToString("N"),
                workAmount = 100,
                allowMixingIngredients = allowMixing,
                ingredientValueGetterClass = typeof(IngredientValueGetter_Nutrition),
                ingredients = new List<IngredientCount>
                {
                    new IngredientCount { filter = meatFilter, count = meat },
                    new IngredientCount { filter = vegFilter, count = veg },
                },
                products = new List<ThingDefCountClass> { new ThingDefCountClass(Def("MealSimple"), 1) },
            };
            recipe.ResolveReferences();
            return recipe;
        }

        private static IEnumerable<RecipeDef> Recipes()
        {
            yield return DefDatabase<RecipeDef>.GetNamed("CookMealFine");
            yield return DefDatabase<RecipeDef>.GetNamed("CookMealLavish");
            yield return DefDatabase<RecipeDef>.GetNamed("CookMealSimple");
            yield return AdHoc(allowMixing: true, meat: 0.25f, veg: 0.25f);
            yield return AdHoc(allowMixing: false, meat: 0.25f, veg: 0.5f);
            yield return AdHoc(allowMixing: true, meat: 0.3f, veg: 1.7f);
        }

        [Fact]
        public void The_check_answers_as_the_plain_gather_and_choose_does()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            Thing bench = ThingMaker.MakeThing(Def("FueledStove"));
            GenSpawn.Spawn(bench, new IntVec3(5, 0, 5), map);
            Pawn cook = NewHuman("Cook");
            GenSpawn.Spawn(cook, new IntVec3(12, 0, 12), map);
            Pawn other = NewHuman("Other");
            GenSpawn.Spawn(other, new IntVec3(20, 0, 20), map);
            List<RecipeDef> recipes = Recipes().ToList();
            var rand = new RandomStream(50);
            int shortcut = 0, found = 0, refusedWithout = 0;

            for (int trial = 0; trial < 300; trial++)
            {
                foreach (Thing t in map.listerThings.AllThings.Where(t => t.def.category == ThingCategory.Item).ToList()) t.Destroy();
                int stacks = rand.Range(0, 7);
                for (int s = 0; s < stacks; s++)
                {
                    Thing item = ThingMaker.MakeThing(Def(Stock[rand.Range(0, Stock.Length)]));
                    // Meat is 0.05 a piece: up to ten pieces straddles a quarter, a third and half of nutrition.
                    item.stackCount = rand.Range(1, 11);
                    GenSpawn.Spawn(item, new IntVec3(rand.Range(0, 30), 0, rand.Range(0, 30)), map);
                    if (item.Spawned && rand.Range(0, 4) == 0) map.reservationManager.Reserve(other, item);
                }

                foreach (RecipeDef recipe in recipes)
                {
                    var bill = new Bill_Production(recipe);
                    bool plain = Plain(bill, cook, bench, out List<(Thing thing, int count)> plainTakes);
                    bool cannot = WorkGiver_DoBill.SomeSlotCannotBeFilled(bill, map, recipe.ingredients!);
                    bool got = WorkGiver_DoBill.TryFindBestBillIngredients(bill, cook, bench, out List<(Thing thing, int count)> takes);

                    Assert.Equal(plain, got);
                    Assert.Equal(plainTakes, takes);
                    Assert.False(cannot && plain, "the shortcut refused a bill the plain check fills: " + recipe.defName);
                    if (cannot) shortcut++;
                    if (plain) found++;
                    if (!plain && !cannot) refusedWithout++;
                }
                map.reservationManager.ReleaseAllClaimedBy(other);
            }
            // Every branch was reached: the shortcut, a bill filled, and a refusal the shortcut could not foresee.
            Assert.True(shortcut > 0, "the shortcut never fired");
            Assert.True(found > 0, "no bill was ever filled");
            Assert.True(refusedWithout > 0, "no refusal was left to the finder");
        }

        /// <summary>Four pieces of meat (0.2 nutrition) can never fill a quarter; five (0.25) may, so the check stays
        /// out of the finder's way there.</summary>
        [Fact]
        public void A_piece_under_the_count_is_short_and_the_count_itself_is_not()
        {
            var map = new CoreMap(12, 12, TerrainDefOf.Soil);
            RecipeDef recipe = AdHoc(allowMixing: true, meat: 0.25f, veg: 0.25f);
            var bill = new Bill_Production(recipe);
            Thing veg = ThingMaker.MakeThing(Def("RawPotatoes"));
            veg.stackCount = 30;
            GenSpawn.Spawn(veg, new IntVec3(2, 0, 2), map);
            Thing meat = ThingMaker.MakeThing(Def("Meat_Generic"));
            meat.stackCount = 4;
            GenSpawn.Spawn(meat, new IntVec3(3, 0, 3), map);
            Assert.True(WorkGiver_DoBill.SomeSlotCannotBeFilled(bill, map, recipe.ingredients!));
            meat.stackCount = 5;
            Assert.False(WorkGiver_DoBill.SomeSlotCannotBeFilled(bill, map, recipe.ingredients!));
            meat.Destroy();
            Assert.True(WorkGiver_DoBill.SomeSlotCannotBeFilled(bill, map, recipe.ingredients!));
        }
    }
}
