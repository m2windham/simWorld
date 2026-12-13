using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// <b>The age's advice weighs what the land gives</b> (backlog 115; translation: citizen-initiated construction).
    /// Serves the first age, Sticks and stones, whose gate is "half the people sleep under their own roof", and every
    /// run that crosses it on a map short of timber; the Classical age's three-quarters asks the same question of its
    /// own plans.
    ///
    /// <para/><b>Why</b> (soak 2026-12-12, seed 99, a map with 1 to 5 trees). Before any house plan was known the
    /// stall already named the plan the town could dig (<see cref="DwellingMaterials.LeastShort"/>, PR 196). Once one
    /// was known it named nothing but an edict: a played town that had learned Windbreak shelters first built wood-walled
    /// huts and waited about 90 days on logs nobody could cut, with the pit house, the same age's other plan, never
    /// named. Hands-off went to pit houses and left the age on day 128, against 163 to 260 for the played towns.
    ///
    /// <para/><b>What it does.</b> When the plan a town raises now (<see cref="DwellingMaterials.PlanToRaise"/>) falls
    /// short of what the land gives it for the houses it still has to raise, and a plan of the same age not yet learned
    /// would fall strictly less short, <see cref="BetterPlanToLearn"/> names that plan, the material the known one waits
    /// on, and the plan it would replace. <see cref="Research.EraConditionBlockers"/> turns that into the stall line
    /// and the research the age waits on, so the research agenda and a player reading the line are pointed at it, as
    /// they are before the first plan is known. Nothing is named while the known plan can be raised, however slowly,
    /// and nothing of a later age: a plan of the age past the town's is renewal's business, not the gate's.
    ///
    /// <para/><b>Real-life analogue.</b> The peoples of the treeless plains and steppe did not wait on timber they did
    /// not have: the Plains and Plateau earth lodges and pit houses, the sod houses of the Nebraska and Dakota
    /// homesteaders, and the turf houses of Iceland were each the house of a land without trees, chosen because of it.
    ///
    /// <para/>Read-only, and nothing here draws from <see cref="Rand"/>.
    /// </summary>
    public static class HousePlanAdvice
    {
        /// <summary>A plan not yet learned that the land would carry better than the one the town raises.</summary>
        public sealed class Advice
        {
            internal Advice(DwellingDef raised, ThingDef shortOf, List<DwellingDef> better)
            {
                Raised = raised;
                ShortOf = shortOf;
                Better = better;
            }

            /// <summary>The plan the town raises now.</summary>
            public DwellingDef Raised { get; }

            /// <summary>What that plan falls shortest of.</summary>
            public ThingDef ShortOf { get; }

            /// <summary>The unlearned plans of the same age that fall least short, in ladder order.</summary>
            public IReadOnlyList<DwellingDef> Better { get; }
        }

        /// <summary>
        /// The unlearned plans of the newest known plan's age that would fall strictly less short of what
        /// <paramref name="settlements"/> can get (<see cref="DwellingMaterials.Obtainable"/>) than the plans they raise
        /// now, counted over the houses each still has to raise; null when no plan is known, the known plan is short of
        /// nothing, or no unlearned plan of its age does better. See the class remarks.
        /// </summary>
        public static Advice? BetterPlanToLearn(IReadOnlyList<World.Settlement> settlements)
        {
            if (settlements == null) throw new ArgumentNullException(nameof(settlements));
            DwellingDef? newest = DwellingUtility.PreferredDwellingDef();
            if (newest == null) return null;
            var unknown = new List<DwellingDef>();
            IReadOnlyList<DwellingDef> ladder = DwellingUtility.Ladder;
            for (int i = 0; i < ladder.Count; i++)
            {
                if (!ladder[i].IsResearchFinished && ReferenceEquals(ladder[i].era, newest.era)) unknown.Add(ladder[i]);
            }
            if (unknown.Count == 0) return null;

            DwellingDef? raised = null;
            long raisedShort = 0;
            var shortBy = new SortedDictionary<string, (ThingDef Def, long By)>(StringComparer.Ordinal);
            var unknownShort = new long[unknown.Count];
            for (int s = 0; s < settlements.Count; s++)
            {
                Map.Map? map = settlements[s].InteriorMap;
                if (map == null) continue;
                int toRaise = HousesStillToRaise(settlements[s], map);
                if (toRaise == 0) continue;
                DwellingDef? plan = DwellingMaterials.PlanToRaise(map);
                if (plan == null) continue;
                raised ??= plan;
                var held = new Dictionary<ThingDef, int>();
                foreach (KeyValuePair<ThingDef, int> kv in DwellingMaterials.CostOf(map, plan))
                {
                    long by = Math.Max(0L, (long)kv.Value * toRaise - Held(map, kv.Key, held));
                    if (by == 0) continue;
                    raisedShort += by;
                    shortBy[kv.Key.defName] = (kv.Key, (shortBy.TryGetValue(kv.Key.defName, out var had) ? had.By : 0) + by);
                }
                for (int u = 0; u < unknown.Count; u++)
                {
                    foreach (KeyValuePair<ThingDef, int> kv in DwellingMaterials.CostOf(map, unknown[u]))
                    {
                        unknownShort[u] += Math.Max(0L, (long)kv.Value * toRaise - Held(map, kv.Key, held));
                    }
                }
            }
            if (raised == null || raisedShort == 0) return null;

            long best = long.MaxValue;
            for (int u = 0; u < unknown.Count; u++) best = Math.Min(best, unknownShort[u]);
            if (best >= raisedShort) return null;
            var better = new List<DwellingDef>();
            for (int u = 0; u < unknown.Count; u++)
            {
                if (unknownShort[u] == best) better.Add(unknown[u]);
            }
            ThingDef? worst = null;
            long worstBy = 0;
            foreach ((ThingDef def, long by) in shortBy.Values)
            {
                if (by > worstBy)
                {
                    worst = def;
                    worstBy = by;
                }
            }
            return new Advice(raised, worst!, better);
        }

        /// <summary>The households of <paramref name="settlement"/> that have no finished house of their own on
        /// <paramref name="map"/> to sleep in: one house each still to raise, at least one while any household is
        /// counted at all.</summary>
        internal static int HousesStillToRaise(World.Settlement settlement, Map.Map map)
        {
            int households = DwellingUtility.Households(settlement).Count;
            if (households == 0) return 0;
            int standing = 0;
            IReadOnlyList<Dwelling> dwellings = DwellingUtility.DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                Dwelling d = dwellings[i];
                if (d.beingDemolished || d.replacedById != 0) continue;
                if (d.completedTick != Building.UnknownBuiltTick || d.IsComplete(map)) standing++;
            }
            return Math.Max(1, households - standing);
        }

        private static int Held(Map.Map map, ThingDef material, Dictionary<ThingDef, int> held)
        {
            if (!held.TryGetValue(material, out int n))
            {
                n = DwellingMaterials.Obtainable(map, material);
                held[material] = n;
            }
            return n;
        }
    }
}
