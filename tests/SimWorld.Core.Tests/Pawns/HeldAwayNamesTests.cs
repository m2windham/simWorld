using System.Collections.Generic;
using System.Linq;

using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Pawns
{
    /// <summary>
    /// One of ours carried off by another people is still one of ours by name (backlog 105): while held, a child born
    /// at home is not given the captive's name, so a captive who escapes or walks back years later does not come home
    /// to a second person of the same name. Once sold away the name is free again, as for the dead.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HeldAwayNamesTests : ContentTestBase
    {
        public HeldAwayNamesTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static Settlement Town(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: false, bandSize: 20);
            Settlement town = game.CivilizationTarget.Seat!;
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(town.tile).Outcome);
            return town;
        }

        /// <summary>Another people of the populated world, to hold the captive.</summary>
        private static Faction Captor(Faction ours) =>
            Find.FactionManager.AllFactionsListForReading.First(f => f != ours && f.def.humanlikeFaction && !f.def.hidden);

        [Fact]
        public void A_captive_held_away_still_holds_their_name_at_home()
        {
            Settlement town = Town("held-away-names");
            Faction ours = town.faction!;
            Pawn victim = town.Citizens.First(p => p.RaceProps.Humanlike);
            string nick = victim.Name!.ToStringShort;

            CaptiveHold hold = CaptiveHold.Take(town, victim, Captor(ours), town.tile, GenDate.TicksPerDay);
            Assert.DoesNotContain(victim, town.Citizens);
            Assert.False(victim.Spawned);
            // Past the day a freshly named founder holds its name before it must be on a roster.
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 2 * GenDate.TicksPerDay);

            Assert.Contains(nick, TownNames.LivingNicks(ours));
            Assert.Contains(nick, TownNames.EveryLivingNick());
            Assert.Contains(victim, hold.PeopleHeldHere);
        }

        [Fact]
        public void A_captive_whose_fate_is_settled_frees_the_name()
        {
            Settlement town = Town("held-away-names-done");
            Faction ours = town.faction!;
            Pawn victim = town.Citizens.First(p => p.RaceProps.Humanlike);

            CaptiveHold hold = CaptiveHold.Take(town, victim, Captor(ours), town.tile, GenDate.TicksPerDay);
            Assert.Single(hold.PeopleHeldHere);
            victim.health.Kill(null, null, DeathCause.Injury);
            Assert.Empty(hold.PeopleHeldHere);
            Assert.DoesNotContain(victim.Name!.ToStringShort, TownNames.LivingNicks(ours));
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_held_captive_by_name()
        {
            Settlement town = Town("held-away-names-save");
            Faction ours = town.faction!;
            Pawn victim = town.Citizens.First(p => p.RaceProps.Humanlike);
            string nick = victim.Name!.ToStringShort;
            CaptiveHold.Take(town, victim, Captor(ours), town.tile, GenDate.TicksPerDay);

            string xml = Scribe.SaveToString(Find.CurrentGame!, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.True(errors.Count == 0, string.Join(" | ", errors));
            CaptiveHold again = loaded.World!.worldObjects.OfType<CaptiveHold>().Single();
            Pawn held = Assert.Single(again.PeopleHeldHere);
            Assert.Equal(nick, held.Name!.ToStringShort);
        }
    }
}
