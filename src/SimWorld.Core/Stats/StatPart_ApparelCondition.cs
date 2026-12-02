using SimWorld.Pawns;

namespace SimWorld.Stats
{
    /// <summary>
    /// A worn-out garment keeps you less warm and stops less of a blow. Under
    /// <see cref="ApparelWear.WornFraction"/> of its hit points a piece of apparel's stat is scaled by
    /// <c>0.5 + condition</c>: whole at half its hit points, 0.6 at the <see cref="ApparelWear.FloorFraction"/>
    /// wear leaves a worn piece at. SimWorld's own (RimWorld scores a tattered piece lower but leaves its
    /// insulation and armour alone); it is what makes a ragged coat a decision rather than a label. A request
    /// for anything but a piece of apparel, a pawn included, passes through unchanged.
    /// </summary>
    public sealed class StatPart_ApparelCondition : StatPart
    {
        public override void TransformValue(StatRequest req, ref float val)
        {
            if (!req.HasThing || req.Thing!.def.apparel == null) return;
            val *= Factor(ApparelWear.Condition(req.Thing));
        }

        /// <summary>The multiplier at <paramref name="condition"/> (0..1 of hit points).</summary>
        public static float Factor(float condition) =>
            condition >= ApparelWear.WornFraction ? 1f : 0.5f + condition;
    }
}
