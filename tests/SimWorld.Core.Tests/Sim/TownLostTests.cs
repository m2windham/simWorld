using System.Collections.Generic;
using System.Linq;

using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using Xunit;

namespace SimWorld.Tests.Sim
{
    /// <summary>
    /// When the town has no one left alive, a short while later it is marked lost, and the world keeps running
    /// (<see cref="GameEnder"/>, RimWorld's <c>GameEnder</c>). This base makes any exception in a tick fail the
    /// test, so running on over an empty town is also a check that nothing throws once everyone is gone.
    /// </summary>
    [Collection("GlobalDefs")]
    public class TownLostTests : ContentTestBase
    {
        /// <summary>Past the countdown, with room for the check's own cadence on either side.</summary>
        private const int PastTheWait = GameEnder.CountdownTicks + 3 * GameEnder.CheckIntervalTicks;

        public TownLostTests(CoreContentFixture content) : base(content)
        {
        }

        private static Game NewTown(string seed) =>
            Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 2, soloStart: true, bandSize: 20);

        private static Settlement TownOf(Game game) => game.World!.worldObjects.OfType<Settlement>().First();

        private static void Run(Game game, int ticks)
        {
            for (int i = 0; i < ticks; i++) game.TickManager.DoSingleTick();
        }

        private static void KillAll(Settlement town, int spare = 0)
        {
            List<Pawn> people = town.Citizens.Where(p => !p.Dead).ToList();
            for (int i = spare; i < people.Count; i++) people[i].health.Kill(null, null);
        }

        [Fact]
        public void A_town_with_no_one_left_is_marked_lost_after_a_short_wait()
        {
            Game game = NewTown("town-lost");
            Settlement town = TownOf(game);
            Run(game, GameEnder.CheckIntervalTicks);
            Assert.False(GodViewSnapshot.Capture().TownLost);

            KillAll(town);
            Run(game, GameEnder.CheckIntervalTicks * 2);
            Assert.False(game.GameEnder.Lost);
            Assert.True(game.GameEnder.CountingDown);

            Run(game, PastTheWait);
            GodViewSnapshot view = GodViewSnapshot.Capture();
            Assert.True(view.TownLost);
            Assert.Equal(GameDay.Number(game.GameEnder.LostTick), view.TownLostDay);
            Assert.True(view.TownLostDay >= 1);
            Assert.Equal("The last of " + town.name + "'s people is gone.", view.TownLostLine);
        }

        [Fact]
        public void The_world_keeps_running_over_an_empty_town_and_the_town_stays_lost()
        {
            Game game = NewTown("town-lost-runs-on");
            KillAll(TownOf(game));
            Run(game, PastTheWait);
            Assert.True(game.GameEnder.Lost);
            int day = game.GameEnder.LostDay;

            // Two days on: nothing throws (the base rethrows any tick fault), the clock moves, the town stays lost.
            int before = game.TickManager.TicksGame;
            Run(game, 2 * GenDate.TicksPerDay);
            Assert.Equal(before + 2 * GenDate.TicksPerDay, game.TickManager.TicksGame);
            Assert.Empty(game.TickManager.Faults.Faults);
            Assert.True(GodViewSnapshot.Capture().TownLost);
            Assert.Equal(day, GodViewSnapshot.Capture().TownLostDay);
        }

        [Fact]
        public void An_opened_town_whose_people_all_die_on_the_map_runs_on_without_a_fault()
        {
            Game game = NewTown("town-lost-on-map");
            Settlement town = TownOf(game);
            game.EnterSettlement(town);
            Run(game, GenDate.TicksPerDay / 4);

            KillAll(town);
            Run(game, PastTheWait);
            Assert.True(game.GameEnder.Lost);

            // A day over the bodies and the empty houses: every system that reads the town's people finds none.
            Run(game, GenDate.TicksPerDay);
            Assert.Empty(game.TickManager.Faults.Faults);
            Assert.True(GodViewSnapshot.Capture().TownLost);
        }

        [Fact]
        public void A_town_with_one_survivor_is_not_lost()
        {
            Game game = NewTown("town-one-left");
            KillAll(TownOf(game), spare: 1);
            Run(game, PastTheWait);

            GodViewSnapshot view = GodViewSnapshot.Capture();
            Assert.False(view.TownLost);
            Assert.Equal(0, view.TownLostDay);
            Assert.Equal("", view.TownLostLine);
        }

        [Fact]
        public void Someone_arriving_before_the_wait_runs_out_calls_it_off()
        {
            Game game = NewTown("town-newcomer");
            Settlement town = TownOf(game);
            KillAll(town);
            Run(game, GameEnder.CheckIntervalTicks * 2);
            Assert.True(game.GameEnder.CountingDown);

            town.AddCitizen(NewHuman("Newcomer"));
            Run(game, PastTheWait);

            Assert.False(game.GameEnder.Lost);
            Assert.False(game.GameEnder.CountingDown);
        }

        [Fact]
        public void A_world_whose_player_never_had_anyone_is_never_lost()
        {
            var ender = new GameEnder();
            for (int t = 0; t < 10 * GameEnder.CountdownTicks; t += GameEnder.CheckIntervalTicks) ender.Check(t, new List<Settlement>());

            Assert.False(ender.Lost);
            Assert.False(ender.CountingDown);
        }

        [Fact]
        public void A_lost_town_is_still_lost_after_a_save_and_load()
        {
            Game game = NewTown("town-lost-save");
            KillAll(TownOf(game));
            Run(game, PastTheWait);
            GameEnder ender = game.GameEnder;
            Assert.True(ender.Lost);

            string xml = Scribe.SaveToString(game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);

            Assert.Empty(errors);
            Assert.True(loaded.GameEnder.Lost);
            Assert.Equal(ender.LostTick, loaded.GameEnder.LostTick);
            Assert.Equal(ender.LostLine, loaded.GameEnder.LostLine);
            Assert.True(GodViewSnapshot.Capture().TownLost);
        }

        [Fact]
        public void The_countdown_round_trips_through_a_save()
        {
            Game game = NewTown("town-countdown-save");
            KillAll(TownOf(game));
            Run(game, GameEnder.CheckIntervalTicks * 2);
            Assert.True(game.GameEnder.CountingDown);

            GameEnder copy = Scribe.Load<GameEnder>(Scribe.SaveToString(game.GameEnder, "ender"), "ender");

            Assert.True(copy.CountingDown);
            Assert.False(copy.Lost);
            Assert.Equal(Scribe.SaveToString(game.GameEnder, "ender"), Scribe.SaveToString(copy, "ender"));
        }
    }
}
