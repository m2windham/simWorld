using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.World;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.PlayerIntervention
{
    /// <summary>
    /// One played game with a <see cref="PlayerBot"/> at the controls: a real settlement opened on a real map,
    /// ticked, with the bot acting at seeded moments and every invariant in <see cref="SimInvariants"/> read
    /// after each action and every few hours of game time. The first violation or exception stops the run and
    /// is reported with the last actions that led to it, which is what makes a failure reproducible.
    /// </summary>
    internal sealed class BotRun
    {
        public const int CheckEveryTicks = 250;

        public Game Game { get; }
        public Settlement Home { get; }
        public PlayerBot Bot { get; }
        public string? Failure { get; private set; }
        /// <summary>Deaths across the civilization, from the storyteller's ledger: the roster prunes the dead,
        /// so counting dead citizens on it always reads zero.</summary>
        public int Deaths => Game.Storyteller.deaths.Total;

        private readonly int actionsPerDay;
        private readonly RandomStream timing;

        public BotRun(string worldSeed, int botSeed, int actionsPerDay, bool threats = true, IEnumerable<string>? only = null, bool solo = true)
        {
            Game = Game.NewGame(
                ScenarioDefOf.TribalStart.scenario, worldSeed, subdivisionOverride: 3, soloStart: solo, bandSize: 20,
                difficultyDef: threats ? null : WithoutThreats());
            Home = Game.CivilizationTarget.Seat ?? throw new InvalidOperationException("no settlement founded");
            GodCommands.OpenSettlement(Home.tile);
            Bot = new PlayerBot(botSeed, Home.tile, only);
            this.actionsPerDay = actionsPerDay;
            timing = new RandomStream(botSeed ^ 0x5bd1e995);
        }

        /// <summary>Takes over a game already in hand, such as one just loaded from a save. The settlement is
        /// the civilization's seat, opened if it is not already.</summary>
        public BotRun(Game game, int botSeed, int actionsPerDay)
        {
            Game = game;
            Home = game.CivilizationTarget.Seat ?? throw new InvalidOperationException("no seat in this game");
            if (Home.InteriorMap == null) GodCommands.OpenSettlement(Home.tile);
            Bot = new PlayerBot(botSeed, Home.tile, null);
            this.actionsPerDay = actionsPerDay;
            timing = new RandomStream(botSeed ^ 0x5bd1e995);
        }

        private static DifficultyDef WithoutThreats()
        {
            DifficultyDef medium = DefDatabase<DifficultyDef>.GetNamed("Medium");
            var copy = (DifficultyDef)Activator.CreateInstance(typeof(DifficultyDef))!;
            foreach (var f in typeof(DifficultyDef).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public))
            {
                f.SetValue(copy, f.GetValue(medium));
            }
            copy.allowBigThreats = false;
            copy.allowIntroThreats = false;
            copy.threatScale = 0f;
            return copy;
        }

        public CoreMap? Map => Home.InteriorMap;

        /// <summary>Runs <paramref name="ticks"/> ticks, acting about <c>actionsPerDay</c> times a day. Returns
        /// false at the first violation, with <see cref="Failure"/> saying what and after which actions.</summary>
        public bool Run(int ticks)
        {
            float perTick = actionsPerDay / (float)GenDate.TicksPerDay;
            for (int i = 0; i < ticks; i++)
            {
                try
                {
                    if (timing.Value < perTick)
                    {
                        string line = Bot.Step();
                        if (line.EndsWith("] ", StringComparison.Ordinal)) return Fail("empty reason: " + line);
                        if (!Verify("after action")) return false;
                    }
                    Game.TickManager.DoSingleTick();
                }
                catch (Exception e)
                {
                    return Fail("exception at tick " + Find.TickManager.TicksGame + ": " + e);
                }
                if (i % CheckEveryTicks == 0 && !Verify("while ticking")) return false;
            }
            return Verify("at the end");
        }

        /// <summary>A stale claim may stand this long before it counts: an hour of game time, far past any job's
        /// own fail check.</summary>
        public const int StaleReservationGraceTicks = 2500;

        private readonly Dictionary<string, int> staleSince = new Dictionary<string, int>();

        private bool Verify(string when)
        {
            List<string> bad = SimInvariants.Check(Map, Home);
            int now = Find.TickManager.TicksGame;
            var stale = new HashSet<string>(SimInvariants.StaleReservations(Map));
            foreach (string k in staleSince.Keys.ToList()) if (!stale.Contains(k)) staleSince.Remove(k);
            foreach (string k in stale)
            {
                if (!staleSince.TryGetValue(k, out int since)) staleSince[k] = now;
                else if (now - since > StaleReservationGraceTicks) bad.Add(k + " for " + (now - since) + " ticks");
            }
            if (bad.Count == 0) return true;
            return Fail(when + " at tick " + Find.TickManager.TicksGame + ": " + string.Join("; ", bad.Take(8)));
        }

        private bool Fail(string what)
        {
            var sb = new StringBuilder(what);
            sb.Append("\nLast actions:\n");
            foreach (string l in Bot.Log.Skip(Math.Max(0, Bot.Log.Count - 15))) sb.Append("  ").Append(l).Append('\n');
            Failure = sb.ToString();
            return false;
        }

        public string Summary()
        {
            var sb = new StringBuilder();
            sb.Append("day ").Append((Find.TickManager.TicksGame / (float)GenDate.TicksPerDay).ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(", citizens alive ").Append(Home.Citizens.Count(p => !p.Dead)).Append(", dead ").Append(Deaths);
            sb.Append("\n");
            var deaths = Game.Storyteller.deaths;
            foreach (global::SimWorld.Pawns.DeathCause c in (global::SimWorld.Pawns.DeathCause[])Enum.GetValues(typeof(global::SimWorld.Pawns.DeathCause)))
            {
                if (deaths[c] > 0) sb.Append("  died of ").Append(c).Append(": ").Append(deaths[c]).Append('\n');
            }
            foreach (var kv in deaths.BySource) sb.Append("  killed by ").Append(kv.Key).Append(": ").Append(kv.Value).Append('\n');
            foreach (var kv in Bot.Tally.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                sb.Append("  ").Append(kv.Key).Append(' ').Append(kv.Value.Done).Append('/').Append(kv.Value.Tried).Append('\n');
            }
            return sb.ToString();
        }
    }
}
