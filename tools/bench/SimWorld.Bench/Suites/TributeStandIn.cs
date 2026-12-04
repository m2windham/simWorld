using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// A stand-in player who pays every tribute demanded (<c>--tribute pay</c>, backlog 68). Nobody answers a
    /// letter in a bench run, so every tribute offer lapses and brings its reprisal; that measures a town that
    /// never pays, and says nothing about what paying buys. Each day this accepts any tribute offer waiting in
    /// the letter stack through the god's own command (<see cref="GodCommands.ResolveLetterChoice"/>), exactly as
    /// a player tapping Accept would, and counts what came of it. It decides nothing else and reads no outcome
    /// before choosing.
    /// </summary>
    internal sealed class TributeStandIn
    {
        private readonly HashSet<Quest> accepted = new HashSet<Quest>();
        private int offers;

        public void DayTick()
        {
            foreach (ChoiceLetter letter in Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().ToList())
            {
                Quest? quest = letter.quest;
                if (quest == null || quest.State != QuestState.NotYetAccepted) continue;
                if (!quest.PartsListForReading.OfType<QuestPart_Tribute>().Any()) continue;
                int choice = letter.choices.FindIndex(c => c.kind == LetterChoiceKind.AcceptQuest);
                if (choice < 0) continue;
                offers++;
                if (GodCommands.ResolveLetterChoice(letter.letterID, choice).Outcome == GodCommandOutcome.Done) accepted.Add(quest);
            }
        }

        public string Summary()
        {
            int paid = 0, unpaid = 0, silver = 0;
            foreach (Quest q in accepted)
            {
                TributeOutcome? o = q.PartsListForReading.OfType<QuestPart_Tribute>().First().Outcome;
                if (o == null) continue;
                if (o.Value.Paid) { paid++; silver += o.Value.HandedOver; }
                else unpaid++;
            }
            int truces = 0, settled = 0;
            Faction? player = Find.FactionManager.OfPlayer;
            if (player != null)
            {
                foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
                {
                    if (ReferenceEquals(f, player)) continue;
                    if (f.InTruceWith(player)) truces++;
                    if (f.settledDown) settled++;
                }
            }
            return "tribute stand-in: " + offers.ToString(CultureInfo.InvariantCulture) + " offers accepted, "
                + paid.ToString(CultureInfo.InvariantCulture) + " paid (" + silver.ToString(CultureInfo.InvariantCulture) + " handed over), "
                + unpaid.ToString(CultureInfo.InvariantCulture) + " fell due unpaid; truces holding " + truces.ToString(CultureInfo.InvariantCulture)
                + ", raiding bands settled " + settled.ToString(CultureInfo.InvariantCulture);
        }
    }
}
