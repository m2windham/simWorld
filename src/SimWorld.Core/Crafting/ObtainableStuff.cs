using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Crafting
{
    /// <summary>
    /// What a work bench is laid in when nothing it can be made of lies on the map and the map has no wood to fell
    /// (backlog 125).
    ///
    /// <para/><b>What was wrong.</b> <see cref="GenStuff.AffordableStuffFor(Map.Map, ThingDef)"/> falls back to wood
    /// "and goes to chop it" when the map holds none of anything. On a nearly treeless map (seed 99 keeps one to five
    /// trees, and every log is already owed to beds and doors) that blueprint never gets its wood: the smithy read
    /// "going up" from day 220 to day 900 while the Bronze age waited on it, and the stalled-site re-plan
    /// (<c>SettlementConstructionInitiative.ReplanStalledSites</c>) put it back in the same wood every pass, because
    /// the picker had no other answer.
    ///
    /// <para/><b>What a real town does.</b> It builds its forge in what it can get. Smithies in the treeless
    /// Near East and on the steppe were stone, clay and mud brick; timber was for those who had it. So when the
    /// wood a bench would wait on cannot come (none loose, none banked, and the standing trees already owed to other
    /// sites), the bench is laid in:
    /// <list type="number">
    /// <item>a stuff it can be made of that the settlement's ledger holds to spare (the ledger feeds a site,
    /// <see cref="Economy.SettlementBuildStock"/>), else</item>
    /// <item>stone blocks a stonecutter's table standing on the map can cut from chunks lying there or banked
    /// (<see cref="StonecutterInitiative"/> keeps the bills), the stone with the most to spare first.</item>
    /// </list>
    /// With neither, the answer is wood as before: there is nothing better to wait on. A house's bed is the dwelling
    /// planner's (<see cref="Building.HideBedding"/>). A door has no list above: when its wood cannot come it is hung
    /// in a hide or a mat the town holds (<see cref="MakeshiftStuff"/>, backlog 113), and otherwise waits on wood.
    ///
    /// <para/><b>The research bench is one</b> (backlog 115). On seed 99 its blueprint waited on logs from day 1, so
    /// the first age learned nothing at a bench for 190 days and its house plan stayed out of reach. A band on a
    /// treeless steppe lays its tools out on a hide by the fire; the bench takes hides (Leathery) the town holds to
    /// spare, which a band that hunts has within days.
    ///
    /// <para/>No draw; ties go by defName.
    /// </summary>
    public static class ObtainableStuff
    {
        /// <summary>
        /// The stuff <paramref name="def"/> should be laid in instead of <paramref name="fallback"/> on
        /// <paramref name="map"/>, or null to keep the fallback: when <paramref name="def"/> is neither a work bench
        /// nor a def with a makeshift stuff (a door, <see cref="MakeshiftStuff"/>), the fallback is not wood, or the
        /// wood can still come (<see cref="WoodCanCome"/>). A door takes only its makeshift stuff the town holds
        /// (<see cref="MakeshiftStuff.HeldFor"/>).
        /// </summary>
        public static ThingDef? InsteadOf(Map.Map map, ThingDef def, ThingDef fallback)
        {
            if (map == null || def == null || fallback == null) return null;
            if (!ReferenceEquals(fallback, StuffDefOf.WoodLog)) return null;
            bool bench = IsWorkBench(def);
            if (!bench && !MakeshiftStuff.HasAny(def)) return null;
            if (WoodCanCome(map, def)) return null;
            // A door is hung in a hide or a mat the town holds (backlog 113); a bench goes on below.
            if (!bench) return MakeshiftStuff.HeldFor(map, def);

            Settlement? settlement = AI.HuntingInitiative.SettlementFor(map);
            int need = def.costStuffCount;
            if (settlement != null)
            {
                foreach (ThingDef stuff in Candidates(def))
                {
                    if (ReferenceEquals(stuff, StuffDefOf.WoodLog)) continue;
                    int spare = MaterialLadder.OnMap(map, stuff) + settlement.StoreCountOf(stuff) - WoodStock.SitesLack(map, stuff);
                    if (spare >= def.CostListCountFor(stuff, stuff)) return stuff;
                }
            }

            ThingDef? best = null;
            int bestSpare = 0;
            foreach (KeyValuePair<ThingDef, int> cut in BlocksACutterCanMake(map, settlement))
            {
                if (!GenStuff.CanMake(cut.Key, def)) continue;
                int spare = cut.Value - WoodStock.SitesLack(map, cut.Key);
                if (spare < Math.Max(need, def.CostListCountFor(cut.Key, cut.Key))) continue;
                if (best == null || spare > bestSpare || (spare == bestSpare && string.CompareOrdinal(cut.Key.defName, best.defName) < 0))
                {
                    best = cut.Key;
                    bestSpare = spare;
                }
            }
            return best;
        }

        /// <summary>
        /// Whether a whole <paramref name="def"/>'s worth of wood can still come to its site: the wood loose on the
        /// map, banked in the ledger and standing in its trees at their growth now, less what every blueprint and
        /// frame already waits for. A tree farm that grows a log a day while three hundred are owed is not wood the
        /// next site will see.
        /// </summary>
        public static bool WoodCanCome(Map.Map map, ThingDef def)
        {
            ThingDef wood = StuffDefOf.WoodLog;
            float have = MaterialLadder.OnMap(map, wood);
            Settlement? settlement = AI.HuntingInitiative.SettlementFor(map);
            if (settlement != null) have += settlement.StoreCountOf(wood);
            IReadOnlyList<Thing> plants = map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant);
            for (int i = 0; i < plants.Count; i++)
            {
                if (plants[i] is Plant tree && tree.Spawned && ReferenceEquals(tree.def.plant?.harvestedThingDef, wood))
                {
                    have += tree.def.plant!.harvestYield * tree.Growth;
                }
            }
            return have - WoodStock.SitesLack(map, wood) >= def.CostListCountFor(wood, wood);
        }

        /// <summary>A building with a bill-giving comp, or the research bench: a work bench. The research bench
        /// gives no bills, but it is the one place research is done, and a town whose bench waits on wood that cannot
        /// come learns nothing at all (backlog 115).</summary>
        public static bool IsWorkBench(ThingDef def)
        {
            if (def != null && def.MadeFromStuff && ReferenceEquals(def, Research.ResearchWorkDefOf.ResearchBench)) return true;
            if (def?.comps == null || !def.MadeFromStuff) return false;
            for (int i = 0; i < def.comps.Count; i++)
            {
                if (def.comps[i] is CompProperties_BillGiver) return true;
            }
            return false;
        }

        /// <summary>The stuffs <paramref name="def"/> can be made of, in <see cref="GenStuff.DefaultStuffFor"/>'s order
        /// and then load order.</summary>
        private static IEnumerable<ThingDef> Candidates(ThingDef def)
        {
            var seen = new HashSet<ThingDef>();
            ThingDef[] chain = { StuffDefOf.WoodLog, StuffDefOf.Steel, StuffDefOf.BlocksGranite, StuffDefOf.Cloth };
            foreach (ThingDef stuff in chain)
            {
                if (GenStuff.CanMake(stuff, def) && seen.Add(stuff)) yield return stuff;
            }
            IReadOnlyList<ThingDef> all = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                if (GenStuff.CanMake(all[i], def) && seen.Add(all[i])) yield return all[i];
            }
        }

        /// <summary>
        /// Each kind of block a stonecutter's table standing (built, not planned) on <paramref name="map"/> could
        /// cut, and how many: the blocks already loose or banked plus what the chunks on the map and in the ledger
        /// would make, by an available stonecutting recipe. Empty with no table standing.
        /// </summary>
        public static Dictionary<ThingDef, int> BlocksACutterCanMake(Map.Map map, Settlement? settlement)
        {
            var made = new Dictionary<ThingDef, int>();
            if (!CutterStands(map)) return made;
            IReadOnlyList<RecipeDef> recipes = DefDatabase<RecipeDef>.AllDefsListForReading;
            for (int r = 0; r < recipes.Count; r++)
            {
                RecipeDef recipe = recipes[r];
                if (!StonecutterInitiative.IsStonecutting(recipe) || !recipe.AvailableNow || recipe.ingredients == null) continue;
                if (recipe.ingredients.Count != 1 || recipe.products == null || recipe.products.Count != 1) continue;
                ThingDef? chunk = Guild.FixedDefOf(recipe.ingredients[0]);
                if (chunk == null) continue;
                int perCut = Math.Max(1, (int)Math.Ceiling(recipe.ingredients[0].count));
                int chunks = MaterialLadder.OnMap(map, chunk) + (settlement?.StoreCountOf(chunk) ?? 0);
                ThingDef block = recipe.products[0].thingDef;
                int blocks = chunks / perCut * recipe.products[0].count;
                if (!made.ContainsKey(block)) blocks += MaterialLadder.OnMap(map, block) + (settlement?.StoreCountOf(block) ?? 0);
                made[block] = (made.TryGetValue(block, out int already) ? already : 0) + blocks;
            }
            return made;
        }

        private static bool CutterStands(Map.Map map)
        {
            IReadOnlyList<ThingDef> all = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                if (!StonecutterInitiative.IsStonecutterBenchDef(all[i])) continue;
                IReadOnlyList<Thing> built = map.listerThings.ThingsOfDef(all[i]);
                for (int b = 0; b < built.Count; b++)
                {
                    if (built[b].Spawned) return true;
                }
            }
            return false;
        }
    }
}
