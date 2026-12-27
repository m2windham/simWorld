using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.God.View;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Sim
{
    /// <summary>
    /// One thing that throws during a tick loses its turn; everything else keeps ticking, and the fault is written
    /// down once a day (<see cref="TickFaultLog"/>, RimWorld's per-thing catch in <c>TickList</c>).
    /// </summary>
    [Collection("GlobalDefs")]
    public class TickFaultTests : ContentTestBase, IDisposable
    {
        public TickFaultTests(CoreContentFixture content) : base(content)
        {
            // These tests watch the guard catch; the shared base makes it rethrow for every other test.
            TickFaultLog.RethrowOnThisThread = false;
        }

        public void Dispose() => TickFaultLog.RethrowOnThisThread = true;

        private sealed class Ticker : ITickable
        {
            private static int nextId = 1;

            public Ticker(bool explodes = false)
            {
                Explodes = explodes;
                TickId = nextId++;
            }

            public bool Explodes { get; }
            public int Ticks { get; private set; }
            public int TickId { get; }
            public bool Destroyed => false;
            public TickerType TickerType => TickerType.Normal;

            public void Tick()
            {
                Ticks++;
                if (Explodes) throw new InvalidOperationException("Sequence contains no elements");
            }

            public void TickRare() => Tick();
            public void TickLong() => Tick();
        }

        private sealed class OtherTicker : ITickable
        {
            public OtherTicker(int id) => TickId = id;
            public int TickId { get; }
            public bool Destroyed => false;
            public TickerType TickerType => TickerType.Normal;
            public void Tick() => throw new NullReferenceException("Object reference not set to an instance of an object.");
            public void TickRare() => Tick();
            public void TickLong() => Tick();
        }

        private static TickManager Clock(params ITickable[] tickables)
        {
            var tm = new TickManager();
            foreach (ITickable t in tickables) tm.RegisterAllTickabilityFor(t);
            return tm;
        }

        [Fact]
        public void A_thing_that_throws_does_not_stop_the_others_from_ticking()
        {
            var before = new Ticker();
            var bad = new Ticker(explodes: true);
            var after = new Ticker();
            TickManager tm = Clock(before, bad, after);

            for (int i = 0; i < 10; i++) tm.DoSingleTick();

            Assert.Equal(10, before.Ticks);
            Assert.Equal(10, after.Ticks);
            Assert.Equal(10, tm.TicksGame);
            Assert.Equal(10, tm.Faults.TotalCaught);
        }

        [Fact]
        public void A_thing_that_throws_every_tick_is_written_down_once_a_day()
        {
            var bad = new Ticker(explodes: true);
            TickManager tm = Clock(bad);

            for (int i = 0; i < 100; i++) tm.DoSingleTick();
            TickFault fault = Assert.Single(tm.Faults.Faults);
            Assert.Equal(1, fault.Tick);
            Assert.Equal(nameof(Ticker), fault.Source);
            Assert.Equal("InvalidOperationException: Sequence contains no elements", fault.Message);

            // The next day it is written down again, once.
            tm.DebugSetTicksGame(GenDate.TicksPerDay);
            for (int i = 0; i < 100; i++) tm.DoSingleTick();
            Assert.Equal(2, tm.Faults.Faults.Count);
            Assert.Equal(200, tm.Faults.TotalCaught);
        }

        [Fact]
        public void Only_the_latest_faults_are_kept()
        {
            var log = new TickFaultLog();
            for (int i = 0; i < TickFaultLog.MaxKept + 5; i++) log.Record(i, "Source" + i, new InvalidOperationException("x"));

            Assert.Equal(TickFaultLog.MaxKept, log.Faults.Count);
            Assert.Equal("Source5", log.Faults[0].Source);
            Assert.Equal("Source" + (TickFaultLog.MaxKept + 4), log.Faults[log.Faults.Count - 1].Source);
        }

        [Fact]
        public void A_tick_step_that_throws_does_not_stop_the_steps_after_it()
        {
            TickManager tm = Clock();
            int ranAfter = 0;
            tm.PostTickers.Add(_ => throw new InvalidOperationException("step failed"));
            tm.PostTickers.Add(_ => ranAfter++);

            for (int i = 0; i < 5; i++) tm.DoSingleTick();

            Assert.Equal(5, ranAfter);
            TickFault fault = Assert.Single(tm.Faults.Faults);
            Assert.False(string.IsNullOrWhiteSpace(fault.Source));
            Assert.Contains("step failed", fault.Message);
        }

        [Fact]
        public void Each_fault_is_offered_to_the_host_once_with_the_whole_exception()
        {
            TickManager tm = Clock(new OtherTicker(7));
            var told = new List<Exception>();
            tm.Faults.Recorded += (_, e) => told.Add(e);

            for (int i = 0; i < 30; i++) tm.DoSingleTick();

            Exception e = Assert.Single(told);
            Assert.IsType<NullReferenceException>(e);
        }

        [Fact]
        public void A_test_that_asks_for_the_exception_still_gets_it()
        {
            TickFaultLog.RethrowOnThisThread = true;
            TickManager tm = Clock(new Ticker(explodes: true));

            Assert.Throws<InvalidOperationException>(() => tm.DoSingleTick());
            Assert.Single(tm.Faults.Faults);
        }

        [Fact]
        public void The_god_view_carries_the_faults_as_plain_values()
        {
            Assert.Empty(GodViewSnapshot.Capture().Faults);

            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "tick-fault-view", subdivisionOverride: 2, soloStart: true, bandSize: 20);
            game.TickManager.RegisterAllTickabilityFor(new Ticker(explodes: true));
            for (int i = 0; i < 20; i++) game.TickManager.DoSingleTick();

            GodViewSnapshot view = GodViewSnapshot.Capture();
            FaultLine line = Assert.Single(view.Faults);
            Assert.Equal(nameof(Ticker), line.Source);
            Assert.True(line.Tick > 0);
            Assert.Contains("Sequence contains no elements", line.Message);
        }
    }
}
