using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

using CoreSettlement = SimWorld.World.Settlement;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Factions
{
    /// <summary>
    /// A treaty or a peace needs the other side's agreement (<see cref="DiplomaticConsent"/>). A playtest across
    /// play styles allied with eleven civilizations on day ten, ended wars the day they began, and pumped goodwill
    /// by re-signing one alliance every ten days.
    /// </summary>
    public class DiplomaticConsentTests : ContentTestBase
    {
        public DiplomaticConsentTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            Find.World = new CoreWorld();
            Find.TickManager.DebugSetTicksGame(0);
        }

        private static TreatyDef Treaty(string defName) => DefDatabase<TreatyDef>.GetNamed(defName);

        private static (Faction player, Faction other) Pair(string otherDef, int goodwill, int playerPeople = 0, int theirPeople = 0)
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var other = new Faction(DefDatabase<FactionDef>.GetNamed(otherDef), "Theirs", "F_Theirs");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(other);
            player.SetRelationDirect(other, Faction.KindFromGoodwill(goodwill), goodwill);
            if (playerPeople > 0) Find.World!.worldObjects.Add(Town(player, 10, playerPeople));
            if (theirPeople > 0) Find.World!.worldObjects.Add(Town(other, 20, theirPeople));
            return (player, other);
        }

        private static CoreSettlement Town(Faction faction, int tile, int people)
        {
            var town = new CoreSettlement(SimWorld.World.WorldObjectDefOf.Settlement, tile, faction, faction.name + "town", 0);
            town.AddStatisticalPeople(people);
            return town;
        }

        private static TreatyOfferView Offer(Faction other, string treaty) =>
            GodViewSnapshot.Capture().Civilizations.Single(c => c.CivilizationId == other.loadID)
                .TreatyOffers.Single(o => o.DefName == treaty);

        // ---- trust for the treaty ----

        [Fact]
        public void An_alliance_wants_trust_and_the_view_says_so_before_the_command_refuses()
        {
            (Faction player, Faction other) = Pair("TribalCivilization", 0);

            TreatyOfferView offer = Offer(other, "Alliance");
            GodCommandResult result = GodCommands.SignTreaty(other.loadID, "Alliance");

            Assert.False(offer.CanSign);
            Assert.Equal(GodCommandOutcome.Refused, result.Outcome);
            Assert.Equal(offer.Reason, result.Reason);
            Assert.Contains("goodwill", result.Reason);
            Assert.Empty(player.RelationWith(other)!.treaties);
            Assert.Equal(0, player.GoodwillWith(other));
        }

        [Fact]
        public void An_alliance_is_signed_once_they_trust_us_enough()
        {
            (Faction player, Faction other) = Pair("TribalCivilization", Treaty("Alliance").minGoodwill);

            Assert.True(Offer(other, "Alliance").CanSign);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.SignTreaty(other.loadID, "Alliance").Outcome);
            Assert.True(player.HasNonAggressionPactWith(other));
        }

        [Fact]
        public void The_treaties_ask_for_rising_trust_a_pact_then_trade_then_alliance()
        {
            int pact = Treaty("NonAggressionPact").minGoodwill;
            int trade = Treaty("TradeAgreement").minGoodwill;
            int alliance = Treaty("Alliance").minGoodwill;

            Assert.True(pact < trade && trade < alliance);
            // Above where goodwill settles on its own, so an alliance has to be earned.
            Assert.True(alliance > DefDatabase<FactionDef>.GetNamed("TribalCivilization").naturalColonyGoodwill.Average);
        }

        [Fact]
        public void A_people_who_resent_us_will_not_sign_a_trade_agreement_but_will_promise_peace()
        {
            (_, Faction other) = Pair("TribalCivilization", -40);

            Assert.Equal(GodCommandOutcome.Refused, GodCommands.SignTreaty(other.loadID, "TradeAgreement").Outcome);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.SignTreaty(other.loadID, "NonAggressionPact").Outcome);
        }

        // ---- no goodwill pump ----

        [Fact]
        public void Renewing_a_treaty_that_still_holds_grants_no_goodwill_again()
        {
            (Faction player, Faction other) = Pair("TribalCivilization", 10);
            TreatyDef trade = Treaty("TradeAgreement");

            Assert.True(player.SignTreaty(other, trade));
            int afterFirst = player.GoodwillWith(other);
            Assert.True(player.SignTreaty(other, trade));
            Assert.True(player.SignTreaty(other, trade));

            Assert.Equal(10 + trade.signingGoodwill, afterFirst);
            Assert.Equal(afterFirst, player.GoodwillWith(other));
        }

        [Fact]
        public void A_lapsed_treaty_signed_again_is_a_fresh_gesture()
        {
            (Faction player, Faction other) = Pair("TribalCivilization", 10);
            TreatyDef trade = Treaty("TradeAgreement");
            Assert.True(player.SignTreaty(other, trade));
            int afterFirst = player.GoodwillWith(other);

            Find.TickManager.DebugSetTicksGame((trade.durationDays + 1) * GenDate.TicksPerDay);
            Assert.True(player.SignTreaty(other, trade));

            Assert.Equal(afterFirst + trade.signingGoodwill, player.GoodwillWith(other));
        }

        [Fact]
        public void An_alliance_already_in_force_is_a_no_op_not_another_thirty_goodwill()
        {
            (Faction player, Faction other) = Pair("TribalCivilization", 60);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.SignTreaty(other.loadID, "Alliance").Outcome);
            int goodwill = player.GoodwillWith(other);
            int treaties = player.RelationWith(other)!.treaties.Count;

            TreatyOfferView offer = Offer(other, "Alliance");
            GodCommandResult again = GodCommands.SignTreaty(other.loadID, "Alliance");

            Assert.False(offer.CanSign);
            Assert.Equal(GodCommandOutcome.NoChange, again.Outcome);
            Assert.Equal(offer.Reason, again.Reason);
            Assert.Contains("already in force", again.Reason);
            Assert.Equal(goodwill, player.GoodwillWith(other));
            Assert.Equal(treaties, player.RelationWith(other)!.treaties.Count);
        }

        // ---- peace takes two ----

        [Fact]
        public void The_stronger_side_will_not_talk_peace_early_in_a_war()
        {
            (Faction player, Faction other) = Pair("TribalCivilization", 0, playerPeople: 20, theirPeople: 100);
            Assert.True(DiplomacyActions.DeclareWar(other, player));
            Find.TickManager.DebugSetTicksGame(30 * GenDate.TicksPerDay);

            GodCommandResult peace = GodCommands.MakePeace(other.loadID);
            GodCommandResult pact = GodCommands.SignTreaty(other.loadID, "NonAggressionPact");

            Assert.Equal(GodCommandOutcome.Refused, peace.Outcome);
            Assert.Contains("upper hand", peace.Reason);
            Assert.Contains("days more", peace.Reason);
            Assert.Equal(GodCommandOutcome.Refused, pact.Outcome);
            Assert.True(player.WarWith(other));
        }

        [Fact]
        public void A_long_war_wears_even_the_stronger_side_down()
        {
            (Faction player, Faction other) = Pair("TribalCivilization", 0, playerPeople: 20, theirPeople: 100);
            Assert.True(DiplomacyActions.DeclareWar(other, player));
            Find.TickManager.DebugSetTicksGame(DiplomacyAI.MinWarDurationForPeaceTicks);

            Assert.Equal(GodCommandOutcome.Done, GodCommands.MakePeace(other.loadID).Outcome);
            Assert.False(player.WarWith(other));
        }

        [Fact]
        public void A_weaker_or_even_enemy_takes_peace_at_once()
        {
            (Faction player, Faction other) = Pair("TribalCivilization", 0, playerPeople: 60, theirPeople: 50);
            Assert.True(DiplomacyActions.DeclareWar(player, other));

            Assert.Equal(GodCommandOutcome.Done, GodCommands.SignTreaty(other.loadID, "NonAggressionPact").Outcome);
            Assert.False(player.WarWith(other));
        }

        [Fact]
        public void An_alliance_does_not_end_a_war_the_enemy_would_accept_peace_from()
        {
            (Faction player, Faction other) = Pair("TribalCivilization", 0, playerPeople: 60, theirPeople: 50);
            Assert.True(DiplomacyActions.DeclareWar(player, other));

            GodCommandResult result = GodCommands.SignTreaty(other.loadID, "Alliance");

            Assert.Equal(GodCommandOutcome.Refused, result.Outcome);
            Assert.Contains("goodwill", result.Reason);
            Assert.True(player.WarWith(other));
        }

        // ---- no one ties their own hands before a war they mean to win ----

        [Fact]
        public void A_hostile_neighbour_strong_enough_to_attack_will_not_sign_a_pact()
        {
            (_, Faction other) = Pair("TribalCivilization", -90, playerPeople: 20, theirPeople: 100);

            GodCommandResult result = GodCommands.SignTreaty(other.loadID, "NonAggressionPact");

            Assert.Equal(GodCommandOutcome.Refused, result.Outcome);
            Assert.Contains("strong enough to attack", result.Reason);
        }

        [Fact]
        public void A_hostile_neighbour_too_weak_to_attack_is_glad_of_a_pact()
        {
            (Faction player, Faction other) = Pair("TribalCivilization", -90, playerPeople: 100, theirPeople: 20);

            Assert.Equal(GodCommandOutcome.Done, GodCommands.SignTreaty(other.loadID, "NonAggressionPact").Outcome);
            Assert.True(player.HasNonAggressionPactWith(other));
        }
    }
}
