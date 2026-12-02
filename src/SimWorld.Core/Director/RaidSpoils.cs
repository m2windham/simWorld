using System.Collections.Generic;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.World;

namespace SimWorld.Director
{
    /// <summary>
    /// Which of a settlement's goods a raiding party would actually carry off, as content
    /// (<see cref="RaidSpoilsDefOf.RaidSpoils"/>). Everything is spoils unless it is named here as bulk.
    /// </summary>
    public sealed class RaidSpoilsDef : Def
    {
        /// <summary>Goods of these categories are too heavy for what they are worth to carry away.</summary>
        public List<ThingCategoryDef> bulkCategories = new List<ThingCategoryDef>();

        /// <summary>Single goods that are bulk without their whole category being so (timber, ore, coal).</summary>
        public List<ThingDef> bulkThings = new List<ThingDef>();
    }

    /// <summary>The one <see cref="RaidSpoilsDef"/>, bound in its own class so no shared DefOf file is edited.</summary>
    [DefOf]
    public static class RaidSpoilsDefOf
    {
        public static RaidSpoilsDef RaidSpoils = null!;
    }

    /// <summary>
    /// What a raid is sized from and what it takes: the market value of what a band of raiders could carry off,
    /// not of everything stacked in the yard.
    ///
    /// <para/><b>A translation, recorded.</b> RimWorld sizes raids from all of a colony's wealth, wood and
    /// stone blocks included (<c>WealthWatcher</c>). Here the storyteller reads only the settlement's goods
    /// ledger, and a town that cut far more timber than it burned (seed 2025, Dec 1: 62k logs, about 74k of its
    /// 91k wealth) drew raids twice the size of its neighbours' for a woodpile no raider would ever carry home.
    /// Raiding parties in history went for what was light and worth the walk back: grain and meat, livestock,
    /// metal, cloth, coin and plate. They did not haul away firewood, quarried stone, ore or coal; those are a
    /// town's work, not its treasure. So a raid answers to the treasure: bulk goods, named in content
    /// (<c>RaidSpoilsDefs/RaidSpoils.xml</c>), count for neither the raid's size nor its loot. People are
    /// still counted separately by the threat curve, exactly as before.
    /// </summary>
    public static class RaidSpoils
    {
        /// <summary>Whether raiders would carry this off. Unknown or absent content counts everything, as before.</summary>
        public static bool WorthCarryingOff(ThingDef def)
        {
            if (def == null) return false;
            RaidSpoilsDef? spoils = RaidSpoilsDefOf.RaidSpoils;
            if (spoils == null) return true;
            if (spoils.bulkThings.Contains(def)) return false;
            if (def.thingCategories != null)
            {
                for (int i = 0; i < def.thingCategories.Count; i++)
                {
                    if (spoils.bulkCategories.Contains(def.thingCategories[i])) return false;
                }
            }
            return true;
        }

        /// <summary>Market value of the settlement's stores that raiders would carry off.</summary>
        public static float ValueOf(Settlement settlement)
        {
            float total = 0f;
            foreach (KeyValuePair<ThingDef, int> entry in settlement.Stores)
            {
                if (entry.Value <= 0 || !WorthCarryingOff(entry.Key)) continue;
                total += TradeUtility.BaseMarketValue(entry.Key) * entry.Value;
            }
            return total;
        }
    }
}
