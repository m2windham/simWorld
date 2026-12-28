using System.Collections.Generic;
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
    /// The band the player is shown is the band that would come (<see cref="OutlawDealings.Band"/>): grown by being left
    /// loose, but held to a fifth of the civilization's people exactly as the raid holds the band it sends
    /// (<see cref="OutlawBand.HoldToBand(List{Pawn}, IIncidentTarget, float)"/>). Dec 28 review: a town of twenty was quoted
    /// a toll, a watch and an attack for a band of twelve while its robbery letters said four.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawBandReckonedTests : ContentTestBase
    {
        public OutlawBandReckonedTests(CoreContentFixture content) : base(content)
        {
        }

        private static OutlawBoldness Boldness => Find.Storyteller.raidAftermath.Outlaws;

        private static ChoicePose Pose()
        {
            ChoicePose pose = ChoicePose.New("7");
            pose.Home.AddStore(DefDatabase<ThingDef>.GetNamed("MealSimple"), 2000);
            pose.Home.AddStore(EconomyThingDefOf.Silver!, 100000);
            return pose;
        }

        [Fact]
        public void A_small_towns_band_is_reckoned_at_what_would_really_come_against_it()
        {
            ChoicePose pose = Pose();
            for (int i = 0; i < 6; i++) Boldness.Notify_Robbed(12, pose.Home.tile);
            int people = pose.Civ.PlayerPawnsForStoryteller.Count(p => !p.Dead);
            Assert.True(Boldness.BandNow > OutlawBand.BandCap(people, Boldness.Factor), "the pose does not test the cap");

            // What the raid would send: a squad of the grown band, held the raid's own way.
            var squad = new List<Pawn>();
            for (int i = 0; i < Boldness.BandNow; i++) squad.Add(NewHuman("Outlaw" + i));
            OutlawBand.HoldToBand(squad, pose.Civ, Boldness.Factor);
            Assert.Equal(squad.Count, OutlawDealings.Band());

            OutlawBandView v = GodViewSnapshot.Capture().Outlaws!;
            Assert.Equal(squad.Count, v.Band);
            Assert.Equal(OutlawDealings.Band() * OutlawDealings.TollSilverPerOutlaw, OutlawDealings.Toll());
            Assert.Equal(RoadWatch.SizeFor(squad.Count), v.WatchNeeded);
            Assert.Equal(!OutlawRoads.KeepToTheRoads(pose.Home, squad.Count), v.AttacksTown);
            Assert.Contains("A band of about " + squad.Count + " outlaws", v.Line);
        }

        [Fact]
        public void A_town_that_grows_lets_the_band_grow_with_it()
        {
            ChoicePose pose = Pose();
            for (int i = 0; i < 6; i++) Boldness.Notify_Robbed(12, pose.Home.tile);
            int small = OutlawDealings.Band();
            for (int i = 0; i < 80; i++) pose.Home.AddCitizen(NewHuman("Townsman" + i));
            int big = OutlawDealings.Band();
            Assert.True(big > small, "the band did not grow with the town: " + small + " then " + big);
            Assert.True(big <= Boldness.BandNow);
        }

        [Fact]
        public void No_band_loose_reckons_none()
        {
            Pose();
            Assert.Equal(0, OutlawDealings.Band());
            Assert.Equal(0, OutlawDealings.Toll());
        }
    }
}
