using SimWorld.Director;
using SimWorld.Pawns;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Backlog 133: a year is named for what a town would remember. Chaotic-99 year 3 was "the year of the first wedding"
    /// over a war and two raids; an ordinary first gives way to two or more deaths or raids, while a moment a town would
    /// remember first (a new age, a war, a named death, a first raid) still names the year.
    /// </summary>
    [Collection("GlobalDefs")]
    public class YearNameLossesTests : ContentTestBase
    {
        public YearNameLossesTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static ChronicleEntry[] Moment(string line) => new[] { new ChronicleEntry(10, line, "", 0f) { isMoment = true } };

        private const string Wedding = "Wedding: Keir Woodhouse and Lyra wed in a match made for them; a new Woodhouse household is founded.";

        [Fact]
        public void A_first_wedding_gives_way_to_two_raids_or_two_dead()
        {
            Assert.Equal("the year of 2 raids", YearReckoning.NameOfYear(Moment(Wedding), 0, 100, 0, 2));
            Assert.Equal("the year we lost 3", YearReckoning.NameOfYear(Moment(Wedding), 0, 100, 3, 2));
        }

        [Fact]
        public void A_first_wedding_still_names_a_year_of_one_raid_or_one_death()
        {
            string alone = YearReckoning.NameOfYear(Moment(Wedding), 0, 100, 0, 0);
            Assert.Contains("wedding", alone);
            Assert.Equal(alone, YearReckoning.NameOfYear(Moment(Wedding), 0, 100, 1, 1));
        }

        [Fact]
        public void A_moment_remembered_first_still_names_a_year_of_raids()
        {
            Assert.Equal("the year the Bronze age began", YearReckoning.NameOfYear(Moment("Era reached: Bronze age, after Agrarian."), 0, 100, 2, 3));
            Assert.Equal("the year of war between Bone Horde and Red Tribe",
                YearReckoning.NameOfYear(Moment("War declared: Bone Horde vs Red Tribe."), 0, 100, 2, 3));
        }
    }
}
