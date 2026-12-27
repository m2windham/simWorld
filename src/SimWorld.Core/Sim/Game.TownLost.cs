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
