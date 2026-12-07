using SimWorld.Defs;
using SimWorld.Sim;

namespace SimWorld.God.View
{
    /// <summary>
    /// The player's answer to an era's choice (host ux-plan 2.5, core request C2): which civic path the town follows
    /// for the rest of the era. The read half is <see cref="EraOutlook.Path"/> and the
    /// <see cref="DecisionKind.EraPath"/> row in <see cref="GodViewSnapshot.PendingDecisions"/>.
    /// </summary>
    public static partial class GodCommands
    {
        /// <summary>
        /// Makes <paramref name="defName"/> the era's path. Naming the path the town already took confirms it and
        /// closes the choice; naming another replaces it at once. Refused for an unknown path, a path of another
        /// era, and once the choice has closed (the window ran out or the player already chose): one pick per era.
        /// </summary>
        public static GodCommandResult ChooseEraPath(string defName)
        {
            if (string.IsNullOrEmpty(defName)) return GodCommandResult.Refused("No path id given.");
            EraPathDef? path = DefDatabase<EraPathDef>.GetNamedSilentFail(defName);
            if (path == null) return GodCommandResult.Refused("No era path named '" + defName + "'.");

            EraPaths paths = Find.God.EraPaths;
            string? refusal = paths.RefusalFor(path);
            if (refusal != null) return GodCommandResult.Refused(refusal);

            bool confirming = paths.Current == path;
            paths.Choose(path);
            return GodCommandResult.Done(confirming
                ? path.LabelCap + " stands for the rest of the age."
                : "The town takes up " + path.LabelCap + " for the rest of the age.");
        }
    }
}
