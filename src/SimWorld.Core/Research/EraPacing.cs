using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.Research
{
    /// <summary>
    /// How the era ladder is paced: what an era's research costs, and which era a civilization is working
    /// toward (system: research, translation "era pacing").
    ///
    /// <para/><b>The RimWorld mechanic.</b> A project costs <see cref="ResearchProjectDef.baseCost"/> points,
    /// multiplied by <see cref="ResearchProjectDef.CostFactor"/> when it sits above the researcher's tech
    /// level, and researchers at benches earn the points. RimWorld paces a colony's climb with those two
    /// numbers and nothing else.
    ///
    /// <para/><b>How the arc changes the answer.</b> RimWorld prices its tree for one colony over a few years.
    /// SimWorld's tree is one settlement over eight eras, and played at RimWorld's price the first four eras
    /// went by in 26 to 78 days each while Medieval and Industrial took a year or more
    /// (<c>docs/research/era-arc.md</c> §2). The arc wants each era to last long enough to be lived in. So each
    /// era carries a cost multiplier of its own (<see cref="EraDef.researchCostFactor"/>), applied in the same
    /// place and the same way as RimWorld's tech-level multiplier. The values are derived, era by era, from an
    /// intended era length, the scholars a nominal settlement has in that era and the points a scholar earns
    /// in a day; <c>Eras.xml</c> carries the arithmetic.
    /// </summary>
    public static class EraPacing
    {
        /// <summary>
        /// The era multiplier on <paramref name="project"/>'s cost: its own era's
        /// <see cref="EraDef.researchCostFactor"/>, lowered for a town the world has outrun (<see cref="IdeasSpread"/>) in the
        /// age it lives in and the ones before it, never in an age ahead of its own (<see cref="IsAheadOfPractice"/>,
        /// backlog 124). A generated endless project carries no era
        /// (<see cref="EndlessResearch"/>) but comes after the whole ladder, so it is priced at the last era's
        /// factor. Without that the tail would open cheaper than the era it follows. Any other project with no
        /// era is off the ladder and is not paced.
        /// </summary>
        public static float CostFactorFor(ResearchProjectDef project) =>
            EraCostFactorFor(project) * Find.God.EraPaths.ResearchCostFactor;

        /// <summary><see cref="CostFactorFor"/> before the era's path (<see cref="God.EraPathDef.researchCostFactor"/>).</summary>
        private static float EraCostFactorFor(ResearchProjectDef project)
        {
            if (project.era != null)
            {
                if (IsMastered(project.era)) return 1f;
                return IsAheadOfPractice(project.era) ? project.era.researchCostFactor * DesksPastThePrice() : IdeasSpread.CostFactor(project.era);
            }
            if (!EndlessResearch.IsGenerated(project)) return 1f;
            EraDef? last = null;
            IReadOnlyList<EraDef> eras = DefDatabase<EraDef>.AllDefsListForReading;
            for (int i = 0; i < eras.Count; i++)
            {
                if (last == null || eras[i].order > last.order) last = eras[i];
            }
            return last?.researchCostFactor ?? 1f;
        }

        /// <summary>
        /// True once the civilization has left <paramref name="era"/> behind: it is the mastered era
        /// (<see cref="ResearchManager.MasteredEra"/>) or one before it. What is left of such an era is priced at
        /// RimWorld's rate (<see cref="CostFactorFor"/>).
        /// <para/><b>Why.</b> An era turns on its spine (<see cref="EraDef.IsComplete"/>), and the agenda works the
        /// spine first (<see cref="ResearchAgenda.GateWork"/>), so a town leaves each era with about half its
        /// projects, the leaves, still to learn, and learns them in the next one. Priced at their own era's
        /// multiplier those leftovers ran the next era long, and the era they came from ran short: Agrarian lasted
        /// 24 days against an intended 60, Bronze 102 against 90, and every era from Medieval on arrived three to five
        /// months early (backlog item 33). Real towns work the same way round: breaking new ground is the dear part
        /// of an age, and catching up on the crafts of one already mastered is cheap, because the foundations are
        /// laid and the knowledge is in the neighbours' hands and the traders' packs. So the era's multiplier is the
        /// price of the frontier, and <c>Eras.xml</c> derives it from the frontier's own work, the gate.
        /// </summary>
        public static bool IsMastered(EraDef era)
        {
            // Behind the era the town is in, which is the mastered era or earlier; read from the kept era, not
            // MasteredEra, which sorts the ladder on every read and this runs on every research tick.
            EraDef? current = Find.ResearchManager.CurrentEra;
            return current != null && era.order < current.order;
        }

        /// <summary>
        /// True when <paramref name="era"/> lies past the era the town lives in (<see cref="ResearchManager.CurrentEra"/>).
        /// Such learning is priced at its era's frontier factor however long the world has known it: ideas spread
        /// (<see cref="IdeasSpread"/>) helps a town with the age it lives in and the ones before it, not the one ahead.
        /// <para/><b>Why</b> (backlog item 124). On seed 99, a nearly treeless map, the towns sat in the Bronze age from
        /// about day 143 to day 900 for want of a smithy. Once the world's clock left the Classical age (day 285) ideas
        /// spread priced what was left of it down to RimWorld's rate within an era's length, so a town that had never
        /// cast bronze learned aqueducts, theatre, taxation and water mills in a year (17 things in year 7 against 4 and
        /// 5 the two years before), had all its learning to hand by day 450 to 480 and nothing to study for the rest of
        /// the run. Real catching-up runs on practice: the late industrialisers took up the railway fast because they
        /// already had the iron, the roads and the trades it plugged into, and a neighbour's craft is learned cheaply
        /// only by people who can put it to use. A bronze-age people with no forge hears of iron and of law codes, and
        /// learns them at the price of working them out. A town keeping pace with the world is never two ages behind
        /// it, so ideas spread never reached the age ahead of it and nothing changes there (backlog 33, 66).
        /// </summary>
        public static bool IsAheadOfPractice(EraDef era)
        {
            EraDef? current = Find.ResearchManager.CurrentEra;
            return current != null && era.order > current.order;
        }

        /// <summary>
        /// How many times the research desks the frontier price was set for the town keeps in its own age, never less
        /// than 1: its ordinary benches (<see cref="WorksInitiativeTuning.ResearchBenchesWanted(int, EraDef)"/>, for its
        /// citizens in <see cref="ResearchManager.CurrentEra"/>) over the benches the measured town keeps then
        /// (<see cref="PricedCitizens"/>). The age ahead of the town's own costs its frontier price times this, so a
        /// town with three times the desks learns that age at the pace the price was set for, not three times as fast.
        /// The player's research focus and an edict's decreed desks are not counted, so pushing a project still pays.
        /// 1 with no town to read (a headless game).
        /// <para/><b>Why</b> (backlog item 124). Learning ahead of practice was already priced at the frontier, but a
        /// frontier price buys an age's worth of learning only at the pace of the town it was derived for: the
        /// militarist town on seed 99 grew to 77 and then 122 people while held in the Bronze age (no tin or copper in
        /// reach), kept three to five benches against the one the price assumed, learned the whole Classical age by
        /// about day 330 and had nothing to study for the last 270 days of a 600-day run. Real learning ahead of
        /// practice comes at the pace the ideas reach a town and can be tried out (a traveller's account of an iron
        /// forge, a neighbour's law code), and seating more scholars to puzzle over a craft nobody practises does not
        /// bring it sooner. Within its own age a big town still learns at the pace of all its desks.
        /// </summary>
        public static float DesksPastThePrice()
        {
            ResearchManager manager = Find.ResearchManager;
            EraDef? current = manager.CurrentEra;
            if (current == null) return 1f;
            int tick = Find.TickManager?.TicksGame ?? 0;
            if (ReferenceEquals(desksCacheManager, manager) && desksCacheTick == tick && ReferenceEquals(desksCacheEra, current)) return desksCacheValue;

            int benches = 0;
            World.World? world = Find.World;
            Factions.Faction? player = Find.FactionManager?.OfPlayer;
            if (world != null)
            {
                IReadOnlyList<World.WorldObject> objects = world.worldObjects;
                for (int i = 0; i < objects.Count; i++)
                {
                    // The player's own towns with a map, by their living people: a neighbour's town opened to look at
                    // keeps no scholars of ours, and the dead keep no desk.
                    if (objects[i] is not World.Settlement town || town.InteriorMap == null) continue;
                    if (player != null && !ReferenceEquals(town.faction, player)) continue;
                    benches += WorksInitiativeTuning.ResearchBenchesWanted(LivingCitizens(town), current);
                }
            }
            int priced = WorksInitiativeTuning.ResearchBenchesWanted((int)Math.Round(PricedCitizens(current)), current);
            float value = benches <= priced ? 1f : (float)benches / priced;

            desksCacheManager = manager;
            desksCacheTick = tick;
            desksCacheEra = current;
            desksCacheValue = value;
            return value;
        }

        private static int LivingCitizens(World.Settlement town)
        {
            int n = 0;
            IReadOnlyList<Pawns.Pawn> citizens = town.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                if (!citizens[i].Dead) n++;
            }
            return n;
        }

        // Read on every research tick while the scholars work ahead of practice, so the towns are walked once a tick.
        // Thread-static like Find's own services, so two games on two threads (a host and a test runner) never share it;
        // keyed on the manager, the tick and the era, so a load, a new game or an era turn reads afresh.
        [ThreadStatic] private static ResearchManager? desksCacheManager;
        [ThreadStatic] private static int desksCacheTick;
        [ThreadStatic] private static EraDef? desksCacheEra;
        [ThreadStatic] private static float desksCacheValue;

        /// <summary>
        /// The citizens of the town the era prices were derived for (<c>Eras.xml</c>, PACING), on the day the world's
        /// clock leaves <paramref name="era"/> (<see cref="FactionAdvancement.DayReached"/> plus its length), the most it
        /// has while in that age: 20 founding, about 30 by day 150, 35 by day 300 and 40 by day 600
        /// (20 + 22(1 - e^(-day/250)), as the 600-day arcs on seeds 99 and 102 measured it on 2026-12-02). Not sourced
        /// beyond that measurement; <c>EraPacingTests</c> replays the same town.
        /// </summary>
        public static float PricedCitizens(EraDef era)
        {
            if (era == null) throw new ArgumentNullException(nameof(era));
            double leaves = FactionAdvancement.DayReached(era) + (double)era.intendedYears * GenDate.DaysPerYear;
            return (float)(20d + 22d * (1d - Math.Exp(-leaves / 250d)));
        }

        /// <summary>
        /// The era the civilization is working toward: the earliest era, by order, that is not yet
        /// <see cref="EraDef.IsComplete"/>. Null once every era on the ladder is complete. This is
        /// <see cref="ResearchManager.NextEra"/> except at the very start, where <see cref="ResearchManager.CurrentEra"/>
        /// falls back to the first era before its spine is done and so names the era after it as next.
        /// </summary>
        public static EraDef? FrontierEra()
        {
            EraDef? frontier = null;
            IReadOnlyList<EraDef> eras = DefDatabase<EraDef>.AllDefsListForReading;
            for (int i = 0; i < eras.Count; i++)
            {
                EraDef era = eras[i];
                if (era.IsComplete) continue;
                if (frontier == null || era.order < frontier.order) frontier = era;
            }
            return frontier;
        }

        /// <summary>
        /// The frontier the research agenda works toward (<see cref="ResearchAgenda.NextProject"/>):
        /// <see cref="FrontierEra"/>, but never more than one era past the era the town is in
        /// (<see cref="ResearchManager.CurrentEra"/>). Backlog items 99 and 111.
        /// <para/><b>Why.</b> An era turns on its research and on its conditions, and research alone never waited:
        /// on seed 99 the town sat in Sticks and stones for 178 days without its roofs while the scholars finished the
        /// Agrarian age's learning on day 104 and the Bronze age's on day 186, so the letters said "That completes the
        /// learning of the Agrarian age" to a camp that had never sown a field, and once the roofs went up the town
        /// crossed two ages on one day. Real learning runs ahead of a people's way of life by a step, not by two: a
        /// band that sleeps in the open studies the farming its neighbours practise, not the bronze casting their
        /// neighbours' neighbours have never seen. So the agenda studies the next age while the town waits, and once
        /// that age's learning is done its scholars turn to other work until the town catches up. The player's or an
        /// edict's own pick is never held back, and research the town's own age waits on
        /// (<see cref="ResearchAgenda.AsksOfTheAge"/>) stays open, so a stalled town can always learn its way out.
        /// </summary>
        public static EraDef? AgendaFrontier()
        {
            EraDef? frontier = FrontierEra();
            if (frontier == null) return null;
            EraDef? next = Find.ResearchManager.NextEra;
            return next != null && frontier.order > next.order ? next : frontier;
        }

        /// <summary>
        /// True when <paramref name="project"/> belongs to an era past <paramref name="frontier"/>, so the
        /// agenda leaves it until the frontier turns. A project with no era is off the ladder and never waits,
        /// and with no frontier (the whole ladder complete) nothing does.
        /// </summary>
        public static bool IsPastFrontier(ResearchProjectDef project, EraDef? frontier) =>
            frontier != null && project.era != null && project.era.order > frontier.order;
    }
}
