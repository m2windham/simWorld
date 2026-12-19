using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace SimWorld.Sim
{
    /// <summary>
    /// <b>Opt-in wall-clock attribution of tick time</b> (backlog 120: a long run gets slower per game day while its
    /// population stays flat, so something that accumulates is paid for every tick, and this says which line grows).
    /// Off by default; <c>tools/bench --profile true</c> turns it on and prints the table once per sample.
    ///
    /// <para/>A call site brackets a section with <see cref="Begin"/> and <see cref="End"/>: with the profiler off,
    /// <see cref="Begin"/> returns 0 and <see cref="End"/> returns at once, so the cost of leaving the brackets in a
    /// hot path is one static read and a compare. Sections nest and every figure is <i>inclusive</i> of the sections
    /// inside it; the keys are path-shaped (<c>tick/post/maps</c>, <c>pawn/jobs/think</c>) so a reader can see the
    /// nesting. The profiler reads only the clock and never anything the simulation reads back, so it cannot change
    /// a run: a profiled and an unprofiled run of one seed print the same readings apart from the timing lines.
    /// </summary>
    public static class TickProfiler
    {
        private sealed class Entry
        {
            public long Elapsed;
            public long Calls;
            public long Items;
        }

        private static readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private static readonly Dictionary<(string, Type), string> TypeKeys = new Dictionary<(string, Type), string>();

        /// <summary>Whether sections are timed. Static and process-wide: the bench runs one game per process.</summary>
        public static bool Enabled { get; set; }

        /// <summary>The start of a section: a timestamp while <see cref="Enabled"/>, otherwise 0.</summary>
        public static long Begin() => Enabled ? Stopwatch.GetTimestamp() : 0L;

        /// <summary>Closes a section opened by <see cref="Begin"/>. A zero start (profiler off) records nothing.</summary>
        public static void End(string key, long start)
        {
            if (start == 0L) return;
            Entry e = Get(key);
            e.Elapsed += Stopwatch.GetTimestamp() - start;
            e.Calls++;
        }

        /// <summary>Closes a section and adds <paramref name="items"/> to its item count (candidates walked, cells
        /// scanned), so a line that grows can be told apart as "called more" or "walks more per call".</summary>
        public static void End(string key, long start, int items)
        {
            if (start == 0L) return;
            Entry e = Get(key);
            e.Elapsed += Stopwatch.GetTimestamp() - start;
            e.Calls++;
            e.Items += items;
        }

        /// <summary>A stable key for a runtime type under <paramref name="prefix"/>, cached so a tick-list walk does
        /// not build a string per tickable.</summary>
        public static string TypeKey(string prefix, Type type)
        {
            if (!TypeKeys.TryGetValue((prefix, type), out string? key))
            {
                key = prefix + type.Name;
                TypeKeys[(prefix, type)] = key;
            }
            return key;
        }

        /// <summary>Every section seen since the last <see cref="Reset"/>: key, milliseconds, calls, items.</summary>
        public static List<(string Key, double Ms, long Calls, long Items)> Snapshot()
        {
            var rows = new List<(string, double, long, long)>(Entries.Count);
            foreach (KeyValuePair<string, Entry> kv in Entries)
            {
                rows.Add((kv.Key, kv.Value.Elapsed * 1000.0 / Stopwatch.Frequency, kv.Value.Calls, kv.Value.Items));
            }
            return rows;
        }

        /// <summary>Forgets every section (the next sample starts from zero).</summary>
        public static void Reset() => Entries.Clear();

        private static Entry Get(string key)
        {
            if (!Entries.TryGetValue(key, out Entry? e))
            {
                e = new Entry();
                Entries[key] = e;
            }
            return e;
        }
    }
}
