using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The posse's offer tells what the band actually did: after a theft by night it speaks of thieves who stole into
    /// the town, never of robbed carts (<see cref="OutlawNightTheft"/>, <see cref="QuestPart_OutlawPosse"/>). After a
    /// robbery on the roads it still speaks of the carts.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawPosseWordingTests : ContentTestBase
    {
        public OutlawPosseWordingTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static ChoicePose Stocked()
        {
            ChoicePose pose = ChoicePose.New("1");
            pose.Home.AddStore(Meal, 600);
            pose.Home.AddStore(EconomyThingDefOf.Silver!, 500);
            return pose;
        }

        private static (Quest Quest, QuestPart_OutlawPosse Part) Posse()
        {
            Quest quest = Find.QuestManager.QuestsListForReading.Single(q => q.PartsListForReading.Any(p => p is QuestPart_OutlawPosse));
            return (quest, (QuestPart_OutlawPosse)quest.PartsListForReading.Single(p => p is QuestPart_OutlawPosse));
        }

        private static string Everything(Quest quest) => quest.name + " | " + quest.description + " | " + QuestOfferText.For(quest);

        [Fact]
        public void After_a_night_theft_the_offer_speaks_of_thieves_in_the_town_not_robbed_carts()
        {
            ChoicePose pose = Stocked();
            Find.LetterStack = new LetterStack();
            OutlawNightTheft.Steal(pose.Home, 3, null);
            (Quest quest, QuestPart_OutlawPosse part) = Posse();

            Assert.True(part.byNight);
            string offer = Everything(quest);
            Assert.Contains("by night", offer);
            Assert.DoesNotContain("cart", offer);
            Assert.Equal(QuestNode_OutlawPosse.NightName, quest.name);
            // The offer's letter does not share the theft letter's name.
            Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "Thieves in the night");

            quest.Accept();
            Letter rideOut = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "A posse rides out");
            Assert.Contains("stole into " + pose.Home.name + " by night", rideOut.text);
            Assert.DoesNotContain("cart", rideOut.text);
        }

        [Fact]
        public void After_a_road_robbery_the_offer_still_speaks_of_the_carts()
        {
            ChoicePose pose = Stocked();
            Find.LetterStack = new LetterStack();
            OutlawRoads.Rob(pose.Home, 3);
            (Quest quest, QuestPart_OutlawPosse part) = Posse();

            Assert.False(part.byNight);
            string offer = Everything(quest);
            Assert.Contains("carts", offer);
            Assert.DoesNotContain("by night", offer);

            quest.Accept();
            Letter rideOut = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "A posse rides out");
            Assert.Contains("robbed the carts", rideOut.text);
        }

        [Fact]
        public void Scribe_round_trip_keeps_how_the_band_robbed_the_town()
        {
            ChoicePose pose = Stocked();
            OutlawNightTheft.Steal(pose.Home, 3, null);
            (Quest quest, QuestPart_OutlawPosse part) = Posse();
            Assert.True(part.byNight);

            string xml = Scribe.SaveToString(pose.Game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            QuestPart_OutlawPosse back = (QuestPart_OutlawPosse)loaded.QuestManager.QuestsListForReading
                .Single(q => q.id == quest.id).PartsListForReading.Single(p => p is QuestPart_OutlawPosse);
            Assert.True(back.byNight);
            Assert.Equal(quest.name, loaded.QuestManager.QuestsListForReading.Single(q => q.id == quest.id).name);
        }
    }
}
