using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Factions;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// A people we go to war with while our search party looks for its caravan pays no thanks when the party comes
    /// back (round 4 blind review, militarist seed 101: war declared on Red Kin and its camp burned on days 60 and 61,
    /// then "Red Kin gave 220 silver in thanks" on day 64). Thanks are not paid to an enemy.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SearchPartyWarTests : ContentTestBase
    {
        public SearchPartyWarTests(CoreContentFixture content) : base(content)
        {
        }

        private static (Quest Quest, QuestPart_SearchParty Part) Fixed(Faction people, int seed)
        {
            var part = new QuestPart_SearchParty
            {
                count = 3,
                days = 4,
                seed = seed,
                rewardSilver = 200f,
                peopleLoadId = people.loadID,
                peopleName = people.name,
                inSignal = "Search.Initiate",
            };
            var quest = new Quest { id = 9300 + seed, root = ChoiceQuestDefOf.Quest_SearchParty, initiateSignal = "Search.Initiate" };
            quest.AddPart(part);
            quest.appearanceTick = Find.TickManager.TicksGame;
            Find.QuestManager.Add(quest);
            return (quest, part);
        }

        /// <summary>Runs one search from a fresh town, going to war with the people first when asked to.</summary>
        private static (QuestPart_SearchParty Part, string Letter) Run(int seed, bool war)
        {
            ChoicePose pose = ChoicePose.New();
            Faction people = pose.Neighbours("Red Kin");
            (Quest quest, QuestPart_SearchParty part) = Fixed(people, seed);
            quest.Accept();
            if (war) pose.Player.SetRelationDirect(people, FactionRelationKind.Hostile, -80);
            Find.TickManager.DebugSetTicksGame(part.returnTick);
            quest.QuestTick();
            return (part, Find.LetterStack.LettersListForReading.Last().text);
        }

        [Fact]
        public void A_people_we_went_to_war_with_sends_no_silver_for_its_caravan()
        {
            int seed = Enumerable.Range(1, 200).FirstOrDefault(s => Run(s, war: false).Part.outcome == SearchOutcome.FoundAlive);
            Assert.True(seed > 0, "no seed under 200 found the caravan alive");

            (QuestPart_SearchParty peace, string peaceLetter) = Run(seed, war: false);
            (QuestPart_SearchParty war, string warLetter) = Run(seed, war: true);

            Assert.True(peace.silverPaid > 0);
            Assert.Contains("in thanks", peaceLetter);
            Assert.Equal(SearchOutcome.FoundAlive, war.outcome);
            Assert.True(war.atWarOnReturn);
            Assert.Equal(0, war.silverPaid);
            Assert.Contains("Red Kin is at war with", warLetter);
            Assert.Contains("sent no thanks", warLetter);
            Assert.DoesNotContain("silver in thanks", warLetter);
        }

        [Fact]
        public void Scribe_round_trip_keeps_that_the_people_was_at_war()
        {
            var part = new QuestPart_SearchParty { atWarOnReturn = true, peopleName = "Red Kin" };
            var quest = new Quest { id = 9399, root = ChoiceQuestDefOf.Quest_SearchParty };
            quest.AddPart(part);

            Quest back = Scribe.Load<Quest>(Scribe.SaveToString(quest, "quest"), "quest", out IReadOnlyList<string> errors, Content.Database);

            Assert.Empty(errors);
            Assert.True(Assert.IsType<QuestPart_SearchParty>(back.PartsListForReading.Single()).atWarOnReturn);
        }
    }
}
