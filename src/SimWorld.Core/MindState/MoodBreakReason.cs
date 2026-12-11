using System.Collections.Generic;
using System.Globalization;
using SimWorld.Pawns;
using SimWorld.Thoughts;

namespace SimWorld.MindState
{
    /// <summary>
    /// What a mood break's letter says about why. "Their mood has been at breaking point for some time" on its
    /// own tells the player that something is wrong and nothing about what: a playtest's warlike town had 168
    /// breaks in the years after it mobilized, every letter worded the same, and no way to see from the letters
    /// that the mobilization was doing it. A friend who snaps at people is usually snapping about something, and
    /// whoever reads the news wants to know what. So the letter names the two thoughts dragging hardest, worst
    /// first, with what each costs, read from the mood as last computed (the read the citizen panel makes, so the
    /// two never disagree and the letter moves no clock).
    /// </summary>
    public static class MoodBreakReason
    {
        public const string Opening = "Their mood has been at breaking point for some time.";

        /// <summary>How many of the heaviest thoughts the letter names.</summary>
        public const int Named = 2;

        public static string For(Pawn pawn)
        {
            ThoughtHandler? handler = pawn.needs?.mood?.thoughts;
            if (handler == null) return Opening;

            var worst = new List<(string label, float offset)>();
            foreach (List<Thought> members in handler.MoodThoughtGroupsAsComputed())
            {
                if (members.Count == 0) continue;
                float offset = ThoughtHandler.StackedMoodOffset(members);
                if (offset >= 0f) continue;
                worst.Add((members[0].LabelCap, offset));
            }
            if (worst.Count == 0) return Opening;
            worst.Sort((a, b) => a.offset.CompareTo(b.offset));

            var parts = new List<string>(Named);
            for (int i = 0; i < worst.Count && i < Named; i++)
            {
                string cost = System.Math.Round(worst[i].offset).ToString("0", CultureInfo.InvariantCulture);
                parts.Add(worst[i].label + " (" + cost + ")");
            }
            return Opening + " Weighing on them most: " + string.Join(", ", parts) + ".";
        }
    }
}
