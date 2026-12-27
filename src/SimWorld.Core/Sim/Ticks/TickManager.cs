using System;
using System.Collections.Generic;

namespace SimWorld.Sim
{
    /// <summary>
    /// The simulation clock (RimWorld: <c>Verse.TickManager</c>). Owns game time, speed, the three tick
    /// lists, and the real-time → tick accumulator. Order inside one tick:
    /// pre-tickers (world, map pre-tick) → normal list → rare list → long list → post-tickers (map post-tick,
    /// director). Rendering never advances time; only <see cref="DoSingleTick"/> does.
    /// </summary>
    public sealed class TickManager : IExposable
    {
        /// <summary>Upper bound on ticks per frame relative to speed, so a hitch cannot run away.</summary>
        public const float MaxTicksPerFrameFactor = 2f;

        private int ticksGameInt;
        private int gameStartAbsTick;
        private TimeSpeed curTimeSpeed = TimeSpeed.Normal;
        private TimeSpeed prePauseTimeSpeed = TimeSpeed.Normal;
        private float realTimeToTickThrough;

        private readonly TickList tickListNormal = new TickList(TickerType.Normal);
        private readonly TickList tickListRare = new TickList(TickerType.Rare);
        private readonly TickList tickListLong = new TickList(TickerType.Long);

        public TimeSlower Slower { get; } = new TimeSlower();

        /// <summary>Run before the tick lists each tick, in order (world tick, map pre-tick).</summary>
        public List<Action<int>> PreTickers { get; } = new List<Action<int>>();

        /// <summary>Run after the tick lists each tick, in order (map post-tick, director, autosave).</summary>
        public List<Action<int>> PostTickers { get; } = new List<Action<int>>();

        public TickManager()
        {
            tickListNormal.Faults = Faults;
            tickListRare.Faults = Faults;
            tickListLong.Faults = Faults;
        }

        /// <summary>Starts the clock at an absolute tick so calendar dates can differ from tick 0.</summary>
        public TickManager(int startAbsTick) : this()
        {
            gameStartAbsTick = startAbsTick;
        }

        /// <summary>
        /// Everything a tick caught and carried on past, from every tick list and every tick step
        /// (<see cref="TickFaultLog"/>). Not saved: like RimWorld's log, it describes this session.
        /// </summary>
        public TickFaultLog Faults { get; } = new TickFaultLog();

        /// <summary>Ticks since this game began.</summary>
        public int TicksGame => ticksGameInt;

        /// <summary>Absolute calendar tick (game start offset + ticks game).</summary>
        public int TicksAbs => ticksGameInt + gameStartAbsTick;

        public int GameStartAbsTick => gameStartAbsTick;

        /// <summary>
        /// Moves the calendar a game starts on (RimWorld: <c>GenTicks.ConfiguredTicksAbsAtGameStart</c>, read when
        /// the TickManager is set up for a new game). Only before the first tick: after it, moving the calendar
        /// would jump every season and date mid-game. <c>Sim.Game.NewGame</c> sets it once it knows the starting
        /// tile (see <see cref="Weather.TwelfthUtility"/>).
        /// </summary>
        public void SetGameStartAbsTick(int startAbsTick)
        {
            if (ticksGameInt != 0) throw new InvalidOperationException("The game start tick can only be set before the first tick.");
            gameStartAbsTick = startAbsTick;
        }

        public TimeSpeed CurTimeSpeed
        {
            get => curTimeSpeed;
            set => curTimeSpeed = value;
        }

        public bool Paused => curTimeSpeed == TimeSpeed.Paused;

        public bool NotPaused => !Paused;

        public float RealTimeToTickThrough => realTimeToTickThrough;

        /// <summary>Ticks per real second divided by 60: 0 / 1 / 3 / 6 / 15, or 1 while a danger forces normal speed.</summary>
        public float TickRateMultiplier
        {
            get
            {
                switch (curTimeSpeed)
                {
                    case TimeSpeed.Paused: return 0f;
                    case TimeSpeed.Normal: return 1f;
                    case TimeSpeed.Fast: return Slower.ForcedNormalSpeed(ticksGameInt) ? 1f : 3f;
                    case TimeSpeed.Superfast: return Slower.ForcedNormalSpeed(ticksGameInt) ? 1f : 6f;
                    case TimeSpeed.Ultrafast: return Slower.ForcedNormalSpeed(ticksGameInt) ? 1f : 15f;
                    default: return -1f;
                }
            }
        }

        public void Pause()
        {
            if (curTimeSpeed != TimeSpeed.Paused)
            {
                prePauseTimeSpeed = curTimeSpeed;
                curTimeSpeed = TimeSpeed.Paused;
            }
        }

        public void TogglePaused()
        {
            if (curTimeSpeed != TimeSpeed.Paused)
            {
                Pause();
            }
            else
            {
                curTimeSpeed = prePauseTimeSpeed == TimeSpeed.Paused ? TimeSpeed.Normal : prePauseTimeSpeed;
            }
        }

        public void RegisterAllTickabilityFor(ITickable tickable)
        {
            if (tickable == null) throw new ArgumentNullException(nameof(tickable));
            TickList? list = TickListFor(tickable.TickerType);
            list?.RegisterThing(tickable);
        }

        public void DeRegisterAllTickabilityFor(ITickable tickable)
        {
            if (tickable == null) throw new ArgumentNullException(nameof(tickable));
            TickList? list = TickListFor(tickable.TickerType);
            list?.DeregisterThing(tickable);
        }

