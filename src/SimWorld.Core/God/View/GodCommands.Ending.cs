using SimWorld.Sim;

namespace SimWorld.God.View
{
    /// <summary>The player's choice to close the town's story (<see cref="RunEndings"/>).</summary>
    public static partial class GodCommands
    {
        /// <summary>
        /// Ends the town's story with the ending on offer (<see cref="RunEndings.Offer"/>), today the last age. The
        /// recap (<see cref="GodViewSnapshot.Recap"/>) stops at this day; the world keeps running, and the player may
        /// keep playing in it. Refused, with the reason the snapshot's <see cref="GodViewSnapshot.Ending"/> shows,
        /// while no ending is on offer; no change once the story has already ended.
        /// </summary>
        public static GodCommandResult EndStory()
        {
            Game? game = Find.CurrentGame;
            if (game == null) return GodCommandResult.Refused("No game running.");

            (EndingKind kind, string reason) = RunEndings.Offer();
            if (kind == EndingKind.None)
            {
                bool chosenAlready = game.RunStory.Ended && game.RunStory.Ending != EndingKind.TownLost && !game.GameEnder.Lost;
                return chosenAlready ? GodCommandResult.NoChange(reason) : GodCommandResult.Refused(reason);
            }

            game.ObserveRunStoryNow();
            game.RunStory.End(kind, Find.TickManager.TicksGame);
            string town = game.RunStory.TownName;
            return GodCommandResult.Done(town.Length > 0 ? "The story of " + town + " ends here." : "The story ends here.");
        }
    }
}
