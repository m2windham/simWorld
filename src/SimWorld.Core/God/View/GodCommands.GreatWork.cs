using SimWorld.Defs;
using SimWorld.GreatWorks;
using SimWorld.Sim;

namespace SimWorld.God.View
{
    /// <summary>The player's choice to begin the town's great work (<see cref="GreatWorkProject"/>).</summary>
    public static partial class GodCommands
    {
        /// <summary>
        /// Begins the great work: stakes out a site near the middle of town. From then on it takes its stages'
        /// materials from the town's stores and its builders' spare hours, and stops in hunger, frost and war.
        /// Refused, with the reason <see cref="GreatWorkView.StartReason"/> shows, before its age, without clear
        /// ground, or once begun.
        /// </summary>
        public static GodCommandResult StartGreatWork()
        {
            Game? game = Find.CurrentGame;
            if (game == null) return GodCommandResult.Refused("No game running.");
            GreatWorkDef? def = DefDatabase<GreatWorkDef>.GetNamedSilentFail(GodViewSnapshot.GreatWorkCommandDefName);
            if (def == null) return GodCommandResult.Refused("There is no great work to build.");
            GreatWorkProject work = game.GreatWork;
            if (work.State != GreatWorkState.NotStarted)
            {
                return GodCommandResult.NoChange(work.State == GreatWorkState.Finished
                    ? "Your town has already raised its great work."
                    : "The great work is already under way.");
            }
            string? refusal = work.Start(def, game.HomeSettlement()?.InteriorMap, Find.TickManager.TicksGame);
            return refusal == null
                ? GodCommandResult.Done("The " + GreatWorkProject.LabelOf(def) + " is begun.")
                : GodCommandResult.Refused(refusal);
        }
    }
}
