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
    /// Lane L4 (stories blueprint A): a name is unique among the living of a people, as a village keeps its
    /// own names apart; raiders and traders do not use up a town's names; when every plain name is taken a
    /// byname tells two people apart ("Corrin the Younger").
    /// </summary>
    [Collection("GlobalDefs")]
    public class TownNamesTests : ContentTestBase
    {
        public TownNamesTests(CoreContentFixture content) : base(content)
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

        [Fact]
        public void A_hundred_and_fifty_more_of_a_people_still_share_no_name_among_the_living()
        {
            Settlement town = Town("town-names-unique");
            Faction people = town.faction!;
            Assert.Equal(0, TownNames.DuplicateNicksAlive(people));
            for (int i = 0; i < 150; i++) Generate(people);
            Assert.Equal(0, TownNames.DuplicateNicksAlive(people));
            Assert.True(TownNames.LivingNicks(people).Count >= 170);
        }

        [Fact]
        public void Raiders_do_not_use_up_a_towns_names()
        {
            Settlement town = Town("town-names-raiders");
            Faction people = town.faction!;
            Faction raiders = Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f => f != people && f.def.humanlikeFaction)
                ?? new Faction(people.def, "Steel Vale", "Faction_raiders_test");
            HashSet<string> townBefore = TownNames.LivingNicks(people);
            var raiderNicks = new List<string>();
            for (int i = 0; i < 60; i++) raiderNicks.Add(Generate(raiders).Name!.ToStringShort);

            HashSet<string> townAfter = TownNames.LivingNicks(people);
            Assert.Equal(townBefore, townAfter);
            Assert.Equal(0, TownNames.DuplicateNicksAlive(raiders));
        }

        [Fact]
        public void A_byname_tells_two_people_apart_and_never_repeats()
        {
            var taken = new HashSet<string> { "Corrin" };
            Assert.Equal("Corrin the Younger", TownNames.Byname("Corrin", "Ashgrove", 20f, taken, _ => 50f));
            Assert.Equal("Corrin Ashgrove", TownNames.Byname("Corrin", "Ashgrove", 60f, taken, _ => 50f));

            taken.Add("Corrin Ashgrove");
            Assert.Equal("Corrin the Third", TownNames.Byname("Corrin", "Ashgrove", 60f, taken, _ => 50f));

            // Every answer is free, however many are already taken.
            for (int i = 0; i < 20; i++)
            {
                string next = TownNames.Byname("Corrin", "Ashgrove", 60f, taken, _ => 50f);
                Assert.DoesNotContain(next, taken);
                taken.Add(next);
            }
        }
    }
}
