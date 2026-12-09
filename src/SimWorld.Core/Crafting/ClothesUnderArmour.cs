using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.Crafting
{
    /// <summary>
    /// The tailor does not sew a garment for somebody the armoury is about to put in armour worn in the same place
    /// (backlog item 38). A hide robe is worn on the middle layer, torso and legs, and so is every coat of armour:
    /// a citizen in a robe takes a hide coat, mail or plate the day one is ready, and the robe is left lying.
    ///
    /// <para/><b>What it cost.</b> On four 360-day runs (seeds 99, 101, 102 and 2025) the founders shed 10 to 18
    /// sound robes for hide coats in the first ninety days, and the tailors then sewed 19 to 35 more, at forty hides
    /// each, of which 12 to 19 were shed sound again for armour: robes made for the same people the armoury was
    /// making hide coats for, from the same hides, so the coats and the winter parkas waited on them
    /// (<see cref="ClothesFirst"/> holds the armour back while clothes are owed).
    ///
    /// <para/><b>Why the planner and not the robe.</b> Real tribal dress wore a hide cuirass over a tunic, and moving
    /// the robe to the skin layer would say so; but then a citizen in a shirt would never be counted for a robe, and
    /// the robe exists for warmth (the exposure lane: children in shirts froze when a quake opened the houses). So
    /// the robe keeps its place and the tailor keeps making it for whoever will not be in armour: babies, whom the
    /// armoury never arms (<see cref="ArmsBearers"/>), and every citizen of a town with no armour it can make now.
    /// Who ends the day in a robe is unchanged; only the robes made to be shed are not made.
    ///
    /// <para/>Read off the armoury's own plan (<see cref="Armoury.BestArmourRecipes"/> and its stop-gaps) and its own
    /// count of who would wear a piece (<see cref="Armoury.WouldWear"/>), so a garment is held back for exactly the
    /// citizens the armour bill is set for.
    /// </summary>
    public static class ClothesUnderArmour
    {
        /// <summary>The armour the settlement on <paramref name="map"/> is making now: the best of each place and
        /// the stop-gaps worked while the best waits on its metal.</summary>
        public static List<ThingDef> PlannedArmour(Map.Map map)
        {
            var planned = new List<ThingDef>();
            foreach (RecipeDef recipe in Armoury.BestArmourRecipes(map)) Add(planned, recipe);
            foreach (RecipeDef recipe in Armoury.StopGapArmourRecipes(map)) Add(planned, recipe);
            return planned;
        }

        /// <summary>
        /// True when <paramref name="pawn"/> will put on a piece of <paramref name="planned"/> armour that would
        /// take <paramref name="clothing"/>'s place, so sewing them <paramref name="clothing"/> only makes something
        /// to be shed. False for armour itself, for a garment no planned armour conflicts with, and for anybody the
        /// armoury does not count.
        /// </summary>
        public static bool ArmourComingInstead(Pawn pawn, ThingDef clothing, IReadOnlyList<ThingDef> planned)
        {
            if (pawn == null || clothing?.apparel == null || Armoury.IsArmour(clothing)) return false;
            var one = new[] { pawn };
            for (int i = 0; i < planned.Count; i++)
            {
                if (!planned[i].apparel!.ConflictsWith(clothing.apparel)) continue;
                if (Armoury.WouldWear(planned[i], one) > 0) return true;
            }
            return false;
        }

        private static void Add(List<ThingDef> planned, RecipeDef recipe)
        {
            ThingDef? product = recipe.products?[0].thingDef;
            if (product?.apparel != null && !planned.Contains(product)) planned.Add(product);
        }
    }
}
