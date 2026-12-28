using System;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Who takes a pardon (<see cref="OutlawDealings.ExpectedTakers"/>, <see cref="OutlawDealings.DrawTakers"/>): a town
    /// with the food towns actually keep tempts some of a small band, nobody knows beforehand exactly how many, and those
    /// who settle are made like the town's own people. Dec 28 review: no pardon was ever taken in a run.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawPardonTakersTests : ContentTestBase
    {
        public OutlawPardonTakersTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static OutlawBoldness Boldness => Find.Storyteller.raidAftermath.Outlaws;

        /// <summary>A town stocked until its stores would feed its people and the band for <paramref name="days"/> days.</summary>
        private static ChoicePose Stocked(float days, int band)
        {
            ChoicePose pose = ChoicePose.New("7");
            for (int i = 0; i < 400 && TownIntake.DaysPutBy(pose.Home, band) < days; i++) pose.Home.AddStore(Meal, 10);
            Assert.True(TownIntake.DaysPutBy(pose.Home, band) >= days, "could not stock the town");
            return pose;
        }

        [Fact]
        public void A_town_with_a_season_put_by_tempts_at_least_one_of_a_fresh_small_band()
        {
            ChoicePose pose = Stocked(OutlawDealings.PlentyDays, OutlawBand.MinBand);
            Boldness.Notify_Robbed(OutlawBand.MinBand, pose.Home.tile);
            Assert.True(OutlawDealings.PardonTakers(pose.Home) >= 1);
            Assert.True(OutlawDealings.ExpectedTakers(pose.Home) >= 1f);
            OutlawBandView v = GodViewSnapshot.Capture().Outlaws!;
            Assert.DoesNotContain("none would take it", v.PardonLabel);
        }

        [Fact]
        public void Plenty_is_a_larder_towns_keep_not_one_none_ever_holds()
        {
            // A town's own "well stocked" mark is a few days; plenty to an outlaw is a season, well short of a year.
            Assert.True(OutlawDealings.PlentyDays > SimWorld.AI.HuntingTuning.DaysOfFoodWanted);
            Assert.True(OutlawDealings.PlentyDays < GenDate.DaysPerYear);
            // A town with ten days put by, typical of a run, tempts a band of six that has robbed once by more than one.
            Assert.True(OutlawDealings.TakersShare(10f, 1) * 6 >= 1.5f, "a band of six offered a pardon by a town of ten days' food yields under two");
        }

        [Fact]
        public void A_hungry_town_or_a_band_doing_well_still_tempts_nobody()
        {
            ChoicePose pose = ChoicePose.New("7");
            for (int i = 0; i < 8; i++) Boldness.Notify_Robbed(6, pose.Home.tile);
            Assert.Equal(0f, OutlawDealings.ExpectedTakers(pose.Home));
            Assert.Equal(0, OutlawDealings.PardonTakers(pose.Home));
            OutlawBandView v = GodViewSnapshot.Capture().Outlaws!;
            Assert.Contains("none would take it", v.PardonLabel);
            Assert.Equal(0, OutlawDealings.Pardon(pose.Home).Takers);
        }

        [Fact]
        public void Who_comes_in_is_drawn_around_the_guess_and_averages_to_it()
        {
            const float expected = 1.4f;
            int sum = 0;
            const int tries = 2000;
            for (int i = 0; i < tries; i++)
            {
                int n = OutlawDealings.DrawTakers(expected, 5, new RandomStream(1000 + i));
                Assert.InRange(n, 1, 2);
                sum += n;
            }
            Assert.InRange(sum / (float)tries, expected - 0.06f, expected + 0.06f);
            Assert.Equal(0, OutlawDealings.DrawTakers(0f, 5, new RandomStream(1)));
            Assert.Equal(3, OutlawDealings.DrawTakers(9f, 3, new RandomStream(1)));
            Assert.Equal(2, OutlawDealings.DrawTakers(2f, 5, new RandomStream(1)));
        }

        [Fact]
        public void A_pardon_is_a_gamble_a_small_band_may_laugh_at()
        {
            // An even chance of one man from a band of three: across many offers some come in and some are laughed at.
            int none = 0;
            int some = 0;
            for (int i = 0; i < 200; i++)
            {
                if (OutlawDealings.DrawTakers(0.5f, OutlawBand.MinBand, new RandomStream(77 + i)) == 0) none++;
                else some++;
            }
            Assert.True(none > 0 && some > 0, "no gamble: " + none + " laughed, " + some + " took it");
        }

        [Fact]
        public void Pardoned_settlers_are_made_like_the_towns_own_people()
        {
            ChoicePose pose = Stocked(OutlawDealings.PlentyDays * 2f, 6);
            Boldness.Notify_Robbed(6, pose.Home.tile);
            int[] before = pose.Home.Citizens.Select(p => p.thingIDNumber).ToArray();
            PawnKindDef? kind = pose.Home.Citizens.First(p => !p.Dead).kindDef;
            // The draw may laugh at the first offer; offer again, a pardon's gap apart, until somebody comes in.
            for (int i = 0; i < 20 && pose.Home.Citizens.Count == before.Length; i++)
            {
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (OutlawDealings.PardonGapDays + 1) * GenDate.TicksPerDay);
                if (!Boldness.BandLoose) Boldness.Notify_Robbed(6, pose.Home.tile);
                OutlawDealings.Pardon(pose.Home);
            }
            Pawn[] settlers = pose.Home.Citizens.Where(p => Array.IndexOf(before, p.thingIDNumber) < 0).ToArray();
            Assert.NotEmpty(settlers);
            Assert.All(settlers, p =>
            {
                Assert.Same(kind, p.kindDef);
                Assert.Same(pose.Home.faction, p.Faction);
            });
        }
    }
}
