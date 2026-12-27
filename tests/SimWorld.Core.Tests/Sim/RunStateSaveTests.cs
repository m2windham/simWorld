using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using Xunit;
using Xunit.Abstractions;

namespace SimWorld.Tests.Sim
{
    /// <summary>
    /// Loading a save twice plays out the same twice (<c>Game.RunState.cs</c>: the shared random stream and the id
    /// counters are saved with the game), whatever the thread held before each load. The "state" compared is the
    /// whole save text after the run: everything the game keeps, line for line.
    ///
    /// <para/><b>What is not claimed.</b> A loaded game does not yet play on exactly as the game it was saved from
    /// would have: one tick after a load the two already differ in a handful of lines, because some of what a
    /// person is in the middle of doing is not saved (a researcher's first tick of study after the load is lost,
    /// a walker re-plans their path and steps to a different cell). Those are gaps in what jobs and paths save,
    /// each its own fix; the random stream, which is what this lane saves, comes back exactly
    /// (<see cref="The_random_stream_comes_back_at_the_position_it_was_saved_at"/>).
    /// </summary>
    [Collection("GlobalDefs")]
    public class RunStateSaveTests : ContentTestBase
    {
        private const int SaveAtTicks = GenDate.TicksPerDay / 2;
        private const int RunOnTicks = GenDate.TicksPerDay / 2;

        private readonly ITestOutputHelper output;

        public RunStateSaveTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private Game PlayedGame()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "runstate-seed", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            game.EnterSettlement(settlement);
            Run(game, SaveAtTicks);
            return game;
        }

        private static void Run(Game game, int ticks)
        {
            for (int i = 0; i < ticks; i++) game.TickManager.DoSingleTick();
        }

        private Game Load(string xml)
        {
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            foreach (string e in errors) output.WriteLine("load error: " + e);
            Assert.Empty(errors);
            return loaded;
        }

        [Fact]
        public void Loading_the_same_save_twice_plays_out_the_same_twice()
        {
            Game game = PlayedGame();
            string saved = Scribe.SaveToString(game, "game");

            // A different stream and counters on the thread before each load: what the save restores must win.
            Rand.Current = new RandomStream(1);
            Game first = Load(saved);
            Run(first, RunOnTicks);
            string a = Scribe.SaveToString(first, "game");

            Rand.Current = new RandomStream(987654);
            for (int i = 0; i < 50; i++) Rand.Current.Range(0, 10);
            Game second = Load(saved);
            Run(second, RunOnTicks);
            string b = Scribe.SaveToString(second, "game");

            Assert.True(a == b, SaveDiff.First(a, b));
        }

        [Fact]
        public void The_random_stream_comes_back_at_the_position_it_was_saved_at()
        {
            Game game = PlayedGame();
            int seed = Rand.Current.Seed;
            uint drawn = Rand.Current.Iterations;
            int nextThing = SimWorld.Things.Thing.NextThingId;
            string saved = Scribe.SaveToString(game, "game");

            Rand.Current = new RandomStream(42);
            SimWorld.Things.Thing.ResetThingIdCounter(nextThing + 1000);
            Load(saved);

            Assert.Equal(seed, Rand.Current.Seed);
            Assert.Equal(drawn, Rand.Current.Iterations);
            Assert.Equal(nextThing, SimWorld.Things.Thing.NextThingId);
        }

        [Fact]
        public void A_save_from_before_the_run_state_loads_and_still_plays_out_the_same_each_time()
        {
            Game game = PlayedGame();
            string saved = StripRunState(Scribe.SaveToString(game, "game"));
            Assert.DoesNotContain("<runState>", saved);

            Rand.Current = new RandomStream(5);
            Game first = Load(saved);
            Run(first, RunOnTicks);
            string a = Scribe.SaveToString(first, "game");

            Rand.Current = new RandomStream(77);
            Game second = Load(saved);
            Run(second, RunOnTicks);
            string b = Scribe.SaveToString(second, "game");

            Assert.True(a == b, SaveDiff.First(a, b));
        }

        private static string StripRunState(string xml)
        {
            int start = xml.IndexOf("<runState>", StringComparison.Ordinal);
            int end = xml.IndexOf("</runState>", StringComparison.Ordinal);
            Assert.True(start >= 0 && end > start, "the save has a run state to strip");
            return xml.Substring(0, start) + xml.Substring(end + "</runState>".Length);
        }
    }

    /// <summary>The first line where two saves part, with a little context (as SaveLoadRoundTripTests reports it).</summary>
    internal static class SaveDiff
    {
        public static string First(string a, string b)
        {
            string[] la = a.Split('\n');
            string[] lb = b.Split('\n');
            int n = Math.Min(la.Length, lb.Length);
            int i = 0;
            while (i < n && la[i] == lb[i]) i++;
            var context = new List<string>();
            for (int k = Math.Max(0, i - 6); k < i; k++) context.Add("  " + la[k].Trim());
            string was = i < la.Length ? la[i].Trim() : "<end>";
            string now = i < lb.Length ? lb[i].Trim() : "<end>";
            return "saves part at line " + (i + 1) + ":\n" + string.Join("\n", context) + "\n- " + was + "\n+ " + now;
        }
    }
}
