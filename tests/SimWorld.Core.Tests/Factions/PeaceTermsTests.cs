using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Factions
{
    /// <summary>
    /// A peace buys a season (<see cref="PeaceTerms"/>). Round 4 review, chaotic seed 101: peace made, and the next
    /// day "turned to open enmity"; peace with Red Kin on day 180 and a Red Kin raid on day 183.
    /// </summary>
    public class PeaceTermsTests : ContentTestBase
    {
        public PeaceTermsTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static (Faction player, Faction rival) AtWar(int goodwill)
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var rival = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Red Kin", "F_RedKin");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(rival);
            player.SetRelationDirect(rival, Faction.KindFromGoodwill(goodwill), goodwill);
            Assert.True(DiplomacyActions.DeclareWar(player, rival, "test"));
            player.SetRelationDirect(rival, Faction.KindFromGoodwill(goodwill), goodwill);
            return (player, rival);
        }

        [Fact]
        public void A_peace_after_a_bitter_war_leaves_relations_clear_of_enmity_and_nobody_raiding_for_a_season()
        {
            (Faction player, Faction rival) = AtWar(-100);
            Assert.True(rival.HostileTo(player));

            Assert.True(DiplomacyActions.MakePeace(player, rival, "test"));

            Assert.False(player.WarWith(rival));
            Assert.False(rival.HostileTo(player));
            Assert.True(player.GoodwillWith(rival) >= PeaceTerms.MinGoodwillAfterPeace);
            Assert.True(PeaceTerms.MinGoodwillAfterPeace > BorderFriction.HostileGoodwill);
            Assert.True(rival.InTruceWith(player));
            Assert.True(IncidentWorker_RaidEnemy.Sworn(rival));

            // The season ends; relations stay where the peace left them, and raiding is possible again only
            // once quarrels sour them back past the line.
            Find.TickManager.DebugSetTicksGame((PeaceTerms.TruceDays + 1) * GenDate.TicksPerDay);
            Assert.False(rival.InTruceWith(player));
            Assert.False(IncidentWorker_RaidEnemy.Sworn(rival));
        }

        [Fact]
        public void A_peace_never_lowers_relations_that_were_already_better()
        {
            (Faction player, Faction rival) = AtWar(-20);

            Assert.True(DiplomacyActions.MakePeace(player, rival, "test"));

            Assert.Equal(-20 + Faction.PeaceGoodwillChange, player.GoodwillWith(rival));
            Assert.Equal(player.GoodwillWith(rival), rival.GoodwillWith(player));
        }
    }
}
