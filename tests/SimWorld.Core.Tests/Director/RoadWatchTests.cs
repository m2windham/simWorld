using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A watch on the roads against the outlaws (<see cref="RoadWatch"/>): a real labour cost while posted, fewer
    /// robberies and a band that does not grow. Expectations read the constants the code uses and assert behaviour.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RoadWatchTests : ContentTestBase
    {
        public RoadWatchTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static RoadWatch Watch => Find.Storyteller.raidAftermath.Watch;

        private static OutlawBoldness Boldness => Find.Storyteller.raidAftermath.Outlaws;

        private static ChoicePose Pose()
        {
            ChoicePose pose = ChoicePose.New("7");
            pose.Home.AddStore(Meal, 2000);
            return pose;
        }

        [Fact]
        public void The_watch_is_about_half_the_band_within_its_bounds_and_more_watchmen_turn_back_more()
        {
            Assert.Equal(RoadWatch.MinWatch, RoadWatch.SizeFor(0));
            Assert.Equal(RoadWatch.MinWatch, RoadWatch.SizeFor(1));
            Assert.Equal(3, RoadWatch.SizeFor(6));
            Assert.Equal(RoadWatch.MaxWatch, RoadWatch.SizeFor(60));
            Assert.True(RoadWatch.TurnBackChance(4, 8) > RoadWatch.TurnBackChance(2, 8));
            Assert.True(RoadWatch.TurnBackChance(3, 6) > RoadWatch.TurnBackChance(3, 12));
            Assert.True(RoadWatch.TurnBackChance(100, 1) <= RoadWatch.MaxTurnBack);
            Assert.Equal(0f, RoadWatch.TurnBackChance(0, 6));
        }

        [Fact]
        public void Posting_takes_the_watchmen_off_work_and_feeds_them_from_the_stores_and_ending_brings_them_back()
        {
            ChoicePose pose = Pose();
            Boldness.Notify_Robbed(6, pose.Home.tile);
            int needed = RoadWatch.SizeFor(OutlawDealings.Band());
            int meals = pose.Home.StoreCountOf(Meal);
            int fitBefore = RoadWatch.Fit(pose.Home).Count;

            GodCommandResult r = GodCommands.PostRoadWatch(pose.Home.tile);
            Assert.Equal(GodCommandOutcome.Done, r.Outcome);
            Assert.True(Watch.Posted);
            Assert.Equal(needed, Watch.Watchmen);
            Pawn[] out_ = pose.Home.Citizens.Where(p => Watch.WatchmenNames.Contains(p.Label)).ToArray();
            Assert.Equal(needed, out_.Length);
            Assert.All(out_, p => Assert.True(p.Suspended && !p.Spawned, p.Label + " is still at work"));
            Assert.Equal(fitBefore - needed, RoadWatch.Fit(pose.Home).Count);
            Assert.True(pose.Home.StoreCountOf(Meal) < meals, "the watch went out without food from the stores");

            Assert.Equal(GodCommandOutcome.NoChange, GodCommands.PostRoadWatch(pose.Home.tile).Outcome);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.EndRoadWatch(pose.Home.tile).Outcome);
            Assert.False(Watch.Posted);
            Assert.All(out_, p => Assert.False(p.Suspended, p.Label + " never came home"));
            Assert.Equal(fitBefore, RoadWatch.Fit(pose.Home).Count);
            Assert.Equal(GodCommandOutcome.NoChange, GodCommands.EndRoadWatch(pose.Home.tile).Outcome);
        }

        [Fact]
        public void A_town_with_too_few_fit_is_told_how_few()
        {
            ChoicePose pose = Pose();
            int fit = RoadWatch.Fit(pose.Home).Count;
            string? why = Watch.PostRefusal(pose.Home, fit + 1);
            Assert.Equal("Only " + fit + " in " + pose.Home.name + " are fit to keep watch on the roads; the watch needs "
                + (fit + 1) + ".", why);
            Assert.False(Watch.Post(pose.Home, fit + 1));
            Assert.False(Watch.Posted);
        }

        [Fact]
        public void The_watch_turns_back_bands_about_as_often_as_its_chance_and_a_turned_back_band_does_not_grow()
        {
            ChoicePose pose = Pose();
            Boldness.Notify_Robbed(8, pose.Home.tile);
            Boldness.Notify_Robbed(8, pose.Home.tile);
            Assert.True(Watch.Post(pose.Home, RoadWatch.SizeFor(8)));
            float chance = RoadWatch.TurnBackChance(Watch.Watchmen, 8);
            int turned = 0;
            const int tries = 400;
            int start = Find.TickManager.TicksGame;
            for (int i = 0; i < tries; i++)
            {
                Find.TickManager.DebugSetTicksGame(start + i * 7);
                if (Watch.TryTurnBack(pose.Home, 8)) turned++;
            }
            float share = turned / (float)tries;
            Assert.InRange(share, chance - 0.1f, chance + 0.1f);
            Assert.Equal(turned, Watch.TimesTurnedBack);
            Assert.Equal(tries - turned, Watch.TimesSlipped);
            Assert.Equal(0, Boldness.LooseTurns);
        }

        [Fact]
        public void Without_a_watch_nothing_is_turned_back()
        {
            ChoicePose pose = Pose();
            for (int i = 0; i < 50; i++)
            {
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 1);
                Assert.False(Watch.TryTurnBack(pose.Home, 4));
            }
        }

        [Fact]
        public void Shifts_change_and_the_watch_goes_round_the_town()
        {
            ChoicePose pose = Pose();
            Assert.True(Watch.Post(pose.Home, RoadWatch.MinWatch));
            string[] first = Watch.WatchmenNames.ToArray();
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + RoadWatch.ShiftDays * GenDate.TicksPerDay);
            Watch.WatchTick(Find.TickManager.TicksGame);
            Assert.True(Watch.Posted);
            Assert.Equal(RoadWatch.MinWatch, Watch.Watchmen);
            Assert.NotEqual(first, Watch.WatchmenNames.ToArray());
            Assert.All(pose.Home.Citizens.Where(p => first.Contains(p.Label) && !Watch.WatchmenNames.Contains(p.Label)),
                p => Assert.False(p.Suspended));
        }

        [Fact]
        public void The_watch_counts_with_the_fighters_a_band_weighs_before_it_comes_at_the_town()
        {
            ChoicePose pose = Pose();
            int fighters = PunitiveStrike.AbleFighters(pose.Home).Count;
            int band = (int)System.Math.Ceiling(fighters / OutlawRoads.OutnumberedBy);
            bool before = OutlawRoads.KeepToTheRoads(pose.Home, band);
            Assert.True(Watch.Post(pose.Home, RoadWatch.MinWatch));
            Assert.Equal(before, OutlawRoads.KeepToTheRoads(pose.Home, band));
        }

        [Fact]
        public void The_view_offers_the_watch_beside_paying_and_pardoning_and_shows_it_while_posted()
        {
            ChoicePose pose = Pose();
            Boldness.Notify_Robbed(6, pose.Home.tile);
            OutlawBandView v = GodViewSnapshot.Capture().Outlaws!;
            Assert.False(v.WatchPosted);
            Assert.True(v.CanPostWatch);
            Assert.Equal("", v.PostWatchReason);
            Assert.Equal(RoadWatch.SizeFor(OutlawDealings.Band()), v.WatchNeeded);
            Assert.False(v.CanEndWatch);
            Assert.Contains("Watch the roads", v.PostWatchLabel);

            GodCommands.PostRoadWatch(pose.Home.tile);
            v = GodViewSnapshot.Capture().Outlaws!;
            Assert.True(v.WatchPosted);
            Assert.Equal(RoadWatch.SizeFor(OutlawDealings.Band()), v.Watchmen);
            Assert.False(v.CanPostWatch);
            Assert.Equal(GodCommands.PostRoadWatch(pose.Home.tile).Reason, v.PostWatchReason);
            Assert.True(v.CanEndWatch);
        }

        [Fact]
        public void A_watch_posted_with_no_band_loose_still_shows()
        {
            ChoicePose pose = Pose();
            Assert.Null(GodViewSnapshot.Capture().Outlaws);
            GodCommands.PostRoadWatch(pose.Home.tile);
            OutlawBandView? v = GodViewSnapshot.Capture().Outlaws;
            Assert.NotNull(v);
            Assert.True(v!.WatchPosted);
            Assert.Equal(0, v.Band);
        }

        [Fact]
        public void The_watch_survives_a_save()
        {
            ChoicePose pose = Pose();
            Assert.True(Watch.Post(pose.Home, 3));
            string xml = Scribe.SaveToString(Find.Storyteller.raidAftermath, "root");
            RaidAftermath loaded = Scribe.Load<RaidAftermath>(xml, "root", out System.Collections.Generic.IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.True(loaded.Watch.Posted);
            Assert.Equal(pose.Home.tile, loaded.Watch.TownTile);
            Assert.Equal(Watch.WatchmenNames.ToArray(), loaded.Watch.WatchmenNames.ToArray());
            Assert.Equal(Watch.PostedTick, loaded.Watch.PostedTick);
        }
    }
}
