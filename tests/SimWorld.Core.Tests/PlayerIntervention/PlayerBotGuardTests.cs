using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;
using Xunit.Abstractions;

namespace SimWorld.Tests.PlayerIntervention
{
    /// <summary>
    /// A seeded player at the controls of a real game, doing awkward things at awkward moments: cancelling what
    /// is half done, unmarking zones out from under haulers, ordering the wrong job at the wrong person, putting
    /// everyone on one job, flipping edicts, trading counts no market holds. None of these runs asks whether the
    /// settlement thrived; a player may run it into the ground. They ask that nothing the player can send
    /// leaves the state wrong (<see cref="SimInvariants"/>), crashes the tick, or comes back with no reason, and
    /// that the same player on the same world plays the same game, before and after a save.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PlayerBotGuardTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public PlayerBotGuardTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        /// <summary>A heavy hand: eighty actions a day, about one every eighteen game minutes.</summary>
        private const int ActionsPerDay = 80;

        [Theory]
        [InlineData("guard-a", 11)]
        [InlineData("guard-b", 22)]
        [InlineData("guard-c", 33)]
        public void A_day_of_awkward_player_actions_leaves_the_world_sound(string world, int botSeed)
        {
            var run = new BotRun(world, botSeed, ActionsPerDay);
            bool ok = run.Run(GenDate.TicksPerDay);
            output.WriteLine(run.Summary());
            Assert.True(ok, run.Failure);
        }

        [Fact]
        public void The_same_player_on_the_same_world_plays_the_same_game()
        {
            string first = PlayAndSave();
            global::SimWorld.Map.Map.ResetMapIdCounter();
            string second = PlayAndSave();
            Assert.True(first == second, "two runs of the same seeds parted: " + FirstDifference(first, second));
        }

        private string PlayAndSave()
        {
            var run = new BotRun("same-player", 7, ActionsPerDay);
            Assert.True(run.Run(GenDate.TicksPerDay / 2), run.Failure);
            return Scribe.SaveToString(run.Game, "game");
        }

        /// <summary>
        /// Saved in the middle of everything the bot set going (orders queued, bills suspended, zones half
        /// unmarked, a frame half built), loaded, and saved again: the same save. Then played on from the load
        /// with the bot still at the controls, so whatever the load restored is also exercised.
        /// </summary>
        [Fact]
        public void A_save_taken_mid_action_loads_to_the_same_game_and_plays_on()
        {
            var run = new BotRun("save-mid-action", 44, ActionsPerDay);
            Assert.True(run.Run(GenDate.TicksPerDay / 2), run.Failure);

            string first = Scribe.SaveToString(run.Game, "game");
            Game loaded = Scribe.Load<Game>(first, "game", out IReadOnlyList<string> errors, Content.Database);
            foreach (string e in errors) output.WriteLine("load error: " + e);
            Assert.Empty(errors);
            string second = Scribe.SaveToString(loaded, "game");
            Assert.True(first == second, FirstDifference(first, second));

            var after = new BotRun(loaded, 45, ActionsPerDay);
            bool ok = after.Run(GenDate.TicksPerDay / 4);
            output.WriteLine(after.Summary());
            Assert.True(ok, after.Failure);
        }

        /// <summary>
        /// The civilization's seat is where the god view reads the open map, where quest rewards go and what the
        /// storyteller scales threats by. Its settlements are not saved with it and were only re-attached on the
        /// storyteller's next cycle, so for up to a thousand ticks after a load the game had no seat at all.
        /// </summary>
        [Fact]
        public void A_loaded_game_has_its_seat_from_the_first_tick()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "seat-after-load", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            int seatTile = game.CivilizationTarget.Seat!.tile;
            for (int i = 0; i < 1500; i++) game.TickManager.DoSingleTick();

            Game loaded = Scribe.Load<Game>(Scribe.SaveToString(game, "game"), "game", out IReadOnlyList<string> errors, Content.Database);

            Assert.Empty(errors);
            Assert.NotNull(loaded.CivilizationTarget.Seat);
            Assert.Equal(seatTile, loaded.CivilizationTarget.Seat!.tile);
        }

        private static string FirstDifference(string a, string b)
        {
            string[] la = a.Split('\n');
            string[] lb = b.Split('\n');
            int n = Math.Min(la.Length, lb.Length);
            int i = 0;
            while (i < n && la[i] == lb[i]) i++;
            string was = i < la.Length ? la[i].Trim() : "<end>";
            string now = i < lb.Length ? lb[i].Trim() : "<end>";
            string before = i > 0 ? la[i - 1].Trim() : "";
            return "line " + (i + 1) + " after '" + before + "':\n- " + was + "\n+ " + now;
        }
    }
}
