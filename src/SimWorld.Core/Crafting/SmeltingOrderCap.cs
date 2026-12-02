using System;

using SimWorld.Defs;

namespace SimWorld.Crafting
{
    /// <summary>
    /// How much of a smelting step's want a furnace's bill holds open at once (backlog item 10). <see
    /// cref="SmeltingInitiative.Plan"/> sizes each step to the whole of what the smithies and the building sites
    /// still want, so an Information-age town that wants plate and rifles for everybody put a standing order for
    /// thousands of bars on its bloomery with no ore in town (seed 99, Dec 1 arc: 3,072 steel and 3,840 iron). A real
    /// smith takes the order the metal on hand can fill and one more batch to send the miners for, and takes the next
    /// as the ore comes in.
    /// <para/>
    /// So a bill's open count (its target less what is on the map) is held to what the step's inputs on hand, on the
    /// map or in the settlement's stores, can make, plus <see cref="OpenBatchIterations"/> more. The rest of the want
    /// is not lost: the plan is remade every pass, and as ore is dug and smelted the cap rises with it. Nor does the
    /// cap starve the chain: the extra batch is what <see cref="AI.MiningInitiative"/> reads as ore to dig, and what
    /// the step below is sized to. Translation, recorded in <c>docs/status.json</c> (crafting): RimWorld's player
    /// sets "do until you have X" by hand.
    /// <para/>
    /// Stateless. Nothing here draws from <see cref="Sim.Rand"/>.
    /// </summary>
    public static class SmeltingOrderCap
    {
        /// <summary>
        /// The iterations a bill holds open past what its inputs on hand make: one batch for the miners and the step
        /// below to fill. Unsourced, a working smith's order book; pinned by a test that a bill with no ore stays a
        /// batch and grows as ore arrives, not by this number.
        /// </summary>
        public const int OpenBatchIterations = 5;

        /// <summary><paramref name="target"/>, the plan's count for <paramref name="recipe"/>'s product, held to
        /// what is on the map now plus what the inputs on hand make plus one batch.</summary>
        public static int Capped(Map.Map map, RecipeDef recipe, int target)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (recipe == null) throw new ArgumentNullException(nameof(recipe));
            if (recipe.products == null || recipe.products.Count == 0) return target;
            ThingDef product = recipe.products[0].thingDef;
            int per = Math.Max(1, MaterialLadder.ProductCount(recipe, product));
            int onMap = MaterialLadder.OnMap(map, product);
            int open = target - onMap;
            if (open <= 0) return target;
            long allowed = ((long)MakeableIterations(map, recipe) + OpenBatchIterations) * per;
            return onMap + (int)Math.Min(open, allowed);
        }

        /// <summary>How many times <paramref name="recipe"/> could run on the inputs the town holds, on the map and in
        /// its stores. A recipe with no fixed input is not held back by this.</summary>
        public static int MakeableIterations(Map.Map map, RecipeDef recipe)
        {
            if (recipe.ingredients == null) return int.MaxValue / 2;
            World.Settlement? settlement = AI.HuntingInitiative.SettlementFor(map);
            int iterations = int.MaxValue / 2;
            foreach (IngredientCount ingredient in recipe.ingredients)
            {
                ThingDef? input = Guild.FixedDefOf(ingredient);
                if (input == null) continue;
                int per = Math.Max(1, (int)Math.Ceiling(ingredient.GetBaseCount()));
                int held = MaterialLadder.OnMap(map, input) + (settlement?.StoreCountOf(input) ?? 0);
                iterations = Math.Min(iterations, held / per);
            }
            return iterations;
        }
    }
}
