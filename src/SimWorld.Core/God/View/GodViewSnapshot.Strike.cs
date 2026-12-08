using System.Collections.Generic;

namespace SimWorld.God.View
{
    /// <summary>
    /// The read half of the strike seam (backlog 72) — see <c>GodCommands.Strike.cs</c> for the write half. Computed
    /// on first read and cached, like <see cref="Civilizations"/> and <see cref="VisitingTraders"/>, and for the same
    /// reason: this partial file cannot widen a constructor declared in <c>GodViewSnapshot.cs</c>.
    /// </summary>
    public sealed partial class GodViewSnapshot
    {
        private IReadOnlyList<StrikeOptionView>? strikeOptions;
        private IReadOnlyList<StrikeUnderwayView>? strikesUnderway;

        /// <summary>Every enemy camp within march of one of our towns, per town, with whether a war party can go now
        /// and why not. Empty, never null, when there is none.</summary>
        public IReadOnlyList<StrikeOptionView> StrikeOptions => strikeOptions ??= StrikeOptionView.Now();

        /// <summary>Every war party away from home now.</summary>
        public IReadOnlyList<StrikeUnderwayView> StrikesUnderway => strikesUnderway ??= StrikeUnderwayView.Now();
    }
}
