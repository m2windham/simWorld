using System;
using System.Collections.Generic;

namespace SimWorld.Sim
{
    /// <summary>One thing that threw during a tick and was caught: when, what, and the exception's own words.</summary>
    public readonly struct TickFault
    {
        public TickFault(int tick, string source, string message)
        {
            Tick = tick;
            Source = source;
            Message = message;
        }

        /// <summary>The game tick it threw on.</summary>
        public int Tick { get; }

        /// <summary>What threw: a thing's defName, or the name of the system a tick step belongs to.</summary>
        public string Source { get; }

        /// <summary>The exception's type and message, one line.</summary>
        public string Message { get; }
    }

    /// <summary>
    /// The exceptions a tick caught and carried on past (RimWorld: <c>Verse.TickList.Tick</c>, which wraps every
    /// thing's tick in a try/catch and logs the error, so one broken pawn cannot stop the world).
    ///
    /// <para/><b>Why catch at all.</b> Without a guard, one exception in any one thing's tick abandons the rest
    /// of that tick, and the same thing throws again on the next, so a single edge-case bug becomes a world that
    /// never moves again. A player would see the clock stop with no reason given. With the guard the thing that
    /// threw loses its turn, every other thing still ticks, and the fault is written down where a host can show
    /// it and a bug report can quote it.
    ///
    /// <para/><b>Not a flood.</b> A thing that throws once usually throws every tick. Each source is recorded at
    /// most once per game day (<see cref="GenDate.TicksPerDay"/>), and only the latest
    /// <see cref="MaxKept"/> are kept. <see cref="TotalCaught"/> counts every catch, recorded or not.
    ///
    /// <para/><b>Tests still see the exception.</b> A test that drives a tick wants the throw, not a quiet line
    /// in a log, or a broken tick path would pass. <see cref="RethrowOnThisThread"/> makes the guard rethrow
    /// after recording; the shared test base turns it on for every test, and the tests of the guard itself turn
    /// it off.
    /// </summary>
    public sealed class TickFaultLog
    {
        /// <summary>How many faults are kept, newest last.</summary>
        public const int MaxKept = 20;

        [ThreadStatic] private static bool rethrowOnThisThread;

        private readonly List<TickFault> faults = new List<TickFault>();
        private readonly Dictionary<string, int> lastDayBySource = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>
        /// When true, the guard records a fault and then rethrows it, as if there were no guard. For tests,
        /// which must fail on an exception rather than log it; a game leaves it false. Per thread.
        /// </summary>
        public static bool RethrowOnThisThread
        {
            get => rethrowOnThisThread;
            set => rethrowOnThisThread = value;
        }

        /// <summary>The faults recorded, oldest first, at most <see cref="MaxKept"/>.</summary>
        public IReadOnlyList<TickFault> Faults => faults;

        /// <summary>Every exception the guard has caught, including the ones not recorded because their source
        /// had already been recorded that day.</summary>
        public int TotalCaught { get; private set; }

        /// <summary>
        /// Raised when a fault is recorded (not on every catch), with the full exception, so a host can write the
        /// stack trace to its own log. The core has no log of its own: it never touches a console or a file.
        /// </summary>
        public event Action<TickFault, Exception>? Recorded;

        /// <summary>
        /// Notes that <paramref name="source"/> threw <paramref name="exception"/> on <paramref name="tick"/>.
        /// Returns true when it was recorded, false when the same source was already recorded that game day.
        /// </summary>
        public bool Record(int tick, string source, Exception exception)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (exception == null) throw new ArgumentNullException(nameof(exception));
            TotalCaught++;
            int day = tick / GenDate.TicksPerDay;
            if (lastDayBySource.TryGetValue(source, out int last) && last == day) return false;
            lastDayBySource[source] = day;

            var fault = new TickFault(tick, source, exception.GetType().Name + ": " + OneLine(exception.Message));
            faults.Add(fault);
            if (faults.Count > MaxKept) faults.RemoveAt(0);
            Recorded?.Invoke(fault, exception);
            return true;
        }

        /// <summary>Forgets everything recorded. For a new game on the same clock.</summary>
        public void Clear()
        {
            faults.Clear();
            lastDayBySource.Clear();
            TotalCaught = 0;
        }

        private static string OneLine(string message)
        {
            if (string.IsNullOrEmpty(message)) return string.Empty;
            int cut = message.IndexOfAny(new[] { '\r', '\n' });
            return cut < 0 ? message : message.Substring(0, cut);
        }
    }
}
