using System.Collections.Generic;

using SimWorld.Sim;

namespace SimWorld.Research
{
    /// <summary>
    /// What the civilization studies next, when nobody has told it (system: research — the agenda half of
    /// "a settlement that cannot research cannot climb the era ladder").
    ///
    /// <para/><b>The gap this closes.</b> Exactly one line in all of <c>src/</c> ever assigned
    /// <see cref="ResearchManager.CurrentProj"/>: <c>God.GodManager.Activate</c>, when an edict carrying a
    /// <see cref="God.EdictDef.researchFocus"/> is issued. Five edicts in shipped content carry one, they are
    /// era-gated, and at most <c>GodTuning.MaxActiveEdicts</c> may be active at a time — against an authored
    /// tree of 245 projects. So a civilization whose god issued no edict researched nothing, forever, and one
    /// that issued every edict it could still only ever studied five named projects. Meanwhile
    /// <see cref="AI.WorkGiver_Research"/> skips outright on a null <see cref="ResearchManager.CurrentProj"/>,
    /// so the whole research work type was idle in a game nobody was micromanaging.
    ///
    /// <para/><b>It never overrides the god.</b> <see cref="EnsureProject"/> only ever fills a null, so an
    /// edict's focus — a decision the player made — stands until it is finished, and this picks up again from
    /// the next project onward. That is the same "reorder, don't replace" line
    /// <c>Building.SettlementConstructionInitiative</c> draws for <c>prioritizedConstruction</c>: the god
    /// steers, the civilization does not stop when the god is not looking.
    ///
    /// <para/><b>Why cheapest-first, and why that is not a made-up policy.</b>
    /// <c>docs/research/tech-reachability.md</c> ran 21 archetype policies over 24 seeds against this exact
    /// tree and measured a policy overlap of 0.977 between them (§3.1) — every engaged policy finishes
    /// substantially the same set — because "cost is the only signal the tree carries" (§5.3): no shipped
    /// project is worth more than another to anything in the game. So the choice of policy is measurably
    /// nearly irrelevant, and the honest one to ship is the cheapest startable project: it is what a people
    /// with no outside knowledge would actually do, it never stalls, and it is deterministic.
    /// <c>defName</c> settles a tie so two runs of the same civilization never diverge on Def load order —
    /// determinism is a feature.
    ///
    /// <para/><b>Cheapest-first, but never past the era being worked toward.</b> Played over the long run,
    /// pure cheapest-first cleared five eras in under four years and then wandered: by year 8 one run was
    /// studying an Exotic project while Information's spine waited (<c>docs/research/era-arc.md</c> §2.1). So
    /// the shelf is the frontier era (<see cref="EraPacing.FrontierEra"/>, the earliest one not yet complete)
    /// and everything before it. Within that the choice is still cheapest-first, so a civilization sweeps up
    /// what its own age has to offer while it finishes the spine that turns it, and only reaches further once
    /// the age has turned. The frontier is also held to one era past the town's own (<see cref="EraPacing.AgendaFrontier"/>),
    /// so a town whose way of life stalls does not learn its way two ages ahead, and the research the town's own age
    /// waits on (<see cref="AsksOfTheAge"/>) comes before everything. Every spine prerequisite sits in the same era or an earlier one (the generator
    /// validates that), so the frontier always has something startable until it is complete.
    ///
    /// <para/><b>Nothing left to study is not a dead end.</b> When no authored project can be started the
    /// agenda asks <see cref="ResearchManager.EnsureSomethingToResearch"/> to mint the next endless age
    /// (research.endless) and looks once more, so a civilization that finished the ladder keeps going instead
    /// of silently idling — the day the reachability study puts at 3,074 for a two-researcher civilization.
    ///
    /// <para/><b>No state of its own, and so nothing to Scribe.</b> The agenda is a pure function of what the
    /// <see cref="ResearchManager"/> already saves; <see cref="ResearchManager.ExposeData"/> round-trips
    /// <c>currentProj</c> itself, so a loaded game resumes the project it was on rather than re-deciding.
    /// </summary>
    public static class ResearchAgenda
    {
        /// <summary>
        /// Sets <see cref="ResearchManager.CurrentProj"/> when it is null and something can be started.
        /// Returns the project now current (which may be one the god chose, untouched), or null when there is
        /// genuinely nothing startable even after the endless tail has been extended.
        /// </summary>
        public static ResearchProjectDef? EnsureProject()
        {
            ResearchManager manager = Find.ResearchManager;
            if (manager.CurrentProj != null) return manager.CurrentProj;

            ResearchProjectDef? next = NextProject();
            if (next == null)
            {
                // Nothing on the authored ladder can be started. Mint the next endless age and look again,
                // exactly once: EnsureSomethingToResearch is itself a bounded catch-up loop, so a second
                // failure here means the content genuinely has no workable track and looping would spin.
                manager.EnsureSomethingToResearch();
                next = NextProject();
            }

            manager.CurrentProj = next;
            return next;
        }

