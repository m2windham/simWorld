using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Crafting
{
    /// <summary>
    /// Mending (backlog item 34): a citizen whose shirt, coat or helmet is worn under
    /// <see cref="ApparelWear.WornFraction"/> takes a little of its material to the bench that makes it, patches
    /// it whole again, and wears it on, instead of the town making a new one.
    ///
    /// <para/><b>Why.</b> Before this, a piece under half its hit points was replaced outright and the old one cut
    /// up: forty cloth for a new shirt every time the old one wore thin, and on a metal-poor map a dented helmet
    /// stayed dented, because fifteen steel for a new one never came (seed 102 at day 840: thirteen citizens in
    /// ragged helmets while the helmet bill waited on steel). People have always mended first and replaced last:
    /// a patch on the elbow, a darned sock, a smith beating out a dent. RimWorld has no mending in its base game;
    /// this is SimWorld's own, recorded as a translation in <c>docs/status.json</c>.
    ///
    /// <para/><b>The rule.</b> A piece can be mended at a bench standing on the map that makes it (any recipe of
    /// that bench whose product is the piece's def), with the material that recipe takes: the piece's own stuff
    /// first, otherwise anything the recipe would accept. A mend puts the piece back to its full hit points,
    /// costs <see cref="MaterialShare"/> of the recipe's material and <see cref="WorkShare"/> of its work for the
    /// share of hit points restored, and leaves the piece one quality step lower: a patched coat is not the coat
    /// it was. An awful piece is past mending and is replaced as before, so a garment is patched two or three
    /// times in its life and then made again. The wearer does the mending (crafting must not be disabled for
    /// them); a child's clothes are still made new.
    ///
    /// <para/><b>Mend before replacing.</b> While a worn piece can be mended now, the outfitting and armoury
    /// planners do not count it as a gap (<see cref="DueForReplacing"/>), so the tailor does not cut a new shirt
    /// for somebody about to patch the old one. Once the material runs out or the piece is past mending it is
    /// counted again, exactly as before.
    ///
    /// <para/>Stateless beyond the piece itself: hit points and quality are already saved with the thing.
    /// </summary>
    public static class Mending
    {
        /// <summary>Share of the recipe's material a mend takes, per share of hit points it restores. A patch
        /// is a scrap, not a new garment. SimWorld's own figure.</summary>
        public const float MaterialShare = 0.25f;

        /// <summary>Share of the recipe's work a mend takes, per share of hit points it restores. SimWorld's own
        /// figure.</summary>
        public const float WorkShare = 0.5f;

        /// <summary>The quality a piece is left at after a mend, or null when it is past mending.</summary>
        public static QualityCategory? QualityAfterMend(Thing piece)
        {
            if (piece == null) throw new ArgumentNullException(nameof(piece));
            CompQuality? quality = (piece as ThingWithComps)?.GetComp<CompQuality>();
            if (quality == null || quality.Quality == QualityCategory.Awful) return null;
            return quality.Quality - 1;
        }

        /// <summary>A piece <paramref name="wearer"/> could mend: worn under half, with a quality step left, and a
        /// wearer able to craft.</summary>
        public static bool WantsMending(Pawn wearer, Thing piece)
        {
            if (wearer == null) throw new ArgumentNullException(nameof(wearer));
            if (piece == null) throw new ArgumentNullException(nameof(piece));
            if (!ApparelWear.IsWorn(piece) || QualityAfterMend(piece) == null) return false;
            return wearer.RaceProps.Humanlike && !wearer.WorkTagIsDisabled(WorkTags.Crafting);
        }

        /// <summary>The recipe <paramref name="bench"/> makes <paramref name="def"/> with, or null.</summary>
        public static RecipeDef? RecipeFor(Thing bench, ThingDef def)
        {
            if (bench == null) throw new ArgumentNullException(nameof(bench));
            IReadOnlyList<RecipeDef> recipes = bench.def.AllRecipes;
            for (int i = 0; i < recipes.Count; i++)
            {
                List<ThingDefCountClass>? products = recipes[i].products;
                if (products == null || recipes[i].ingredients == null || recipes[i].ingredients!.Count == 0) continue;
                for (int p = 0; p < products.Count; p++)
                {
                    if (ReferenceEquals(products[p].thingDef, def)) return recipes[i];
                }
            }
            return null;
        }

        /// <summary>The materials a mend of <paramref name="piece"/> by <paramref name="recipe"/> may take, best
        /// first: the piece's own stuff, then whatever else the recipe's first ingredient accepts.</summary>
        public static List<ThingDef> MaterialsFor(Thing piece, RecipeDef recipe)
        {
            var materials = new List<ThingDef>();
            ThingFilter filter = recipe.ingredients![0].filter;
            if (piece.Stuff != null && filter.Allows(piece.Stuff)) materials.Add(piece.Stuff);
            foreach (ThingDef def in filter.AllowedThingDefs)
            {
                if (!materials.Contains(def)) materials.Add(def);
            }
            return materials;
        }

        /// <summary>Share of its hit points a mend would restore to <paramref name="piece"/>.</summary>
        public static float MissingShare(Thing piece) => 1f - ApparelWear.Condition(piece);

        /// <summary>Units of material a mend of <paramref name="piece"/> by <paramref name="recipe"/> takes: at
        /// least one.</summary>
        public static int MaterialCount(Thing piece, RecipeDef recipe) =>
            Math.Max(1, (int)Math.Ceiling(recipe.ingredients![0].GetBaseCount() * MaterialShare * MissingShare(piece)));

        /// <summary>Work a mend of <paramref name="piece"/> by <paramref name="recipe"/> takes.</summary>
        public static float WorkAmount(Thing piece, RecipeDef recipe) =>
            Math.Max(1f, recipe.WorkAmountTotal(piece.Stuff) * WorkShare * MissingShare(piece));

        /// <summary>
        /// Where <paramref name="wearer"/> could mend <paramref name="piece"/> on <paramref name="map"/>: a bench that
        /// makes it and is in use, and a stack of a material it takes with enough on it. With
        /// <paramref name="reachFor"/> set, the bench and the stack must also be ones that pawn can reserve and
        /// reach; without it (a planner asking whether mending is in prospect) any on the map count.
        /// </summary>
        public static bool TryFindMend(Map.Map map, Thing piece, Pawn? reachFor, out Thing? bench, out Thing? material, out int count)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (piece == null) throw new ArgumentNullException(nameof(piece));
            bench = null;
            material = null;
            count = 0;
            IReadOnlyList<Thing> benches = map.listerThings.ThingsInGroup(ThingRequestGroup.PotentialBillGiver);
            for (int b = 0; b < benches.Count; b++)
            {
                Thing candidate = benches[b];
                if (!candidate.Spawned || !PoweredBench.UsableNow(candidate)) continue;
                RecipeDef? recipe = RecipeFor(candidate, piece.def);
                if (recipe == null) continue;
                if (reachFor != null && (!map.reservationManager.CanReserve(reachFor, candidate)
                    || !Reachability.CanReach(reachFor, candidate, PathEndMode.Touch))) continue;
                int needed = MaterialCount(piece, recipe);
                foreach (ThingDef def in MaterialsFor(piece, recipe))
                {
                    IReadOnlyList<Thing> stacks = map.listerThings.ThingsOfDef(def);
                    for (int s = 0; s < stacks.Count; s++)
                    {
                        Thing stack = stacks[s];
                        if (!stack.Spawned || stack.stackCount < needed) continue;
                        if (reachFor != null && (!map.reservationManager.CanReserve(reachFor, stack)
                            || !Reachability.CanReach(reachFor, stack, PathEndMode.ClosestTouch))) continue;
                        bench = candidate;
                        material = stack;
                        count = needed;
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Whether a worn <paramref name="piece"/> on <paramref name="wearer"/> is due for a new one rather than a
        /// mend: it is worn, and either past mending or with nothing to mend it with on the map now. What the
        /// outfitting and armoury planners read in place of <see cref="ApparelWear.IsWorn"/>.
        /// </summary>
        public static bool DueForReplacing(Pawn wearer, Thing piece)
        {
            if (!ApparelWear.IsWorn(piece)) return false;
            if (wearer?.Map == null || !WantsMending(wearer, piece)) return true;
            return !TryFindMend(wearer.Map, piece, null, out _, out _, out _);
        }

        /// <summary>The piece <paramref name="wearer"/> should mend next at <paramref name="bench"/> with
        /// <paramref name="material"/>: the most worn piece they have on that the bench makes and the material
        /// suits. Null when there is none.</summary>
        public static ThingWithComps? PieceToMend(Pawn wearer, Thing bench, ThingDef material)
        {
            ThingWithComps? best = null;
            IReadOnlyList<ThingWithComps> worn = wearer.apparel.WornApparel;
            for (int i = 0; i < worn.Count; i++)
            {
                ThingWithComps piece = worn[i];
                if (!WantsMending(wearer, piece)) continue;
                RecipeDef? recipe = RecipeFor(bench, piece.def);
                if (recipe == null || !MaterialsFor(piece, recipe).Contains(material)) continue;
                if (best == null || ApparelWear.Condition(piece) < ApparelWear.Condition(best)) best = piece;
            }
            return best;
        }

        /// <summary>Makes <paramref name="piece"/> whole and takes a quality step off it.</summary>
        public static void Mend(ThingWithComps piece)
        {
            if (piece == null) throw new ArgumentNullException(nameof(piece));
            QualityCategory? after = QualityAfterMend(piece);
            if (after == null) return;
            piece.HitPoints = piece.MaxHitPoints;
            piece.GetComp<CompQuality>()!.SetQuality(after.Value);
        }
    }
}
