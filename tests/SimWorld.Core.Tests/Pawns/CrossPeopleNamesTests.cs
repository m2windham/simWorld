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
    /// A name is one person's among the living of every people, not only their own (round 4 blind review: the town's
    /// newborn Katrine and Red Tribe's Katrine, later that people's elder, were both "Katrine" in every letter; earlier
    /// reviews found Gallow and Palewind shared across peoples). Letters name a person by one word, so among the living
    /// that word is theirs alone. The dead are not held to it.
    /// </summary>
    [Collection("GlobalDefs")]
    public class CrossPeopleNamesTests : ContentTestBase
    {
        public CrossPeopleNamesTests(CoreContentFixture content) : base(content)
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

        private static Faction Other(Faction people, string name, string id) =>
            Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f => f != people && f.def.humanlikeFaction && !f.def.hidden && f.name == name)
            ?? AddFaction(people, name, id);

        private static Faction AddFaction(Faction like, string name, string id)
        {
            var f = new Faction(like.def, name, id);
            Find.FactionManager.Add(f);
            return f;
        }

        [Fact]
        public void A_newborn_and_a_stranger_take_no_name_a_living_member_of_another_people_answers_to()
        {
            Settlement town = Town("cross-people-names");
            Faction ours = town.faction!;
            Faction redTribe = Other(ours, "Red Tribe Test", "Faction_red_test");
            Faction greyKeep = Other(ours, "Grey Keep Test", "Faction_grey_test");

            var reds = new List<Pawn>();
            for (int i = 0; i < 40; i++)
                reds.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Tribesperson, faction: redTribe)));

            var born = new List<Pawn>();
            for (int i = 0; i < 40; i++)
                born.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Tribesperson, faction: ours, newborn: true)));

            var greys = new List<Pawn>();
            for (int i = 0; i < 40; i++)
                greys.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Tribesperson, faction: greyKeep)));

            HashSet<string> redNicks = new HashSet<string>(reds.Select(p => p.Name!.ToStringShort));
            HashSet<string> bornNicks = new HashSet<string>(born.Select(p => p.Name!.ToStringShort));
            HashSet<string> greyNicks = new HashSet<string>(greys.Select(p => p.Name!.ToStringShort));
            Assert.Equal(40, redNicks.Count);
            Assert.Empty(bornNicks.Intersect(redNicks));
            Assert.Empty(greyNicks.Intersect(redNicks));
            Assert.Empty(greyNicks.Intersect(bornNicks));
            Assert.Empty(greyNicks.Intersect(TownNames.LivingNicks(ours)));
        }
    }
}
