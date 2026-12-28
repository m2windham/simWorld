using System.Linq;

using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Sim;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// A stand-in player who makes peace whenever a rival's envoys ask (<c>--peace accept</c>). Nobody answers a letter in
    /// a bench run, so every offer lapses and the war goes on; that measures a town that never makes peace. Each day this
    /// answers any peace offer waiting in the letter stack through the god's own command
    /// (<see cref="GodCommands.ResolveLetterChoice"/>), exactly as a player tapping "Make peace" would. It decides nothing
    /// else and reads no outcome before choosing.
    /// </summary>
    internal sealed class PeaceStandIn
    {
        public void DayTick()
        {
            foreach (ChoiceLetter letter in Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().ToList())
            {
                int choice = letter.choices.FindIndex(c => c.kind == LetterChoiceKind.PeaceOffer);
                if (choice < 0) continue;
                GodCommands.ResolveLetterChoice(letter.letterID, choice);
            }
        }
    }
}
