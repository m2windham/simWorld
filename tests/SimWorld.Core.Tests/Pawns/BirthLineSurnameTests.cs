using SimWorld.Pawns;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Pawns
{
    /// <summary>The birth line names the baby with its surname once (round 4, militarist seed 99 day 223: "Birth: Leon
    /// Woodhouse Woodhouse", a baby known by first and last name because another Leon lived).</summary>
    [Collection("GlobalDefs")]
    public class BirthLineSurnameTests : ContentTestBase
    {
        public BirthLineSurnameTests(CoreContentFixture content) : base(content)
        {
        }

        private static (Pawn Mother, Pawn Father) Parents()
        {
            Pawn mother = NewHuman("Liesel");
            mother.gender = Gender.Female;
            Pawn father = NewHuman("Keir");
            father.gender = Gender.Male;
            return (mother, father);
        }

        [Fact]
        public void A_baby_known_by_both_names_has_its_surname_said_once()
        {
            (Pawn mother, Pawn father) = Parents();
            Pawn baby = NewHuman("x");
            baby.gender = Gender.Male;
            baby.Name = new NameTriple("Leon", "Leon Woodhouse", "Woodhouse");
            Assert.Equal("Birth: Leon Woodhouse, son of Liesel and Keir.", FamilyManager.BirthLine(baby, mother, father, null));
        }

        [Fact]
        public void A_baby_known_by_first_name_gets_the_surname_added()
        {
            (Pawn mother, Pawn father) = Parents();
            Pawn baby = NewHuman("x");
            baby.gender = Gender.Female;
            baby.Name = new NameTriple("Dilys", "Dilys", "Slate");
            Assert.Equal("Birth: Dilys Slate, daughter of Liesel and Keir.", FamilyManager.BirthLine(baby, mother, father, null));
        }
    }
}
