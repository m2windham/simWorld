using System.Collections.Generic;

namespace SimWorld.Research
{
    /// <summary>
    /// The way to a research project the town cannot start yet: what it has to learn first, and which of that it
    /// can begin now (system: research, the focus half of the player's research lever).
    ///
    /// <para/><b>The problem this solves.</b> A research focus, the player's own pick or an edict's
    /// (<see cref="God.EdictDef.researchFocus"/>), names a goal. An edict was free to name one whose prerequisites
    /// were not finished: "raise the roofs" names Pit dwellings, which needs Woodworking. Issued before Woodworking
    /// was done, it made Pit dwellings the current project outright, and since research progress never asked about
    /// prerequisites the town learned to frame a pit house before it had learned to work the wood for it (seed 99,
    /// Dec 13 engagement run: the player's own Woodworking pick on day 5 was replaced by Pit dwellings on day 15,
    /// and the player had to name Woodworking again on day 20).
    ///
    /// <para/><b>Real-life analogue.</b> A chief who says "learn to build pit houses" is not refused, and is not
    /// obeyed out of order either: the band learns to shape timber first and frames the house with it after.
    /// So a goal with unfinished prerequisites is kept as the goal, and the town works through what it needs,
    /// one startable step at a time (<see cref="ResearchManager.FocusOn"/>).
    ///
    /// <para/><b>Which step first.</b> Any unfinished prerequisite that can be started now is a real step, so the
    /// choice among them is the agenda's own (<see cref="ResearchAgenda"/>): cheapest at what the town will pay
    /// for it, ties by <c>defName</c> so a run never depends on Def load order.
    /// </summary>
    public static class ResearchRoute
    {
        /// <summary>
        /// The project to study now on the way to <paramref name="goal"/>: the goal itself when it can be started,
        /// otherwise the cheapest unfinished prerequisite on its way (visible and hidden, at any depth) that can be
        /// started now. Null when the goal is finished, or when nothing on the way can be started.
        /// </summary>
        public static ResearchProjectDef? NextStepToward(ResearchProjectDef goal)
        {
            if (goal.IsFinished) return null;
            if (goal.CanStartNow) return goal;
            ResearchProjectDef? best = null;
            List<ResearchProjectDef> before = UnfinishedPrerequisites(goal);
            for (int i = 0; i < before.Count; i++)
            {
                ResearchProjectDef candidate = before[i];
                if (!candidate.CanStartNow) continue;
                if (best == null || IsCheaperThan(candidate, best)) best = candidate;
            }
            return best;
        }

        /// <summary>Every unfinished project <paramref name="goal"/> waits on, at any depth, visible and hidden
        /// alike, in the order first met walking from the goal. The goal itself is not included.</summary>
        public static List<ResearchProjectDef> UnfinishedPrerequisites(ResearchProjectDef goal)
        {
            var found = new List<ResearchProjectDef>();
            var seen = new HashSet<ResearchProjectDef> { goal };
            var queue = new Queue<ResearchProjectDef>();
            queue.Enqueue(goal);
            while (queue.Count > 0)
            {
                ResearchProjectDef project = queue.Dequeue();
                Visit(project.prerequisites, seen, found, queue);
                Visit(project.hiddenPrerequisites, seen, found, queue);
            }
            return found;
        }

        private static void Visit(List<ResearchProjectDef>? prerequisites, HashSet<ResearchProjectDef> seen,
            List<ResearchProjectDef> found, Queue<ResearchProjectDef> queue)
        {
            if (prerequisites == null) return;
            for (int i = 0; i < prerequisites.Count; i++)
            {
                ResearchProjectDef? p = prerequisites[i];
                if (p == null || p.IsFinished || !seen.Add(p)) continue;
                found.Add(p);
                queue.Enqueue(p);
            }
        }

        private static bool IsCheaperThan(ResearchProjectDef candidate, ResearchProjectDef incumbent)
        {
            float candidateCost = candidate.baseCost * EraPacing.CostFactorFor(candidate);
            float incumbentCost = incumbent.baseCost * EraPacing.CostFactorFor(incumbent);
            if (candidateCost != incumbentCost) return candidateCost < incumbentCost;
            return string.CompareOrdinal(candidate.defName, incumbent.defName) < 0;
        }
    }
}
