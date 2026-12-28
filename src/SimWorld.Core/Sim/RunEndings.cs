using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Research;

namespace SimWorld.Sim
{
    /// <summary>
    /// Which ending the player may take now, if any, and why not otherwise.
    ///
    /// <para/><b>The RimWorld mechanic.</b> RimWorld ends a colony two ways: everyone is gone (<see cref="GameEnder"/>),
    /// or the player launches the ship and the game shows the story so far and lets them keep playing. Launching is
    /// the player's choice, taken when the colony has built what the ending asks; nothing forces it.
    ///
    /// <para/><b>Across the eras.</b> One settlement rising through eight ages has a natural last step: the last
    /// age. Reaching it is the long climb done, and the player may close the town's story there, or decline and
    /// keep playing into the endless ages. Taking it ends the story, not the world: the recap stops at that day and
    /// the world keeps ticking, as RimWorld's does behind its ending screen.
    ///
    /// <para/><b>The great work.</b> A town that finishes its great work (<see cref="GreatWorks.GreatWorkProject"/>)
    /// may end its story there too, whatever age it is in: RimWorld's ship, shaped by the arc into the cathedral a
    /// town raises over generations. It is offered ahead of the last age, and declining keeps the game going.
    /// </summary>
    public static class RunEndings
    {
        /// <summary>The command's name as the player reads it.</summary>
        public const string EndStoryLabel = "End this town's story";

        /// <summary>Why the story cannot be ended while no one in the town is alive.</summary>
        public const string NoOneLeftReason = "No one is left alive in the town.";

        /// <summary>
        /// The ending the player may take now and a short reason: <see cref="EndingKind.None"/> with the reason it
        /// is not offered, or the kind on offer with a line the host can show beside the button.
        /// </summary>
        public static (EndingKind Kind, string Reason) Offer()
        {
            Game? game = Find.CurrentGame;
            if (game == null) return (EndingKind.None, "No game running.");
            if (game.GameEnder.Lost) return (EndingKind.None, "The town is gone.");
            if (game.RunStory.Ended) return (EndingKind.None, "The story has already ended.");
            // Everyone is gone and the town is about to be marked lost (GameEnder's countdown), or the last of them
            // died since its last count. A dead town did not complete its story; it is lost, and says so.
            if (game.GameEnder.CountingDown || (game.RunStory.Begun && game.LivingTownspeopleNow() == 0))
                return (EndingKind.None, NoOneLeftReason);

            if (game.GreatWork.State == GreatWorks.GreatWorkState.Finished)
            {
                GreatWorks.GreatWorkDef? work = game.GreatWork.Def;
                string name = work != null ? GreatWorks.GreatWorkProject.LabelOf(work) : "great work";
                return (EndingKind.GreatWork, "Your town has raised the " + name + ".");
            }

            EraDef? last = LastEra();
            EraDef? current = Find.ResearchManager.CurrentEra;
            if (last == null) return (EndingKind.None, "There are no ages.");
            if (current == null || current.order < last.order)
            {
                return (EndingKind.None, "Reach the " + YearReckoning.AgeName(RunStory.NameOf(last)) + " first.");
            }
            return (EndingKind.LastAge, "Your town has reached the last age.");
        }

        /// <summary>The last era of the authored ladder, by order.</summary>
        public static EraDef? LastEra()
        {
            IReadOnlyList<EraDef> eras = DefDatabase<EraDef>.AllDefsListForReading;
            EraDef? last = null;
            for (int i = 0; i < eras.Count; i++)
            {
                if (last == null || eras[i].order > last.order) last = eras[i];
            }
            return last;
        }
    }
}
