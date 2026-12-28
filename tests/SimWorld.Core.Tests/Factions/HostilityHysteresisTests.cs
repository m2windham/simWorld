using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Factions
{
    /// <summary>
    /// Hostility has a way in and a different way out (<see cref="Faction.KindAfterGoodwillChange"/>): a falling relation
    /// turns hostile at -75 and stays hostile until goodwill is back to 0. Seen in a run before: Red Kin's feud reached -75
    /// on day 77, drift took it to -74 the next morning, and the war party they had just sent "turned for home: they are
    /// no longer our enemies".
    /// </summary>
    public class HostilityHysteresisTests : ContentTestBase
    {
        public HostilityHysteresisTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static (Faction player, Faction rival) Pair()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var rival = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Red Kin", "F_RedKin");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(rival);
            return (player, rival);
        }

        private static (Faction player, Faction rival) TurnedHostileByFalling()
        {
            (Faction player, Faction rival) = Pair();
            player.SetRelationDirect(rival, FactionRelationKind.Neutral, -60);
            Assert.True(player.TryAffectGoodwillWith(rival, -15, reason: BorderFriction.Reason));
            Assert.Equal(Faction.HostileGoodwill, player.GoodwillWith(rival));
            Assert.True(rival.HostileTo(player));
            return (player, rival);
        }

        [Fact]
        public void A_hostile_people_a_point_above_the_line_is_still_hostile()
        {
            (Faction player, Faction rival) = TurnedHostileByFalling();

            Assert.True(rival.TryAffectGoodwillWith(player, 1, reason: "NaturalGoodwillDrift"));

            Assert.Equal(Faction.HostileGoodwill + 1, player.GoodwillWith(rival));
            Assert.True(rival.HostileTo(player));
            Assert.True(player.HostileTo(rival));
        }

        [Fact]
        public void A_hostile_people_climbing_to_just_below_zero_is_still_hostile_and_at_zero_is_neutral()
        {
            (Faction player, Faction rival) = TurnedHostileByFalling();

            player.TryAffectGoodwillWith(rival, Faction.HostilityEndsGoodwill - 1 - player.GoodwillWith(rival));
            Assert.Equal(Faction.HostilityEndsGoodwill - 1, player.GoodwillWith(rival));
            Assert.True(rival.HostileTo(player));

            player.TryAffectGoodwillWith(rival, 1);
            Assert.Equal(Faction.HostilityEndsGoodwill, player.GoodwillWith(rival));
            Assert.False(rival.HostileTo(player));
            Assert.Equal(FactionRelationKind.Neutral, rival.RelationKindWith(player));
            Assert.Equal(FactionRelationKind.Neutral, player.RelationKindWith(rival));
        }

        [Fact]
        public void A_neutral_people_falling_to_just_above_the_line_stays_neutral()
        {
            (Faction player, Faction rival) = Pair();
            player.SetRelationDirect(rival, FactionRelationKind.Neutral, -50);

            player.TryAffectGoodwillWith(rival, Faction.HostileGoodwill + 1 - player.GoodwillWith(rival));

            Assert.Equal(Faction.HostileGoodwill + 1, player.GoodwillWith(rival));
            Assert.False(rival.HostileTo(player));
        }

        [Fact]
        public void A_neutral_people_left_below_the_line_by_a_pact_is_not_driven_back_into_enmity_by_a_rise()
        {
            (Faction player, Faction rival) = Pair();
            player.SetRelationDirect(rival, FactionRelationKind.Neutral, -90);

            player.TryAffectGoodwillWith(rival, 1, reason: "NaturalGoodwillDrift");
            Assert.False(rival.HostileTo(player));

            player.TryAffectGoodwillWith(rival, -1);
            Assert.True(rival.HostileTo(player));
        }

        [Fact]
        public void Natural_drift_does_not_end_a_feud_that_has_just_turned_to_enmity()
        {
            (Faction player, Faction rival) = TurnedHostileByFalling();

            // Ten days of the tribal peoples' upward drift, half a point a day.
            for (int t = Faction.GoodwillCheckInterval; t <= 10 * GenDate.TicksPerDay; t += Faction.GoodwillCheckInterval)
            {
                Find.TickManager.DebugSetTicksGame(t);
                rival.FactionTick();
            }

            Assert.True(player.GoodwillWith(rival) > Faction.HostileGoodwill);
            Assert.True(rival.HostileTo(player));
            Assert.Null(RaidForewarning.WhyTurnedBack(rival));
        }

        [Fact]
        public void A_peace_still_ends_hostility()
        {
            (Faction player, Faction rival) = TurnedHostileByFalling();
            Assert.True(DiplomacyActions.DeclareWar(player, rival, "test"));

            Assert.True(DiplomacyActions.MakePeace(player, rival, "test"));

            Assert.False(rival.HostileTo(player));
            Assert.True(player.GoodwillWith(rival) < Faction.HostilityEndsGoodwill);
            Assert.NotNull(RaidForewarning.WhyTurnedBack(rival));
        }

        [Fact]
        public void Peace_terms_alone_end_the_raiding_of_a_people_hostile_without_a_war()
        {
            (Faction player, Faction rival) = TurnedHostileByFalling();
            Assert.False(rival.WarWith(player));

            PeaceTerms.Apply(rival, player);

            Assert.False(rival.HostileTo(player));
            Assert.False(player.HostileTo(rival));
        }

        [Fact]
        public void A_non_aggression_pact_ends_hostility_where_goodwill_stands()
        {
            (Faction player, Faction rival) = TurnedHostileByFalling();
            TreatyDef pact = DefDatabase<TreatyDef>.GetNamed("NonAggressionPact");

            Assert.True(player.SignTreaty(rival, pact));

            Assert.False(rival.HostileTo(player));
            Assert.True(player.GoodwillWith(rival) < Faction.HostilityEndsGoodwill);
        }

        [Fact]
        public void A_war_ended_by_a_pact_leaves_no_enmity_behind()
        {
            (Faction player, Faction rival) = Pair();
            player.SetRelationDirect(rival, FactionRelationKind.Neutral, 0);
            Assert.True(DiplomacyActions.DeclareWar(player, rival, "test"));
            Assert.True(rival.HostileTo(player));

            Assert.True(DiplomacyActions.SignTreaty(player, rival, DefDatabase<TreatyDef>.GetNamed("NonAggressionPact"), "test"));

            Assert.False(player.WarWith(rival));
            Assert.False(rival.HostileTo(player));
        }

        [Fact]
        public void A_settled_reaver_band_is_no_longer_hostile()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var band = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Reavers", "F_Reavers");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(band);
            band.TryMakeInitialRelationsWith(player, new RandomStream(1));
            Assert.True(band.HostileTo(player));

            for (int i = 0; i < Faction.TributesToSettle; i++) band.TrySettleDown(player);

            Assert.False(band.HostileTo(player));
            Assert.Equal(Faction.SettledGoodwill, band.GoodwillWith(player));
        }

        [Fact]
        public void A_hostile_people_above_the_line_survives_a_save_and_load_still_hostile()
        {
            (Faction player, Faction rival) = TurnedHostileByFalling();
            rival.TryAffectGoodwillWith(player, 30);
            Assert.True(rival.HostileTo(player));

            string xml = Scribe.SaveToString(Find.FactionManager, "factionManager");
            FactionManager loaded = Scribe.Load<FactionManager>(xml, "factionManager", out IReadOnlyList<string> errors, Content.Database);

            Assert.Empty(errors);
            Faction loadedPlayer = loaded.OfPlayer!;
            Faction loadedRival = loaded.FirstFactionOfDef(rival.def)!;
            Assert.Equal(player.GoodwillWith(rival), loadedPlayer.GoodwillWith(loadedRival));
            Assert.True(loadedRival.HostileTo(loadedPlayer));
            Assert.True(loadedPlayer.HostileTo(loadedRival));

            // And it carries on by the same rule after the load: back to 0 ends it.
            loadedPlayer.TryAffectGoodwillWith(loadedRival, -loadedPlayer.GoodwillWith(loadedRival));
            Assert.False(loadedRival.HostileTo(loadedPlayer));
        }
    }
}
