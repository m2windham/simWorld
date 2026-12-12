using System.Collections.Generic;

using SimWorld.Pawns;
using SimWorld.Thoughts;

namespace SimWorld.Director
{
    /// <summary>
    /// The living people of a civilization, for something that happens to all of them at once: a sign in the sky
    /// (<see cref="IncidentWorker_Eclipse"/>, <see cref="Quests.QuestPart_Omen"/>). Stateless.
    /// </summary>
    public static class Townsfolk
    {
        /// <summary>Every living humanlike citizen of every settlement <paramref name="civ"/> holds, in roster
        /// order. Empty with no civilization.</summary>
        public static List<Pawn> Living(CivilizationTarget? civ)
        {
            var living = new List<Pawn>();
            if (civ == null) return living;
            foreach (Pawn pawn in civ.PlayerPawnsForStoryteller)
            {
                if (pawn == null || pawn.Dead || !pawn.RaceProps.Humanlike) continue;
                living.Add(pawn);
            }
            return living;
        }

        /// <summary>Gives <paramref name="memory"/> to each of <paramref name="people"/> who has a mood to carry
        /// it (a second sign the same day renews the first rather than stacking); returns how many carry it.</summary>
        public static int Grant(IEnumerable<Pawn> people, ThoughtDef memory)
        {
            int given = 0;
            foreach (Pawn pawn in people)
            {
                MemoryThoughtHandler? memories = pawn.needs?.mood?.thoughts?.memories;
                if (memories == null) continue;
                memories.TryGainMemory(memory);
                given++;
            }
            return given;
        }
    }
}
