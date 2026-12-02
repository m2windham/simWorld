using System.Collections.Generic;

using SimWorld.Things;
using SimWorld.Thoughts;

namespace SimWorld.Pawns
{
    /// <summary>
    /// A citizen minds going about in rags: active while anything they wear is under
    /// <see cref="ApparelWear.RaggedFraction"/> of its hit points. One small stage, SimWorld's own wording and
    /// figure. A settlement that keeps up with its tailoring never sees it, because a shirt is replaced around a
    /// quarter of its hit points and a coat at half; it shows when the hide or cloth runs out, which is the
    /// moment it should.
    /// </summary>
    public sealed class ThoughtWorker_ApparelThreadbare : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            IReadOnlyList<ThingWithComps>? worn = pawn?.apparel?.WornApparel;
            if (worn == null) return ThoughtState.Inactive;
            for (int i = 0; i < worn.Count; i++)
            {
                if (ApparelWear.IsRagged(worn[i])) return ThoughtState.ActiveDefault;
            }
            return ThoughtState.Inactive;
        }
    }
}
