using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.Crafting
{
    /// <summary>
    /// A town's first claim on its steel is the power plant it has laid out, not another coat of armour: while a
    /// generator, turbine or battery planned or going up on the map still waits for a metal, the armoury makes
    /// nothing whose metal is that one (<see cref="OutfittingInitiative"/> asks before it sizes a bow, gun or armour
    /// bill).
    /// <para/>
    /// <b>Why.</b> A generator takes 100 steel at once; a helmet takes 15 and a mail shirt 40, and a smith picks up
    /// whatever lies in the stockpile the moment it is smelted. Measured on the metal lane's arc runs (seed 20/99,
    /// threats on): the town learned Electricity by day 470 and laid out its first generator, smelted steel every
    /// season after, and put all of it into chain shirts and plate. The generator stood as a blueprint from day 480
    /// to day 600, and the town never had power.
    /// <para/>
    /// <b>Translated, not ported.</b> In RimWorld the player decides which bill waits; here nobody does, and a town
    /// that has decided to build a plant is taken to want it built. Only plants and batteries hold the armoury, not
    /// heaters or conduits: a plant is one build that opens the age, while a heater per house is a steady draw that
    /// would hold the armour for years. The works the grid is raised for (the electric smelter,
    /// <see cref="PoweredBench.IsPoweredWorks"/>) holds it too: it is one build, and the reason for the plant. Stateless: the blueprints and frames are the record.
    /// </summary>
    public static class PowerFirst
    {
        /// <summary>Metal still owed to the power plants and batteries planned or going up on <paramref name="map"/>:
        /// a blueprint's whole fixed cost, a frame's <see cref="Frame.MaterialStillNeeded"/>.</summary>
        public static Dictionary<ThingDef, int> MetalOwedToPlants(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            var owed = new Dictionary<ThingDef, int>();
            foreach (ThingRequestGroup group in new[] { ThingRequestGroup.Blueprint, ThingRequestGroup.BuildingFrame })
            {
                IReadOnlyList<Thing> sites = map.listerThings.ThingsInGroup(group);
                for (int i = 0; i < sites.Count; i++)
                {
                    Thing t = sites[i];
                    if (!t.Spawned || !(t.def.entityToBuild is ThingDef built) || !(IsPlantOrStore(built) || PoweredBench.IsPoweredWorks(built)) || built.costList == null) continue;
                    foreach (ThingDefCountClass c in built.costList)
                    {
                        if (!IsMetal(c.thingDef)) continue;
                        int units = t is Frame frame ? frame.MaterialStillNeeded(c.thingDef) : c.count;
                        if (units > 0) owed[c.thingDef] = (owed.TryGetValue(c.thingDef, out int n) ? n : 0) + units;
                    }
                }
            }
            return owed;
        }

        /// <summary>Whether <paramref name="def"/> makes power or stores it: a plant (negative draw) or a battery.</summary>
        public static bool IsPlantOrStore(ThingDef def)
        {
            if (def?.comps == null) return false;
            foreach (CompProperties c in def.comps)
            {
                if (c is CompProperties_PowerBattery) return true;
                if (c is CompProperties_PowerTrader trader && trader.basePowerConsumption < 0f) return true;
            }
            return false;
        }

        /// <summary>
        /// Whether the armoury should hold <paramref name="recipe"/> back: some ingredient of it would be made of a
        /// metal a plant still waits for, by the metal the armoury would smelt for it (<see cref="Armoury.GoalMetal"/>).
        /// </summary>
        public static bool HoldsBack(Map.Map map, RecipeDef recipe, IReadOnlyDictionary<ThingDef, int> owed)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (owed == null || owed.Count == 0 || recipe?.ingredients == null) return false;
            var metals = new List<ThingDef>();
            foreach (IngredientCount ingredient in recipe.ingredients)
            {
                metals.Clear();
                foreach (ThingDef def in ingredient.filter.AllowedThingDefs)
                {
                    if (IsMetal(def)) metals.Add(def);
                }
                if (metals.Count == 0) continue;
                ThingDef? goal = Armoury.GoalMetal(map, recipe, metals);
                if (goal != null && owed.ContainsKey(goal)) return true;
            }
            return false;
        }

        private static bool IsMetal(ThingDef def) =>
            def.stuffProps?.categories != null && def.stuffProps.categories.Contains(MaterialLadderDefOf.Metallic);
    }
}
