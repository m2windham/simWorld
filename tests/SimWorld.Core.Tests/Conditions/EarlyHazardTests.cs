using System.Linq;

using SimWorld.Building;
using SimWorld.Conditions;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Conditions
{
    /// <summary>
    /// Lane L7, onboarding C5: the first days are not the time for a quake or a drought. A playtest opened with an
    /// earthquake on day 4 and a drought letter about crops to a band that had sown nothing; Jamestown and Plymouth
    /// met hunger and sickness in their first season, not the ground opening under them.
    /// </summary>
    public class EarlyHazardTests : ContentTestBase
    {
        public EarlyHazardTests(CoreContentFixture content) : base(content)
        {
            CorpseDefGenerator.EnsureGenerated();
            NameUseChecker.Clear();
        }

        [Fact]
        public void No_earthquake_in_the_first_two_months_and_no_drought_in_the_first_fortnight()
        {
            IncidentDef quake = DefDatabase<IncidentDef>.GetNamed("Earthquake");
            IncidentDef drought = DefDatabase<IncidentDef>.GetNamed("Drought");
            Assert.InRange(quake.earliestDay, 45, 75);
            Assert.InRange(drought.earliestDay, 10, 20);
            Assert.True(quake.earliestDay > drought.earliestDay);
        }

        [Fact]
        public void A_drought_before_any_field_is_sown_is_told_as_a_foragers_loss()
        {
            string forager = IncidentWorker_Drought.LetterText(0.4f, 12f, noFieldSown: true);
            string farmer = IncidentWorker_Drought.LetterText(0.4f, 12f, noFieldSown: false);

            Assert.Contains("Wild plants", forager);
            Assert.Contains("12 days", forager);
            Assert.DoesNotContain("Crops", forager);
            Assert.Contains("Crops", farmer);
        }

        [Fact]
        public void A_field_is_read_off_the_maps_growing_zones()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "early-drought", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement seat = game.CivilizationTarget.Seat!;
            Assert.True(GodCommands.OpenSettlement(seat.tile).Changed);
            bool sown = seat.InteriorMap!.zoneManager.AllZones.Any(z => z is Zone_Growing);
            Assert.Equal(!sown, IncidentWorker_Drought.NoFieldSown());
        }
    }
}
