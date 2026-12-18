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
    /// No one who is or meets the town is called by a surname one of its households carries (round 4 blind review,
    /// handsoff-99: a wanderer called Meadowsweet joined a town with a Meadowsweet household, wed, and "the Meadowsweet
    /// household is founded" a second time). A village tells its families apart by surname.
    /// </summary>
    [Collection("GlobalDefs")]
    public class TownSurnameNickTests : ContentTestBase
    {
        public TownSurnameNickTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        [Fact]
        public void No_stranger_or_newborn_is_called_by_a_town_surname()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "town-surname-nicks", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement town = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(town.tile).Outcome);
            Faction ours = town.faction!;
            var other = new Faction(ours.def, "Surname Test People", "Faction_surname_test");
            Find.FactionManager.Add(other);

            HashSet<string> surnames = new HashSet<string>(TownNames.LivingMembers(ours)
                .Select(p => p.Name).OfType<NameTriple>().Select(n => n.last));
            Assert.NotEmpty(surnames);

            var made = new List<Pawn>();
            for (int i = 0; i < 200; i++)
                made.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Tribesperson, faction: other)));
            for (int i = 0; i < 40; i++)
                made.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Tribesperson, faction: ours, newborn: true)));

            foreach (Pawn p in made)
            {
                string nick = p.Name!.ToStringShort;
                Assert.DoesNotContain(nick, surnames);
            }
        }
    }
}
