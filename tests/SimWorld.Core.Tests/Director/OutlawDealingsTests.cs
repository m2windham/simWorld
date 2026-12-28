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
    /// Dealing with outlaws short of a posse (<see cref="OutlawDealings"/>): pay them off, or offer a pardon. Each has
    /// a cost the player feels, and the band answers as a real band would. Expectations read the constants the code
    /// uses and assert behaviour, not tuned literals.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawDealingsTests : ContentTestBase
    {
        public OutlawDealingsTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static ThingDef Silver => EconomyThingDefOf.Silver!;

        private static OutlawBoldness Boldness => Find.Storyteller.raidAftermath.Outlaws;

        private static ChoicePose Pose(int meals, int silver)
        {
            ChoicePose pose = ChoicePose.New("7");
            if (meals > 0) pose.Home.AddStore(Meal, meals);
            if (silver > 0) pose.Home.AddStore(Silver, silver);
            return pose;
        }

        private static int Days(int n) => n * GenDate.TicksPerDay;

        [Fact]
        public void Nothing_can_be_done_about_a_band_that_is_not_there()
        {
            ChoicePose pose = Pose(2000, 5000);
            Assert.Equal("No outlaw band is robbing the roads.", OutlawDealings.PayRefusal(pose.Home));
            Assert.Equal("No outlaw band is robbing the roads.", OutlawDealings.PardonRefusal(pose.Home));
            Assert.Equal(GodCommandOutcome.Refused, GodCommands.PayOutlaws(pose.Home.tile).Outcome);
            Assert.Null(GodViewSnapshot.Capture().Outlaws);
        }

        [Fact]
        public void The_toll_grows_with_the_band_and_with_every_toll_already_paid()
        {
            ChoicePose pose = Pose(2000, 100000);
            // A town big enough that a fifth of it does not hold the band at six (OutlawDealings.Band).
            for (int i = 0; i < 40; i++) pose.Home.AddCitizen(NewHuman("Townsman" + i));
            Boldness.Notify_Robbed(6, pose.Home.tile);
            int small = OutlawDealings.Toll();
            Assert.Equal(OutlawDealings.Band() * OutlawDealings.TollSilverPerOutlaw, small);
            Boldness.Notify_Robbed(6, pose.Home.tile);
            Boldness.Notify_Robbed(6, pose.Home.tile);
            int grown = OutlawDealings.Toll();
            Assert.True(grown > small, "a grown band asks no more: " + small + " then " + grown);

            int beforePaying = OutlawDealings.Toll();
            OutlawDealings.Pay(pose.Home);
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + Days(OutlawDealings.QuietDays + 1));
            Assert.True(OutlawDealings.Toll() > beforePaying, "paying did not raise the next toll");
            Assert.Equal(1, Boldness.TimesPaid);
        }

        [Fact]
        public void A_town_short_of_silver_and_food_is_told_how_short()
        {
            // No food to pay the rest in (OutlawTollInKind): refused, with both shortfalls named.
            ChoicePose pose = Pose(0, 10);
            Boldness.Notify_Robbed(6, pose.Home.tile);
            string? why = OutlawDealings.PayRefusal(pose.Home);
            Assert.NotNull(why);
            Assert.StartsWith(pose.Home.name + " has 10 silver and no food to spare. The band wants " + OutlawDealings.Toll() + " silver", why);
            GodCommandResult r = GodCommands.PayOutlaws(pose.Home.tile);
            Assert.Equal(GodCommandOutcome.Refused, r.Outcome);
            Assert.Equal(why, r.Reason);
            Assert.Equal(10, pose.Home.StoreCountOf(Silver));
        }

        [Fact]
        public void Paying_costs_the_silver_buys_quiet_roads_and_the_band_comes_back_bigger()
        {
            ChoicePose pose = Pose(2000, 5000);
            Boldness.Notify_Robbed(6, pose.Home.tile);
            int toll = OutlawDealings.Toll();
            float factorBefore = Boldness.Factor;
            int start = Find.TickManager.TicksGame;

            GodCommandResult r = GodCommands.PayOutlaws(pose.Home.tile);
            Assert.Equal(GodCommandOutcome.Done, r.Outcome);
            Assert.Equal(5000 - toll, pose.Home.StoreCountOf(Silver));
            Assert.True(OutlawRoads.Cleared(start + Days(OutlawDealings.QuietDays - 1)));
            Assert.False(OutlawRoads.Cleared(start + Days(OutlawDealings.QuietDays + 1)));
            Assert.True(Boldness.Factor > factorBefore, "a paid band did not grow");
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label == "Outlaws paid off");

            // While paid, neither choice is open, and both say why.
            Assert.StartsWith("The roads are already quiet for", OutlawDealings.PayRefusal(pose.Home));
            Assert.StartsWith("The roads are already quiet for", OutlawDealings.PardonRefusal(pose.Home));
        }

        [Fact]
        public void More_take_a_pardon_from_a_well_fed_town_and_fewer_from_a_band_doing_well()
        {
            Assert.True(OutlawDealings.TakersShare(OutlawDealings.PlentyDays, 0) > OutlawDealings.TakersShare(5f, 0));
            Assert.True(OutlawDealings.TakersShare(OutlawDealings.PlentyDays, 0) > OutlawDealings.TakersShare(OutlawDealings.PlentyDays, 4));
            Assert.Equal(0f, OutlawDealings.TakersShare(0f, 10));
            Assert.True(OutlawDealings.TakersShare(float.PositiveInfinity, 0) <= OutlawDealings.PardonMaxShare);

            ChoicePose fed = Pose(20000, 0);
            Boldness.Notify_Robbed(10, fed.Home.tile);
            int fedTakers = OutlawDealings.PardonTakers(fed.Home);
            ChoicePose bare = Pose(0, 0);
            int bareTakers = OutlawDealings.PardonTakers(bare.Home);
            Assert.True(fedTakers > bareTakers, "food made no difference: " + fedTakers + " vs " + bareTakers);
        }

        [Fact]
        public void A_pardon_settles_some_in_the_town_shrinks_the_band_and_cannot_be_offered_again_at_once()
        {
            ChoicePose pose = Pose(20000, 0);
            Boldness.Notify_Robbed(10, pose.Home.tile);
            Boldness.Notify_Robbed(12, pose.Home.tile);
            int band = OutlawDealings.Band();
            float expected = OutlawDealings.ExpectedTakers(pose.Home);
            Assert.True(expected >= 1f, "a well-fed town tempted fewer than one: " + expected);
            int people = pose.Home.TotalPopulation;

            GodCommandResult r = GodCommands.PardonOutlaws(pose.Home.tile);
            Assert.Equal(GodCommandOutcome.Done, r.Outcome);
            // Who comes in is drawn around the guess: the whole men of it, or one more.
            int least = (int)System.Math.Floor(expected);
            int most = (int)System.Math.Ceiling(expected);
            Assert.InRange(pose.Home.TotalPopulation - people, (least + 1) / 2, (most + 1) / 2);
            Assert.True(OutlawDealings.Band() < band || !Boldness.BandLoose, "the band did not shrink: " + band + " -> " + OutlawDealings.Band());
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label == "Pardon for the outlaws");

            if (Boldness.BandLoose)
            {
                Assert.StartsWith("A pardon was offered", OutlawDealings.PardonRefusal(pose.Home));
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + Days(OutlawDealings.PardonGapDays));
                Assert.Null(OutlawDealings.PardonRefusal(pose.Home));
            }
        }

        [Fact]
        public void A_pardon_that_leaves_too_few_to_rob_breaks_the_band_and_clears_the_roads()
        {
            ChoicePose pose = Pose(20000, 0);
            Boldness.Notify_Robbed(OutlawBand.MinBand, pose.Home.tile);
            Assert.True(OutlawDealings.PardonTakers(pose.Home) >= 1);
            OutlawDealings.PardonResult r = OutlawDealings.Pardon(pose.Home);
            Assert.True(r.Broken);
            Assert.False(Boldness.BandLoose);
            Assert.Equal(1f, Boldness.Factor);
            Assert.True(OutlawRoads.Cleared(Find.TickManager.TicksGame + Days(1)));
        }

        [Fact]
        public void A_pardon_nobody_takes_is_laughed_at_and_emboldens_the_band()
        {
            ChoicePose pose = Pose(0, 0);
            Boldness.Notify_Robbed(6, pose.Home.tile);
            for (int i = 0; i < 6; i++) Boldness.Notify_Robbed(6, pose.Home.tile);
            Assert.Equal(0, OutlawDealings.PardonTakers(pose.Home));
            int turns = Boldness.LooseTurns;
            int people = pose.Home.TotalPopulation;
            OutlawDealings.PardonResult r = OutlawDealings.Pardon(pose.Home);
            Assert.Equal(0, r.Takers);
            Assert.Equal(turns + 1, Boldness.LooseTurns);
            Assert.Equal(people, pose.Home.TotalPopulation);
        }

        [Fact]
        public void The_view_offers_exactly_what_the_commands_would_do_in_their_words()
        {
            ChoicePose pose = Pose(20000, 10);
            // A town big enough that a fifth of it does not hold the band (OutlawDealings.Band).
            for (int i = 0; i < 40; i++) pose.Home.AddCitizen(NewHuman("Townsman" + i));
            Boldness.Notify_Robbed(6, pose.Home.tile);
            Boldness.Notify_Robbed(9, pose.Home.tile);
            OutlawBandView v = GodViewSnapshot.Capture().Outlaws!;
            Assert.NotNull(v);
            Assert.Equal(pose.Home.tile, v.TownTile);
            Assert.Equal(OutlawDealings.Band(), v.Band);
            Assert.Equal(6, v.FirstBand);
            Assert.Contains("It has grown from about 6", v.Line);
            // 10 silver, and food to spare for the rest (OutlawTollInKind): the view offers it, and says how it is paid.
            Assert.True(v.CanPay);
            Assert.Null(OutlawDealings.PayRefusal(pose.Home));
            Assert.Equal("", v.PayReason);
            Assert.Equal(10, v.TollSilver);
            Assert.True(v.TollFoodDays > 0);
            Assert.True(v.CanPardon);
            Assert.Equal("", v.PardonReason);
            Assert.Equal(OutlawDealings.PardonTakers(pose.Home), v.PardonTakers);
            Assert.Contains(v.TollWords, v.PayLabel);
            Assert.Contains("10 silver and about " + v.TollFoodDays.ToString(System.Globalization.CultureInfo.InvariantCulture), v.PayLabel);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.PardonOutlaws(v.TownTile).Outcome);
        }

        [Fact]
        public void The_robbery_letter_names_the_three_choices()
        {
            ChoicePose pose = Pose(2000, 500);
            OutlawRoads.Rob(pose.Home, 5);
            global::SimWorld.Letters.Letter letter = Find.LetterStack.LettersListForReading.Last(l => l.label == "Outlaws on the road");
            Assert.Contains("send a posse", letter.text);
            Assert.Contains("pay them to stay away", letter.text);
            Assert.Contains("offer them a pardon", letter.text);
            Assert.Equal(pose.Home.tile, Boldness.TownTile);
        }

        [Fact]
        public void A_town_that_is_not_ours_cannot_pay_or_pardon()
        {
            ChoicePose pose = Pose(2000, 5000);
            var (_, camp) = pose.Raiders();
            Boldness.Notify_Robbed(6, pose.Home.tile);
            Assert.Equal(GodCommandOutcome.Refused, GodCommands.PayOutlaws(camp.tile).Outcome);
            Assert.Equal(GodCommandOutcome.Refused, GodCommands.PardonOutlaws(camp.tile).Outcome);
        }

        [Fact]
        public void Dealings_survive_a_save()
        {
            var aftermath = new RaidAftermath();
            OutlawBoldness b = aftermath.Outlaws;
            b.Notify_Robbed(5, 42);
            b.Notify_Paid(9000);
            b.Notify_Pardon(100, b.BandNow, 0, 0);
            string xml = Scribe.SaveToString(aftermath, "root");
            RaidAftermath loaded = Scribe.Load<RaidAftermath>(xml, "root", out System.Collections.Generic.IReadOnlyList<string> errors);
            Assert.Empty(errors);
            OutlawBoldness back = loaded.Outlaws;
            Assert.Equal(b.LastBand, back.LastBand);
            Assert.Equal(42, back.TownTile);
            Assert.Equal(1, back.TimesPaid);
            Assert.Equal(9000, back.QuietUntilTick);
            Assert.True(back.QuietPaid);
            Assert.Equal(100, back.LastPardonTick);
            Assert.Equal(b.LooseTurns, back.LooseTurns);
            Assert.Equal(b.BandNow, back.BandNow);
            Assert.Equal(b.Factor, back.Factor);
        }
    }
}
