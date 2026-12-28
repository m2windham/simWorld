using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Quiet roads draw brigands (<see cref="OutlawBand.RoadsQuiet"/>): a town no people can raid, that no raider or
    /// outlaw has come for in <see cref="OutlawBand.QuietRoadDays"/> days, meets outlaws on the next raid firing in
    /// season. The Dec 28 trader on seed 101 met nobody for 172 days on a run of missed rolls.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawQuietRoadsTests : ContentTestBase
    {
        public OutlawQuietRoadsTests(CoreContentFixture content) : base(content)
        {
        }

        private static IncidentWorker_RaidEnemy Worker => (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

        private static void ToDay(int day) => Find.TickManager.DebugSetTicksGame(day * GenDate.TicksPerDay);

        private static ChoicePose Stocked()
        {
            ChoicePose pose = ChoicePose.New("5");
            pose.Home.AddStore(DefDatabase<ThingDef>.GetNamed("MealSimple"), 600);
            pose.Home.AddStore(EconomyThingDefOf.Silver!, 500);
            return pose;
        }

        [Fact]
        public void The_roads_count_as_quiet_from_the_outlaws_first_day_until_a_raid_comes()
        {
            ChoicePose pose = Stocked();
            ToDay(OutlawBand.EarliestDay + OutlawBand.QuietRoadDays - 1);
            Assert.False(OutlawBand.RoadsQuiet(pose.Civ));
            Assert.Equal(OutlawBand.Chance, OutlawBand.ChanceNow(pose.Civ));

            ToDay(OutlawBand.EarliestDay + OutlawBand.QuietRoadDays);
            Assert.True(OutlawBand.RoadsQuiet(pose.Civ));
            Assert.Equal(1f, OutlawBand.ChanceNow(pose.Civ));

            // A raid of any kind ends the quiet, and it counts again from that day.
            pose.Civ.StoryState.Notify_IncidentFired(new FiringIncident(IncidentDefOf.RaidEnemy, null, new IncidentParms { target = pose.Civ }));
            Assert.False(OutlawBand.RoadsQuiet(pose.Civ));
            ToDay(OutlawBand.EarliestDay + 2 * OutlawBand.QuietRoadDays);
            Assert.True(OutlawBand.RoadsQuiet(pose.Civ));
        }

        [Fact]
        public void After_long_quiet_the_next_raid_in_season_is_outlaws_and_then_the_odds_return()
        {
            ChoicePose pose = Stocked();
            ToDay(OutlawBand.EarliestDay + OutlawBand.QuietRoadDays + 1);
            pose.IntoRaidingSeason();
            Assert.False(IncidentWorker_RaidEnemy.InLull(pose.Civ));
            Assert.True(OutlawBand.RoadsQuiet(pose.Civ));

            Assert.True(Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 300f }), "quiet roads brought nobody");
            Assert.True(Worker.LastOutlaws);
            Assert.False(OutlawBand.RoadsQuiet(pose.Civ));
            Assert.Equal(OutlawBand.Chance, OutlawBand.ChanceNow(pose.Civ));
        }

        [Fact]
        public void Cleared_roads_stay_clear_however_long_they_have_been_quiet()
        {
            // Paid off (or broken by a posse or a pardon): the quiet is bought, and no band comes while it lasts.
            ChoicePose pose = Stocked();
            ToDay(OutlawBand.EarliestDay + OutlawBand.QuietRoadDays + 1);
            pose.IntoRaidingSeason();
            Find.Storyteller.raidAftermath.Outlaws.Notify_Paid(Find.TickManager.TicksGame + 40 * GenDate.TicksPerDay);
            Assert.True(OutlawBand.RoadsQuiet(pose.Civ));
            for (int i = 0; i < 10; i++)
            {
                Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 300f });
                Assert.False(Worker.LastOutlaws);
            }
        }
    }
}
