using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.Crafting
{
    /// <summary>
    /// Worn-out clothes are replaced before anybody is fitted for armour made of the same material (backlog item 8).
    /// In 600-day runs the armoury's hide-armour bill took the town's leather as fast as hunters brought it in, and
    /// two citizens in three wore ragged parkas for most of the run because a parka needs 80 leather and there was
    /// never 80 lying spare. Putting clothes above armour on the bench (<see cref="OutfittingInitiative"/>) does not
    /// cure that: a bench passes over a bill it cannot gather ingredients for and works the next one, so the armour
    /// kept eating the hides in smaller lots before a parka's worth could pile up. A town short of hides patches its people's winter coats before it makes leather
    /// jerkins, so while anybody's worn-out clothing waits on a material, armour that takes that material waits
    /// too. It only ever holds a bill back; once the coats are made the armour bill comes back on the next pass.
    ///
    /// <para/>Only replacements count (<see cref="OutfittingInitiative.WantsReplacing"/>), not citizens who have
    /// never owned a piece: a robe nobody's robe needs replacing does not hold armour up. This port's own rule, the
    /// same shape as <see cref="PowerFirst.HoldsBack"/>; RimWorld leaves bill order to the player.
    /// </summary>
    public static class ClothesFirst
    {
        /// <summary>The materials that clothing recipes on <paramref name="benches"/> need for citizens whose
        /// worn-out pieces they would replace.</summary>
        public static HashSet<ThingDef> OwedToClothes(IReadOnlyList<Thing> benches, IReadOnlyList<Pawn> citizens)
        {
            if (benches == null) throw new ArgumentNullException(nameof(benches));
            if (citizens == null) throw new ArgumentNullException(nameof(citizens));
            var owed = new HashSet<ThingDef>();
            var seen = new HashSet<RecipeDef>();
            for (int b = 0; b < benches.Count; b++)
            {
                if (!benches[b].Spawned) continue;
                IReadOnlyList<RecipeDef> recipes = benches[b].def.AllRecipes;
                for (int r = 0; r < recipes.Count; r++)
                {
                    RecipeDef recipe = recipes[r];
                    if (!seen.Add(recipe) || !IsClothing(recipe) || !recipe.AvailableNow || recipe.ingredients == null) continue;
                    if (!AnyWantsReplacing(recipe, citizens)) continue;
                    foreach (IngredientCount ingredient in recipe.ingredients)
                    {
                        foreach (ThingDef def in ingredient.filter.AllowedThingDefs) owed.Add(def);
                    }
                }
            }
            return owed;
        }

        /// <summary>Whether the armour <paramref name="recipe"/> should wait: some ingredient it takes could only be
        /// one of the materials <paramref name="owed"/> to clothing.</summary>
        public static bool HoldsBack(RecipeDef recipe, HashSet<ThingDef> owed)
        {
            if (owed == null || owed.Count == 0 || recipe?.ingredients == null || !Armoury.IsArmourRecipe(recipe)) return false;
            foreach (IngredientCount ingredient in recipe.ingredients)
            {
                bool any = false, allOwed = true;
                foreach (ThingDef def in ingredient.filter.AllowedThingDefs)
                {
                    any = true;
                    if (!owed.Contains(def)) { allOwed = false; break; }
                }
                if (any && allOwed) return true;
            }
            return false;
        }

        private static bool IsClothing(RecipeDef recipe) =>
            OutfittingInitiative.IsOutfitting(recipe) && recipe.products!.TrueForAll(p => p.thingDef.IsApparel)
            && !Armoury.IsArmourRecipe(recipe);

        private static bool AnyWantsReplacing(RecipeDef recipe, IReadOnlyList<Pawn> citizens)
        {
            for (int p = 0; p < recipe.products!.Count; p++)
            {
                ThingDef product = recipe.products[p].thingDef;
                for (int c = 0; c < citizens.Count; c++)
                {
                    if (OutfittingInitiative.WantsReplacing(citizens[c], product)) return true;
                }
            }
            return false;
        }
    }
}
