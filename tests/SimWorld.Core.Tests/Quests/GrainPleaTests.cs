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
    /// A hungry neighbour (round 4 engagement review, Decisions): a people at peace with the town asks for about a week
    /// of its eating. Giving moves the food out of the town's stores and raises goodwill; refusing costs goodwill. It is
    /// only asked of a town with food to spare, so the choice is the town's margin against a neighbour's hunger.
    /// </summary>
    [Collection("GlobalDefs")]
    public class GrainPleaTests : ContentTestBase
    {
        public GrainPleaTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new Storyteller();
            Find.FactionManager = new FactionManager();
            QuestGen.ResetIdCounterForTests();
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static QuestScriptDef Plea => DefDatabase<QuestScriptDef>.GetNamed("Quest_GrainPlea");

        private static (Settlement Town, Faction Player, Faction People) Pose(int people, int meals)
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            Find.FactionManager.Add(player);
            var neighbours = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Reed Folk", "F_ReedFolk");
            Find.FactionManager.Add(neighbours);
            player.SetRelationDirect(neighbours, FactionRelationKind.Neutral, 0);
            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, player, "Oakmere", 0);
            for (int i = 0; i < people; i++) seat.AddCitizen(NewHuman("Citizen" + i));
            if (meals > 0) seat.AddStore(Meal, meals);
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(target);
            return (seat, player, neighbours);
        }

        private static Quest Generate()
        {
            Quest quest = QuestGen.Generate(Plea, new Slate());
            Find.QuestManager.Add(quest);
            return quest;
        }

        private static QuestPart_GrainPlea Part(Quest quest) =>
            Assert.IsType<QuestPart_GrainPlea>(quest.PartsListForReading.Single(p => p is QuestPart_GrainPlea));

        private static IEnumerable<string> Chronicle() =>
            Find.Storyteller.Chronicle.Select(e => e.incidentDefName ?? "");

        [Fact]
        public void A_town_with_nothing_to_spare_is_not_asked()
        {
            Pose(6, 0);
            Assert.False(Plea.CanRun(100f));
        }

        [Fact]
        public void A_town_with_food_to_spare_is_asked_and_told_what_it_costs()
        {
            (Settlement town, _, _) = Pose(6, 400);
            Assert.True(Plea.CanRun(100f));
            Quest quest = Generate();
            string offer = QuestOfferText.For(quest);

            Assert.Contains("From: Reed Folk.", offer);
            Assert.Contains("7 days of your town's eating", offer);
            Assert.Contains("Oakmere's stores feed its people for", offer);
            Assert.Contains("goodwill with Reed Folk rises by " + QuestPart_GrainPlea.GoodwillGiven, offer);
            Assert.Contains("goodwill with Reed Folk falls by " + (-QuestPart_GrainPlea.GoodwillRefused), offer);
            Assert.Contains("harvest of Reed Folk has failed", quest.description);
            Assert.True(Part(quest).nutrition > 0f);
        }

        [Fact]
        public void Giving_moves_about_a_week_of_food_out_and_raises_goodwill()
        {
            (Settlement town, Faction player, Faction people) = Pose(6, 400);
            Quest quest = Generate();
            QuestPart_GrainPlea part = Part(quest);
            int mealsBefore = town.StoreCountOf(Meal);
            int goodwillBefore = people.GoodwillWith(player);

            quest.Accept();

            int sent = mealsBefore - town.StoreCountOf(Meal);
            float each = Meal.ingestible!.nutrition;
            Assert.True(sent * each >= part.nutrition - 0.001f, "at least what was asked goes");
            Assert.True(sent * each < part.nutrition + each, "no more than one meal over what was asked");
            Assert.True(part.given);
            Assert.Equal(goodwillBefore + QuestPart_GrainPlea.GoodwillGiven, people.GoodwillWith(player));
            Letter letter = Find.LetterStack.LettersListForReading.Last();
            Assert.Equal("Food sent to Reed Folk", letter.label);
            Assert.Contains(Chronicle(), l => l.StartsWith(QuestPart_GrainPlea.ChroniclePrefix) && l.Contains("sent food"));
        }

        [Fact]
        public void Refusing_or_ignoring_costs_goodwill_and_keeps_the_food()
        {
            (Settlement town, Faction player, Faction people) = Pose(6, 400);
            Quest refused = Generate();
            int before = people.GoodwillWith(player);
            refused.Reject();
            Assert.Equal(before + QuestPart_GrainPlea.GoodwillRefused, people.GoodwillWith(player));
            Assert.Equal(400, town.StoreCountOf(Meal));
            Assert.Contains(Chronicle(), l => l.StartsWith(QuestPart_GrainPlea.ChroniclePrefix) && l.Contains("sent nothing"));

            Quest ignored = Generate();
            before = people.GoodwillWith(player);
            ignored.Expire();
            Assert.Equal(before + QuestPart_GrainPlea.GoodwillRefused, people.GoodwillWith(player));
        }

        [Fact]
        public void Feeding_a_neighbour_counts_for_more_than_finding_its_caravan()
        {
            Assert.True(QuestPart_GrainPlea.GoodwillGiven > QuestPart_SearchParty.GoodwillFoundAlive);
            Assert.True(QuestPart_GrainPlea.GoodwillRefused < 0);
        }

        [Fact]
        public void A_plea_survives_a_save_and_a_load()
        {
            Pose(6, 400);
            Quest quest = Generate();
            QuestPart_GrainPlea before = Part(quest);
            string offer = QuestOfferText.For(quest);

            string xml = Scribe.SaveToString(Find.QuestManager, "questManager");
            QuestManager loaded = Scribe.Load<QuestManager>(xml, "questManager", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            Quest after = Assert.Single(loaded.QuestsListForReading);
            QuestPart_GrainPlea part = Part(after);
            Assert.Equal(before.nutrition, part.nutrition);
            Assert.Equal(before.peopleLoadId, part.peopleLoadId);
            Assert.Equal(offer, QuestOfferText.For(after));
        }
    }
}
