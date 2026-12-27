namespace SimWorld.God.View
{
    /// <summary>
    /// One thing that threw during a tick and was caught, so the world kept going (<see cref="Sim.TickFaultLog"/>).
    /// Values only: <see cref="Source"/> is a defName or a system's name, never the thing itself.
    /// </summary>
    public sealed class FaultLine
    {
        public FaultLine(int tick, string source, string message)
        {
            Tick = tick;
            Source = source;
            Message = message;
        }

        /// <summary>The game tick it threw on.</summary>
        public int Tick { get; }

        /// <summary>What threw: a thing's defName, or the name of the system a tick step belongs to.</summary>
        public string Source { get; }

        /// <summary>The exception's type and message, one line. Words for a bug report, not for the player's
        /// eyes as they stand: a host shows that something went wrong and offers these to copy.</summary>
        public string Message { get; }
    }
}
