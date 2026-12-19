using System.Linq;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using Xunit;

using EconomyThingDefOf = global::SimWorld.Economy.EconomyThingDefOf;
using TraderCaravan = global::SimWorld.Economy.TraderCaravan;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A caravan's arrival is announced (lane L1, Feedback F): who has come, to which settlement, what it
    /// mainly carries, how much silver it can buy with and how long it stays. The Dec 11 logs had 139
    /// caravans arrive with no letter at all.
    /// </summary>
    public class CaravanArrivalLetterTests : ContentTestBase
    {
        public CaravanArrivalLetterTests(CoreContentFixture content) : base(content)
        {
        }

        [Fact]
        public void A_caravan_that_lands_sends_one_letter_naming_who_where_what_and_how_long()
        {
            Game game = Game.NewGame(
                ScenarioDefOf.TribalStart.scenario, "caravan-letter",
                subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            Find.FactionManager.Add(new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Riverfolk", "F_Riverfolk"));

            IncidentDef arrival = DefDatabase<IncidentDef>.GetNamed("TraderCaravanArrival");
            Find.Storyteller.incidentQueue.Add(
                new FiringIncident(arrival, null, new IncidentParms { target = game.CivilizationTarget }),
                Find.TickManager.TicksGame + 10);
            for (int i = 0; i < 2 * Storyteller.IncidentCycleLengthTicks; i++) game.TickManager.DoSingleTick();

            TraderCaravan caravan = Assert.Single(game.World.worldObjects.OfType<TraderCaravan>());
            Letter letter = Assert.Single(
                Find.LetterStack.LettersListForReading, l => l.def == CalendarLetterDefOf.CaravanArrival);
            Assert.Contains("Riverfolk", letter.label);
            Assert.Contains("Riverfolk", letter.text);
            Assert.Contains(settlement.name, letter.text);
            Assert.Contains("will stay about", letter.text);
            Assert.Contains(caravan.TraderKind.label!, letter.text);

            int silver = caravan.Goods.Where(g => g.def == EconomyThingDefOf.Silver).Sum(g => g.count);
            if (silver > 0) Assert.Contains(silver + " silver", letter.text);
            else Assert.Contains("no silver", letter.text);

            ThingDef? mostValuable = caravan.Goods
                .Where(g => g.def != EconomyThingDefOf.Silver)
                .OrderByDescending(g => global::SimWorld.Economy.TradeUtility.BaseMarketValue(g.def) * g.count)
                .Select(g => g.def).FirstOrDefault();
            if (mostValuable != null) Assert.Contains(mostValuable.label ?? mostValuable.defName, letter.text);
        }
    }
}
