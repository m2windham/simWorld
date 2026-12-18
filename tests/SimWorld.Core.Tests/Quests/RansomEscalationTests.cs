using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Thoughts;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// Paying a ransom teaches the takers: the next captive the same people seize is priced higher, and the offer says
    /// why. Round 4 review, chaotic seed 101: one band seized three people in 180 days and was paid at once each time,
    /// for 340, 190 and 370 silver's worth.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RansomEscalationTests : ContentTestBase
    {
        public RansomEscalationTests(CoreContentFixture content) : base(content)
        {
        }

        private static IncidentWorker_CaptiveTaken Worker() =>
            (IncidentWorker_CaptiveTaken)DefDatabase<IncidentDef>.GetNamed("CaptiveTaken").Worker;

        private static QuestPart_Ransom Part(Quest quest) =>
            Assert.IsType<QuestPart_Ransom>(quest.PartsListForReading.Single(p => p is QuestPart_Ransom));

        [Fact]
        public void Each_ransom_paid_raises_the_next_one_these_captors_ask()
        {
            Pawn p = NewHuman("Fernley");
            int first = RansomTerms.Price(p, 0);
            int second = RansomTerms.Price(p, 1);
            int third = RansomTerms.Price(p, 2);
            Assert.True(second > first, first + " then " + second);
            Assert.True(third > second, second + " then " + third);
            Assert.Equal(first, RansomTerms.Price(p));
        }

        [Fact]
        public void A_band_paid_once_asks_more_for_the_next_captive_and_says_so()
        {
            ChoicePose pose = ChoicePose.New("1");
            (Faction band, _) = pose.Raiders("Red Kin");
            pose.IntoRaidingSeason();
            IncidentWorker_CaptiveTaken worker = Worker();
            var parms = new IncidentParms { target = pose.Civ, points = 200f, forced = true };

            Assert.True(worker.TryExecute(parms));
            QuestPart_Ransom firstPart = Part(worker.LastQuest!);
            Assert.Equal(0, firstPart.paidBefore);
            Assert.DoesNotContain("before, and ask more", QuestOfferText.For(worker.LastQuest!));
            CaptiveHold firstHold = worker.LastHold!;
            pose.Home.AddStore(EconomyThingDefOf.Silver!, 5000);
            worker.LastQuest!.Accept();
            Assert.True(firstPart.paid);
            Assert.Equal(1, RansomTerms.PaidTo(band));
            Find.TickManager.DebugSetTicksGame(firstHold.FateTick);
            firstHold.Tick(pose.World);

            Assert.True(worker.TryExecute(parms));
            QuestPart_Ransom secondPart = Part(worker.LastQuest!);
            Pawn captive = worker.LastHold!.Captive!;
            Assert.Equal(1, secondPart.paidBefore);
            Assert.Equal(RansomTerms.Price(captive, 1), secondPart.ransom);
            Assert.True(secondPart.ransom > RansomTerms.Price(captive, 0));
            Assert.Contains("Red Kin have been paid for one of ours before, and ask more each time.", QuestOfferText.For(worker.LastQuest!));
        }

        [Fact]
        public void A_ransom_refused_teaches_nothing()
        {
            ChoicePose pose = ChoicePose.New("2");
            (Faction band, _) = pose.Raiders();
            pose.IntoRaidingSeason();
            IncidentWorker_CaptiveTaken worker = Worker();
            Assert.True(worker.TryExecute(new IncidentParms { target = pose.Civ, points = 200f, forced = true }));
            worker.LastQuest!.Reject();
            worker.LastHold!.Refused();
            Assert.Equal(0, RansomTerms.PaidTo(band));
        }

        [Fact]
        public void The_count_paid_before_survives_a_save()
        {
            ChoicePose pose = ChoicePose.New("3");
            pose.Raiders("Red Kin");
            pose.IntoRaidingSeason();
            IncidentWorker_CaptiveTaken worker = Worker();
            Assert.True(worker.TryExecute(new IncidentParms { target = pose.Civ, points = 200f, forced = true }));
            Quest quest = worker.LastQuest!;
            Part(quest).paidBefore = 2;

            string xml = Scribe.SaveToString(pose.Game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Quest offer = loaded.QuestManager.QuestsListForReading.Single(q => q.id == quest.id);
            Assert.Equal(2, Part(offer).paidBefore);
        }
    }
}
