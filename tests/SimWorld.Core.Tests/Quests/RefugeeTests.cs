using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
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
    /// Refugees at the gate (lane L6): taking them in puts real people on the roster, who eat from the stores
    /// at once; turning them away, or never answering, changes nothing but the chronicle.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RefugeeTests : ContentTestBase
    {
        public RefugeeTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            QuestGen.ResetIdCounterForTests();
        }

        private static (Faction player, Settlement seat) Town(int people, int meals)
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            Find.FactionManager.Add(player);
            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, player, "Oakmere", 0);
            for (int i = 0; i < people; i++) seat.AddCitizen(NewHuman("Citizen" + i));
            if (meals > 0) seat.AddStore(DefDatabase<ThingDef>.GetNamed("MealSimple"), meals);
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(target);
            return (player, seat);
        }

        private static Quest Generate()
        {
            Quest quest = QuestGen.Generate(DefDatabase<QuestScriptDef>.GetNamed("Quest_Refugees"), new Slate());
            Find.QuestManager.Add(quest);
            return quest;
        }

        private static IEnumerable<string> Chronicle() =>
            Find.Storyteller.Chronicle.Select(e => e.incidentDefName ?? "");

        [Fact]
        public void Taking_them_in_adds_people_who_eat_from_the_stores()
        {
            (_, Settlement seat) = Town(6, 60);
            Quest quest = Generate();
            QuestPart_Refugees part = Assert.IsType<QuestPart_Refugees>(RefugeeTerms.Of(quest));
            Assert.InRange(part.count, 2, 4);
            int daysBefore = RefugeeTerms.DaysOfFood(seat, 0);

            quest.Accept();

            Assert.True(part.takenIn);
            Assert.Equal(6 + part.count, seat.Citizens.Count);
            Assert.True(RefugeeTerms.DaysOfFood(seat, 0) < daysBefore, "more mouths, the same stores");
            StandardLetter letter = Assert.IsType<StandardLetter>(Find.LetterStack.LettersListForReading.Last());
            Assert.Equal("Refugees taken in", letter.label);
            Assert.Contains("join Oakmere", letter.text);
            Assert.Contains(Chronicle(), l => l.StartsWith(QuestPart_Refugees.ChroniclePrefix) && l.Contains("taken in"));
        }

        [Fact]
        public void Ignoring_the_offer_changes_nothing_but_the_chronicle()
        {
            (_, Settlement seat) = Town(6, 60);
            Quest quest = Generate();
            int letters = Find.LetterStack.LettersListForReading.Count;

            quest.Expire();

            Assert.Equal(6, seat.Citizens.Count);
            Assert.Equal(letters, Find.LetterStack.LettersListForReading.Count);
            Assert.Contains(Chronicle(), l => l.StartsWith(QuestPart_Refugees.ChroniclePrefix) && l.Contains("turned away"));
        }

        [Fact]
        public void The_offer_names_the_mouths_against_the_stores_and_what_refusing_costs()
        {
            (_, Settlement seat) = Town(6, 60);
            Quest quest = Generate();
            QuestPart_Refugees part = RefugeeTerms.Of(quest)!;

            string offer = QuestOfferText.For(quest);

            Assert.Contains("room and food for " + part.count + " people", offer);
            Assert.Contains("Oakmere's stores feed its people for " + RefugeeTerms.DaysOfFood(seat, 0) + " days", offer);
            Assert.Contains("with them", offer);
            Assert.Contains("they go on down the road and nothing else happens", offer);
            Assert.True(RefugeeTerms.DaysOfFood(seat, part.count) < RefugeeTerms.DaysOfFood(seat, 0));
        }

        [Fact]
        public void A_town_with_bare_stores_is_told_its_stores_are_bare_not_zero_days_twice()
        {
            Town(6, 0);
            Quest quest = Generate();
            string offer = QuestOfferText.For(quest);

            Assert.Contains("has no food put by", offer);
            Assert.DoesNotContain("for 0 days", offer);
        }

        [Fact]
        public void The_same_offer_brings_people_of_the_same_ages()
        {
            (_, Settlement first) = Town(4, 30);
            Quest a = Generate();
            int seed = RefugeeTerms.Of(a)!.seed;
            a.Accept();
            List<int> agesA = RefugeeTerms.Of(a)!.Arrived.Select(p => p.ageTracker.AgeBiologicalYears).ToList();

            Find.FactionManager = new FactionManager();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            (_, Settlement second) = Town(4, 30);
            var part = new QuestPart_Refugees { count = agesA.Count, seed = seed };
            var quest = new Quest { id = 99 };
            quest.AddPart(part);
            part.Enable(new Signal("x"));

            // Names are drawn against the names already in use, so only the seeded draws are compared.
            Assert.Equal(agesA, part.Arrived.Select(p => p.ageTracker.AgeBiologicalYears).ToList());
        }

        [Fact]
        public void A_refugee_offer_survives_a_save_and_a_load()
        {
            Town(6, 60);
            Quest quest = Generate();
            QuestPart_Refugees before = RefugeeTerms.Of(quest)!;
            string offer = QuestOfferText.For(quest);

            string xml = Scribe.SaveToString(Find.QuestManager, "questManager");
            QuestManager loaded = Scribe.Load<QuestManager>(xml, "questManager", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            Quest after = Assert.Single(loaded.QuestsListForReading);
            QuestPart_Refugees part = Assert.IsType<QuestPart_Refugees>(RefugeeTerms.Of(after));
            Assert.Equal(before.count, part.count);
            Assert.Equal(before.seed, part.seed);
            Assert.Equal(offer, QuestOfferText.For(after));
        }
    }
}
