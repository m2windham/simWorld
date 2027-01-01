using System;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The outlaws' toll paid in food where the silver runs out (<see cref="OutlawTollInKind"/>). Black rent and
    /// Danegeld were paid in meal and cattle by places with no coin; the band that robs the carts for food takes food to
    /// stay off them, at the rate a robbery already sets, and never out of the town's reserve. Expectations read the
    /// constants and the reserve the code uses, not tuned literals.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawTollInKindTests : ContentTestBase
    {
        public OutlawTollInKindTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static ThingDef Silver => EconomyThingDefOf.Silver!;

        private static OutlawBoldness Boldness => Find.Storyteller.raidAftermath.Outlaws;

        private static float PersonDay => PunitiveStrike.NutritionPerHeadPerDay;

        /// <summary>A town with a band of six loose, <paramref name="silver"/> silver, and its reserve of food plus
        /// <paramref name="spareDays"/> days of one person's food over it.</summary>
        private static ChoicePose Pose(int silver, float spareDays)
        {
            ChoicePose pose = ChoicePose.New("11");
            FoundingProvisionTestUtil.TakeOut(pose.Home);
            float reserve = MetalImport.FoodReserve(pose.Home, pose.Home.InteriorMap);
            int meals = (int)Math.Ceiling((reserve + spareDays * PersonDay) / Meal.ingestible!.nutrition);
            if (meals > 0) pose.Home.AddStore(Meal, meals);
            if (silver > 0) pose.Home.AddStore(Silver, silver);
            Boldness.Notify_Robbed(6, pose.Home.tile);
            return pose;
        }

        private static float FoodHeld(ChoicePose pose) => pose.Home.StoreCountOf(Meal) * Meal.ingestible!.nutrition;

        [Fact]
        public void A_day_of_food_stands_for_what_a_robber_takes_of_each()
        {
            // One robber's silver, paid in kind, is one robber's food: a toll in kind is no cheaper than a robbery.
            Assert.Equal(OutlawRoads.SilverPerRobber / OutlawRoads.DaysOfFoodPerRobber, OutlawTollInKind.SilverPerPersonDay);
            ChoicePose pose = Pose(0, 1000f);
            OutlawTollInKind.Split split = OutlawTollInKind.SplitFor(pose.Home, OutlawRoads.SilverPerRobber);
            Assert.Equal(0, split.Silver);
            Assert.Equal((int)OutlawRoads.DaysOfFoodPerRobber, split.FoodDays);
        }

        [Fact]
        public void A_town_with_the_silver_pays_in_silver_alone()
        {
            ChoicePose pose = Pose(100000, 1000f);
            float food = FoodHeld(pose);
            OutlawTollInKind.Split split = OutlawDealings.TollSplit(pose.Home);
            Assert.Equal(OutlawDealings.Toll(), split.Silver);
            Assert.Equal(0, split.FoodDays);

            OutlawDealings.Pay(pose.Home);
            Assert.Equal(100000 - split.Toll, pose.Home.StoreCountOf(Silver));
            Assert.Equal(food, FoodHeld(pose), 3);
        }

        [Fact]
        public void A_town_short_of_silver_pays_all_it_has_and_the_rest_in_food()
        {
            ChoicePose pose = Pose(0, 1000f);
            int toll = OutlawDealings.Toll();
            Assert.True(toll > 40, "the toll is too small to split: " + toll);
            int held = toll / 2;
            pose.Home.AddStore(Silver, held);
            float foodBefore = FoodHeld(pose);
            OutlawTollInKind.Split split = OutlawDealings.TollSplit(pose.Home);
            int expectedDays = (int)Math.Ceiling((split.Toll - held) / OutlawTollInKind.SilverPerPersonDay - 1e-4f);
            Assert.Equal(held, split.Silver);
            Assert.Equal(expectedDays, split.FoodDays);
            Assert.Null(OutlawDealings.PayRefusal(pose.Home));

            // The view says what will be paid, before anything is paid.
            OutlawBandView view = GodViewSnapshot.Capture().Outlaws!;
            Assert.True(view.CanPay);
            Assert.Equal(held, view.TollSilver);
            Assert.Equal(expectedDays, view.TollFoodDays);
            string words = held + " silver and about " + expectedDays + " days of one person's food";
            Assert.StartsWith("Pay them off: " + words + ".", view.PayLabel);

            GodCommandResult r = GodCommands.PayOutlaws(pose.Home.tile);
            Assert.Equal(GodCommandOutcome.Done, r.Outcome);
            Assert.Contains(words, r.Reason);
            Assert.Equal(0, pose.Home.StoreCountOf(Silver));
            float taken = foodBefore - FoodHeld(pose);
            Assert.True(taken >= expectedDays * PersonDay - 1e-3f, "too little food taken: " + taken);
            Assert.True(taken < expectedDays * PersonDay + Meal.ingestible!.nutrition, "more than one meal over: " + taken);
            Assert.True(OutlawRoads.Cleared(Find.TickManager.TicksGame + GenDate.TicksPerDay));
            Assert.Contains(Find.LetterStack.LettersListForReading,
                l => l.label == "Outlaws paid off" && l.text.Contains(words));
        }

        [Fact]
        public void A_town_with_no_silver_pays_wholly_in_food()
        {
            ChoicePose pose = Pose(0, 2000f);
            OutlawTollInKind.Split split = OutlawDealings.TollSplit(pose.Home);
            Assert.Equal(0, split.Silver);
            Assert.True(split.FoodDays > 0);
            Assert.Equal("about " + split.FoodDays + " days of one person's food", OutlawTollInKind.Words(split));
            OutlawDealings.Pay(pose.Home);
            Assert.Equal(1, Boldness.TimesPaid);
        }

        [Fact]
        public void Paying_never_takes_the_town_below_its_reserve()
        {
            // Spare food just short of the toll's share: refused, and nothing leaves the stores.
            ChoicePose shortPose = Pose(0, 0f);
            int needDays = OutlawDealings.TollSplit(shortPose.Home).FoodDays;
            ChoicePose pose = Pose(0, needDays - 2);
            float food = FoodHeld(pose);
            string? why = OutlawDealings.PayRefusal(pose.Home);
            Assert.NotNull(why);
            Assert.Contains("days of one person's food to spare", why);
            Assert.Contains("about " + needDays + " days' worth", why);
            Assert.False(GodViewSnapshot.Capture().Outlaws!.CanPay);
            Assert.Equal(GodCommandOutcome.Refused, GodCommands.PayOutlaws(pose.Home.tile).Outcome);
            Assert.Equal(food, FoodHeld(pose), 3);

            // Enough spare: paid, and what is left is still at or over the reserve.
            ChoicePose ok = Pose(0, needDays + 1);
            OutlawDealings.Pay(ok.Home);
            Assert.True(MetalImport.SpareNutrition(ok.Home, ok.Home.InteriorMap) >= -Meal.ingestible!.nutrition,
                "the toll ate into the reserve");
        }

        [Fact]
        public void A_toll_in_kind_is_saved_with_the_band_as_any_toll_is()
        {
            ChoicePose pose = Pose(0, 2000f);
            OutlawDealings.Pay(pose.Home);
            int quiet = Boldness.QuietUntilTick;
            string xml = Scribe.SaveToString(Find.Storyteller.raidAftermath, "root");
            RaidAftermath loaded = Scribe.Load<RaidAftermath>(xml, "root", out System.Collections.Generic.IReadOnlyList<string> errors);
            Assert.Empty(errors);
            OutlawBoldness copy = loaded.Outlaws;
            Assert.Equal(1, copy.TimesPaid);
            Assert.Equal(quiet, copy.QuietUntilTick);
            Assert.True(copy.QuietPaid);
        }
    }
}
