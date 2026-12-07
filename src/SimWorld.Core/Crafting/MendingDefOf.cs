using SimWorld.AI;
using SimWorld.Defs;

namespace SimWorld.Crafting
{
    /// <summary>The JobDef <see cref="JobGiver_MendApparel"/> issues, in its own <c>[DefOf]</c> class rather
    /// than appended to a shared one (CLAUDE.md).</summary>
    [DefOf]
    public static class MendingDefOf
    {
        /// <summary>Carries material to a bench and mends a worn piece the pawn has on
        /// (<see cref="JobDriver_MendApparel"/>).</summary>
        public static JobDef MendApparel = null!;
    }
}
