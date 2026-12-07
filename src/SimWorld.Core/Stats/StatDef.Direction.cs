namespace SimWorld.Defs
{
    /// <summary>
    /// Which way a stat is good for the people it belongs to, so a line that moves it can say whether it is a gain
    /// or a cost (<see cref="God.View.EffectSide"/>, host request REQ 010). Its own partial file so the field never
    /// touches the Defs-layer or pipeline halves other lanes edit.
    /// </summary>
    public partial class StatDef
    {
        /// <summary>
        /// Whether a higher value is better for the pawn: true for nearly every stat (speeds, yields, thresholds
        /// before shock). False where a higher value hurts, as <c>MentalBreakThreshold</c> does: a higher threshold
        /// means a breakdown at a better mood. SimWorld's own field, not a RimWorld one.
        /// </summary>
        public bool higherIsBetter = true;
    }
}
