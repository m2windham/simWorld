using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Backlog 46: raids came every ten days or so all game, whatever the season and however well a town fought.
    /// Two lulls now shape the cycle: winter closes the raiding season before industry (<see cref="RaidingSeason"/>),
    /// and a people that keeps beating raids off is left alone for a while (<see cref="RaidReputation"/>).
    /// </summary>
    [Collection("GlobalDefs")]
    public class RaidLullTests : ContentTestBase
    {
        private const int Day = GenDate.TicksPerDay;

        public RaidLullTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            NameUseChecker.Clear();
        }

        private static EraDef Era(string defName) => DefDatabase<EraDef>.GetNamed(defName);

        private static long AtYearPct(float pct) => (long)(pct * GenDate.TicksPerYear);

        // ---- The season ----

        [Fact]
        public void Before_industry_nobody_raids_in_the_northern_winter_and_the_rest_of_the_year_is_open()
        {
            EraDef bronze = Era("Bronze");
            Assert.True(RaidingSeason.InLull(AtYearPct(0.80f), 45f, 0f, bronze));
            Assert.True(RaidingSeason.InLull(AtYearPct(0.99f), 45f, 0f, bronze));
            Assert.False(RaidingSeason.InLull(AtYearPct(0.10f), 45f, 0f, bronze));
            Assert.False(RaidingSeason.InLull(AtYearPct(0.40f), 45f, 0f, bronze));
            Assert.False(RaidingSeason.InLull(AtYearPct(0.60f), 45f, 0f, bronze));
        }

        [Fact]
        public void The_southern_winter_falls_half_a_year_later()
        {
            EraDef medieval = Era("Medieval");
            Assert.True(RaidingSeason.InLull(AtYearPct(0.30f), -40f, 0f, medieval));
            Assert.False(RaidingSeason.InLull(AtYearPct(0.80f), -40f, 0f, medieval));
        }

        [Fact]
        public void One_quadrum_in_four_is_closed_wherever_the_seat_is()
        {
            foreach (float latitude in new[] { 2f, -3f, 30f, -55f, 75f, -80f })
            {
                int closed = 0;
                for (int day = 0; day < GenDate.DaysPerYear; day++)
                {
                    if (RaidingSeason.InLull((long)day * Day + Day / 2, latitude, 0f, Era("Agrarian"))) closed++;
                }
                Assert.Equal(GenDate.DaysPerQuadrum, closed);
            }
        }

        [Fact]
        public void From_industry_on_there_is_no_raiding_season()
        {
            Assert.True(RaidingSeason.InLull(AtYearPct(0.85f), 45f, 0f, Era("Medieval")));
            foreach (string era in new[] { "Industrial", "Information", "Exotic" })
                Assert.False(RaidingSeason.InLull(AtYearPct(0.85f), 45f, 0f, Era(era)));
        }

        [Fact]
        public void The_player_is_told_once_when_the_season_closes_and_once_when_it_opens()
        {
            var season = new RaidingSeason();
            int Letters(string label) => Find.LetterStack.LettersListForReading.Count(l => l.label == label);

            season.SeasonTick(false);
            season.SeasonTick(false);
            Assert.Equal(0, Letters("Winter closes the roads"));
            Assert.Equal(0, Letters("The raiding season opens"));

            season.SeasonTick(true);
            season.SeasonTick(true);
            Assert.Equal(1, Letters("Winter closes the roads"));

            season.SeasonTick(false);
            season.SeasonTick(false);
            Assert.Equal(1, Letters("The raiding season opens"));

            // Saved mid-winter, it does not announce the same winter twice.
            season.SeasonTick(true);
            RaidingSeason read = Scribe.Load<RaidingSeason>(Scribe.SaveToString(season, "season"), "season");
            read.SeasonTick(true);
            Assert.Equal(2, Letters("Winter closes the roads"));
        }

        [Fact]
        public void A_world_s_winter_stops_an_ordinary_raid_and_a_promised_one_still_comes()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "raid-season", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "RaidSeason", 2, soloStart: true);
            Find.World = world;
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i =>
                !world.grid.Tiles[i].WaterCovered && System.Math.Abs(world.grid.LongLatOf(i).latitude) > 15);
            Faction ours = world.factions.First();
            Settlement town = SettlementFounder.Found(world, tile, ours, 20, new RandomStream(77), "Wintermere");
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { town });
            var rough = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");
            IncidentWorker worker = IncidentDefOf.RaidEnemy.Worker;
            IncidentParms Parms(bool forced) => new IncidentParms { target = target, points = 300f, faction = rough, forced = forced };

            int winterDay = Enumerable.Range(0, GenDate.DaysPerYear).First(d =>
            {
                Find.TickManager.DebugSetTicksGame(d * Day + Day / 2);
                return RaidingSeason.InLull(target);
            });
            int summerDay = (winterDay + GenDate.DaysPerYear / 2) % GenDate.DaysPerYear;

            Find.TickManager.DebugSetTicksGame(GenDate.TicksPerYear + winterDay * Day + Day / 2);
            Assert.False(worker.CanFireNow(Parms(false)));
            Assert.True(worker.CanFireNow(Parms(true)));

            Find.TickManager.DebugSetTicksGame(GenDate.TicksPerYear + summerDay * Day + Day / 2);
            Assert.True(worker.CanFireNow(Parms(false)));
        }

        // ---- The reputation ----

        [Fact]
        public void Each_raid_beaten_off_buys_more_quiet_up_to_a_third_of_a_year()
        {
            var rep = new RaidReputation();
            Assert.False(rep.Deters(0));

            int now = 10 * Day;
            float last = 0f;
            for (int i = 1; i <= 10; i++)
            {
                rep.Notify_RaidRepulsed(now, "Rough");
                float quiet = (rep.DeterredUntilTick - now) / (float)Day;
                Assert.True(quiet >= last, "quiet shrank after victory " + i);
                Assert.True(quiet <= RaidReputation.MaxDeterredDays);
                Assert.True(rep.Deters(now + 1));
                last = quiet;
                now += Day;
            }
            Assert.Equal(RaidReputation.MaxDeterredDays, last);
            Assert.True(RaidReputation.DeterredDays(1) < RaidReputation.DeterredDays(5));
        }

        [Fact]
        public void A_name_fades_after_a_year()
        {
            var rep = new RaidReputation();
            for (int i = 0; i < 5; i++) rep.Notify_RaidRepulsed(i * Day, "Rough");
            Assert.Equal(5, rep.Remembered(5 * Day));
            Assert.Equal(0, rep.Remembered(4 * Day + RaidReputation.MemoryTicks + 1));

            int later = 10 * Day + 2 * RaidReputation.MemoryTicks;
            rep.Notify_RaidRepulsed(later, "Rough");
            Assert.Equal(RaidReputation.DeterredDays(1), (rep.DeterredUntilTick - later) / (float)Day, 3);
            Assert.Equal(6, rep.RepulsesEver);
        }

        [Fact]
        public void Word_spreads_from_the_third_victory_in_a_year()
        {
            var rep = new RaidReputation();
            int Letters() => Find.LetterStack.LettersListForReading.Count(l => l.label == "Word of the defence spreads");
            rep.Notify_RaidRepulsed(0, "Rough");
            rep.Notify_RaidRepulsed(Day, "Rough");
            Assert.Equal(0, Letters());
            rep.Notify_RaidRepulsed(2 * Day, "Rough");
            Assert.Equal(1, Letters());
        }

        [Fact]
        public void While_raiders_keep_away_the_storyteller_sends_none_but_a_promised_reprisal_still_comes()
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 3, null, "Holdfast", 0);
            for (int i = 0; i < 5; i++) settlement.AddCitizen(NewHuman("Holdfast" + i));
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { settlement });
            var rough = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");
            IncidentWorker worker = IncidentDefOf.RaidEnemy.Worker;
            IncidentParms Parms(bool forced) => new IncidentParms { target = target, points = 300f, faction = rough, forced = forced };

            Find.TickManager.DebugSetTicksGame(30 * Day);
            Assert.True(worker.CanFireNow(Parms(false)));

            Storyteller st = Find.Storyteller;
            for (int i = 0; i < 3; i++) st.raidReputation.Notify_RaidRepulsed(Find.TickManager.TicksGame, "Rough");
            Assert.False(worker.CanFireNow(Parms(false)));
            Assert.True(worker.CanFireNow(Parms(true)));

            Find.TickManager.DebugSetTicksGame(st.raidReputation.DeterredUntilTick);
            Assert.True(worker.CanFireNow(Parms(false)));
        }

        [Fact]
        public void The_storyteller_saves_its_raid_season_and_reputation()
        {
            Storyteller st = Find.Storyteller;
            st.raidReputation.Notify_RaidRepulsed(100, "Rough");
            st.raidReputation.Notify_RaidRepulsed(200, "Rough");
            st.raidingSeason.SeasonTick(true);

            Storyteller read = Scribe.Load<Storyteller>(Scribe.SaveToString(st, "storyteller"), "storyteller");
            Assert.Equal(st.raidReputation.DeterredUntilTick, read.raidReputation.DeterredUntilTick);
            Assert.Equal(2, read.raidReputation.Remembered(300));
            Assert.Equal(2, read.raidReputation.RepulsesEver);

            int before = Find.LetterStack.LettersListForReading.Count;
            read.raidingSeason.SeasonTick(true);
            Assert.Equal(before, Find.LetterStack.LettersListForReading.Count);
        }
    }
}
