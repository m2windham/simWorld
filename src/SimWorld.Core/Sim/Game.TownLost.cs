namespace SimWorld.Sim
{
    /// <summary>
    /// The game's <see cref="Sim.GameEnder"/>: whether the player's town has been lost, counted on a tick step
    /// of its own and saved with the game (RimWorld keeps its <c>GameEnder</c> on <c>Game</c> the same way).
    /// </summary>
    public sealed partial class Game
    {
        private GameEnder? gameEnder;

        /// <summary>Whether the player's town has been lost, and when (<see cref="Sim.GameEnder"/>).</summary>
        public GameEnder GameEnder => gameEnder ??= new GameEnder();

        /// <summary>The player's living townspeople now, counted as <see cref="Sim.GameEnder"/> counts them; 0 with no
        /// world. Read off the roll at the moment, not at the ender's last count, which may be up to a second old.</summary>
        internal int LivingTownspeopleNow() => world == null ? 0 : GameEnder.LivingTownspeople(PlayerSettlements());

        private void GameEnderTick()
        {
            if (world == null) return;
            int now = TickManager.TicksGame;
            if (now % GameEnder.CheckIntervalTicks != 0) return;
            GameEnder.Check(now, PlayerSettlements());
        }

        private void ExposeGameEnder()
        {
            GameEnder? ender = gameEnder;
            Scribe_Deep.Look(ref ender, "gameEnder");
            gameEnder = ender;
        }
    }
}
