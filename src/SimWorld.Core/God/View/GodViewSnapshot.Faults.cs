using System;
using System.Collections.Generic;

using SimWorld.Sim;

namespace SimWorld.God.View
{
    public sealed partial class GodViewSnapshot
    {
        private IReadOnlyList<FaultLine>? faults;

        /// <summary>
        /// What the simulation caught and carried on past this session, oldest first, at most
        /// <see cref="TickFaultLog.MaxKept"/> (<see cref="TickFaultLog"/>: each source at most once a game day).
        /// Empty with no game running, and empty in a healthy game. A host shows that something went wrong
        /// rather than the lines themselves, and keeps them for a bug report.
        ///
        /// <para/>Built the first time it is read and cached on this snapshot, the way <see cref="Alerts"/> is.
        /// </summary>
        public IReadOnlyList<FaultLine> Faults => faults ??= CaptureFaults();

        private static IReadOnlyList<FaultLine> CaptureFaults()
        {
            Game? game = Find.CurrentGame;
            if (game == null) return Array.Empty<FaultLine>();
            IReadOnlyList<TickFault> recorded = game.TickManager.Faults.Faults;
            if (recorded.Count == 0) return Array.Empty<FaultLine>();
            var lines = new FaultLine[recorded.Count];
            for (int i = 0; i < recorded.Count; i++)
            {
                TickFault f = recorded[i];
                lines[i] = new FaultLine(f.Tick, f.Source, f.Message);
            }
            return lines;
        }
    }
}