        public TickList? TickListFor(TickerType type)
        {
            switch (type)
            {
                case TickerType.Normal: return tickListNormal;
                case TickerType.Rare: return tickListRare;
                case TickerType.Long: return tickListLong;
                default: return null;
            }
        }

        /// <summary>Advances the simulation by exactly one tick regardless of speed or pause.</summary>
        public void DoSingleTick()
        {
            ticksGameInt++;
            int t = ticksGameInt;
            if (TickProfiler.Enabled)
            {
                DoSingleTickProfiled(t);
                return;
            }
            for (int i = 0; i < PreTickers.Count; i++) RunStep(PreTickers[i], t, "pre-tick step ", i);
            tickListNormal.Tick(t);
            tickListRare.Tick(t);
            tickListLong.Tick(t);
            for (int i = 0; i < PostTickers.Count; i++) RunStep(PostTickers[i], t, "post-tick step ", i);
        }

        /// <summary>
        /// Runs one tick step behind the same guard the tick lists use (RimWorld wraps each map and game
        /// component's tick the same way): a step that throws is recorded and the steps after it still run.
        /// The fault names the system that threw where the exception says (the declaring type of the method
        /// it came from), and the step's place in the list where it does not.
        /// </summary>
        private void RunStep(Action<int> step, int t, string kind, int index)
        {
            try
            {
                step(t);
            }
            catch (Exception e)
            {
                Faults.Record(t, StepSource(e, kind, index), e);
                if (TickFaultLog.RethrowOnThisThread) throw;
            }
        }

        private static string StepSource(Exception e, string kind, int index)
        {
            Type? thrower = e.TargetSite?.DeclaringType;
            // A compiler-made closure class is named for nothing a reader would recognise; its outer type is.
            while (thrower != null && thrower.Name.IndexOf('<') >= 0 && thrower.DeclaringType != null) thrower = thrower.DeclaringType;
            if (thrower != null && thrower.Name.IndexOf('<') < 0) return thrower.Name;
            return kind + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static readonly string[] PreKeys = Keys("tick/pre/", 8);
        private static readonly string[] PostKeys = Keys("tick/post/", 40);

        private static string[] Keys(string prefix, int n)
        {
            var keys = new string[n];
            for (int i = 0; i < n; i++) keys[i] = prefix + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
            return keys;
        }

        /// <summary>The same tick as <see cref="DoSingleTick"/>, in the same order, with each hook and tick list timed
        /// (<see cref="TickProfiler"/>, backlog 120). Hooks are keyed by their position in the list.</summary>
        private void DoSingleTickProfiled(int t)
        {
            long all = TickProfiler.Begin();
            for (int i = 0; i < PreTickers.Count; i++)
            {
                long p = TickProfiler.Begin();
                RunStep(PreTickers[i], t, "pre-tick step ", i);
                TickProfiler.End(i < PreKeys.Length ? PreKeys[i] : "tick/pre/more", p);
            }
            long n = TickProfiler.Begin();
            tickListNormal.Tick(t);
            TickProfiler.End("tick/list/normal", n);
            n = TickProfiler.Begin();
            tickListRare.Tick(t);
            TickProfiler.End("tick/list/rare", n);
            n = TickProfiler.Begin();
            tickListLong.Tick(t);
            TickProfiler.End("tick/list/long", n);
            for (int i = 0; i < PostTickers.Count; i++)
            {
                long p = TickProfiler.Begin();
                RunStep(PostTickers[i], t, "post-tick step ", i);
                TickProfiler.End(i < PostKeys.Length ? PostKeys[i] : "tick/post/more", p);
            }
            TickProfiler.End("tick", all);
        }

        /// <summary>
        /// Converts real elapsed seconds into ticks at the current speed. At most
        /// <see cref="MaxTicksPerFrameFactor"/> × multiplier ticks run per call (RimWorld's per-frame cap, sized
        /// for ~60 fps) and any leftover backlog is dropped, so a slow frame slows the game rather than
        /// fast-forwarding it afterwards. Returns the number of ticks run.
        /// </summary>
        public int TickManagerUpdate(float deltaSeconds)
        {
            if (Paused) return 0;
            float multiplier = TickRateMultiplier;
            if (multiplier <= 0f) return 0;

            realTimeToTickThrough += Math.Min(deltaSeconds, 1f);
            float secondsPerTick = 1f / (GenTicks.TicksPerRealSecond * multiplier);
            int cap = (int)Math.Ceiling(multiplier * MaxTicksPerFrameFactor);

            int ran = 0;
            while (realTimeToTickThrough > 0f && ran < cap)
            {
                DoSingleTick();
                realTimeToTickThrough -= secondsPerTick;
                ran++;
            }
            if (realTimeToTickThrough > 0f)
            {
                realTimeToTickThrough = 0f;
            }
            return ran;
        }

        /// <summary>Debug/test helper: jumps the clock without ticking anything.</summary>
        public void DebugSetTicksGame(int newTicksGame)
        {
            ticksGameInt = newTicksGame;
        }

        public void ResetTickLists()
        {
            tickListNormal.Reset();
            tickListRare.Reset();
            tickListLong.Reset();
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref ticksGameInt, "ticksGame");
            Scribe_Values.Look(ref gameStartAbsTick, "gameStartAbsTick");
            Scribe_Values.Look(ref curTimeSpeed, "curTimeSpeed", TimeSpeed.Normal);
            Scribe_Values.Look(ref prePauseTimeSpeed, "prePauseTimeSpeed", TimeSpeed.Normal);
        }
    }
}
