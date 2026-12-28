using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The road watch stands down once the band it faced is gone (<see cref="RoadWatch.StandDownWhy"/>): broken, spent on
    /// the town, or paid to keep off the roads. Dec 28 review: the watch only ever ended when too few were fit, so it kept
    /// fighters off work and fed from the stores long after there was nothing on the roads to guard against.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RoadWatchStandDownTests : ContentTestBase
    {
        public RoadWatchStandDownTests(CoreContentFixture content) : base(content)
        {
        }

        private static RoadWatch Watch => Find.Storyteller.raidAftermath.Watch;

        private static OutlawBoldness Boldness => Find.Storyteller.raidAftermath.Outlaws;

        private static ChoicePose Posted()
        {
            ChoicePose pose = ChoicePose.New("7");
            pose.Home.AddStore(DefDatabase<ThingDef>.GetNamed("MealSimple"), 2000);
            Boldness.Notify_Robbed(6, pose.Home.tile);
            Assert.True(Watch.Post(pose.Home, RoadWatch.SizeFor(OutlawDealings.Band())));
            Assert.True(Watch.FacedBand);
            return pose;
        }

        private static void TickADay()
        {
            int now = Find.TickManager.TicksGame + GenDate.TicksPerDay;
            Find.TickManager.DebugSetTicksGame(now);
            Watch.WatchTick(now);
        }

        private static void AssertStoodDown(ChoicePose pose, Pawn[] watchmen, string why)
        {
            Assert.False(Watch.Posted);
            Assert.All(watchmen, p => Assert.False(p.Suspended, p.Label + " was left on the roads"));
            global::SimWorld.Letters.Letter letter = Find.LetterStack.LettersListForReading.Last(l => l.label == "Road watch ended");
            Assert.Contains(why, letter.text);
        }

        private static Pawn[] Out(ChoicePose pose) =>
            pose.Home.Citizens.Where(p => Watch.WatchmenNames.Contains(p.Label)).ToArray();

        [Fact]
        public void A_band_broken_by_a_posse_sends_the_watch_home()
        {
            ChoicePose pose = Posted();
            Pawn[] out_ = Out(pose);
            TickADay();
            Assert.True(Watch.Posted, "the watch came home with the band still loose");
            Boldness.Notify_PosseBack(broke: true, beatenOff: false);
            TickADay();
            AssertStoodDown(pose, out_, "no outlaw band is loose");
        }

        [Fact]
        public void A_band_that_spent_itself_on_the_town_sends_the_watch_home()
        {
            ChoicePose pose = Posted();
            Pawn[] out_ = Out(pose);
            Boldness.Notify_CameAtTown();
            TickADay();
            AssertStoodDown(pose, out_, "no outlaw band is loose");
        }

        [Fact]
        public void A_band_paid_to_keep_off_the_roads_sends_the_watch_home()
        {
            ChoicePose pose = Posted();
            Pawn[] out_ = Out(pose);
            Boldness.Notify_Paid(Find.TickManager.TicksGame + OutlawDealings.QuietDays * GenDate.TicksPerDay);
            TickADay();
            AssertStoodDown(pose, out_, "paid to keep off the roads");
        }

        [Fact]
        public void A_pardon_that_leaves_a_band_loose_keeps_the_watch_out()
        {
            ChoicePose pose = Posted();
            int band = OutlawDealings.Band();
            Assert.True(band - 1 >= OutlawBand.MinBand, "the pose does not leave a band after one taker");
            Assert.False(Boldness.Notify_Pardon(Find.TickManager.TicksGame, band, 1, 0));
            Assert.True(Boldness.BandLoose);
            for (int i = 0; i < RoadWatch.ShiftDays * 2; i++) TickADay();
            Assert.True(Watch.Posted);
        }

        [Fact]
        public void A_watch_posted_before_any_band_is_kept_until_a_band_comes_and_goes()
        {
            ChoicePose pose = ChoicePose.New("7");
            pose.Home.AddStore(DefDatabase<ThingDef>.GetNamed("MealSimple"), 2000);
            Assert.True(Watch.Post(pose.Home, RoadWatch.MinWatch));
            Assert.False(Watch.FacedBand);
            for (int i = 0; i < RoadWatch.ShiftDays * 2; i++) TickADay();
            Assert.True(Watch.Posted, "a precaution the town chose was called off with no band ever seen");

            Boldness.Notify_Robbed(4, pose.Home.tile);
            TickADay();
            Assert.True(Watch.FacedBand);
            Pawn[] out_ = Out(pose);
            Boldness.Notify_PosseBack(broke: true, beatenOff: false);
            TickADay();
            AssertStoodDown(pose, out_, "no outlaw band is loose");
        }

        [Fact]
        public void What_the_watch_has_faced_survives_a_save()
        {
            Posted();
            string xml = Scribe.SaveToString(Find.Storyteller.raidAftermath, "root");
            RaidAftermath loaded = Scribe.Load<RaidAftermath>(xml, "root", out System.Collections.Generic.IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.True(loaded.Watch.FacedBand);
        }
    }
}
