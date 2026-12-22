using System.Collections.Generic;

using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Thoughts;

namespace SimWorld.God.View
{
    public sealed partial class CitizenLine
    {
        /// <summary>
        /// The heaviest thing on their mind, in the player's words ("insulted"): the label of the most negative
        /// row of <see cref="CitizenView.Thoughts"/>, so the roster can answer "who is unhappy, and why?" without
        /// a click per person. Null when nothing weighs on them (every thought is neutral or good), when they have
        /// no mood, and at <see cref="PawnTier.Statistical"/>, where the mood is drawn from the cohort and no
        /// thought explains it (the same rule <see cref="CitizenView.ThoughtsFidelity"/> follows).
        /// </summary>
        public string? WorstThoughtLabel { get; private set; }

        /// <summary>What that thought costs, in mood points out of 100 — negative, and the same number its row in
        /// <see cref="CitizenView.Thoughts"/> carries (stacking included); 0 when <see cref="WorstThoughtLabel"/>
        /// is null.</summary>
        public float WorstThoughtOffset { get; private set; }

        /// <summary>
        /// Reads the worst thought the way the citizen sheet (<c>CitizenView.ThoughtsOf</c>) and the break letter
        /// (<see cref="MindState.MoodBreakReason"/>) do: the mood thoughts as last computed, grouped, each group
        /// weighed by <see cref="ThoughtHandler.StackedMoodOffset"/>. No situational thought is recomputed, so
        /// looking moves no clock. The lowest strictly-negative group wins and the first of equals is kept, which
        /// is the row the sheet's stable worst-first sort puts at the top. No list is built beyond the one the
        /// handler's read already returns.
        /// </summary>
        internal void FillWorstThought(Pawn pawn, PawnTier tier)
        {
            if (tier == PawnTier.Statistical) return;
            Need_Mood? mood = pawn.needs?.mood;
            ThoughtHandler? handler = mood?.thoughts;
            if (handler == null) return;

            List<List<Thought>> groups = handler.MoodThoughtGroupsAsComputed();
            float worst = 0f;
            Thought? head = null;
            for (int g = 0; g < groups.Count; g++)
            {
                List<Thought> members = groups[g];
                if (members.Count == 0) continue;
                float offset = ThoughtHandler.StackedMoodOffset(members);
                if (offset < worst)
                {
                    worst = offset;
                    head = members[0];
                }
            }
            if (head == null) return;
            WorstThoughtLabel = head.LabelCap;
            WorstThoughtOffset = worst;
        }
    }
}
