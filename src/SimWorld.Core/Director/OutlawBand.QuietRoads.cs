using SimWorld.Defs;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// Quiet roads draw brigands (outlaws-2 lane, Dec 28): the flat start a peaceful town could have.
    ///
    /// <para/><b>What was wrong.</b> A town no people can raid meets outlaws on <see cref="OutlawBand.Chance"/> of the
    /// storyteller's raid firings, and a raid firing in the rains or the winter lull (<see cref="RaidingSeason"/>) is
    /// spent without a roll. Since towns are founded where the year has seasons (PR 235) that lull closes a quarter of
    /// the year, and a run of misses on what is left goes uncorrected: the Dec 28 playtest's trader on seed 101 met no
    /// raider and no outlaw for its first 172 days, and its year letters read "No raiders came" twice (the instrumented
    /// re-run: four in-season firings by day 121, every one a missed roll at four in ten). The engagement studies name
    /// exactly that stretch, nothing happening, as the failure mode.
    ///
    /// <para/><b>The real-world shape.</b> Frontier settlements met thieves in their first seasons: horse and cattle
    /// stealing in the early American West and on the Australian frontier, and the brigands of every border. A place
    /// that has gone long without trouble keeps a slack watch and sends its carts out unguarded, and word of easy
    /// pickings travels along the same roads. So once no raider or outlaw has come for
    /// <see cref="QuietRoadDays"/> days (counted from <see cref="EarliestDay"/> for a town nobody has come for yet),
    /// the next raid firing in season that would roll for outlaws brings them for certain.
    ///
    /// <para/>The roll is still drawn, so the ambient stream moves as before; only its odds change, and only on the
    /// outlaw roll. A town with an enemy in reach is untouched, and a posse, a pardon or a toll still clears the roads
    /// (<see cref="OutlawRoads.Cleared"/>), which is checked before any roll. The span is judgement (UNSOURCED), half a
    /// game year, pinned by tests on behaviour.
    /// </summary>
    public static partial class OutlawBand
    {
        /// <summary>Days without a raider or an outlaw after which the next outlaw roll comes up for certain: half a year.</summary>
        public const int QuietRoadDays = 30;

        /// <summary>The chance the outlaw roll succeeds for <paramref name="target"/> now: <see cref="Chance"/>, or 1
        /// once the roads have been quiet <see cref="QuietRoadDays"/> days. Costs no random draw.</summary>
        public static float ChanceNow(IIncidentTarget? target) => RoadsQuiet(target) ? 1f : Chance;

        /// <summary>Whether no raid (a people's, or outlaws', on the town or the roads) has come for
        /// <see cref="QuietRoadDays"/> days, counted from <see cref="EarliestDay"/> when none ever has.</summary>
        public static bool RoadsQuiet(IIncidentTarget? target)
        {
            if (target?.StoryState == null) return false;
            int now = Find.TickManager.TicksGame;
            int since = EarliestDay * GenDate.TicksPerDay;
            IncidentDef? raid = IncidentDefOf.RaidEnemy;
            if (raid != null)
            {
                int last = target.StoryState.LastFireTick(raid);
                if (last > since) since = last;
            }
            return now - since >= QuietRoadDays * GenDate.TicksPerDay;
        }
    }
}