        /// <summary>
        /// The cheapest project, priced at its era's factor (<see cref="EraPacing.CostFactorFor"/>), the civilization could start right now (<see cref="ResearchProjectDef.CanStartNow"/>
        /// — not finished, every visible and hidden prerequisite finished) and that is not in an era past the
        /// frontier (<see cref="EraPacing.AgendaFrontier"/>, <see cref="EraPacing.IsPastFrontier"/>), ties broken by
        /// <c>defName</c>. Research the town's own age waits on (<see cref="AsksOfTheAge"/>) goes first, past the
        /// frontier or not. A project the
        /// frontier's gate still waits on (<see cref="GateWork"/>) goes ahead of every other.
        /// Null when nothing at all is startable. Reads <see cref="ResearchManager.AllProjects"/> live and
        /// caches nothing: projects are minted into it while a game runs (research.endless), so a cache here
        /// would go stale the first time an age opened.
        ///
        /// <para/><b>The gate's research first.</b> The way out of an era is its research spine as well as its
        /// conditions (<see cref="EraDef.GateOpen"/>), and cheapest-first left the spine for last: the spine is
        /// what later ages build on, so it is rarely the cheapest thing in its era. In the fourth playtest the
        /// Agrarian age stood at 90% with every condition met while the agenda swept up cheaper leaves, and
        /// Selective breeding (600 points, a spine project) waited until the tester chose it by hand. Within the
        /// gate's own work the choice is still cheapest-first, and once it is done the agenda returns to the
        /// whole shelf. What is left of earlier eras still goes first (<see cref="Tier"/>): a band finishes its
        /// starting kit before it studies the next age.
        /// </summary>
        public static ResearchProjectDef? NextProject()
        {
            IReadOnlyList<ResearchProjectDef> all = Find.ResearchManager.AllProjects;
            EraDef? frontier = EraPacing.AgendaFrontier();
            HashSet<ResearchProjectDef> gate = GateWork(frontier);
            HashSet<ResearchProjectDef> asks = AsksOfTheAge();
            ResearchProjectDef? best = null;
            int bestTier = int.MaxValue;
            for (int i = 0; i < all.Count; i++)
            {
                ResearchProjectDef candidate = all[i];
                if (!candidate.CanStartNow) continue;
                if (!asks.Contains(candidate) && EraPacing.IsPastFrontier(candidate, frontier)) continue;
                int tier = Tier(candidate, frontier, gate, asks);
                if (best == null || tier < bestTier || (tier == bestTier && IsCheaperThan(candidate, best)))
                {
                    best = candidate;
                    bestTier = tier;
                }
            }
            return best;
        }

        /// <summary>The order the agenda works in: what is left of the eras before the frontier (the starting
        /// kit, priced at its own era's lower rate), then the frontier's gate work, then the rest.</summary>
        public static int Tier(ResearchProjectDef project, EraDef? frontier, HashSet<ResearchProjectDef> gate)
        {
            if (frontier != null && project.era != null && project.era.order < frontier.order) return 0;
            return gate.Contains(project) ? 1 : 2;
        }

