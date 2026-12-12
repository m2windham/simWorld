using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// The lost caravan as a search party (backlog 85): accepting sends real, named people away for days, who do no
    /// work at home and come back with whatever they found; refusing costs a little goodwill and the caravan stays
    /// lost. The analogue is the frontier search party and the mountain rescue: hands taken from the harvest to
    /// look for strangers on a neighbour's word.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SearchPartyTests : ContentTestBase
    {
        public SearchPartyTests(CoreContentFixture content) : base(content)
        {
        }

        private static Quest Offer(ChoicePose pose)
        {
            Quest quest = QuestGen.Generate(ChoiceQuestDefOf.Quest_SearchParty, new Slate());
            Find.QuestManager.Add(quest);
            return quest;
        }

        /// <summary>A search with fixed terms, for the tests that compare one search against another.</summary>
        private static (Quest Quest, QuestPart_SearchParty Part) Fixed(Faction people, int seed, int count = 3, int days = 4)
        {
            var part = new QuestPart_SearchParty
            {
                count = count,
                days = days,
                seed = seed,
                rewardSilver = 200f,
                peopleLoadId = people.loadID,
                peopleName = people.name,
                inSignal = "Search.Initiate",
            };
            var quest = new Quest { id = 9000 + seed, root = ChoiceQuestDefOf.Quest_SearchParty, initiateSignal = "Search.Initiate" };
            quest.AddPart(part);
            quest.appearanceTick = Find.TickManager.TicksGame;
            Find.QuestManager.Add(quest);
            return (quest, part);
        }

        private static QuestPart_SearchParty Part(Quest quest) =>
            Assert.IsType<QuestPart_SearchParty>(quest.PartsListForReading.Single(p => p is QuestPart_SearchParty));

        private static List<Pawn> Members(Settlement town, QuestPart_SearchParty part) =>
            part.memberIds.Select(id => town.Citizens.Single(p => p.thingIDNumber == id)).ToList();

        private static void Return(Quest quest, QuestPart_SearchParty part)
        {
            Find.TickManager.DebugSetTicksGame(part.returnTick);
            quest.QuestTick();
        }

        private static IEnumerable<string> Chronicle() =>
            Find.Storyteller.Chronicle.Select(e => e.incidentDefName ?? "");

        [Fact]
        public void The_offer_names_the_hands_the_days_the_risk_and_what_refusing_costs()
        {
            ChoicePose pose = ChoicePose.New();
            pose.Neighbours("Reed Folk");
            Quest quest = Offer(pose);
            QuestPart_SearchParty part = Part(quest);

            string offer = QuestOfferText.For(quest);

            Assert.Contains("From: Reed Folk.", offer);
            Assert.Contains("Asks: " + part.count + " of your able adults for about " + part.days + " days", offer);
            Assert.Contains("named when they set out", offer);
            Assert.Contains("do no work at home", offer);
            Assert.Contains("1 in 6", offer);
            Assert.Contains(part.count + " hands short", offer);
            Assert.Contains("goodwill with Reed Folk falls by 5 and the caravan is never found", offer);
            Assert.Contains(((int)System.Math.Round(part.rewardSilver, System.MidpointRounding.AwayFromZero)).ToString(System.Globalization.CultureInfo.InvariantCulture), offer);
            Assert.InRange(part.count, 2, 4);
            Assert.InRange(part.days, 3, 6);
            Assert.Equal(0, QuestOfferTerms.SilverDemanded(quest));
        }

        [Fact]
        public void Accepting_sends_named_people_away_who_do_no_work_and_they_come_back()
        {
            ChoicePose pose = ChoicePose.New();
            pose.Neighbours();
            Quest quest = Offer(pose);
            QuestPart_SearchParty part = Part(quest);
            int citizens = pose.Home.Citizens.Count;
            int able = AwayFromHome.Able(pose.Home).Count;

            quest.Accept();

            Assert.True(part.Away);
            Assert.Equal(part.count, part.memberIds.Count);
            List<Pawn> gone = Members(pose.Home, part);
            Assert.All(gone, p =>
            {
                Assert.True(p.Suspended, p.Label + " should be away");
                Assert.False(p.Spawned, p.Label + " should not be on the map");
            });
            Assert.Equal(citizens, pose.Home.Citizens.Count);
            Assert.Equal(able - part.count, AwayFromHome.Able(pose.Home).Count);
            Letter sent = Find.LetterStack.LettersListForReading.Last();
            Assert.Equal("Search party sets out", sent.label);
            Assert.All(gone, p => Assert.Contains(p.Label, sent.text));
            Assert.Contains(Chronicle(), l => l.StartsWith(QuestPart_SearchParty.ChroniclePrefix) && l.Contains("set out"));

            Find.TickManager.DebugSetTicksGame(part.returnTick - 1);
            quest.QuestTick();
            Assert.True(part.Away);
            Assert.All(gone, p => Assert.True(p.Suspended));

            Return(quest, part);

            Assert.False(part.Away);
            Assert.NotEqual(SearchOutcome.Pending, part.outcome);
            Assert.NotEqual(QuestState.Ongoing, quest.State);
            Assert.All(gone, p => Assert.False(p.Suspended, p.Label + " should be home"));
            Letter back = Find.LetterStack.LettersListForReading.Last();
            Assert.Contains(back.label, new[] { "Caravan found alive", "Caravan found too late", "Search party back empty-handed" });
            Assert.All(gone.Where(p => !p.Dead), p => Assert.Contains(p.Label, back.text));
        }

        [Fact]
        public void What_comes_home_follows_what_was_found()
        {
            ChoicePose pose = ChoicePose.New();
            Faction people = pose.Neighbours();
            ThingDef silver = EconomyThingDefOf.Silver!;
            var seen = new HashSet<SearchOutcome>();

            for (int seed = 1; seed <= 24; seed++)
            {
                pose.Player.SetRelationDirect(people, FactionRelationKind.Neutral, 0);
                (Quest quest, QuestPart_SearchParty part) = Fixed(people, seed);
                int coinsBefore = pose.Home.StoreCountOf(silver);
                quest.Accept();
                Assert.True(part.Away, "seed " + seed + " should have found people to send");
                Return(quest, part);

                int coins = pose.Home.StoreCountOf(silver) - coinsBefore;
                int goodwill = people.GoodwillWith(pose.Player);
                seen.Add(part.outcome);
                switch (part.outcome)
                {
                    case SearchOutcome.FoundAlive:
                        Assert.Equal(200, coins);
                        Assert.Equal(QuestPart_SearchParty.GoodwillFoundAlive, goodwill);
                        Assert.Contains(quest.RewardsGiven, r => r.kind == QuestRewardSink.SilverKind);
                        break;
                    case SearchOutcome.FoundTooLate:
                        Assert.Equal(80, coins);
                        Assert.Equal(QuestPart_SearchParty.GoodwillFoundTooLate, goodwill);
                        Assert.Null(part.Recruit);
                        break;
                    case SearchOutcome.NotFound:
                        Assert.Equal(0, coins);
                        Assert.Equal(QuestPart_SearchParty.GoodwillNotFound, goodwill);
                        Assert.Null(part.Recruit);
                        break;
                    default:
                        Assert.Fail("seed " + seed + " ended as " + part.outcome);
                        break;
                }
                if (part.Recruit != null)
                {
                    Assert.Equal(SearchOutcome.FoundAlive, part.outcome);
                    Assert.Contains(part.Recruit, pose.Home.Citizens);
                }
            }

            // Twenty-four searches with a find chance of about two in three: both a find and an empty-handed return.
            Assert.Contains(SearchOutcome.NotFound, seen);
            Assert.True(seen.Contains(SearchOutcome.FoundAlive) || seen.Contains(SearchOutcome.FoundTooLate));
        }

        [Fact]
        public void The_longer_the_offer_waits_the_fewer_are_found_alive()
        {
            Assert.True(QuestPart_SearchParty.AliveChance(0f) > QuestPart_SearchParty.AliveChance(2f));
            Assert.True(QuestPart_SearchParty.AliveChance(2f) >= QuestPart_SearchParty.AliveChance(10f));
            Assert.True(QuestPart_SearchParty.AliveChance(10f) > 0f);
            Assert.True(QuestPart_SearchParty.FindChance(4) > QuestPart_SearchParty.FindChance(2));
            Assert.True(QuestPart_SearchParty.FindChance(40) < 1f);
        }

        [Fact]
        public void Refusing_costs_goodwill_and_the_caravan_is_never_found()
        {
            ChoicePose pose = ChoicePose.New();
            Faction people = pose.Neighbours("Reed Folk");
            Quest quest = Offer(pose);
            int before = people.GoodwillWith(pose.Player);

            quest.Reject();

            Assert.Equal(before + QuestPart_SearchParty.GoodwillRefused, people.GoodwillWith(pose.Player));
            Assert.Empty(Part(quest).memberIds);
            Assert.All(pose.Home.Citizens, p => Assert.False(p.Suspended));
            Assert.Contains(Chronicle(), l => l.StartsWith(QuestPart_SearchParty.ChroniclePrefix) && l.Contains("never found"));
        }

        [Fact]
        public void Ignoring_the_offer_counts_as_refusing()
        {
            ChoicePose pose = ChoicePose.New();
            Faction people = pose.Neighbours();
            Quest quest = Offer(pose);
            int before = people.GoodwillWith(pose.Player);

            quest.Expire();

            Assert.Equal(before + QuestPart_SearchParty.GoodwillRefused, people.GoodwillWith(pose.Player));
            Assert.Contains(Chronicle(), l => l.StartsWith(QuestPart_SearchParty.ChroniclePrefix) && l.Contains("never found"));
        }

        [Fact]
        public void No_offer_comes_when_there_is_nobody_to_have_lost_a_caravan()
        {
            ChoicePose pose = ChoicePose.New();
            Assert.Empty(QuestNode_SearchParty.Candidates());
            Assert.False(ChoiceQuestDefOf.Quest_SearchParty.CanRun(100f));

            pose.Raiders();
            Assert.Empty(QuestNode_SearchParty.Candidates());

            pose.Neighbours();
            Assert.Single(QuestNode_SearchParty.Candidates());
            Assert.True(ChoiceQuestDefOf.Quest_SearchParty.CanRun(100f));
        }

        [Fact]
        public void The_old_lost_caravan_letter_is_no_longer_drawn()
        {
            Assert.Equal(0f, DefDatabase<QuestScriptDef>.GetNamed("Quest_LostCaravan").rootSelectionWeight);
            Assert.True(ChoiceQuestDefOf.Quest_SearchParty.rootSelectionWeight > 0f);
            Assert.Equal(0f, ChoiceQuestDefOf.Quest_Ransom.rootSelectionWeight);
        }

        [Fact]
        public void The_same_search_sends_the_same_people_and_finds_the_same_thing()
        {
            (List<int> Picked, SearchOutcome Outcome, int Silver, int Hurt) Run()
            {
                ChoicePose pose = ChoicePose.New("7");
                Faction people = pose.Neighbours();
                List<int> able = AwayFromHome.Able(pose.Home).Select(p => p.thingIDNumber).ToList();
                (Quest quest, QuestPart_SearchParty part) = Fixed(people, 4242);
                quest.Accept();
                List<int> picked = part.memberIds.Select(id => able.IndexOf(id)).ToList();
                Return(quest, part);
                return (picked, part.outcome, part.silverPaid, part.woundedNames.Count);
            }

            var a = Run();
            var b = Run();

            Assert.Equal(a.Picked, b.Picked);
            Assert.Equal(a.Outcome, b.Outcome);
            Assert.Equal(a.Silver, b.Silver);
            Assert.Equal(a.Hurt, b.Hurt);
        }

        [Fact]
        public void Scribe_round_trip_mid_search_keeps_the_searchers_away_and_they_still_come_home()
        {
            ChoicePose pose = ChoicePose.New();
            pose.Neighbours();
            Quest quest = Offer(pose);
            QuestPart_SearchParty part = Part(quest);
            quest.Accept();
            List<int> ids = part.memberIds.ToList();
            int homeTile = pose.Home.tile;
            Find.TickManager.DebugSetTicksGame(part.departTick + (part.returnTick - part.departTick) / 2);

            string xml = Scribe.SaveToString(pose.Game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            Quest again = loaded.QuestManager.QuestsListForReading.Single(q => q.id == quest.id);
            QuestPart_SearchParty loadedPart = Part(again);
            Assert.Equal(QuestState.Ongoing, again.State);
            Assert.True(loadedPart.Away);
            Assert.Equal(ids, loadedPart.memberIds);
            Assert.Equal(part.memberNames, loadedPart.memberNames);
            Assert.Equal(part.returnTick, loadedPart.returnTick);
            Assert.Equal(part.seed, loadedPart.seed);
            Assert.Equal(part.peopleLoadId, loadedPart.peopleLoadId);
            Assert.NotNull(loadedPart.People());

            Settlement home = loaded.World!.Settlements.Single(s => s.tile == homeTile);
            List<Pawn> away = Members(home, loadedPart);
            Assert.All(away, p => Assert.True(p.Suspended));

            Return(again, loadedPart);
            Assert.NotEqual(SearchOutcome.Pending, loadedPart.outcome);
            Assert.All(away, p => Assert.False(p.Suspended));
        }
    }
}
