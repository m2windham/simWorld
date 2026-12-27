namespace SimWorld.Sim
{
    /// <summary>
    /// The game's <see cref="Sim.RunStory"/>: what the end of a run tells, read on a tick step of its own and saved
    /// with the game, beside <see cref="GameEnder"/>.
    /// </summary>
    public sealed partial class Game
    {
        private RunStory? runStory;

        /// <summary>The run's record for its ending: ages, totals, and whether the story has ended (<see cref="Sim.RunStory"/>).</summary>
        public RunStory RunStory => runStory ??= new RunStory();

        /// <summary>After <see cref="GameEnderTick"/>, so the tick a town is marked lost is the tick its story ends.</summary>
        private void RunStoryTick()
        {
            if (world == null) return;
            int now = TickManager.TicksGame;
            if (now % RunStory.CheckIntervalTicks != 0) return;
            RunStory.Observe(now, PlayerSettlements(), gameEnder);
        }

        /// <summary>Reads the run now, off its cadence: a command that ends the story reads it first, so the day it
        /// ends is counted.</summary>
        internal void ObserveRunStoryNow()
        {
            if (world == null) return;
            RunStory.Observe(TickManager.TicksGame, PlayerSettlements(), gameEnder);
        }

        private void ExposeRunStory()
        {
            RunStory? story = runStory;
            Scribe_Deep.Look(ref story, "runStory");
            runStory = story;
        }
    }
}
