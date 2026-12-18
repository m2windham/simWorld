using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.World
{
    /// <summary>
    /// Backlog 104: a played chaotic run's year letters came out about two people a year short of their own head count.
    /// The tally read births and newcomers off the chronicle and deaths off the death ledger: a captive carried off, a
    /// refugee taken in and a captive come home were never counted, and a stranger who "passed through and did not stay"
    /// was counted as a newcomer. The town's roster now keeps its own count, and founders + born + newcomers + came home
    /// - died - taken captive - left is always the living.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PopulationLedgerTests : ContentTestBase
    {
        public PopulationLedgerTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static ChoicePose Pose(string seed)
        {
            ChoicePose pose = ChoicePose.New(seed);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(pose.Home.tile).Outcome);
            return pose;
        }

        private static Pawn Stranger(Settlement town) =>
            PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Tribesperson, faction: town.faction));

        private static void AssertCloses(Settlement town)
        {
            PopulationTotals t = town.LedgerTotals();
            Assert.Equal(0, t.Unexplained);
            Assert.Equal(town.Citizens.Count(p => !p.Dead), t.Founders + t.Born + t.Newcomers + t.CameHome - t.Died - t.TakenCaptive - t.Left);
        }

        [Fact]
        public void Every_way_on_and_off_the_roster_is_counted_and_the_count_closes()
        {
            ChoicePose pose = Pose("ledger-doors");
            Settlement town = pose.Home;
            PopulationTotals start = town.LedgerTotals();
            Assert.Equal(town.Citizens.Count, start.Founders);
            AssertCloses(town);

            // A wanderer stays.
            town.AddCitizen(Stranger(town));
            Assert.Equal(1, town.LedgerTotals().Newcomers);
            AssertCloses(town);

            // One dies: counted at once, before the roster sweep drops them, and not again after it.
            Pawn dead = town.Citizens.First(p => !p.Dead && p.ageTracker.AgeBiologicalYears > 15);
            dead.health.Kill(null, null);
            Assert.Equal(1, town.LedgerTotals().Died);
            AssertCloses(town);
            town.SyncCitizenSpawns();
            Assert.DoesNotContain(dead, town.Citizens);
            Assert.Equal(1, town.LedgerTotals().Died);
            AssertCloses(town);

            // One is carried off, and comes home.
            (Faction band, Settlement camp) = pose.Raiders();
            Pawn victim = IncidentWorker_CaptiveTaken.Victims(town).First();
            CaptiveHold hold = CaptiveHold.Take(town, victim, band, camp.tile, GenDate.TicksPerDay);
            Assert.Equal(1, town.LedgerTotals().TakenCaptive);
            AssertCloses(town);
            hold.Ransom();
            Find.TickManager.DebugSetTicksGame(hold.FateTick);
            hold.Tick(pose.World);
            Assert.Equal(CaptiveFate.Home, hold.Fate);
            Assert.Equal(1, town.LedgerTotals().CameHome);
            AssertCloses(town);

            // A household that walks away.
            Pawn leaver = town.Citizens.First(p => !p.Dead);
            Assert.True(town.RemoveCitizen(leaver));
            Assert.Equal(1, town.LedgerTotals().Left);
            AssertCloses(town);
        }

        [Fact]
        public void Births_from_the_yearly_sweep_are_counted_as_born()
        {
            ChoicePose pose = Pose("ledger-births");
            Settlement town = pose.Home;
            int year = GenDate.TicksPerYear;
            for (int y = 1; y <= 6; y++)
            {
                // The sweep schedules the year's births and delivers the last year's due ones; the settlement's own
                // tick delivers the rest on their day.
                Find.TickManager.DebugSetTicksGame(y * year);
                town.GrowthTick();
                AssertCloses(town);
            }
            Assert.True(town.LedgerTotals().Born > 0, "six years of a band of twenty should bring a birth");
            int infants = town.Citizens.Count(p => !p.Dead && p.ageTracker.AgeBiologicalYears < 6);
            Assert.True(town.LedgerTotals().Born >= infants);
        }

        [Fact]
        public void The_season_tally_names_a_captive_taken_and_not_a_stranger_who_passed_through()
        {
            ChoicePose pose = Pose("ledger-season");
            Settlement town = pose.Home;
            Storyteller teller = Find.Storyteller;
            teller.seasonDispatch.SeasonTick(null);
            int peopleBefore = town.Citizens.Count(p => !p.Dead);

            (Faction band, Settlement camp) = pose.Raiders();
            CaptiveHold.Take(town, IncidentWorker_CaptiveTaken.Victims(town).First(), band, camp.tile, GenDate.TicksPerDay);
            teller.RecordChronicle("Wanderer: a stranger passed through " + town.name + " and did not stay, with nothing put by.");
            town.AddCitizen(Stranger(town));

            int quadrum = SeasonDispatch.QuadrumIndex(Find.TickManager.TicksAbs, 0f);
            int boundary = (quadrum + 1) * GenDate.TicksPerQuadrum - Find.TickManager.GameStartAbsTick;
            Find.TickManager.DebugSetTicksGame(boundary + 1);
            teller.seasonDispatch.SeasonTick(null);

            Letter dispatch = Find.LetterStack.LettersListForReading.Last(l => l.def == CalendarLetterDefOf.SeasonDispatch);
            Assert.Contains("1 newcomer settled", dispatch.text);
            Assert.Contains("1 taken captive", dispatch.text);
            Assert.DoesNotContain("2 newcomers", dispatch.text);
            Assert.Equal(peopleBefore, town.Citizens.Count(p => !p.Dead));
        }

        [Fact]
        public void A_tally_says_how_the_head_count_moved()
        {
            var tally = new SeasonTally(2, 1, 1, 0, 1, 2, 1);
            Assert.Equal(0, tally.NetPeople);
            Assert.Equal("2 born, 1 died, 1 newcomer settled, 1 came home, 2 taken captive and 1 left.", tally.Sentence());
        }

        [Fact]
        public void The_count_survives_a_save_and_load_and_a_dead_body_on_the_map_is_still_counted()
        {
            ChoicePose pose = Pose("ledger-save");
            Settlement town = pose.Home;
            town.AddCitizen(Stranger(town));
            Pawn dead = town.Citizens.First(p => !p.Dead && p.Spawned);
            dead.health.Kill(null, null);
            PopulationTotals before = town.LedgerTotals();
            Assert.Equal(1, before.Died);

            string xml = Scribe.SaveToString(pose.Game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Settlement again = loaded.World!.Settlements.Single(s => s.tile == town.tile);
            PopulationTotals after = again.LedgerTotals();
            Assert.Equal(before.Arrivals, after.Arrivals);
            Assert.Equal(before.Died, after.Died);
            Assert.Equal(before.Living, after.Living);
            Assert.Equal(0, after.Unexplained);
        }
    }
}
