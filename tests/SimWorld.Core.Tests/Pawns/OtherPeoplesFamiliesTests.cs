using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Pawns
{
    /// <summary>
    /// The chronicle is the player's people's history (backlog 100 and 104). Every town in the world runs the
    /// same demography, and the neighbours' weddings, births and old-age deaths used to land in it as if they
    /// were the town's own: an elder of another people seemed to marry in, and the year's tally of births
    /// never matched its head count.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OtherPeoplesFamiliesTests : ContentTestBase
    {
        private readonly Faction ours;
        private readonly Faction neighbours;

        public OtherPeoplesFamiliesTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
            Find.FamilyManager = new FamilyManager();
            Find.FactionManager = new FactionManager();
            ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            neighbours = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Stone Folk", "F_Stone");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(neighbours);
        }

        private static Pawn Adult(float age, Gender gender, Faction faction)
        {
            Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, fixedGender: gender, fixedBiologicalAge: age));
            p.faction = faction;
            return p;
        }

        private static List<string> Lines(string prefix) =>
            Find.Storyteller.Chronicle.Select(e => e.incidentDefName).Where(l => l.StartsWith(prefix)).ToList();

        [Fact]
        public void Another_peoples_wedding_is_not_written_into_our_chronicle()
        {
            Pawn a = Adult(30f, Gender.Female, neighbours);
            Pawn b = Adult(31f, Gender.Male, neighbours);

            Find.FamilyManager.ProcessMarriages(new List<Pawn> { a, b });

            Assert.Equal(b.thingIDNumber, a.relations.spouseId);
            Assert.Empty(Lines("Wedding:"));
        }

        [Fact]
        public void Our_own_wedding_still_is()
        {
            Pawn a = Adult(30f, Gender.Female, ours);
            Pawn b = Adult(31f, Gender.Male, ours);

            Find.FamilyManager.ProcessMarriages(new List<Pawn> { a, b });

            Assert.Single(Lines("Wedding:"));
        }

        [Fact]
        public void Another_peoples_births_are_not_counted_as_ours()
        {
            var theirs = new List<Pawn>();
            var ourPeople = new List<Pawn>();
            for (int i = 0; i < 12; i++)
            {
                theirs.Add(Adult(22f, i % 2 == 0 ? Gender.Female : Gender.Male, neighbours));
                ourPeople.Add(Adult(22f, i % 2 == 0 ? Gender.Female : Gender.Male, ours));
            }
            Find.FamilyManager.ProcessMarriages(theirs);
            Find.FamilyManager.ProcessMarriages(ourPeople);
            int theirsBefore = theirs.Count, oursBefore = ourPeople.Count;
            for (int year = 0; year < 6; year++)
            {
                Find.FamilyManager.ProcessBirths(theirs);
                Find.FamilyManager.ProcessBirths(ourPeople);
            }

            Assert.True(theirs.Count > theirsBefore, "the neighbours had children");
            Assert.Equal(ourPeople.Count - oursBefore, Lines("Birth:").Count);
        }
    }
}
