using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// A tribute demand whose people was broken after it was sent says why refusing costs nothing (round 4 blind
    /// review, militarist seed 101 day 151: Stone Folk "demands tribute or threatens reprisal" the day their last camp
    /// burned, and the offer read "if refused: nothing happens" with no reason given).
    /// </summary>
    [Collection("GlobalDefs")]
    public class TributeBrokenSenderTests : ContentTestBase
    {
        public TributeBrokenSenderTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            Find.QuestManager = new QuestManager();
        }

        private static (Quest Quest, Faction Rival) Demand()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            Find.FactionManager.Add(player);
            var rival = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Stone Folk", "F_StoneFolk");
            Find.FactionManager.Add(rival);
            player.SetRelationDirect(rival, FactionRelationKind.Hostile, -60);
            var quest = new Quest { id = 9400, root = DefDatabase<QuestScriptDef>.GetNamed("Quest_Tribute") };
            quest.AddPart(new QuestPart_Tribute
            {
                silverDemanded = 500f,
                factionLoadId = rival.loadID,
                factionDefName = rival.def.defName,
                goodwillOnRefusal = -10f,
            });
            return (quest, rival);
        }

        [Fact]
        public void A_demand_from_a_people_broken_since_says_why_refusing_costs_nothing()
        {
            (Quest quest, Faction rival) = Demand();
            rival.defeated = true;

            string refused = QuestOfferTerms.IfRefusedText(quest);

            Assert.StartsWith("nothing happens: ", refused);
            Assert.Contains("has been broken since", refused);
        }

        [Fact]
        public void A_demand_from_a_people_still_standing_reads_as_before()
        {
            (Quest quest, _) = Demand();

            Assert.DoesNotContain("broken since", QuestOfferTerms.IfRefusedText(quest));
        }
    }
}
