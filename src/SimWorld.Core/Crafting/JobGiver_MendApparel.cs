using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.Crafting
{
    /// <summary>
    /// Sends a citizen to mend the most worn piece they have on (backlog item 34, <see cref="Mending"/>): a
    /// <see cref="MendingDefOf.MendApparel"/> job at a bench that makes it, with a stack of its material. Sits in
    /// the humanlike tree just under <see cref="JobGiver_OptimizeApparel"/>, so a citizen with a sound spare lying
    /// about changes into it first, and one without patches the old piece. Gated by the piece itself: only a
    /// piece worn under half, with a quality step left, is ever looked at, so a citizen in sound clothes costs one
    /// pass over what they have on.
    /// </summary>
    public sealed class JobGiver_MendApparel : ThinkNode_JobGiver
    {
        protected override Job? TryGiveJob(Pawn pawn)
        {
            if (pawn.apparel == null || pawn.Map == null || !pawn.RaceProps.Humanlike) return null;
            if (pawn.carryTracker?.CarriedThing != null) return null;

            ThingWithComps? worst = null;
            IReadOnlyList<ThingWithComps> worn = pawn.apparel.WornApparel;
            for (int i = 0; i < worn.Count; i++)
            {
                if (!Mending.WantsMending(pawn, worn[i])) continue;
                if (worst == null || ApparelWear.Condition(worn[i]) < ApparelWear.Condition(worst)) worst = worn[i];
            }
            if (worst == null) return null;

            if (!Mending.TryFindMend(pawn.Map, worst, pawn, out Thing? bench, out Thing? material, out int count)) return null;
            return new Job(MendingDefOf.MendApparel, bench!, material!) { count = count };
        }
    }
}
