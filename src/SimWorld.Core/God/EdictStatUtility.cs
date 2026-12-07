using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Stats;

namespace SimWorld.God
{
    /// <summary>
    /// What the edicts in force do to one citizen's stats (<see cref="EdictDef.statFactors"/>,
    /// <see cref="EdictDef.statOffsets"/>). <see cref="Stats.StatWorker.GetValueUnfinalized"/> folds these into
    /// its offset and factor passes beside traits, hediffs and genes, the place RimWorld's own
    /// <c>StatWorker</c> folds an ideoligion's precepts: an edict is the precept the whole civilization keeps.
    /// <para/>
    /// Only the civilization's own people are touched. <see cref="EdictWorker.AppliesTo"/> answers "any
    /// humanlike" by default, which is harmless for a mood thought nobody else has, but a raider must not study
    /// faster because the town chartered a university.
    /// </summary>
    public static class EdictStatUtility
    {
        /// <summary>The summed <see cref="EdictDef.statOffsets"/> on <paramref name="stat"/> for <paramref name="pawn"/>.</summary>
        public static float OffsetFor(Pawn pawn, StatDef stat)
        {
            float offset = 0f;
            // The era's path in force, as a second precept everyone keeps (EraPathDef).
            EraPathDef? path = Find.God.EraPaths.Current;
            if (path != null && path.statOffsets.Count > 0 && EraPaths.Reaches(pawn))
            {
                offset += path.statOffsets.GetStatOffsetFromList(stat);
            }
            IReadOnlyList<EdictDef>? edicts = InForce();
            if (edicts == null) return offset;
            for (int i = 0; i < edicts.Count; i++)
            {
                EdictDef def = edicts[i];
                if (def.statOffsets.Count == 0 || !Reaches(def, pawn)) continue;
                offset += def.statOffsets.GetStatOffsetFromList(stat);
            }
            return offset;
        }

        /// <summary>The product of <see cref="EdictDef.statFactors"/> on <paramref name="stat"/> for <paramref name="pawn"/>.</summary>
        public static float FactorFor(Pawn pawn, StatDef stat)
        {
            float factor = 1f;
            EraPathDef? path = Find.God.EraPaths.Current;
            if (path != null && path.statFactors.Count > 0 && EraPaths.Reaches(pawn))
            {
                factor *= path.statFactors.GetStatFactorFromList(stat);
            }
            IReadOnlyList<EdictDef>? edicts = InForce();
            if (edicts == null) return factor;
            for (int i = 0; i < edicts.Count; i++)
            {
                EdictDef def = edicts[i];
                if (def.statFactors.Count == 0 || !Reaches(def, pawn)) continue;
                factor *= def.statFactors.GetStatFactorFromList(stat);
            }
            return factor;
        }

        /// <summary>The edicts in force, or null when none is, so a stat read with no edicts costs one check.</summary>
        private static IReadOnlyList<EdictDef>? InForce()
        {
            IReadOnlyList<EdictDef> edicts = Find.God.ActiveEdicts;
            return edicts.Count == 0 ? null : edicts;
        }

        /// <summary>Whether <paramref name="def"/>'s stat changes reach <paramref name="pawn"/>: one of the player's
        /// people, and someone the edict applies to (children are spared an edict that spares them).</summary>
        public static bool Reaches(EdictDef def, Pawn pawn) =>
            pawn.Faction != null && pawn.Faction.def.isPlayer && def.Worker.AppliesTo(pawn);
    }
}
