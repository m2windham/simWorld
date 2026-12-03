using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.Crafting
{
    /// <summary>
    /// An industrial town that has learned Electricity electrifies its works (backlog item 44): it raises the electric
    /// smelter as its steel and copper works, and <c>Building.SettlementPower</c> lays the generator and the conduit to
    /// run it. RimWorld's player builds the smelter the day the research lands; the settlement is that player.
    /// <para/>
    /// <b>Why.</b> Measured on five seeds over 600 days (Dec 3 health check): every town reached the Industrial age and
    /// none left it. The way out asks for a grid in service for 60 days, and the only thing in the town that ever asked
    /// for power was a house heater, which towns at 20-27 C never wanted. The smelter was raised only when the armoury
    /// happened to want steel at the moment steel lay spare, so most towns never built it. Real towns did not electrify
    /// to heat houses: the first power stations ran mills, works and lights, and the electric furnace was the steel
    /// works of the electric age.
    /// <para/>
    /// <b>What it raises.</b> Each researched bench that works only with power (<see cref="PoweredBench.IsPoweredWorks"/>),
    /// once, when the town has work for it (some recipe of it whose fixed inputs the town has or can come by: an iron or
    /// copper vein it can reach, ore on the map or in its ledger) and can build it (its metal is spare now, or the town
    /// can make that metal: the bloomery cements the steel the smelter is built of, because the blueprint itself asks
    /// for it through <see cref="MaterialLadder.ConstructionMetalWanted"/>). Beside the smithy, like every furnace
    /// (<see cref="SmeltingInitiative"/>). A town with no ore of any kind raises nothing: it has nothing to smelt.
    /// <para/>
    /// The old furnace goes on working until the new one has power (<see cref="MaterialLadder.BenchFor"/>), so a town is
    /// never left without its steel while the grid goes up. Stateless: the blueprint is the record.
    /// </summary>
    public static class Electrification
    {
        /// <summary>Places the blueprint of the first researched powered works the town wants and has none of; returns
        /// whether one was placed. Called from <see cref="SmeltingInitiative.Run"/>.</summary>
        public static bool RaiseWorks(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (map.settlementCompound == null) return false;
            IReadOnlyList<ThingDef> all = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                ThingDef def = all[i];
                if (!PoweredBench.IsPoweredWorks(def) || !def.IsResearchFinished || GenConstruct.BlueprintDefFor(def) == null) continue;
                if (SettlementWorksInitiative.CountBuiltOrPlanned(map, def) > 0) continue;
                if (!HasWorkFor(map, def) || !CanBuild(map, def)) continue;
                SmeltingInitiative.Place(map, def);
                return SettlementWorksInitiative.CountBuiltOrPlanned(map, def) > 0;
            }
            return false;
        }

        /// <summary>Whether some researched recipe worked at <paramref name="bench"/> has every fixed input on the map, in
        /// the town's ledger, or to be come by (a reachable vein, or a recipe the town can work).</summary>
        public static bool HasWorkFor(Map.Map map, ThingDef bench)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (bench == null) throw new ArgumentNullException(nameof(bench));
            IReadOnlyList<RecipeDef> recipes = bench.AllRecipes;
            for (int r = 0; r < recipes.Count; r++)
            {
                RecipeDef recipe = recipes[r];
                if (!recipe.AvailableNow || recipe.ingredients == null || recipe.ingredients.Count == 0) continue;
                bool all = true;
                foreach (IngredientCount ingredient in recipe.ingredients)
                {
                    ThingDef? input = Guild.FixedDefOf(ingredient);
                    if (input == null || !Gettable(map, input))
                    {
                        all = false;
                        break;
                    }
                }
                if (all) return true;
            }
            return false;
        }

        /// <summary>Whether every metal <paramref name="bench"/>'s cost list asks for is spare now or can be made.</summary>
        public static bool CanBuild(Map.Map map, ThingDef bench)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (bench == null) throw new ArgumentNullException(nameof(bench));
            if (bench.costList == null) return true;
            foreach (ThingDefCountClass cost in bench.costList)
            {
                List<StuffCategoryDef>? categories = cost.thingDef?.stuffProps?.categories;
                if (categories == null || !categories.Contains(MaterialLadderDefOf.Metallic)) continue;
                if (MaterialLadder.Spare(map, cost.thingDef!) >= cost.count) continue;
                if (!MaterialLadder.CanGet(map, cost.thingDef!)) return false;
            }
            return true;
        }

        private static bool Gettable(Map.Map map, ThingDef def) =>
            MaterialLadder.OnMap(map, def) > 0
            || HuntingInitiative.SettlementFor(map)?.StoreCountOf(def) > 0
            || MaterialLadder.CanGet(map, def);
    }
}
