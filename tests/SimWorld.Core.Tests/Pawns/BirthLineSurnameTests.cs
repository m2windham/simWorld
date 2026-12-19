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
        /// <summary>Round 4, hands-off seed 101 day 63: "Birth: Lorcan Eastwick, son of Fernley and Quentin." Neither
        /// parent showed the surname, and the elder of the town went by "Eastwick". The father it came from is named with it.</summary>
        [Fact]
        public void The_parent_the_surname_comes_from_is_named_with_it()
        {
            (Pawn mother, Pawn father) = Parents();
            mother.Name = new NameTriple("Fernley", "Fernley", "Ashdown");
            father.Name = new NameTriple("Quentin", "Quentin", "Eastwick");
            Pawn baby = NewHuman("x");
            baby.gender = Gender.Male;
            baby.Name = new NameTriple("Lorcan", "Lorcan", "Eastwick");
            Assert.Equal("Birth: Lorcan Eastwick, son of Fernley and Quentin Eastwick.", FamilyManager.BirthLine(baby, mother, father, null));
        }

        [Fact]
        public void A_mother_who_gave_the_surname_is_named_with_it_and_a_shown_surname_is_not_repeated()
        {
            (Pawn mother, Pawn father) = Parents();
            mother.Name = new NameTriple("Fernley", "Fernley", "Ashdown");
            father.Name = new NameTriple("Quentin", "Quentin", "Eastwick");
            Pawn baby = NewHuman("x");
            baby.gender = Gender.Female;
            baby.Name = new NameTriple("Wren", "Wren", "Ashdown");
            Assert.Equal("Birth: Wren Ashdown, daughter of Fernley Ashdown and Quentin.", FamilyManager.BirthLine(baby, mother, father, null));

            father.Name = new NameTriple("Holt", "Eastwick", "Eastwick");
            baby.Name = new NameTriple("Lorcan", "Lorcan", "Eastwick");
            Assert.Equal("Birth: Lorcan Eastwick, daughter of Fernley and Eastwick.", FamilyManager.BirthLine(baby, mother, father, null));
        }
    }
}
