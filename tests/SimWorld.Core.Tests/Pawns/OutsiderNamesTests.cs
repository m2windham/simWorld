using System.Collections.Generic;
using System.Linq;

using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Pawns
{
    /// <summary>
    /// Backlog 133: a raider, refugee, wanderer or captive who arrives with the name of one of the town's own
    /// people, living or dead, makes every later line name one person for two (chaotic-99: a raider "Ivorine" cut
    /// down a child while the town's Ivorine lived; builder-101: a refugee "Eastwick" fifty days after the elder
    /// Eastwick was buried). Outsiders keep clear of the town's names while the name bank allows; a baby born in
    /// the town is not held to it, since naming a child for the dead is ordinary.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutsiderNamesTests : ContentTestBase
    {
        public OutsiderNamesTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static Settlement Town(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement town = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(town.tile).Outcome);
            return town;
        }

        private static Pawn Generate(Faction faction) =>
            PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Tribesperson, faction: faction));

        private static Faction Raiders(Faction people) =>
            Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f => f != people && f.def.humanlikeFaction)
                ?? new Faction(people.def, "Steel Vale", "Faction_raiders_test");

        [Fact]
        public void Raiders_and_newcomers_do_not_take_the_name_of_a_townsperson_living_or_dead()
        {
            Settlement town = Town("outsider-names");
            Faction people = town.faction!;
            Assert.Same(people, Find.FactionManager.OfPlayer);

            Pawn elder = town.Citizens[0];
            string elderName = elder.Name!.ToStringShort;
            elder.health.Kill(null, null);
            Assert.True(elder.Dead);
            Assert.DoesNotContain(elderName, TownNames.LivingNicks(people));

            var ours = new HashSet<string>(TownNames.LivingNicks(people)) { elderName };

            Faction raiders = Raiders(people);
            for (int i = 0; i < 40; i++)
            {
                string raider = Generate(raiders).Name!.ToStringShort;
                Assert.DoesNotContain(raider, ours);
            }

            // A refugee or wanderer is generated straight into the town's people: still not the dead elder's name.
            for (int i = 0; i < 20; i++)
            {
                string newcomer = Generate(people).Name!.ToStringShort;
                Assert.NotEqual(elderName, newcomer);
                Assert.DoesNotContain(newcomer, ours);
                ours.Add(newcomer);
            }
            Assert.Equal(0, TownNames.DuplicateNicksAlive(people));
        }

        [Fact]
        public void The_towns_names_are_remembered_across_a_save_and_load()
        {
            Settlement town = Town("outsider-names-save");
            string founder = town.Citizens[0].Name!.ToStringShort;
            Assert.True(NameUseChecker.PlayerNickIsUsed(founder));

            Game game = Find.CurrentGame!;
            string xml = Scribe.SaveToString(game, "game");
            NameUseChecker.Clear();
            Assert.False(NameUseChecker.PlayerNickIsUsed(founder));
            Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Assert.True(NameUseChecker.PlayerNickIsUsed(founder));
        }
    }
}
