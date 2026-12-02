using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Sim;

namespace SimWorld.Research
{
    /// <summary>
    /// What the civilization has actually made with its own hands and kept running: the record the industry era
    /// conditions read (<see cref="EraCondition_Made"/>, <see cref="EraCondition_PoweredDays"/>;
    /// <c>docs/design/era-progression.md</c> §2, "Industry, not knowledge").
    ///
    /// <para/><b>Why a record and not a stock count.</b> An age is the industry a town has run, not what it holds
    /// on a given morning: steel is spent on walls and guns as fast as it is made, so a town that smelted a
    /// thousand bars and built with every one of them has the stock of a town that never lit a furnace. What it
    /// made does not go down, and that is the fact an age rests on. Bought metal is not counted: an industrial
    /// age is one that can make its own iron, not one that can afford someone else's.
    ///
    /// <para/><b>What is counted.</b> <see cref="Notify_Made"/>: every product of a finished bill
    /// (<see cref="Crafting.JobDriver_DoBill"/>), on any map the civilization works. <see cref="Sample"/>: once
    /// per god tick, whether any power net on a measured settlement both made power and had something drawing on
    /// it. A generator stoked with nothing wired to it is an engine in a shed; a grid is power made and used.
    ///
    /// <para/>SimWorld's own: RimWorld has no eras, and keeps no such record (its <c>RecordsUtility</c> counts per
    /// pawn, and nothing reads it for progression).
    /// </summary>
    public sealed class IndustryRecord : IExposable
    {
        private Dictionary<string, int> made = new Dictionary<string, int>();
        private int poweredTicks;
        private int lastSampleTick = -1;

        /// <summary>The longest gap one <see cref="Sample"/> may credit. Two god ticks: a reload or a skipped tick
        /// may stretch a gap, and a gap that long was not watched.</summary>
        public const int MaxSampleGapTicks = 2 * God.GodTuning.GodTickIntervalTicks;

        /// <summary>Units of <paramref name="def"/> this civilization has made at its own benches.</summary>
        public int MadeCount(ThingDef def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            return made.TryGetValue(def.defName, out int n) ? n : 0;
        }

        /// <summary>Days the town's grid carried power: a net that made power while something drew on it.</summary>
        public float PoweredDays => poweredTicks / (float)GenDate.TicksPerDay;

        /// <summary>A bill finished and put <paramref name="count"/> of <paramref name="def"/> on the floor.</summary>
        public void Notify_Made(ThingDef def, int count)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (count <= 0) return;
            made[def.defName] = MadeCount(def) + count;
        }

        /// <summary>
        /// Credits the ticks since the last sample to the grid if any of <paramref name="maps"/> (the measured
        /// settlements' interiors) has a working grid now. The first sample only starts the clock. Called from
        /// <see cref="God.GodManager.GodTick"/> through <see cref="ResearchManager.IndustryTick"/>.
        /// </summary>
        public void Sample(IReadOnlyList<Map.Map> maps, int now)
        {
            if (maps == null) throw new ArgumentNullException(nameof(maps));
            int last = lastSampleTick;
            lastSampleTick = now;
            if (last < 0 || now <= last) return;
            int gap = Math.Min(now - last, MaxSampleGapTicks);
            for (int i = 0; i < maps.Count; i++)
            {
                if (GridWorking(maps[i]))
                {
                    poweredTicks += gap;
                    return;
                }
            }
        }

        /// <summary>A net on <paramref name="map"/> makes power and something on it asks for some.</summary>
        public static bool GridWorking(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            IReadOnlyList<PowerNet> nets = map.powerNetManager.Nets;
            for (int i = 0; i < nets.Count; i++)
            {
                if (nets[i].Generation() > 0f && nets[i].Demand() > 0f) return true;
            }
            return false;
        }

        /// <summary>For tests and scenario setup: the record as if the grid had run for <paramref name="days"/>.</summary>
        public void SetPoweredDaysForSetup(float days) => poweredTicks = (int)(days * GenDate.TicksPerDay);

        public void ExposeData()
        {
            Dictionary<string, int>? byName = made;
            Scribe_Collections.Look(ref byName, "made", LookMode.Value, LookMode.Value);
            if (Scribe.mode == LoadSaveMode.LoadingVars) made = byName ?? new Dictionary<string, int>();
            Scribe_Values.Look(ref poweredTicks, "poweredTicks");
            Scribe_Values.Look(ref lastSampleTick, "lastSampleTick", -1);
        }
    }
}
