using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// No outlaw band under three (<see cref="OutlawBand.TopUp"/>). Two men on a road are a pair of thieves, not a band,
    /// and the pardon letter already says a band under three is too few to rob the roads; the Dec 28 playtest still saw
    /// "a band of 2 robbed the carts". The storyteller's turn is kept, as the smallest band that is a band.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawMinBandTests : ContentTestBase
    {
        public OutlawMinBandTests(CoreContentFixture content) : base(content)
        {
        }

        private static IncidentWorker_RaidEnemy Worker => (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

        private static Pawn Outlaw(Faction outlaws) =>
            global::SimWorld.Pawns.Generation.PawnGenerator.GeneratePawn(new global::SimWorld.Pawns.Generation.PawnGenerationRequest(
                DefDatabase<PawnKindDef>.GetNamed("Raider_Melee"), mustBeCapableOfViolence: true, faction: outlaws));

        [Fact]
        public void A_pair_is_topped_up_to_a_band_of_the_same_people_and_kinds()
        {
            ChoicePose.New();
            Faction outlaws = OutlawBand.GetOrMake();
            var squad = new List<Pawn> { Outlaw(outlaws), Outlaw(outlaws) };
            Assert.Equal(OutlawBand.MinBand - 2, OutlawBand.TopUp(squad, outlaws));
            Assert.Equal(OutlawBand.MinBand, squad.Count);
            Assert.All(squad, p => Assert.Same(outlaws, p.Faction));
            Assert.All(squad, p => Assert.Equal("Raider_Melee", p.kindDef!.defName));
        }

        [Fact]
        public void A_band_already_three_or_more_is_left_as_it_is()
        {
            ChoicePose.New();
            Faction outlaws = OutlawBand.GetOrMake();
            var three = new List<Pawn> { Outlaw(outlaws), Outlaw(outlaws), Outlaw(outlaws) };
            Assert.Equal(0, OutlawBand.TopUp(three, outlaws));
            Assert.Equal(3, three.Count);
            var none = new List<Pawn>();
            Assert.Equal(0, OutlawBand.TopUp(none, outlaws));
            Assert.Empty(none);
        }

        [Fact]
        public void A_poor_town_s_points_still_send_no_band_under_three()
        {
            // Points too few for a second man: the robbery is still by a band of at least three.
            ChoicePose pose = ChoicePose.New();
            pose.Home.AddStore(DefDatabase<ThingDef>.GetNamed("MealSimple"), 600);
            pose.Home.AddStore(EconomyThingDefOf.Silver!, 500);
            for (int i = 0; i < 40; i++) pose.Home.AddCitizen(NewHuman("Townsman" + i));
            int earliest = (int)((OutlawBand.EarliestDay + 1f) * GenDate.TicksPerDay);
            if (Find.TickManager.TicksGame < earliest) Find.TickManager.DebugSetTicksGame(earliest);
            pose.IntoRaidingSeason();

            int robberies = 0;
            for (int i = 0; i < 80 && robberies < 3; i++)
            {
                if (Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 1f }) && Worker.LastOutlaws
                    && Worker.LastRoadRobbery is OutlawRoads.Robbery robbery)
                {
                    Assert.True(robbery.Band >= OutlawBand.MinBand, "a band of " + robbery.Band + " robbed the carts");
                    robberies++;
                }
            }
            Assert.True(robberies > 0, "no outlaw band came in 80 tries");
        }
    }
}