        /// <summary><see cref="Tier(ResearchProjectDef, EraDef?, HashSet{ResearchProjectDef})"/>, with the research
        /// the town's own age waits on (<see cref="AsksOfTheAge"/>) ahead of everything.</summary>
        public static int Tier(ResearchProjectDef project, EraDef? frontier, HashSet<ResearchProjectDef> gate, HashSet<ResearchProjectDef> asks) =>
            asks.Contains(project) ? -1 : Tier(project, frontier, gate);

        /// <summary>
        /// The research the town's own age waits on: for every unmet condition of
        /// <see cref="ResearchManager.CurrentEra"/>, the unfinished route to the thing it asks for
        /// (<see cref="EraConditionBlockers.ResearchWaitedOn"/>). Studied before anything else, whatever era it
        /// belongs to. Empty with nothing to measure or every condition met. Backlog item 87.
        /// <para/><b>Why.</b> A gate is research and conditions (<see cref="EraDef.GateOpen"/>), and the agenda only
        /// ever worked the research half. In the rusher playtest the Classical age asked for 100 iron smelted from
        /// day 99, the stall letter said "waits on Iron research (not the research focus)", and for 35 days the
        /// scholars studied medicine. A people whose age turns on iron puts its learned to the smelting of iron:
        /// real states founded mining academies and assay offices for the metal their age ran on, not for the
        /// next curiosity on the shelf.
        /// </summary>
        public static HashSet<ResearchProjectDef> AsksOfTheAge()
        {
            var asks = new HashSet<ResearchProjectDef>();
            EraDef? era = Find.ResearchManager.CurrentEra;
            if (era == null || era.conditions.Count == 0) return asks;
            EraConditionContext context = EraConditionContext.Now();
            if (!context.Measurable) return asks;
            for (int i = 0; i < era.conditions.Count; i++)
            {
                IReadOnlyList<ResearchProjectDef> route = EraConditionBlockers.ResearchWaitedOn(era.conditions[i], context);
                for (int r = 0; r < route.Count; r++) asks.Add(route[r]);
            }
            return asks;
        }

        /// <summary>
        /// Every unfinished project the way out of <paramref name="frontier"/> still waits on: its spine
        /// (<see cref="EraDef.SpineProjects"/>, or every project of an era that has none, which is what
        /// <see cref="EraDef.IsComplete"/> asks of such an era) and, transitively, whatever those need first,
        /// whatever era it is in. Empty with no frontier.
        /// </summary>
        public static HashSet<ResearchProjectDef> GateWork(EraDef? frontier)
        {
            var gate = new HashSet<ResearchProjectDef>();
            if (frontier == null) return gate;
            IReadOnlyList<ResearchProjectDef> required = frontier.SpineProjects.Count > 0 ? frontier.SpineProjects : frontier.Projects;
            var stack = new Stack<ResearchProjectDef>();
            for (int i = 0; i < required.Count; i++) stack.Push(required[i]);
            while (stack.Count > 0)
            {
                ResearchProjectDef project = stack.Pop();
                if (project.IsFinished || !gate.Add(project)) continue;
                PushAll(project.prerequisites, stack);
                PushAll(project.hiddenPrerequisites, stack);
            }
            return gate;
        }

        private static void PushAll(List<ResearchProjectDef>? projects, Stack<ResearchProjectDef> into)
        {
            if (projects == null) return;
            for (int i = 0; i < projects.Count; i++)
            {
                if (projects[i] != null) into.Push(projects[i]);
            }
        }

        private static bool IsCheaperThan(ResearchProjectDef candidate, ResearchProjectDef incumbent)
        {
            float candidateCost = PricedCost(candidate);
            float incumbentCost = PricedCost(incumbent);
            if (candidateCost != incumbentCost) return candidateCost < incumbentCost;
            return string.CompareOrdinal(candidate.defName, incumbent.defName) < 0;
        }

        // Cheapest by what the project will actually take, its era's price included. Ranked by baseCost alone,
        // a 200-point Agrarian project priced at 1,200 went ahead of the 300-point first-era projects that
        // gate the first house, and a founding band waited for its roof into the first heat wave.
        private static float PricedCost(ResearchProjectDef project) =>
            project.baseCost * EraPacing.CostFactorFor(project);
    }
}
