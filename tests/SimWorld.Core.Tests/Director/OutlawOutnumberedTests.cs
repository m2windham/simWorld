using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A handful of outlaws does not storm a town that outnumbers it two to one (<see cref="OutlawRoads.OutnumberedBy"/>).
    /// At the old four to one, a town of twenty met a fresh band of four walking in against a dozen fighters; robber
    /// gangs that tried that against a roused town were shot to pieces. A fresh band robs the roads instead, and a band
    /// big enough to have a chance still comes. Expectations read the constants the code uses.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawOutnumberedTests : ContentTestBase
    {
        public OutlawOutnumberedTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static IncidentWorker_RaidEnemy Worker => (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

        private ChoicePose Town(int people)
        {
            ChoicePose pose = ChoicePose.New("1");
            List<Pawn> living = pose.Home.Citizens.Where(p => !p.Dead).ToList();
            for (int i = people; i < living.Count; i++) pose.Home.RemoveCitizen(living[i], Departure.Left);
            while (OutlawNightTheft.People(pose.Home) < people) pose.Home.AddCitizen(NewHuman("Townsman" + OutlawNightTheft.People(pose.Home)));
            pose.Home.AddStore(Meal, 600);
            pose.Home.AddStore(EconomyThingDefOf.Silver!, 500);
            Assert.Equal(people, OutlawNightTheft.People(pose.Home));
            return pose;
        }

        [Fact]
        public void A_band_keeps_to_the_roads_exactly_when_outnumbered_two_to_one()
        {
            ChoicePose pose = Town(20);
            int fighters = PunitiveStrike.AbleFighters(pose.Home).Count;
            int most = (int)System.Math.Floor(fighters / OutlawRoads.OutnumberedBy);

            Assert.True(OutlawRoads.KeepToTheRoads(pose.Home, most));
            Assert.False(OutlawRoads.KeepToTheRoads(pose.Home, most + 1));
            Assert.True(OutlawNightTheft.AttacksTown(pose.Home, most + 1), "a band with a fighting chance still comes at the town");
        }

        [Fact]
        public void A_fresh_band_does_not_storm_a_town_of_fifteen_to_twenty_four_that_outnumbers_it()
        {
            int checkedTowns = 0;
            for (int people = OutlawNightTheft.SmallTownBelow; people <= 24; people++)
            {
                ChoicePose pose = Town(people);
                int band = OutlawBand.BandCap(people);
                int fighters = PunitiveStrike.AbleFighters(pose.Home).Count;
                if (fighters < OutlawRoads.OutnumberedBy * band) continue;
                checkedTowns++;
                Assert.False(OutlawNightTheft.AttacksTown(pose.Home, band),
                    $"a band of {band} attacked a town of {people} with {fighters} fighters");
            }
            Assert.True(checkedTowns > 0, "no town of fifteen to twenty-four outnumbered its fresh band two to one");
        }

        [Fact]
        public void A_town_of_twenty_is_robbed_on_the_road_not_attacked()
        {
            ChoicePose pose = Town(20);
            Assert.True(PunitiveStrike.AbleFighters(pose.Home).Count >= OutlawRoads.OutnumberedBy * OutlawBand.BandCap(20),
                "the pose should outnumber a fresh band two to one");
            int earliest = (int)((OutlawBand.EarliestDay + 1f) * GenDate.TicksPerDay);
            if (Find.TickManager.TicksGame < earliest) Find.TickManager.DebugSetTicksGame(earliest);
            pose.IntoRaidingSeason();
            Find.LetterStack = new LetterStack();

            bool came = false;
            for (int i = 0; i < 60 && !came; i++)
            {
                came = Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 300f }) && Worker.LastOutlaws;
                if (!came) Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + GenDate.TicksPerDay / 4);
            }
            Assert.True(came, "no outlaws came to the town of twenty in 60 tries");

            Assert.NotNull(Worker.LastRoadRobbery);
            Assert.Null(Worker.LastRaidPawns);
            Assert.Null(Worker.LastWarned);
            Assert.Null(Worker.LastRaidOutcome);
            Assert.Null(Worker.LastNightTheft);
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label == "Outlaws on the road");
        }
    }
}
