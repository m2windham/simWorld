using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// Who may demand tribute (<see cref="TributeDemanders"/>), as a game would meet it through
    /// <c>Quest_Tribute</c>: a power clearly stronger than the player whatever its mood, or an enemy strong enough
    /// to hurt; never an ally, a pact partner, a faction with nobody in it or one already defeated; and the demand
    /// scaled to the gap.
    ///
    /// <para/>Before: only a faction of the one kind <c>OutlanderCivilization</c> could demand, the first such on
    /// the roster, for the same figure whatever stood behind it, so a solo start (where none exists until the
    /// industrial era) never saw a demand while enemies sat next door.
    ///
    /// <para/>Strengths are people in settlements (<see cref="DiplomacyAI.StrengthOf"/>); the expectations read
    /// the bars off the constants the rule uses, never a tuned literal.
    /// </summary>
    [Collection("GlobalDefs")]
    public class TributeDemanderTests : ContentTestBase
    {
        private const int Us = TributeStrength.PlayerPeople;

        public TributeDemanderTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.World = null;
            QuestGen.ResetIdCounterForTests();
        }

        private static QuestScriptDef Tribute => DefDatabase<QuestScriptDef>.GetNamed("Quest_Tribute");

        private static Faction NewFaction(string defName, string name)
        {
            var faction = new Faction(DefDatabase<FactionDef>.GetNamed(defName), name, "F_" + name.Replace(" ", ""));
            Find.FactionManager.Add(faction);
            return faction;
        }

        /// <summary>The player and one other faction of <paramref name="defName"/>, posed at
        /// <paramref name="people"/> against the player's <see cref="Us"/>, at <paramref name="goodwill"/>.</summary>
        private static (Faction player, Faction other) Posed(int people, int goodwill = 0, string defName = "TribalCivilization")
        {
            Faction player = NewFaction("PlayerCivilization", "Us");
            Faction other = NewFaction(defName, "Them");
            player.SetRelationDirect(other, Faction.KindFromGoodwill(goodwill), goodwill);
            TributeStrength.Pose(player, other, Us, people);
            RichTreasury();
            return (player, other);
        }

        /// <summary>A treasury far larger than any demand here, so what a town can bear (<see cref="TributeBurden"/>,
        /// its own suite) never holds a demand down in a suite about who makes it.</summary>
        private static void RichTreasury()
        {
            var seat = new global::SimWorld.World.Settlement(global::SimWorld.World.WorldObjectDefOf.Settlement, 1, null, "Seat", 0);
            seat.AddStore(global::SimWorld.Economy.EconomyThingDefOf.Silver, 1_000_000);
            var target = new global::SimWorld.Director.CivilizationTarget();
            target.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(target);
        }

        private static bool MayDemand(Faction faction) =>
            TributeDemanders.Candidates().Any(c => ReferenceEquals(c.Faction, faction));

        private static Quest Generate(float points = 140f)
        {
            var slate = new Slate();
            slate.Set("points", points);
            return QuestGen.Generate(Tribute, slate);
        }

        /// <summary>The people a faction needs to stand at <paramref name="ratio"/> of the player's strength, rounded up.</summary>
        private static int PeopleAt(float ratio) => (int)System.Math.Ceiling(ratio * Us);

        // ---- who ----

        [Fact]
        public void A_power_clearly_stronger_may_demand_even_on_neutral_terms()
        {
            (_, Faction other) = Posed(PeopleAt(DiplomacyAI.MinAttackStrengthRatio));
            Assert.True(MayDemand(other));
            Assert.True(Tribute.CanRun(140f));
        }

        [Fact]
        public void A_power_on_neutral_terms_that_is_not_clearly_stronger_may_not()
        {
            (_, Faction other) = Posed(PeopleAt(DiplomacyAI.MinAttackStrengthRatio) - 1);
            Assert.False(MayDemand(other));
            Assert.False(Tribute.CanRun(140f), "nobody can make the demand, so the tribute is not offered");
        }

        [Fact]
        public void An_enemy_may_demand_without_being_stronger()
        {
            (_, Faction other) = Posed(PeopleAt(TributeDemanders.MinHostileStrengthRatio), goodwill: -100);
            Assert.True(MayDemand(other));
            Assert.True(Tribute.CanRun(140f));
        }

        [Fact]
        public void An_enemy_too_weak_to_hurt_you_may_not()
        {
            (_, Faction other) = Posed(PeopleAt(TributeDemanders.MinHostileStrengthRatio) - 1, goodwill: -100);
            Assert.False(MayDemand(other));
            Assert.False(Tribute.CanRun(140f));
        }

        [Fact]
        public void An_ally_never_demands_however_strong()
        {
            (_, Faction other) = Posed(Us * 10, goodwill: 90);
            Assert.False(MayDemand(other));
        }

        [Fact]
        public void A_power_bound_by_a_non_aggression_pact_never_demands()
        {
            (Faction player, Faction other) = Posed(Us * 10);
            Assert.True(MayDemand(other));
            Assert.True(player.SignTreaty(other, DefDatabase<TreatyDef>.GetNamed("NonAggressionPact")));
            Assert.False(MayDemand(other));
        }

        [Fact]
        public void A_faction_with_nobody_in_it_or_defeated_never_demands()
        {
            (Faction player, Faction empty) = Posed(0);
            Assert.False(MayDemand(empty));

            Faction strong = NewFaction("TribalCivilization", "Strong");
            TributeStrength.Add(Find.World!, strong, Us * 10, "Strong seat");
            Assert.True(MayDemand(strong));
            strong.defeated = true;
            Assert.False(MayDemand(strong));
            Assert.False(Tribute.CanRun(140f));
        }

        [Fact]
        public void Any_kind_of_faction_may_demand_not_only_outlander_civilizations()
        {
            (_, Faction tribe) = Posed(Us * 4);
            Assert.NotEqual("OutlanderCivilization", tribe.def.defName);

            Quest quest = Generate();
            QuestPart_Tribute demand = quest.PartsListForReading.OfType<QuestPart_Tribute>().Single();
            Assert.Same(tribe, QuestOfferTerms.Sender(quest));
            Assert.Equal(tribe.loadID, demand.factionLoadId);
            Assert.Equal(tribe.def.defName, demand.factionDefName);
        }

        [Fact]
        public void Of_two_factions_of_one_kind_the_demand_comes_from_the_one_that_can_make_it()
        {
            Faction player = NewFaction("PlayerCivilization", "Us");
            Faction hamlet = NewFaction("OutlanderCivilization", "Hamlet");
            Faction empire = NewFaction("OutlanderCivilization", "Empire");
            TributeStrength.Pose(player, hamlet, Us, Us / 2);
            TributeStrength.Add(Find.World!, empire, Us * 6, "Empire seat");
            RichTreasury();

            Quest quest = Generate();
            Assert.Same(empire, QuestOfferTerms.Sender(quest));
            Assert.Equal("Empire", QuestOfferTerms.SenderText(quest));
        }

        // ---- how much ----

        [Fact]
        public void The_demand_grows_with_the_strength_gap_and_is_held_between_its_bounds()
        {
            Assert.Equal(1f, TributeDemanders.DemandFactor(1f), 3);
            float previous = 0f;
            foreach (float ratio in new[] { 0.25f, 0.5f, 1f, 1.5f, 2f, 4f })
            {
                float factor = TributeDemanders.DemandFactor(ratio);
                Assert.True(factor >= previous, "a larger gap never asks less");
                previous = factor;
            }
            Assert.True(TributeDemanders.DemandFactor(4f) > TributeDemanders.DemandFactor(2f));
            Assert.Equal(TributeDemanders.MaxDemandFactor, TributeDemanders.DemandFactor(1000f));
            Assert.Equal(TributeDemanders.MinDemandFactor, TributeDemanders.DemandFactor(0.001f));
        }

        [Fact]
        public void A_much_stronger_demander_asks_more_of_the_same_threat_than_a_merely_stronger_one()
        {
            Posed(PeopleAt(2f));
            int modest = QuestOfferTerms.SilverDemanded(Generate(200f));

            Find.FactionManager = new FactionManager();
            Find.World = null;
            Posed(PeopleAt(8f));
            int heavy = QuestOfferTerms.SilverDemanded(Generate(200f));

            Assert.True(heavy > modest, $"eight times our strength asks {heavy}, twice asks {modest}");
            Assert.True(heavy <= TributeDemanders.Rounded(200f * TributeDemanders.MaxDemandFactor));
        }

        [Fact]
        public void A_demand_that_would_come_to_no_silver_is_not_made()
        {
            Posed(PeopleAt(DiplomacyAI.MinAttackStrengthRatio));
            Assert.True(Tribute.CanRun(140f));
            Assert.False(Tribute.CanRun(0.3f), "nobody sends envoys to ask for no silver");
        }

        // ---- the letter ----

        /// <summary>Round 4, builder seed 99: the reason came as a "Tribute demanded" letter a day after the demand
        /// was accepted. It belongs on the offer, where the choice is made.</summary>
        [Fact]
        public void The_offer_names_the_demander_and_why_it_can_ask()
        {
            Posed(Us * 3, goodwill: -100);
            Quest quest = Generate();
            string offer = QuestOfferText.For(quest);
            Assert.Contains("Them demands tribute.", offer);
            Assert.Contains("hostile to you", offer);
            Assert.Contains("three times your strength", offer);
            Assert.DoesNotContain("[", offer);
            Assert.DoesNotContain(quest.PartsListForReading.OfType<QuestPart_Letter>(), l => l.text.Contains("demands tribute"));
        }

        [Fact]
        public void Letter_tokens_fill_from_the_slate_and_unknown_ones_are_left_as_written()
        {
            var slate = new Slate();
            slate.Set("demander_name", "Varn Reach");
            Assert.Equal("Varn Reach demands. [nobody]", QuestNode_Letter.Fill("[demander_name] demands. [nobody]", slate));
        }
    }
}
