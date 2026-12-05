using System.Linq;

using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// How long the Information age holds (backlog 66). Its grid bar is counted from the day the town's grid first
    /// carried power, not from the day the era turned (<see cref="IndustryRecord.PoweredDays"/>), and on the 900-day
    /// arcs the grid was what held the town in both Industrial and Information. So the Information age lasts its
    /// power bar less Industrial's, and at 240 against 60 every run held it exactly 180 days where it is meant to
    /// hold 3.5 years. This pins that gap to the era's own intended years, in a band, not the literal bar.
    /// </summary>
    [Collection("GlobalDefs")]
    public class InformationEraLengthTests : ContentTestBase
    {
        public InformationEraLengthTests(CoreContentFixture content) : base(content)
        {
        }

        private static EraDef Era(string name) => DefDatabase<EraDef>.GetNamed(name);

        private static float PowerBar(EraDef era) =>
            era.conditions.OfType<EraCondition_PoweredDays>().Single().days;

        [Fact]
        public void A_town_held_by_its_grid_spends_about_its_intended_years_in_the_Information_age()
        {
            EraDef information = Era("Information");
            float held = PowerBar(information) - PowerBar(Era("Industrial"));
            float intended = information.intendedYears * GenDate.DaysPerYear;

            // Within a tenth of the design either way: the 240 bar held the era 180 days, a seventh short.
            Assert.InRange(held, intended * 0.9f, intended * 1.1f);
        }
    }
}
