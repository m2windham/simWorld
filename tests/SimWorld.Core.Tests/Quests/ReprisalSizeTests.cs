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
    /// A reprisal for a refused tribute punishes the town and does not wipe it out (backlog 69,
    /// <see cref="ReprisalSize"/>). Before, it was sized to the demand's price with nothing tying it to the town as
    /// it stood, and on populated seed 555 a town of 28 met 21 raiders and lost 20 people.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ReprisalSizeTests : ContentTestBase
    {
        public ReprisalSizeTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            QuestGen.ResetIdCounterForTests();
        }

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static (CivilizationTarget target, Settlement seat) HostileRivalAnd(int silver)
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            var rival = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Varn Reach", "F_Varn");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(rival);
            TributeStrength.Pose(player, rival);
            player.SetRelationDirect(rival, FactionRelationKind.Hostile, -100);
            Find.TickManager.DebugSetTicksGame((int)((rival.def.earliestRaidDays + 1f) * GenDate.TicksPerDay));

            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, null, "Seat", 0);
            seat.AddStore(Silver, silver);
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(target);
            return (target, seat);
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

        private static float Cap(IIncidentTarget target) =>
            ReprisalSize.MaxThreatFactor * StorytellerUtility.DefaultThreatPointsNow(target);

        [Fact]
        public void The_cap_is_more_than_an_ordinary_raid_and_no_more_than_the_strongest_demand()
        {
            // An ordinary raid is the threat now, give or take a tenth on the shipped storytellers' draws.
            Assert.InRange(ReprisalSize.MaxThreatFactor, 1.1f, TributeDemanders.MaxDemandFactor);
        }

        [Fact]
        public void A_reprisal_priced_far_past_the_town_is_held_to_a_little_more_than_an_ordinary_raid()
        {
            (CivilizationTarget target, _) = HostileRivalAnd(500);
            float threat = StorytellerUtility.DefaultThreatPointsNow(target);
            Quest quest = Demand(threat * 4f);
            int priced = TributeOf(quest).ReprisalPoints;
            Assert.True(priced > Cap(target), "the pose did not price the demand past the cap");

            quest.Reject();

            QueuedIncident raid = Assert.Single(Find.Storyteller.incidentQueue.Queued);
            Assert.Same(IncidentDefOf.RaidEnemy, raid.def);
            Assert.True(raid.points < priced);
            Assert.InRange(raid.points, threat * 1.1f, Cap(target) + 0.5f);
        }

        [Fact]
        public void A_reprisal_within_the_cap_comes_as_priced()
        {
            (CivilizationTarget target, _) = HostileRivalAnd(500);
            float threat = StorytellerUtility.DefaultThreatPointsNow(target);
            Quest quest = Demand(threat / 2f);
            int priced = TributeOf(quest).ReprisalPoints;
            Assert.True(priced <= Cap(target));

            quest.Reject();

            Assert.Equal(priced, (int)Assert.Single(Find.Storyteller.incidentQueue.Queued).points);
        }

        [Fact]
        public void A_town_that_lost_what_it_had_since_the_demand_faces_a_smaller_reprisal()
        {
            (CivilizationTarget target, Settlement seat) = HostileRivalAnd(1_000_000);
            float rich = StorytellerUtility.DefaultThreatPointsNow(target);
            Quest quest = Demand(rich);
            int priced = TributeOf(quest).ReprisalPoints;

            // Sacked, burned or spent between the demand and the refusal: the reprisal is sized to what is left.
            seat.AddStore(Silver, -999_500);
            float poor = StorytellerUtility.DefaultThreatPointsNow(target);
            Assert.True(poor < rich / 2f, "the pose did not make the town poorer");

            quest.Reject();

            float points = Assert.Single(Find.Storyteller.incidentQueue.Queued).points;
            Assert.True(points < priced);
            Assert.InRange(points, 1f, Cap(target) + 0.5f);
        }
    }
}
