using System;
using System.Collections.Generic;
using SimWorld.Defs;

namespace SimWorld.Crafting
{
    /// <summary>
    /// Chooses which candidate ItemStacks satisfy a bill's recipe (RimWorld:
    /// <c>WorkGiver_DoBill.TryFindBestBillIngredients</c>, ported over <see cref="ItemStack"/> candidates
    /// instead of map Things — stockpile scanning and distance ordering land with the Map/AI module).
    /// <paramref name="candidates"/> is assumed already ordered by whatever priority the caller wants
    /// (nearest first, typically); this never reorders it.
    /// </summary>
    public static class BillIngredientsFinder
    {
        internal const float Epsilon = 0.0001f;

        /// <summary>
        /// Fills <paramref name="chosen"/> with one entry per stack (or partial stack) consumed and returns
        /// true, or clears it and returns false when the recipe's ingredient slots cannot all be filled from
        /// <paramref name="candidates"/>.
        /// </summary>
        public static bool TryFindBestIngredients(Bill bill, IReadOnlyList<ItemStack> candidates, List<ItemStack> chosen)
        {
            if (bill == null) throw new ArgumentNullException(nameof(bill));
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            if (chosen == null) throw new ArgumentNullException(nameof(chosen));

            chosen.Clear();
            List<IngredientCount>? ingredients = bill.recipe.ingredients;
            if (ingredients == null || ingredients.Count == 0) return false;

            // How much of each candidate stack is still unclaimed; carried across ingredient slots so one
            // plentiful pile can satisfy more than one slot, and a slot can span several piles (splitting).
            var remaining = new int[candidates.Count];
            for (int i = 0; i < candidates.Count; i++) remaining[i] = candidates[i].Count;

            IngredientValueGetter valueGetter = bill.recipe.IngredientValueGetter;
            bool allowMixing = bill.recipe.allowMixingIngredients;

            foreach (IngredientCount ingredient in ingredients)
            {
                float need = ingredient.GetBaseCount();

                // Unmixed, a slot is filled from one def: the first, in the caller's order, that can fill it on
                // its own (RimWorld's no-mix search tries each available def in turn). Locking to whatever lay
                // nearest made a parka (80 of hide, cloth or wool) fail on a 75-stack of cloth beside the bench
                // while 150 hides lay next to it, though the settlement's own stock check
                // (SettlementBillStock.SlotMet, "one def enough on its own") already called the bill fillable.
                ThingDef? lockedDef = null;
                if (!allowMixing)
                {
                    lockedDef = FirstDefThatFills(bill, ingredient, candidates, remaining, valueGetter, need);
                    if (lockedDef == null)
                    {
                        chosen.Clear();
                        return false;
                    }
                }

                for (int i = 0; i < candidates.Count && need > Epsilon; i++)
                {
                    if (remaining[i] <= 0) continue;
                    ItemStack stack = candidates[i];

                    if (!allowMixing && lockedDef != null && stack.Def != lockedDef) continue;
                    if (!bill.ingredientFilter.Allows(stack)) continue;
                    if (!ingredient.filter.Allows(stack)) continue;

                    float valuePerUnit = valueGetter.ValuePerUnitOf(stack.Def);
                    if (valuePerUnit <= 0f) continue;

                    int neededUnits = (int)Math.Ceiling(need / valuePerUnit - Epsilon);
                    if (neededUnits < 1) neededUnits = 1;
                    int takeUnits = Math.Min(remaining[i], neededUnits);
                    if (takeUnits <= 0) continue;

                    chosen.Add(stack with { Count = takeUnits });
                    remaining[i] -= takeUnits;
                    need -= takeUnits * valuePerUnit;
                    lockedDef = stack.Def;
                }

                if (need > Epsilon)
                {
                    chosen.Clear();
                    return false;
                }
            }
            return true;
        }

        /// <summary>The first def among <paramref name="candidates"/>, in their order, whose unclaimed stacks the
        /// slot accepts add up to <paramref name="need"/>; null when no single def does.</summary>
        private static ThingDef? FirstDefThatFills(Bill bill, IngredientCount ingredient, IReadOnlyList<ItemStack> candidates,
            int[] remaining, IngredientValueGetter valueGetter, float need)
        {
            var tried = new HashSet<ThingDef>();
            for (int i = 0; i < candidates.Count; i++)
            {
                ThingDef def = candidates[i].Def;
                if (!tried.Add(def)) continue;
                float valuePerUnit = valueGetter.ValuePerUnitOf(def);
                if (valuePerUnit <= 0f) continue;

                float total = 0f;
                for (int j = i; j < candidates.Count; j++)
                {
                    ItemStack stack = candidates[j];
                    if (stack.Def != def || remaining[j] <= 0) continue;
                    if (!bill.ingredientFilter.Allows(stack) || !ingredient.filter.Allows(stack)) continue;
                    total += remaining[j] * valuePerUnit;
                }
                if (total >= need - Epsilon) return def;
            }
            return null;
        }
    }
}
