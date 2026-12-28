using SimWorld.GreatWorks;
using SimWorld.World;

namespace SimWorld.Sim
{
    /// <summary>
    /// The game's <see cref="GreatWorkProject"/>: the town's optional great work, advanced once an hour on a tick
    /// step of its own and saved with the game, beside <see cref="Sim.RunStory"/>.
    /// </summary>
    public sealed partial class Game
    {
        private GreatWorkProject? greatWork;

        /// <summary>The town's great work, begun or not (<see cref="GreatWorkProject"/>).</summary>
        public GreatWorkProject GreatWork => greatWork ??= new GreatWorkProject();

        /// <summary>The great work if one has ever been begun or loaded, else null; unlike <see cref="GreatWork"/> it
        /// never creates one, so a hot reader (the woodcutters' target) costs nothing in a game without one.</summary>
        internal GreatWorkProject? GreatWorkIfBegun => greatWork;

        private void GreatWorkTick()
        {
            if (world == null || greatWork == null || greatWork.State != GreatWorkState.Building) return;
            int now = TickManager.TicksGame;
            if (now % GreatWorkTuning.CheckIntervalTicks != 0) return;
            Settlement? home = HomeSettlement();
            greatWork.Tick(now, home, home?.InteriorMap);
        }

        /// <summary>The player's town with a map, the one a great work goes up in; null when there is none.</summary>
        internal Settlement? HomeSettlement()
        {
            var settlements = PlayerSettlements();
            for (int i = 0; i < settlements.Count; i++)
            {
                if (settlements[i].InteriorMap != null) return settlements[i];
            }
            return settlements.Count > 0 ? settlements[0] : null;
        }

        private void ExposeGreatWork()
        {
            GreatWorkProject? work = greatWork;
            Scribe_Deep.Look(ref work, "greatWork");
            greatWork = work;
        }
    }
}
