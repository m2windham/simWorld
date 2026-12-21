using System.Collections.Generic;

using SimWorld.Pawns;
using Xunit;

namespace SimWorld.Tests.Pawns
{
    /// <summary>
    /// A wedding names the household it founds, and a second living household of one name is "a new" one: two
    /// brothers who each marry found two Zephrine households, not one founded twice (round 6 review, militarist
    /// seed 99, day 480).
    /// </summary>
    public class HouseLabelTests
    {
        private static Family Named(string surname, int living) => new Family { surname = surname, livingCount = living };

        [Fact]
        public void The_first_household_of_a_name_is_the_household()
        {
            Family first = Named("Zephrine", 2);
            Assert.Equal("the Zephrine household", FamilyManager.HouseLabel(first, new List<Family> { first, Named("Hartwell", 2) }));
        }

        [Fact]
        public void A_second_living_household_of_the_same_name_is_a_new_one()
        {
            Family elder = Named("Zephrine", 2);
            Family second = Named("Zephrine", 2);
            Assert.Equal("a new Zephrine household", FamilyManager.HouseLabel(second, new List<Family> { elder, second }));
        }

        [Fact]
        public void A_household_whose_people_are_all_gone_does_not_count()
        {
            Family gone = Named("Zephrine", 0);
            Family now = Named("Zephrine", 2);
            Assert.Equal("the Zephrine household", FamilyManager.HouseLabel(now, new List<Family> { gone, now }));
        }

        [Fact]
        public void A_household_with_no_surname_is_a_new_household()
        {
            Family plain = Named("", 2);
            Assert.Equal("a new household", FamilyManager.HouseLabel(plain, new List<Family> { plain }));
        }
    }
}
