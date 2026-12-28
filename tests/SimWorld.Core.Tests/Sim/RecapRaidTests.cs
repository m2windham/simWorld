using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.AI.Group;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Sim
{
    /// <summary>
    /// The recap's "Raids beaten off" and its first-raid headline tell a won raid from a lost one. The account line
    /// "Raid ended: …" is written for every raid, so counting those lines put a raid that killed people and carried
    /// others off on the end screen as a victory, and its highlight read "First raid beaten off". In real life a
    /// town's annals would not call a raid that emptied half its houses beaten off: it lived through it.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RecapRaidTests : ContentTestBase
    {
        public RecapRaidTests(CoreContentFixture content) : base(content)
        {
        }

        private static Game NewTown(string seed) =>
            Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 2, soloStart: true, bandSize: 20);

        private static void Run(Game game, int ticks)
        {
            for (int i = 0; i < ticks; i++) game.TickManager.DoSingleTick();
        }

        /// <summary>A band at a town of its own on a small map, with an account open for it.</summary>
        private static Lord RaidOn(string townName)
        {
            var map = new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours_" + townName);
            var theirs = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Grey Keep", "F_Grey_" + townName);
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(theirs);
            ours.SetRelationDirect(theirs, FactionRelationKind.Hostile, -100);
            var town = new Settlement(WorldObjectDefOf.Settlement, 7, ours, townName, 0);
            var squad = new List<Pawn>();
            for (int i = 0; i < 3; i++)
            {
                Pawn r = NewHuman("Raider" + i);
                r.faction = theirs;
                GenSpawn.Spawn(r, new IntVec3(5 + i, 0, 20), map);
                squad.Add(r);
            }
            Lord lord = LordMaker.MakeNewLord(theirs, new LordJob_AssaultColony(theirs), map, squad);
            Find.Storyteller.raidAftermath.Accounts.OpenFor(theirs, lord, town, squad.Count, forewarned: false);
            return lord;
        }

        private static void Close(Lord lord, RaidEnding ending, bool beatenOff)
        {
            RaidAccounts accounts = Find.Storyteller.raidAftermath.Accounts;
            Assert.True(accounts.Notify_BandGone(lord, ending, beatenOff ? 2 : 0, 0, beatenOff, null));
            int now = Find.TickManager.TicksGame + RaidAccounts.QuietTicks + 1;
            Find.TickManager.DebugSetTicksGame(now);
            accounts.AccountsTick(now, Find.Storyteller.deaths, Find.Storyteller.raidAftermath.Blood);
        }

        private static ChronicleEntry LastRaidEnded() =>
            Find.Storyteller.Chronicle.Last(e => e.incidentDefName.StartsWith(RunStory.RaidEndedPrefix, StringComparison.Ordinal));

        [Fact]
        public void A_raid_that_left_in_good_order_is_not_counted_beaten_off_nor_titled_so()
        {
            Game game = NewTown("recap-raid-lost");
            Run(game, RunStory.CheckIntervalTicks);
            Close(RaidOn("Ashford"), RaidEnding.Withdrew, beatenOff: false);

            ChronicleEntry line = LastRaidEnded();
            Assert.Null(line.reason);
            Assert.Equal(0, game.RunStory.RaidsWithstood);
            RecapHighlight h = GodViewSnapshot.HighlightOf(line)!;
            Assert.DoesNotContain("beaten off", h.Title, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("After the first raid", h.Title);
        }

        [Fact]
        public void A_raid_the_town_broke_is_counted_beaten_off_and_titled_so()
        {
            Game game = NewTown("recap-raid-won");
            Run(game, RunStory.CheckIntervalTicks);
            Close(RaidOn("Ashford"), RaidEnding.Broke, beatenOff: true);

            ChronicleEntry line = LastRaidEnded();
            Assert.Equal(RaidAccounts.BeatenOffReason, line.reason);
            Assert.Equal(1, game.RunStory.RaidsWithstood);
            Assert.Equal("First raid beaten off", GodViewSnapshot.HighlightOf(line)!.Title);
        }

        [Fact]
        public void Raids_beaten_off_are_never_more_than_raids_met()
        {
            Game game = NewTown("recap-raid-bound");
            Run(game, RunStory.CheckIntervalTicks);
            // A wild pack driven off a town off the map writes the raid's own words; it is not a raid.
            Find.Storyteller.RecordChronicle("Raid: Raiders struck Ashford and were driven off; 2 of the attackers dead.");
            // And a raid's account written by "Raid ended" alone, with no raid of the storyteller's behind it.
            Find.Storyteller.RecordChronicle(RunStory.RaidEndedPrefix + "Grey Keep at Ashford, 4 came, 0 fell; we lost 3.");
            Run(game, 2 * RunStory.CheckIntervalTicks);
            Assert.Equal(0, game.RunStory.RaidsWithstood);

            // A raid beaten off that no raid line came before is still a raid met.
            game.RunStory.NoteRaidBeatenOff();
            Assert.Equal(1, game.RunStory.RaidsWithstood);
            Assert.True(game.RunStory.RaidsWithstood <= game.RunStory.RaidsMet);

            RunRecap recap = GodViewSnapshot.Capture().Recap!;
            Assert.True(recap.Totals.RaidsWithstood <= recap.Totals.RaidsMet);
            Assert.Equal(recap.Totals.RaidsWithstood, recap.Totals.Stats.Single(s => s.Key == "raids").Value);
        }

        [Fact]
        public void The_count_beaten_off_survives_a_save_under_its_old_name()
        {
            Game game = NewTown("recap-raid-save");
            Run(game, RunStory.CheckIntervalTicks);
            game.RunStory.NoteRaidBeatenOff();
            game.RunStory.NoteRaidBeatenOff();
            string xml = Scribe.SaveToString(game.RunStory, "runStory");
            Assert.Contains("<raidsWithstood>2</raidsWithstood>", xml, StringComparison.Ordinal);
            RunStory copy = Scribe.Load<RunStory>(xml, "runStory");
            Assert.Equal(2, copy.RaidsWithstood);
            Assert.True(copy.RaidsWithstood <= copy.RaidsMet);
        }
    }
}
