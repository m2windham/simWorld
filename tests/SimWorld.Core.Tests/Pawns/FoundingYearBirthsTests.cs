using System.Linq;

using SimWorld.Defs;
using SimWorld.Scenario;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.Tests.Pawns
{
    /// <summary>
    /// A new band has children in its founding year (release verify, Dec 18: no birth in 61 days of a new game). The
    /// yearly sweep rolls a year's births at the year's turn and spreads them over the year after it, so without a
    /// founding roll the first births waited a whole year.
    /// </summary>
    [Collection("GlobalDefs")]
    public class FoundingYearBirthsTests : ContentTestBase
    {
        public FoundingYearBirthsTests(CoreContentFixture content) : base(content)
        {
        }

        [Theory]
        [InlineData("simworld-host")]
        [InlineData("founding-year-births")]
        public void A_new_band_has_births_due_within_its_founding_year(string seed)
        {
            SimWorld.Map.Map.ResetMapIdCounter();
            Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);

            int now = Find.TickManager.TicksGame;
            int yearEnd = now - (now % DemographyTuning.DemographyIntervalTicks) + DemographyTuning.DemographyIntervalTicks;
            var due = Find.FamilyManager.PendingBirths.ToList();

            Assert.NotEmpty(due);
            Assert.All(due, b => Assert.InRange(b.dueTick, now + 1, yearEnd));
            // One birth at a time to a household: the founding roll is the year's roll, not an extra one.
            Assert.Equal(due.Count, due.Select(b => b.familyId).Distinct().Count());
        }

        [Fact]
        public void A_second_founding_roll_never_gives_a_household_two_children_due()
        {
            SimWorld.Map.Map.ResetMapIdCounter();
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "founding-year-turn", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            var dueBefore = Find.FamilyManager.PendingBirths.Select(b => b.familyId).ToHashSet();

            // Rolling the founding year again (a second band, the same households) adds nothing to a household that
            // already has a child due.
            var band = game.World!.worldObjects.OfType<CoreSettlement>().First().Citizens.ToList();
            Find.FamilyManager.RollFoundingYear(band);
            var due = Find.FamilyManager.PendingBirths.ToList();
            Assert.Equal(due.Count, due.Select(b => b.familyId).Distinct().Count());
            Assert.All(dueBefore, id => Assert.Equal(1, due.Count(b => b.familyId == id)));
        }
    }
}
