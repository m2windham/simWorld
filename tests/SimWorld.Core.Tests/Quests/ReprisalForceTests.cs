using System.Collections.Generic;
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
    /// A tribute offer names the war party behind it in heads, beside the town's own muster (backlog 14,
    /// <see cref="ReprisalForce"/>). Before, the offer said only "a force sized to the demand", which no player can
    /// weigh against handing over the town's silver.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ReprisalForceTests : ContentTestBase
    {
        public ReprisalForceTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            QuestGen.ResetIdCounterForTests();
        }

        private static Faction Rival(string kind)
        {
            var rival = new Faction(DefDatabase<FactionDef>.GetNamed(kind), "Varn Reach", "F_Varn_" + kind);
            Find.FactionManager.Add(rival);
            return rival;
        }

        private static (CivilizationTarget Target, Settlement Seat, Faction Rival) HostileRivalAnd(int silver, int people)
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            Find.FactionManager.Add(player);
            Faction rival = Rival("OutlanderCivilization");
            TributeStrength.Pose(player, rival);
            player.SetRelationDirect(rival, FactionRelationKind.Hostile, -100);
            Find.TickManager.DebugSetTicksGame((int)((rival.def.earliestRaidDays + 1f) * GenDate.TicksPerDay));

            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, null, "Seat", 0);
            seat.AddStore(EconomyThingDefOf.Silver, silver);
            if (people > 0) seat.AddStatisticalPeople(people);
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(target);
            return (target, seat, rival);
        }

        private static Quest Demand(float points)
        {
            var slate = new Slate();
            slate.Set("points", points);
            Quest quest = QuestGen.Generate(TributeQuestDefOf.Quest_Tribute, slate);
            Find.QuestManager.Add(quest);
            return quest;
        }

        private static QuestPart_Tribute TributeOf(Quest quest) => quest.PartsListForReading.OfType<QuestPart_Tribute>().Single();

        /// <summary>The mean head count of real squads the faction buys at <paramref name="points"/>.</summary>
        private static double MeanSquad(Faction faction, float points, int squads)
        {
            int total = 0;
            for (int i = 0; i < squads; i++)
            {
                var parms = new PawnGroupMakerParms { faction = faction, groupKind = PawnGroupKindDefOf.Combat, points = points };
                total += PawnGroupMakerUtility.GeneratePawns(parms).Count;
            }
            return total / (double)squads;
        }

        [Theory]
        [InlineData("OutlanderCivilization")]
        [InlineData("TribalCivilization")]
        [InlineData("RoughOutlanders")]
        public void The_estimate_is_within_a_quarter_of_the_squads_the_faction_really_buys(string kind)
        {
            Faction rival = Rival(kind);
            int last = 0;
            foreach (float points in new[] { 150f, 400f, 1000f })
            {
                int estimate = ReprisalForce.RaidersFor(rival, points);
                double real = MeanSquad(rival, points, 30);
                Assert.True(real > 0, kind + " fielded nobody at " + points);
                Assert.InRange(estimate, real * 0.75, real * 1.25);
                // More points, a bigger war party.
                Assert.True(estimate >= last, kind + " shrank at " + points);
                last = estimate;
            }
        }

        [Fact]
        public void A_budget_below_the_cheapest_fighter_still_names_one_raider()
        {
            Assert.Equal(1, ReprisalForce.RaidersFor(Rival("OutlanderCivilization"), 1f));
            Assert.Equal(0, ReprisalForce.RaidersFor(Rival("OutlanderCivilization"), 0f));
        }

        [Fact]
        public void The_offer_names_the_raiders_and_the_towns_muster_where_it_used_to_say_sized_to_the_demand()
        {
            (CivilizationTarget target, Settlement seat, _) = HostileRivalAnd(500, 20);
            Quest quest = Demand(StorytellerUtility.DefaultThreatPointsNow(target));
            QuestPart_Tribute demand = TributeOf(quest);

            int? raiders = ReprisalForce.Raiders(demand);
            Assert.NotNull(raiders);
            Assert.True(raiders > 0);
            int muster = SettlementRaidResolver.MusterOf(seat);
            Assert.True(muster > 0, "the pose musters nobody");

            string refused = QuestOfferTerms.IfRefusedText(quest);
            Assert.Contains("about " + raiders + " raider", refused);
            Assert.Contains("against the " + muster + " of your people", refused);
            Assert.DoesNotContain("sized to the demand", refused);
            Assert.Contains("about " + raiders + " raider", QuestOfferTerms.RiskText(quest) + " " + QuestOfferText.For(quest));
        }

        [Fact]
        public void The_named_war_party_is_the_reprisal_that_comes()
        {
            (CivilizationTarget target, _, Faction rival) = HostileRivalAnd(500, 20);
            Quest quest = Demand(StorytellerUtility.DefaultThreatPointsNow(target) * 4f);
            int named = ReprisalForce.Raiders(TributeOf(quest))!.Value;

            quest.Reject();

            // The queued raid carries the points the offer counted from, so the offer and the raid cannot disagree on
            // more than the squad's own draw.
            float points = Assert.Single(Find.Storyteller.incidentQueue.Queued).points;
            Assert.Equal(ReprisalForce.RaidersFor(rival, points), named);
        }

        [Fact]
        public void A_demand_with_no_raid_behind_it_names_no_war_party()
        {
            (CivilizationTarget target, _, Faction rival) = HostileRivalAnd(500, 20);
            Faction player = Find.FactionManager.OfPlayer!;
            // Friends who will not turn hostile over one refusal: the offer says no raid follows.
            player.SetRelationDirect(rival, FactionRelationKind.Ally, 100);
            Quest quest = Demand(StorytellerUtility.DefaultThreatPointsNow(target));
            Assert.DoesNotContain("raider", QuestOfferTerms.IfRefusedText(quest));
        }

        [Fact]
        public void Reading_the_offer_draws_nothing_from_the_seeded_stream()
        {
            (CivilizationTarget target, _, _) = HostileRivalAnd(500, 20);
            Quest quest = Demand(StorytellerUtility.DefaultThreatPointsNow(target));
            uint before = Rand.Current.Iterations;
            for (int i = 0; i < 5; i++) QuestOfferText.For(quest);
            Assert.Equal(before, Rand.Current.Iterations);
        }

        [Fact]
        public void The_named_war_party_survives_a_save_and_load()
        {
            (CivilizationTarget target, _, _) = HostileRivalAnd(500, 20);
            Quest quest = Demand(StorytellerUtility.DefaultThreatPointsNow(target) * 2f);
            string before = QuestOfferTerms.IfRefusedText(quest);
            int? raiders = ReprisalForce.Raiders(TributeOf(quest));

            string xml = Scribe.SaveToString(Find.QuestManager, "questManager");
            QuestManager loaded = Scribe.Load<QuestManager>(xml, "questManager", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            Quest back = Assert.Single(loaded.QuestsListForReading);
            Assert.Equal(raiders, ReprisalForce.Raiders(TributeOf(back)));
            Assert.Equal(before, QuestOfferTerms.IfRefusedText(back));
        }
    }
}
