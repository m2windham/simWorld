using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Stats;

namespace SimWorld.Crafting
{
    /// <summary>
    /// <b>A doorway closed with what there is</b> (backlog 113). What a thing is made of when its proper stuff cannot
    /// come: a door hung as a hide flap or a woven mat (<see cref="ThingDef.makeshiftStuffCategories"/>).
    ///
    /// <para/><b>Why.</b> On the playstyle bench's seed 99, a nearly treeless steppe, hide bedding (PR 188) let the
    /// first pit houses take their beds, but every door still waited on logs that no tree on the map could give
    /// (<see cref="GenStuff.AffordableStuffFor(Map.Map, ThingDef)"/> falls back to wood "and goes to chop it").
    /// Real pit houses and earth lodges, and the tents and yurts of peoples with no timber, closed their doorways with
    /// a hide flap, a felt curtain or a woven mat; a plank door was for those who had planks.
    ///
    /// <para/><b>Only when wood cannot come.</b> A makeshift stuff is never the planner's pick while the def's
    /// ordinary stuffs can be had: <see cref="GenStuff.AffordableStuffFor(Map.Map, ThingDef)"/> skips it, so a town
    /// on a wooded map hangs wooden doors exactly as before, loose hides or not. When the wood the def would wait on
    /// cannot come (<see cref="ObtainableStuff.WoodCanCome"/>: none loose, none banked, the standing trees already
    /// owed to other sites), it is hung in the makeshift stuff the town holds most of to spare
    /// (<see cref="HeldFor"/>), ties by defName. With none held it waits on wood as before.
    ///
    /// <para/><b>A worse door.</b> A flap stops the wind, not a raider: the def's
    /// <see cref="ThingDef.makeshiftStatFactors"/> apply on top of the stuff's own factors (<see cref="StatFactor"/>),
    /// so a hide door has fewer hit points than a wooden one. Nothing here draws from <see cref="Sim.Rand"/>.
    /// </summary>
    public static class MakeshiftStuff
    {
        /// <summary>Whether <paramref name="def"/> names any makeshift stuff category.</summary>
        public static bool HasAny(ThingDef def) => def.makeshiftStuffCategories != null && def.makeshiftStuffCategories.Count > 0;

        /// <summary>Whether <paramref name="def"/> could be made of <paramref name="stuff"/> only through its makeshift
        /// categories: every category the two share is one of them.</summary>
        public static bool IsMakeshift(ThingDef stuff, ThingDef def)
        {
            if (!HasAny(def) || stuff?.stuffProps?.categories == null || def.stuffCategories == null) return false;
            bool shares = false;
            foreach (StuffCategoryDef category in def.stuffCategories)
            {
                if (!stuff.stuffProps.categories.Contains(category)) continue;
                if (!def.makeshiftStuffCategories!.Contains(category)) return false;
                shares = true;
            }
            return shares;
        }

        /// <summary>
        /// The makeshift stuff <paramref name="def"/> is made of on <paramref name="map"/> when its wood cannot come:
        /// of those the town holds a whole one's worth of to spare (on the map and in the ledger, less what every
        /// blueprint and frame already waits for: <see cref="MaterialLadder.Spare"/>), the one with the most to spare,
        /// the first by defName on a tie. Null when it holds none.
        /// </summary>
        public static ThingDef? HeldFor(Map.Map map, ThingDef def)
        {
            if (!HasAny(def)) return null;
            ThingDef? best = null;
            int bestSpare = 0;
            IReadOnlyList<ThingDef> all = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                ThingDef stuff = all[i];
                if (!IsMakeshift(stuff, def)) continue;
                int need = def.CostListCountFor(stuff, stuff);
                if (need <= 0) continue;
                int spare = MaterialLadder.Spare(map, stuff);
                if (spare < need) continue;
                if (best == null || spare > bestSpare || (spare == bestSpare && string.CompareOrdinal(stuff.defName, best.defName) < 0))
                {
                    best = stuff;
                    bestSpare = spare;
                }
            }
            return best;
        }

        /// <summary>The factor <paramref name="def"/>'s <see cref="ThingDef.makeshiftStatFactors"/> put on
        /// <paramref name="stat"/> when it is made of <paramref name="stuff"/> and that stuff is makeshift for it; 1
        /// otherwise.</summary>
        public static float StatFactor(ThingDef? def, ThingDef? stuff, StatDef stat)
        {
            if (def?.makeshiftStatFactors == null || stuff == null || !IsMakeshift(stuff, def)) return 1f;
            return def.makeshiftStatFactors.GetStatFactorFromList(stat);
        }
    }
}
