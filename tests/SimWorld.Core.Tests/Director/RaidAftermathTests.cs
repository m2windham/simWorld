using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The lull after a massacre (<see cref="RaidAftermath"/>): a raid cycle that has killed a fifth of a town in a
    /// season moves on for a season, once, and never cancels a reprisal already promised. Before it, seed 2025
    /// lost 15 of 31 people in 150 days and was raided every week the whole way down.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RaidAftermathTests : ContentTestBase
    {
        private const int Season = GenDate.TicksPerQuadrum;

        public RaidAftermathTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            NameUseChecker.Clear();
        }

        private static string Raid => IncidentDefOf.RaidEnemy.defName;

        private static void RaidKills(DeathLedger ledger, int n) => ledger.RecordAttributed(Raid, n);

        [Fact]
        public void One_or_two_dead_in_a_skirmish_is_the_ordinary_cost_of_raids_and_changes_nothing()
        {
            var aftermath = new RaidAftermath();
            var ledger = new DeathLedger();
            aftermath.AftermathTick(0, ledger, () => 20);

            RaidKills(ledger, 2);
            Assert.False(aftermath.AftermathTick(1000, ledger, () => 18));
            Assert.False(aftermath.InRespite(2000));
            Assert.Equal(0, aftermath.RespitesGranted);
        }

        [Fact]
        public void A_fifth_of_the_town_killed_in_a_season_sends_the_raiders_away_for_a_season()
        {
            var aftermath = new RaidAftermath();
            var ledger = new DeathLedger();
            aftermath.AftermathTick(0, ledger, () => 20);

            RaidKills(ledger, 2);
            Assert.False(aftermath.AftermathTick(10_000, ledger, () => 18));
            RaidKills(ledger, 2);
            int now = 10 * GenDate.TicksPerDay;
            Assert.True(aftermath.AftermathTick(now, ledger, () => 16));

            Assert.True(aftermath.InRespite(now));
            Assert.True(aftermath.InRespite(now + Season - 1));
            Assert.False(aftermath.InRespite(now + Season));
            Assert.Equal(1, aftermath.RespitesGranted);
            // The letter waits for the dying to stop, then comes.
            Assert.DoesNotContain(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Lull:", System.StringComparison.Ordinal));
            aftermath.AftermathTick(now + RaidAftermath.AnnounceAfterQuietTicks, ledger, () => 16);
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Lull:", System.StringComparison.Ordinal));
        }

        /// <summary>
        /// The wounded of a raid bleed out over the hours after it. The playtest's lull letter was written at the
        /// seventh death of twenty-one ("the raids have cost 7 of 26 people") on a day the chronicle also said twenty
        /// died. The letter now waits until a day passes with no new raid death, and counts them all.
        /// </summary>
        [Fact]
        public void The_lull_letter_counts_the_wounded_who_die_after_it_opens()
        {
            var aftermath = new RaidAftermath();
            var ledger = new DeathLedger();
            aftermath.AftermathTick(0, ledger, () => 26);

            RaidKills(ledger, 7);
            int now = 5 * GenDate.TicksPerDay;
            Assert.True(aftermath.AftermathTick(now, ledger, () => 19));
            Assert.True(aftermath.InRespite(now), "no raid slips in while the count settles");

            RaidKills(ledger, 14);
            aftermath.AftermathTick(now + 2000, ledger, () => 5);
            aftermath.AftermathTick(now + 2000 + RaidAftermath.AnnounceAfterQuietTicks - 1, ledger, () => 5);
            Assert.DoesNotContain(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Lull:", System.StringComparison.Ordinal));

            aftermath.AftermathTick(now + 2000 + RaidAftermath.AnnounceAfterQuietTicks, ledger, () => 5);
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName == "Lull: the raiders move on after 21 deaths.");
            Assert.Equal(1, aftermath.RespitesGranted);
            Assert.Equal(0, aftermath.RecentRaidDeaths);
        }

        [Fact]
        public void A_letter_still_waiting_survives_a_save()
        {
            var aftermath = new RaidAftermath();
            var ledger = new DeathLedger();
            aftermath.AftermathTick(0, ledger, () => 20);
            RaidKills(ledger, 5);
            Assert.True(aftermath.AftermathTick(1000, ledger, () => 15));

            RaidAftermath read = Scribe.Load<RaidAftermath>(Scribe.SaveToString(aftermath, "aftermath"), "aftermath");
            read.AftermathTick(1000 + RaidAftermath.AnnounceAfterQuietTicks, ledger, () => 15);
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName == "Lull: the raiders move on after 5 deaths.");
        }

        [Fact]
        public void Losses_more_than_a_season_apart_do_not_add_up_to_a_catastrophe()
        {
            var aftermath = new RaidAftermath();
            var ledger = new DeathLedger();
            aftermath.AftermathTick(0, ledger, () => 20);

            RaidKills(ledger, 2);
            aftermath.AftermathTick(1000, ledger, () => 18);
            RaidKills(ledger, 2);
            Assert.False(aftermath.AftermathTick(1000 + Season + 1, ledger, () => 16));
            Assert.Equal(2, aftermath.RecentRaidDeaths);
        }

        [Fact]
        public void A_small_band_needs_three_dead_before_a_loss_is_a_massacre()
        {
            Assert.Equal(3, RaidAftermath.CatastropheDeaths(5));
            Assert.Equal(3, RaidAftermath.CatastropheDeaths(15));
            Assert.Equal(4, RaidAftermath.CatastropheDeaths(20));
            Assert.Equal(7, RaidAftermath.CatastropheDeaths(31));

            var aftermath = new RaidAftermath();
            var ledger = new DeathLedger();
            aftermath.AftermathTick(0, ledger, () => 5);
            RaidKills(ledger, 2);
            Assert.False(aftermath.AftermathTick(1000, ledger, () => 3));
            RaidKills(ledger, 1);
            Assert.True(aftermath.AftermathTick(2000, ledger, () => 2));
        }

        [Fact]
        public void Deaths_from_anything_but_raids_do_not_count()
        {
            var aftermath = new RaidAftermath();
            var ledger = new DeathLedger();
            aftermath.AftermathTick(0, ledger, () => 20);

            for (int i = 0; i < 10; i++) ledger.Record(DeathCause.Starvation);
            ledger.RecordAttributed("ManhunterPack", 6);
            Assert.False(aftermath.AftermathTick(1000, ledger, () => 4));
            Assert.Equal(0, aftermath.RecentRaidDeaths);
        }

        [Fact]
        public void A_lull_is_granted_once_per_catastrophe_and_cannot_be_stretched_by_dying_inside_it()
        {
            var aftermath = new RaidAftermath();
            var ledger = new DeathLedger();
            aftermath.AftermathTick(0, ledger, () => 20);
            RaidKills(ledger, 5);
            Assert.True(aftermath.AftermathTick(1000, ledger, () => 15));
            int end = aftermath.RespiteUntilTick;

            // A queued reprisal kills more during the lull: it does not lengthen it.
            RaidKills(ledger, 5);
            Assert.False(aftermath.AftermathTick(5000, ledger, () => 10));
            Assert.Equal(end, aftermath.RespiteUntilTick);
            Assert.Equal(1, aftermath.RespitesGranted);

            // Once it ends, the raids come back; those old deaths are past the season and buy nothing more.
            Assert.False(aftermath.AftermathTick(5000 + Season + 1, ledger, () => 10));
            Assert.False(aftermath.InRespite(5000 + Season + 1));
            Assert.Equal(1, aftermath.RespitesGranted);
        }

        [Fact]
        public void During_a_lull_the_storyteller_sends_no_raid_but_a_promised_reprisal_still_comes()
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 3, null, "Ashford", 0);
            for (int i = 0; i < 5; i++) settlement.AddCitizen(NewHuman("Ashford" + i));
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { settlement });
            var faction = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");
            IncidentWorker worker = IncidentDefOf.RaidEnemy.Worker;

            Find.TickManager.DebugSetTicksGame(30 * GenDate.TicksPerDay);
            IncidentParms Parms(bool forced) => new IncidentParms { target = target, points = 300f, faction = faction, forced = forced };
            Assert.True(worker.CanFireNow(Parms(false)));

            Storyteller st = Find.Storyteller;
            st.raidAftermath.AftermathTick(Find.TickManager.TicksGame, st.deaths, () => 20);
            st.deaths.RecordAttributed(Raid, 6);
            Assert.True(st.raidAftermath.AftermathTick(Find.TickManager.TicksGame, st.deaths, () => 14));

            Assert.False(worker.CanFireNow(Parms(false)));
            Assert.True(worker.CanFireNow(Parms(true)));

            Find.TickManager.DebugSetTicksGame(st.raidAftermath.RespiteUntilTick);
            Assert.True(worker.CanFireNow(Parms(false)));
        }

        [Fact]
        public void The_lull_and_the_losses_it_is_counting_survive_a_save()
        {
            var written = new RaidAftermath();
            var ledger = new DeathLedger();
            written.AftermathTick(0, ledger, () => 20);
            RaidKills(ledger, 5);
            written.AftermathTick(1000, ledger, () => 15);
            RaidKills(ledger, 2);
            written.AftermathTick(2000, ledger, () => 13);

            RaidAftermath read = Scribe.Load<RaidAftermath>(Scribe.SaveToString(written, "raidAftermath"), "raidAftermath");

            Assert.Equal(written.RespiteUntilTick, read.RespiteUntilTick);
            Assert.Equal(written.RespitesGranted, read.RespitesGranted);
            Assert.Equal(written.RecentRaidDeaths, read.RecentRaidDeaths);
            Assert.True(read.InRespite(3000));

            // It also remembers how many raid deaths it has already seen: no new ones, no new losses.
            read.AftermathTick(3000, ledger, () => 13);
            Assert.Equal(written.RecentRaidDeaths, read.RecentRaidDeaths);
        }

        [Fact]
        public void The_storyteller_saves_its_aftermath()
        {
            Storyteller st = Find.Storyteller;
            st.raidAftermath.AftermathTick(0, st.deaths, () => 20);
            st.deaths.RecordAttributed(Raid, 6);
            st.raidAftermath.AftermathTick(500, st.deaths, () => 14);

            Storyteller read = Scribe.Load<Storyteller>(Scribe.SaveToString(st, "storyteller"), "storyteller");
            Assert.Equal(st.raidAftermath.RespiteUntilTick, read.raidAftermath.RespiteUntilTick);
            Assert.Equal(1, read.raidAftermath.RespitesGranted);
        }
    }
}
