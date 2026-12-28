using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.God.View;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The four answers to a loose band, held against each other only where they contradict (Dec 28 review: nothing
    /// locked them). Paying or pardoning while a posse rides, and riding after a band that is gone, are refused, in plain
    /// words the view shows as they stand; paying or pardoning while the watch is out, and posting a watch while a posse
    /// rides, are not.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawAnswerLocksTests : ContentTestBase
    {
        public OutlawAnswerLocksTests(CoreContentFixture content) : base(content)
        {
        }

        private static OutlawBoldness Boldness => Find.Storyteller.raidAftermath.Outlaws;

        private static ChoicePose Pose()
        {
            ChoicePose pose = ChoicePose.New("7");
            pose.Home.AddStore(DefDatabase<ThingDef>.GetNamed("MealSimple"), 20000);
            pose.Home.AddStore(EconomyThingDefOf.Silver!, 5000);
            Boldness.Notify_Robbed(6, pose.Home.tile);
            return pose;
        }

        private static (Quest Quest, QuestPart_OutlawPosse Part) Posse(ChoicePose pose)
        {
            int band = OutlawDealings.Band();
            var part = new QuestPart_OutlawPosse
            {
                band = band,
                count = QuestPart_OutlawPosse.MinRiders,
                seed = 5,
                homeName = pose.Home.name,
                homeTile = pose.Home.tile,
                inSignal = "Posse.Initiate",
            };
            var quest = new Quest { id = 9200, root = OutlawPosseQuestDefOf.Quest_OutlawPosse, initiateSignal = "Posse.Initiate" };
            quest.AddPart(part);
            quest.appearanceTick = Find.TickManager.TicksGame;
            Find.QuestManager.Add(quest);
            return (quest, part);
        }

        [Fact]
        public void No_paying_or_pardoning_a_band_the_posse_is_hunting()
        {
            ChoicePose pose = Pose();
            (Quest quest, QuestPart_OutlawPosse part) = Posse(pose);
            Assert.Null(OutlawDealings.PayRefusal(pose.Home));
            Assert.Null(OutlawDealings.PardonRefusal(pose.Home));

            quest.Accept();
            Assert.True(part.Away);
            Assert.Equal(OutlawDealings.PayWhilePosseRides, OutlawDealings.PayRefusal(pose.Home));
            Assert.Equal(OutlawDealings.PardonWhilePosseRides, OutlawDealings.PardonRefusal(pose.Home));
            GodCommandResult pay = GodCommands.PayOutlaws(pose.Home.tile);
            Assert.Equal(GodCommandOutcome.Refused, pay.Outcome);
            Assert.Equal(OutlawDealings.PayWhilePosseRides, pay.Reason);
            Assert.Equal(OutlawDealings.PardonWhilePosseRides, GodCommands.PardonOutlaws(pose.Home.tile).Reason);
            OutlawBandView v = GodViewSnapshot.Capture().Outlaws!;
            Assert.False(v.CanPay);
            Assert.Equal(OutlawDealings.PayWhilePosseRides, v.PayReason);
            Assert.False(v.CanPardon);
            Assert.Equal(OutlawDealings.PardonWhilePosseRides, v.PardonReason);

            // A watch can still go out beside the posse: guarding the carts while others hunt is no contradiction.
            Assert.Null(Find.Storyteller.raidAftermath.Watch.PostRefusal(pose.Home, RoadWatch.MinWatch));

            // Once the posse is home and the band still loose, both answers open again.
            Find.TickManager.DebugSetTicksGame(part.returnTick);
            quest.QuestTick();
            Assert.False(part.Away);
            if (Boldness.BandLoose)
            {
                Assert.NotEqual(OutlawDealings.PayWhilePosseRides, OutlawDealings.PayRefusal(pose.Home));
                Assert.NotEqual(OutlawDealings.PardonWhilePosseRides, OutlawDealings.PardonRefusal(pose.Home));
            }
        }

        [Fact]
        public void Paying_or_pardoning_with_the_watch_out_is_allowed()
        {
            ChoicePose pose = Pose();
            Assert.True(Find.Storyteller.raidAftermath.Watch.Post(pose.Home, RoadWatch.MinWatch));
            Assert.Null(OutlawDealings.PayRefusal(pose.Home));
            Assert.Null(OutlawDealings.PardonRefusal(pose.Home));
        }

        [Fact]
        public void A_posse_cannot_ride_after_a_band_that_is_gone()
        {
            ChoicePose pose = Pose();
            (Quest quest, _) = Posse(pose);
            Assert.Null(QuestAcceptRefusal.For(quest));
            Boldness.Notify_CameAtTown();
            Assert.Equal(OutlawPosseRefusal.NoBand, QuestAcceptRefusal.For(quest));
        }

        [Fact]
        public void A_posse_may_still_ride_after_a_band_the_town_has_paid()
        {
            ChoicePose pose = Pose();
            (Quest quest, _) = Posse(pose);
            OutlawDealings.Pay(pose.Home);
            Assert.Null(QuestAcceptRefusal.For(quest));
        }
    }
}
