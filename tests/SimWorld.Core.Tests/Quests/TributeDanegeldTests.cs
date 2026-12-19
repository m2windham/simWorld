using System;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// Tribute as an honest Danegeld gamble (lane L6, decisions C1, feedback E): the offer names the truce it buys and
    /// how far a band is from settling; each payment raises the next demand; a glut of food counts for less; the paid
    /// letter is a receipt; and a raiding band's refusals name tribute and its camp instead of "no peace is possible".
    /// </summary>
    [Collection("GlobalDefs")]
    public class TributeDanegeldTests : ContentTestBase
    {
        private const string BandName = "Grey Wolves";

        public TributeDanegeldTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.World = null!;
            QuestGen.ResetIdCounterForTests();
        }

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static (Faction player, Faction band) PlayerAndBand(string def = "RoughOutlanders")
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            var band = new Faction(DefDatabase<FactionDef>.GetNamed(def), BandName, "F_Band");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(band);
            TributeStrength.Pose(player, band);
            player.SetRelationDirect(band, FactionRelationKind.Hostile, -100);
            Find.TickManager.DebugSetTicksGame((int)((band.def.earliestRaidDays + 1f) * GenDate.TicksPerDay));
            return (player, band);
        }

        private static Settlement Holding(int silver)
        {
            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, null, "Oakmere", 0);
            seat.AddStore(Silver, silver);
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(target);
            return seat;
        }

        private static Quest Generate(float points = 140f)
        {
            var slate = new Slate();
            slate.Set("points", points);
            Quest quest = QuestGen.Generate(DefDatabase<QuestScriptDef>.GetNamed("Quest_Tribute"), slate);
            Find.QuestManager.Add(quest);
            return quest;
        }

        private static QuestPart_Tribute DemandOf(Quest quest) => quest.PartsListForReading.OfType<QuestPart_Tribute>().Single();

        private static TributeOutcome Pay(Quest quest)
        {
            int due = QuestOfferTerms.TicksAfterAcceptance(quest, DemandOf(quest));
            quest.Accept();
            for (int i = 0; i < due; i++)
            {
                Find.TickManager.DoSingleTick();
                quest.QuestTick();
            }
            return DemandOf(quest).Outcome!.Value;
        }

        [Fact]
        public void Each_payment_raises_the_next_demand_from_the_same_band()
        {
            (Faction player, Faction band) = PlayerAndBand();
            Holding(10_000_000);

            Quest first = Generate();
            float firstAsk = DemandOf(first).silverDemanded;
            Assert.True(Pay(first).Paid);
            Find.TickManager.DebugSetTicksGame(band.TruceUntilWith(player));

            float secondAsk = DemandOf(Generate()).silverDemanded;
            Assert.True(secondAsk > firstAsk * 1.2f, "the second demand (" + secondAsk + ") rose on the first (" + firstAsk + ")");
            Assert.True(secondAsk < firstAsk * 2f, "but by a step, not a doubling");
        }

        [Fact]
        public void Escalation_compounds_and_never_asks_more_than_the_treasury_holds()
        {
            Assert.Equal(1f, TributeBurden.Escalation(0));
            Assert.True(TributeBurden.Escalation(2) > TributeBurden.Escalation(1));
            Assert.True(TributeBurden.Escalation(1) > 1f);
            Assert.True(TributeBurden.Demand(10_000f, 1.5f, 500f, paidBefore: 30) <= 500f);
        }

        [Fact]
        public void The_offer_names_the_truce_and_the_road_to_settling_instead_of_nothing()
        {
            PlayerAndBand();
            Holding(10_000_000);
            Quest quest = Generate();

            string reward = QuestOfferText.RewardLine(quest);
            Assert.NotEqual("nothing", reward);
            Assert.Contains(BandName, reward, StringComparison.Ordinal);
            Assert.Contains(GenDate.ToStringTicksToPeriod(QuestPart_Tribute.TruceTicks), reward, StringComparison.Ordinal);
            Assert.Contains("payment 1 of the " + Faction.TributesToSettle, reward, StringComparison.Ordinal);
            Assert.Contains("next demand", reward, StringComparison.Ordinal);
            Assert.Contains("Reward: " + reward, QuestOfferText.For(quest), StringComparison.Ordinal);
        }

        [Fact]
        public void A_great_power_is_offered_a_truce_but_no_settling()
        {
            PlayerAndBand("OutlanderCivilization");
            Holding(10_000_000);
            string reward = QuestOfferText.RewardLine(Generate());
            Assert.Contains("raiders stay away", reward, StringComparison.Ordinal);
            Assert.DoesNotContain("settles", reward, StringComparison.Ordinal);
        }

        [Fact]
        public void The_paid_letter_is_a_receipt_with_what_left_and_when_the_truce_ends()
        {
            (Faction player, Faction band) = PlayerAndBand();
            Holding(10_000_000);
            TributeOutcome paid = Pay(Generate());
            Assert.True(paid.Paid);

            Letter receipt = Find.LetterStack.LettersListForReading.Single(l => l.label == "Tribute paid");
            Assert.Contains(BandName, receipt.text, StringComparison.Ordinal);
            Assert.Contains("silver", receipt.text, StringComparison.Ordinal);
            Assert.Contains("Oakmere's stores", receipt.text, StringComparison.Ordinal);
            // Days are named as the player counts them, from day 1 (backlog 132).
            Assert.Contains("day " + GameDay.Number(band.TruceUntilWith(player)), receipt.text, StringComparison.Ordinal);
            Assert.Contains("payment 1 of the " + Faction.TributesToSettle, receipt.text, StringComparison.Ordinal);
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.text.Contains("The threat passes", StringComparison.Ordinal));
        }

        [Fact]
        public void A_year_of_food_in_store_counts_for_half_in_a_tribute()
        {
            ThingDef rice = DefDatabase<ThingDef>.GetNamed("RawRice");
            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, null, "Oakmere", 0);
            seat.AddCitizen(NewHuman("Ada"));
            seat.AddCitizen(NewHuman("Bo"));
            float yearOfFood = SettlementSubsistence.BurnPerDay(seat) * GenDate.DaysPerYear;
            int lean = (int)(yearOfFood * 0.5f / rice.ingestible!.nutrition);
            seat.AddStore(rice, lean);
            Assert.False(TributeBurden.HoldsYearOfFood(seat));
            float leanValue = TributeBurden.PayableValue(seat);

            seat.SetStoreCount(rice, lean * 4);
            Assert.True(TributeBurden.HoldsYearOfFood(seat));
            float glutValue = TributeBurden.PayableValue(seat);
            // Four times the grain, but each sack counts for half: worth about twice the lean store, not four times.
            Assert.InRange(glutValue / leanValue, 1.8f, 2.2f);
            Assert.Equal(TradeUtility.BaseMarketValue(rice) * TributeBurden.SurplusFoodValueFactor, TributeBurden.UnitValue(rice, glut: true), 3);
            Assert.Equal(TradeUtility.BaseMarketValue(Silver), TributeBurden.UnitValue(Silver, glut: true), 3);
        }

        [Fact]
        public void A_raiding_bands_refusals_name_tribute_and_its_camp()
        {
            (Faction player, Faction band) = PlayerAndBand();
            band.tributesTaken = 1;

            string peace = RaiderBandTerms.Refusal(band, "talk peace");
            Assert.StartsWith(BandName + " will not talk peace.", peace, StringComparison.Ordinal);
            Assert.Contains("tribute " + Faction.TributesToSettle + " times (paid 1 so far)", peace, StringComparison.Ordinal);
            Assert.Contains("burn its camp", peace, StringComparison.Ordinal);
            Assert.Contains(BandName + " seat", peace, StringComparison.Ordinal);
            Assert.DoesNotContain("no peace is possible", peace, StringComparison.Ordinal);

            if (player.WarWith(band))
            {
                GodCommandResult made = GodCommands.MakePeace(band.loadID);
                Assert.False(made.Changed);
                Assert.Contains("tribute", made.Reason, StringComparison.Ordinal);
            }
            Assert.Contains("tribute", GodCommands.TreatyRefusal(player, band)!, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData(0.2f, "1 in 5")]
        [InlineData(0.5f, "even")]
        [InlineData(0.8f, "8 in 10")]
        [InlineData(0.01f, "almost no chance")]
        public void Odds_read_as_plain_likelihoods(float chance, string expected)
        {
            Assert.Contains(expected, RaiderBandTerms.OddsText(chance), StringComparison.Ordinal);
        }
    }
}
