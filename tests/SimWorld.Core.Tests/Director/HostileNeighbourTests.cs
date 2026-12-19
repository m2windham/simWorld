using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A hostile band next door is a people with a head count, and the town has ways out (backlog 68).
    ///
    /// <para/><b>What this suite exists to stop happening again.</b> Since a lone town started meeting neighbours,
    /// three seeds in four put a reaver band of twenty to forty people half a day away as a permanent enemy. It
    /// raided at whatever size the town's wealth called for, never short of men however many it lost, could not be
    /// paid off (tribute bought nothing but the absence of a reprisal), and could not be driven off. Now a war party
    /// is held to what its people can field (<see cref="WarBand"/>), the men it loses come off its count, a band bled
    /// small abandons its camp, a pact or a truce bought with tribute keeps its raiders home
    /// (<see cref="IncidentWorker_RaidEnemy.Sworn"/>), and a band paid often enough settles down
    /// (<see cref="Faction.TrySettleDown"/>).
    ///
    /// <para/>The worlds here are real generated worlds, seeded, at the arc bench's size, as in
    /// <see cref="RaidReachTests"/>. Expectations read the constants the code uses, never a tuned literal.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HostileNeighbourTests : ContentTestBase
    {
        public HostileNeighbourTests(CoreContentFixture content) : base(content)
        {
        }

        // ---- fixtures ----

        private sealed class Pose
        {
            public CoreWorld World = null!;
            public Faction Player = null!;
            public Settlement Home = null!;
            public CivilizationTarget Civ = null!;
            public List<int> Reachable = null!;
        }

        /// <summary>
        /// A generated world with every born faction retired and the player's seat, its founding band alive. Nobody
        /// has the seat open, so a raid on it resolves abstractly, as most raids in a run do; a test that wants the
        /// interior opens it (<see cref="Open"/>).
        /// </summary>
        private static Pose NewWorld(string seed)
        {
            Game game = Game.NewGame(SimWorld.Scenario.ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: false,
                startTile: global::SimWorld.Tests.Content.WrittenOnSite.OfPopulated(seed), bandSize: 20);
            Faction player = Find.FactionManager.OfPlayer!;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (!ReferenceEquals(f, player)) f.defeated = true;
            }
            CoreWorld world = game.World!;
            Settlement home = game.CivilizationTarget.Seat!;
            List<int> reachable = Reachable(world, home.tile);
            var civ = new CivilizationTarget(Find.Storyteller);
            civ.SetSettlements(new[] { home });
            return new Pose { World = world, Player = player, Home = home, Civ = civ, Reachable = reachable };
        }

        private static global::SimWorld.Map.Map Open(Pose pose)
        {
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(pose.Home.tile).Outcome);
            return pose.Home.InteriorMap!;
        }

        private static List<int> Reachable(CoreWorld world, int from)
        {
            var list = new List<(int Tile, float Cost)>();
            WorldGrid grid = world.grid;
            for (int b = 0; b < grid.TilesCount; b++)
            {
                if (b == from || grid.Tiles[b].WaterCovered) continue;
                if (SeaLanes.TryRoute(grid, from, b, SeaReach.Coastal, out float cost)) list.Add((b, cost));
            }
            return list.OrderBy(x => x.Cost).Select(x => x.Tile).ToList();
        }

        private static FactionDef Reavers => DefDatabase<FactionDef>.GetNamed("RoughOutlanders");

        private static (Faction band, Settlement camp) Band(Pose pose, int people, string name = "Reavers")
        {
            var band = new Faction(Reavers, name, "F_" + name);
            Find.FactionManager.Add(band);
            pose.Player.SetRelationDirect(band, FactionRelationKind.Hostile, -100);
            var camp = new Settlement(WorldObjectDefOf.Settlement, pose.Reachable[2], band, name + " camp", 0);
            camp.AddStatisticalPeople(people);
            pose.World.worldObjects.Add(camp);
            Find.TickManager.DebugSetTicksGame((int)((Reavers.earliestRaidDays + 1f) * GenDate.TicksPerDay));
            return (band, camp);
        }

        private static IncidentWorker_RaidEnemy Worker => (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

        private static bool Raid(Pose pose, Faction band, float points) =>
            Worker.TryExecute(new IncidentParms { target = pose.Civ, points = points, faction = band, forced = true });

        private static bool CanFire(Pose pose) =>
            IncidentDefOf.RaidEnemy.Worker.CanFireNow(new IncidentParms { target = pose.Civ, points = 400f });

        // ---- a war party is the band's own men ----

        [Fact]
        public void A_band_fields_no_more_than_its_share_of_its_people_however_rich_the_town()
        {
            Pose pose = NewWorld("1");
            (Faction band, Settlement camp) = Band(pose, 30);
            int cap = WarBand.MaxFielded(band);
            Assert.Equal((int)(camp.TotalPopulation * WarBand.FieldableShare), cap);

            Assert.True(Raid(pose, band, 20_000f));
            Assert.InRange(Worker.LastRaidPawns!.Count, 1, cap);
        }

        [Fact]
        public void A_people_large_enough_to_field_the_whole_raid_sends_it_untrimmed()
        {
            Pose pose = NewWorld("1");
            (Faction band, _) = Band(pose, 1000, "Horde");
            int cap = WarBand.MaxFielded(band);

            Assert.True(Raid(pose, band, 2_000f));
            int sent = Worker.LastRaidPawns!.Count;
            Assert.True(sent < cap, "a raid of " + sent + " from a horde able to field " + cap);
            var squad = new List<Pawn>(Worker.LastRaidPawns!);
            Assert.Equal(0, WarBand.HoldToBand(squad, band));
        }

        [Fact]
        public void Raiders_killed_in_an_abstract_raid_come_off_the_bands_own_count()
        {
            Pose pose = NewWorld("1");
            (Faction band, Settlement camp) = Band(pose, 40);
            int killedInAll = 0;
            for (int i = 0; i < 6 && killedInAll == 0; i++)
            {
                int before = camp.TotalPopulation;
                Assert.True(Raid(pose, band, 300f));
                int killed = Worker.LastRaidOutcome!.Value.RaidersKilled;
                killedInAll += killed;
                if (!pose.World.worldObjects.Contains(camp)) break; // bled out: the break-up test owns that case
                Assert.Equal(before - killed, camp.TotalPopulation);
            }
            Assert.True(killedInAll > 0, "the town killed none of the raiders in six raids");
        }

        [Fact]
        public void A_raider_killed_on_a_watched_map_comes_off_the_bands_count_once()
        {
            Pose pose = NewWorld("1");
            (Faction band, Settlement camp) = Band(pose, 40);
            Assert.True(Raid(pose, band, 300f));
            global::SimWorld.Map.Map map = Open(pose);
            Pawn raider = Worker.LastRaidPawns!.First(p => !p.Dead);
            GenSpawn.Spawn(raider, new IntVec3(map.Size.x / 2, 0, map.Size.z / 2), map);
            int before = camp.TotalPopulation;

            raider.health.Kill(null, null);

            Assert.True(raider.Dead);
            Assert.Equal(before - 1, camp.TotalPopulation);
        }

        [Fact]
        public void A_death_that_is_not_a_raiders_charges_no_band()
        {
            Pose pose = NewWorld("1");
            (_, Settlement camp) = Band(pose, 40);
            global::SimWorld.Map.Map map = Open(pose);
            Pawn bystander = NewHuman("Bystander");
            GenSpawn.Spawn(bystander, new IntVec3(map.Size.x / 2, 0, map.Size.z / 2), map);
            int before = camp.TotalPopulation;

            bystander.health.Kill(null, null);

            Assert.Equal(before, camp.TotalPopulation);
        }

        [Fact]
        public void Losses_take_the_fighting_men_from_the_named_roster_once_the_cohort_is_spent()
        {
            Pose pose = NewWorld("1");
            (Faction band, Settlement camp) = Band(pose, 0);
            var elder = NewHuman("Elder");
            elder.ageTracker.DebugSetAge(70f);
            var fighter = NewHuman("Fighter");
            fighter.ageTracker.DebugSetAge(25f);
            camp.AddCitizen(elder);
            camp.AddCitizen(fighter);
            camp.AddStatisticalPeople(WarBand.MinViableBand + 5);

            Assert.Equal(WarBand.MinViableBand + 6, WarBand.ChargeLosses(band, camp.tile, WarBand.MinViableBand + 6));
            Assert.True(fighter.Dead);
            Assert.False(elder.Dead);
        }

        // ---- a band bled small breaks up ----

        [Fact]
        public void A_camp_bled_below_a_viable_band_is_abandoned_and_the_town_is_told()
        {
            Pose pose = NewWorld("1");
            (Faction band, Settlement camp) = Band(pose, WarBand.MinViableBand + 3);
            Find.LetterStack = new LetterStack();

            WarBand.ChargeLosses(band, pose.Home.tile, 3);
            Assert.Contains(camp, pose.World.worldObjects);
            Assert.False(band.defeated);

            WarBand.ChargeLosses(band, pose.Home.tile, 1);
            Assert.DoesNotContain(camp, pose.World.worldObjects);
            Assert.True(band.defeated);
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label == "Raiders gone from " + camp.name);
            Assert.False(CanFire(pose), "the only enemy has gone");
        }

        [Fact]
        public void A_people_with_another_settlement_left_is_not_defeated_when_one_camp_breaks_up()
        {
            Pose pose = NewWorld("1");
            (Faction band, Settlement camp) = Band(pose, WarBand.MinViableBand);
            var other = new Settlement(WorldObjectDefOf.Settlement, pose.Reachable[pose.Reachable.Count - 1], band, "Far camp", 0);
            other.AddStatisticalPeople(30);
            pose.World.worldObjects.Add(other);

            // The nearer camp takes the losses of a fight near it.
            WarBand.ChargeLosses(band, camp.tile, 1);
            Assert.DoesNotContain(camp, pose.World.worldObjects);
            Assert.Contains(other, pose.World.worldObjects);
            Assert.False(band.defeated);
            Assert.Equal(30, other.TotalPopulation);
        }

        [Fact]
        public void A_town_that_keeps_beating_its_raids_off_drives_the_band_away_in_the_end()
        {
            Pose pose = NewWorld("1");
            (Faction band, Settlement camp) = Band(pose, 40);
            int raids = 0;
            while (pose.World.worldObjects.Contains(camp) && raids < 60)
            {
                if (!Raid(pose, band, 300f)) break;
                raids++;
            }
            Assert.DoesNotContain(camp, pose.World.worldObjects);
            Assert.True(band.defeated);
        }

        // ---- sworn not to raid ----

        [Fact]
        public void A_truce_keeps_a_hostile_bands_raiders_home_until_it_runs_out()
        {
            Pose pose = NewWorld("1");
            (Faction band, _) = Band(pose, 40);
            Assert.True(CanFire(pose));

            band.GrantTruce(pose.Player, GenDate.TicksPerDay * 10);
            Assert.True(band.InTruceWith(pose.Player));
            Assert.True(pose.Player.InTruceWith(band));
            Assert.True(IncidentWorker_RaidEnemy.Sworn(band));
            Assert.False(CanFire(pose));
            Assert.True(band.HostileTo(pose.Player), "a truce is bought, not a friendship");

            Find.TickManager.DebugSetTicksGame(band.TruceUntilWith(pose.Player));
            Assert.False(band.InTruceWith(pose.Player));
            Assert.True(CanFire(pose));
        }

        [Fact]
        public void A_truce_is_extended_but_never_shortened()
        {
            Pose pose = NewWorld("1");
            (Faction band, _) = Band(pose, 40);
            band.GrantTruce(pose.Player, GenDate.TicksPerDay * 20);
            int long20 = band.TruceUntilWith(pose.Player);

            pose.Player.GrantTruce(band, GenDate.TicksPerDay * 5);
            Assert.Equal(long20, band.TruceUntilWith(pose.Player));

            band.GrantTruce(pose.Player, GenDate.TicksPerDay * 30);
            Assert.True(band.TruceUntilWith(pose.Player) > long20);
            Assert.Equal(band.TruceUntilWith(pose.Player), pose.Player.TruceUntilWith(band));
        }

        [Fact]
        public void A_non_aggression_pact_keeps_a_hostile_peoples_raiders_home()
        {
            Pose pose = NewWorld("1");
            var empire = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Empire", "F_Empire");
            Find.FactionManager.Add(empire);
            var seat = new Settlement(WorldObjectDefOf.Settlement, pose.Reachable[2], empire, "Empire seat", 0);
            seat.AddStatisticalPeople(200);
            pose.World.worldObjects.Add(seat);
            pose.Player.SetRelationDirect(empire, FactionRelationKind.Neutral, -20);
            TreatyDef pact = DefDatabase<TreatyDef>.AllDefsListForReading.First(d => d.nonAggression);
            Assert.True(pose.Player.SignTreaty(empire, pact));
            pose.Player.SetRelationDirect(empire, FactionRelationKind.Hostile, -100);
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((empire.def.earliestRaidDays + 1f) * GenDate.TicksPerDay));

            Assert.True(IncidentWorker_RaidEnemy.Sworn(empire));
            Assert.False(CanFire(pose));
        }

        /// <summary>
        /// Buying off one of two raiding neighbours takes its share of the raids away; it does not hand that share to
        /// the other. Before, the raid's faction was drawn from the unsworn only, so a populated world's town that
        /// paid tribute was raided exactly as often, by someone else (seed 99, 600 days: 26 raids unpaid, 32 paid).
        /// </summary>
        [Fact]
        public void A_truce_with_one_of_two_raiders_keeps_its_share_of_the_raids_home()
        {
            Pose pose = NewWorld("1");
            (Faction paid, _) = Band(pose, 400, "Paid");
            (Faction other, _) = Band(pose, 400, "Other");
            paid.GrantTruce(pose.Player, GenDate.TicksPerYear);
            Assert.True(CanFire(pose), "the unpaid band still raids");

            int byPaid = 0, byOther = 0, keptHome = 0;
            for (int i = 0; i < 30; i++)
            {
                bool fired = Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 300f });
                if (fired && ReferenceEquals(Worker.LastRaidFaction, paid)) byPaid++;
                else if (fired && ReferenceEquals(Worker.LastRaidFaction, other)) byOther++;
                else if (!fired && ReferenceEquals(Worker.LastKeptHome, paid)) keptHome++;
            }
            Assert.Equal(0, byPaid);
            Assert.True(byOther > 0, "the unpaid band never raided");
            Assert.True(keptHome > 0, "the paid band's share of the raids went to the other band");
            Assert.InRange(byOther + keptHome, 30, 30);
        }

        // ---- paid off long enough, a band settles down ----

        [Fact]
        public void A_raiding_band_paid_often_enough_settles_down_as_a_wary_neighbour()
        {
            Pose pose = NewWorld("1");
            (Faction band, _) = Band(pose, 40);
            Assert.True(band.IsPermanentEnemy);

            Assert.True(Faction.TributesToSettle > 2, "two payments no longer settle a band (lane L6, the Danegeld rule)");
            for (int i = 1; i < Faction.TributesToSettle; i++)
            {
                Assert.False(band.TrySettleDown(pose.Player));
                Assert.True(band.IsPermanentEnemy);
                Assert.True(band.HostileTo(pose.Player));
            }

            Assert.True(band.TrySettleDown(pose.Player));
            Assert.Equal(Faction.TributesToSettle, band.tributesTaken);
            Assert.False(band.IsPermanentEnemy);
            Assert.False(band.HostileTo(pose.Player));
            Assert.Equal(Faction.SettledGoodwill, pose.Player.GoodwillWith(band));

            // From here its goodwill moves as anyone's does: a gift is felt, which it never was before.
            int before = pose.Player.GoodwillWith(band);
            Assert.True(band.TryAffectGoodwillWith(pose.Player, 10, reason: "gift"));
            Assert.True(pose.Player.GoodwillWith(band) > before);
            Assert.False(band.TrySettleDown(pose.Player), "a band settles once");
        }

        [Fact]
        public void A_people_that_was_never_a_permanent_enemy_only_counts_its_tributes()
        {
            Pose pose = NewWorld("1");
            var empire = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Empire", "F_Empire");
            Find.FactionManager.Add(empire);
            pose.Player.SetRelationDirect(empire, FactionRelationKind.Hostile, -90);
            Assert.False(empire.TrySettleDown(pose.Player));
            Assert.False(empire.TrySettleDown(pose.Player));
            Assert.Equal(2, empire.tributesTaken);
            Assert.False(empire.settledDown);
            Assert.Equal(-90, pose.Player.GoodwillWith(empire));
        }

        // ---- save and load ----

        [Fact]
        public void Scribe_round_trip_keeps_a_truce_a_settled_band_and_its_tributes()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            var band = new Faction(Reavers, "Reavers", "F_Reavers");
            var raw = new Faction(Reavers, "Raw", "F_Raw");
            Find.TickManager.DebugSetTicksGame(1000);
            player.SetRelationDirect(band, FactionRelationKind.Hostile, -100);
            player.SetRelationDirect(raw, FactionRelationKind.Hostile, -100);
            band.GrantTruce(player, GenDate.TicksPerDay * 15);
            for (int i = 0; i < Faction.TributesToSettle; i++) band.TrySettleDown(player);
            raw.TrySettleDown(player);

            var manager = new FactionManager();
            manager.Add(player);
            manager.Add(band);
            manager.Add(raw);
            string xml = Scribe.SaveToString(manager, "factionManager");
            FactionManager loaded = Scribe.Load<FactionManager>(xml, "factionManager", out IReadOnlyList<string> errors, Content.Database);

            Assert.Empty(errors);
            Faction us = loaded.AllFactionsListForReading.Single(f => f.name == "Us");
            Faction b = loaded.AllFactionsListForReading.Single(f => f.name == "Reavers");
            Faction r = loaded.AllFactionsListForReading.Single(f => f.name == "Raw");
            Assert.True(b.settledDown);
            Assert.False(b.IsPermanentEnemy);
            Assert.Equal(Faction.TributesToSettle, b.tributesTaken);
            Assert.Equal(band.TruceUntilWith(player), b.TruceUntilWith(us));
            Assert.Equal(band.TruceUntilWith(player), us.TruceUntilWith(b));
            Assert.True(r.IsPermanentEnemy);
            Assert.Equal(1, r.tributesTaken);
            Assert.False(r.InTruceWith(us));
        }
    }
}
