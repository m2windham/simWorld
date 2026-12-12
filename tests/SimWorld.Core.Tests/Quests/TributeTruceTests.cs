using System;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// What paying a tribute buys (<see cref="QuestPart_Tribute.TruceTicks"/>, backlog 68): a year in which the
    /// demander's raiders stay home, and no fresh demand from it until that year is out; and a raiding band paid
    /// often enough settles on its land as a neighbour, as the Danes in England and Normandy did.
    ///
    /// <para/>Before: a payment bought only the absence of the reprisal. A reaver band paid in full raided again on
    /// the storyteller's schedule a fortnight later and asked again ten days after that, so paying was never worth
    /// it and the band could not be bought off at any price.
    /// </summary>
    [Collection("GlobalDefs")]
    public class TributeTruceTests : ContentTestBase
    {
        private const string BandName = "Grey Wolves";

        public TributeTruceTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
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

        private static (CivilizationTarget target, Settlement seat) Holding(int silver)
        {
            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, null, "Seat", 0);
            seat.AddStore(Silver, silver);
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(target);
            return (target, seat);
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
        public void Paying_a_hostile_demander_buys_a_years_truce_and_no_new_demand_while_it_holds()
        {
            (Faction player, Faction band) = PlayerAndBand();
            Holding(100_000);
            Assert.Contains(TributeDemanders.Candidates(), c => ReferenceEquals(c.Faction, band));

            Quest quest = Generate();
            Assert.True(Pay(quest).Paid);

            int now = Find.TickManager.TicksGame;
            Assert.True(band.InTruceWith(player));
            Assert.Equal(now + QuestPart_Tribute.TruceTicks, band.TruceUntilWith(player));
            Assert.True(IncidentWorker_RaidEnemy.Sworn(band));
            Assert.DoesNotContain(TributeDemanders.Candidates(), c => ReferenceEquals(c.Faction, band));
            Assert.True(band.HostileTo(player), "a truce is bought, not a friendship");

            Find.TickManager.DebugSetTicksGame(band.TruceUntilWith(player));
            Assert.False(IncidentWorker_RaidEnemy.Sworn(band));
            Assert.Contains(TributeDemanders.Candidates(), c => ReferenceEquals(c.Faction, band));
        }

        [Fact]
        public void A_demand_that_goes_unpaid_buys_no_truce()
        {
            (Faction player, Faction band) = PlayerAndBand();
            (_, Settlement seat) = Holding(500);
            Quest quest = Generate();
            seat.SetStoreCount(Silver, 0); // spent before the demand fell due
            Assert.False(Pay(quest).Paid);
            Assert.False(band.InTruceWith(player));
            Assert.Equal(0, band.tributesTaken);
        }

        [Fact]
        public void A_reaver_band_paid_often_enough_settles_down_and_says_so()
        {
            (Faction player, Faction band) = PlayerAndBand();
            Holding(1_000_000);

            for (int i = 1; i < Faction.TributesToSettle; i++)
            {
                Assert.True(Pay(Generate()).Paid);
                Assert.True(band.IsPermanentEnemy, "payment " + i + " of " + Faction.TributesToSettle + " does not settle the band");
                Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label == "Raiders settle down");
                Find.TickManager.DebugSetTicksGame(band.TruceUntilWith(player));
            }
            Assert.True(Pay(Generate()).Paid);

            Assert.True(band.settledDown);
            Assert.False(band.IsPermanentEnemy);
            Assert.False(band.HostileTo(player));
            Assert.True(band.InTruceWith(player), "the last payment still bought its year");
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label == "Raiders settle down" && l.text.Contains(BandName, StringComparison.Ordinal));
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Raiders settled:", StringComparison.Ordinal));
        }

        [Fact]
        public void A_great_power_paid_off_buys_a_truce_but_stays_what_it_was()
        {
            (Faction player, Faction power) = PlayerAndBand("OutlanderCivilization");
            Holding(100_000);
            Assert.True(Pay(Generate()).Paid);
            Find.TickManager.DebugSetTicksGame(power.TruceUntilWith(player));
            Assert.True(Pay(Generate()).Paid);

            Assert.True(power.InTruceWith(player));
            Assert.False(power.settledDown);
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label == "Raiders settle down");
        }
    }
}
