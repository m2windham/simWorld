using System.Linq;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Letters
{
    /// <summary>
    /// The first hours read right (play harness, seed 7, 2027-01-01). A season the town saw for only hours gets no
    /// dispatch of its own: "Summer dispatch, year 1" came two hours after the founding. And the founding band opens its
    /// packs when it makes camp, so the first screen doesn't read "Food 0" beside a council letter counting eleven days.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OpeningHoursTests : ContentTestBase
    {
        public OpeningHoursTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
        }

        private static Letter[] Dispatches() =>
            Find.LetterStack.LettersListForReading.Where(l => l.def == CalendarLetterDefOf.SeasonDispatch).ToArray();

        [Fact]
        public void A_season_seen_for_hours_is_told_with_the_next_one()
        {
            Storyteller teller = Find.Storyteller;
            int quadrum = SeasonDispatch.QuadrumIndex(Find.TickManager.TicksAbs, 0f);
            int boundary = (quadrum + 1) * GenDate.TicksPerQuadrum - Find.TickManager.GameStartAbsTick;

            // The town's first look falls two hours before the quarter turns.
            Find.TickManager.DebugSetTicksGame(boundary - 2 * GenDate.TicksPerHour);
            teller.seasonDispatch.SeasonTick(null);
            teller.seasonDispatch.NoteDiscovery("Cordage");
            Find.TickManager.DebugSetTicksGame(boundary + 1);
            teller.seasonDispatch.SeasonTick(null);
            Assert.Empty(Dispatches());

            // The next turn of the quarter sends one dispatch, and what the stub season saw is in it.
            Find.TickManager.DebugSetTicksGame(boundary + GenDate.TicksPerQuadrum + 1);
            teller.seasonDispatch.SeasonTick(null);
            Letter dispatch = Assert.Single(Dispatches());
            Assert.Contains("Cordage", dispatch.text);
        }

        [Fact]
        public void The_band_s_food_is_in_the_stores_on_the_founding_tick_and_is_paid_once()
        {
            Game game = Game.NewGame(global::SimWorld.Scenario.ScenarioDefOf.TribalStart.scenario, "7");
            global::SimWorld.World.Settlement home = game.CivilizationTarget.Seat!;
            Assert.Equal(Find.TickManager.TicksGame, home.foundingTick);
            Assert.True(home.foundingProvisioned);
            float atFounding = SettlementLarder.StoredNutrition(home);
            Assert.True(atFounding > 0f, "The packs are open from the first screen.");
            global::SimWorld.God.View.SettlementSummary summary =
                global::SimWorld.God.View.GodViewSnapshot.Capture().Settlements.First(s => s.Tile == home.tile);
            Assert.True(summary.FoodDays > 5f, "The first screen's food figure: " + summary.FoodDays);

            // The first subsistence pass does not pay the provision a second time.
            Find.TickManager.DebugSetTicksGame(home.foundingTick + SettlementSubsistenceTuning.IntervalTicks);
            Assert.Equal(0, SettlementSubsistence.ProvisionIfNewlyFounded(home));
        }
    }
}
