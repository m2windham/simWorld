using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A town's council answers repeated raids with a war party only when a frontier town would have (backlog 79):
    /// after a season of raids from one people, against the camp they come from, within reach, at clear odds, with a
    /// home guard kept back, not under a truce, one campaign a year. The poses are <see cref="PunitiveStrikeTests"/>'
    /// own. Expectations read the council's constants or compare outcomes; none pins a tuned literal.
    /// </summary>
    [Collection("GlobalDefs")]
    public class StrikeCouncilTests : ContentTestBase
    {
        public StrikeCouncilTests(CoreContentFixture content) : base(content)
        {
        }

        // ---- fixtures (PunitiveStrikeTests' poses) ----

        private sealed class Pose
        {
            public Game Game = null!;
            public CoreWorld World = null!;
            public Faction Player = null!;
            public Settlement Home = null!;
            public CivilizationTarget Civ = null!;
            public List<int> Reachable = null!;
        }

        private static Pose NewWorld(string seed = "1")
        {
            Game game = Game.NewGame(SimWorld.Scenario.ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: false, bandSize: 20);
            Faction player = Find.FactionManager.OfPlayer!;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (!ReferenceEquals(f, player)) f.defeated = true;
            }
            CoreWorld world = game.World!;
            Settlement home = game.CivilizationTarget.Seat!;
            var civ = new CivilizationTarget(Find.Storyteller);
            civ.SetSettlements(new[] { home });
            Find.LetterStack = new LetterStack();
            var pose = new Pose { Game = game, World = world, Player = player, Home = home, Civ = civ, Reachable = Reachable(world, home.tile) };
            ThingDef ration = SettlementLarder.ProvisionDef()!;
            home.SetStoreCount(ration, home.StoreCountOf(ration) + 2000);
            return pose;
        }

        private static int FreeTile(Pose pose, int index)
        {
            var taken = new HashSet<int>(pose.World.Settlements.Select(s => s.tile));
            return pose.Reachable.Where(t => !taken.Contains(t)).ElementAt(index);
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

        private static (Faction band, Settlement camp) Band(Pose pose, int people, string name = "Reavers", int reachIndex = 2)
        {
            var band = new Faction(Reavers, name, "F_" + name);
            Find.FactionManager.Add(band);
            pose.World.factions.Add(band);
            pose.Player.SetRelationDirect(band, FactionRelationKind.Hostile, -100);
            var camp = new Settlement(WorldObjectDefOf.Settlement, FreeTile(pose, reachIndex), band, name + " camp", 0);
            camp.AddStatisticalPeople(people);
            pose.World.worldObjects.Add(camp);
            if (Find.TickManager.TicksGame < (int)((Reavers.earliestRaidDays + 1f) * GenDate.TicksPerDay))
            {
                Find.TickManager.DebugSetTicksGame((int)((Reavers.earliestRaidDays + 1f) * GenDate.TicksPerDay));
            }
            return (band, camp);
        }

        private static IncidentWorker_RaidEnemy Worker => (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

        private static int Now => Find.TickManager.TicksGame;

        private static RaidGrievances Ledger => Find.Storyteller.raidGrievances;

        /// <summary><paramref name="count"/> raids by <paramref name="band"/> on the home town, a day apart, ending now.</summary>
        private static void Raided(Pose pose, Faction band, int count)
        {
            for (int i = count - 1; i >= 0; i--) Ledger.Notify_Raid(pose.Home.tile, band, Now - i * GenDate.TicksPerDay);
        }

        /// <summary>A small band: small enough that half the founding band's fighters outmatch it two to one.</summary>
        private const int SmallBand = 6;

        /// <summary>A band no founding town's men can match.</summary>
        private const int GreatBand = 150;

        private static StrikeParty Launch(Pose pose, StrikeCounsel counsel)
        {
            GodCommandResult r = GodCommands.StrikeCamp(counsel.Town.tile, counsel.Camp.tile, counsel.Fighters);
            Assert.True(r.Outcome == GodCommandOutcome.Done, r.Reason);
            return PunitiveStrike.PartyFrom(counsel.Town.tile)!;
        }

        // ---- the ledger ----

        [Fact]
        public void A_raid_landing_on_a_town_is_remembered_against_the_people_that_sent_it()
        {
            Pose pose = NewWorld();
            (Faction band, _) = Band(pose, 40);
            (Faction other, _) = Band(pose, 40, "Others", reachIndex: 4);

            Assert.True(Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 300f, faction = band, forced = true }));
            Assert.Same(pose.Home, Worker.LastRaidSettlement);

            Assert.Equal(1, Ledger.RaidsBy(pose.Home.tile, band, Now));
            Assert.Equal(0, Ledger.RaidsBy(pose.Home.tile, other, Now));
        }

        [Fact]
        public void A_raid_is_forgotten_after_a_year()
        {
            Pose pose = NewWorld();
            (Faction band, _) = Band(pose, 40);
            int then = Now;
            Ledger.Notify_Raid(pose.Home.tile, band, then);
            Assert.Equal(1, Ledger.RaidsBy(pose.Home.tile, band, then + RaidGrievances.MemoryTicks));
            Assert.Equal(0, Ledger.RaidsBy(pose.Home.tile, band, then + RaidGrievances.MemoryTicks + 1));
        }

        // ---- provoked ----

        [Fact]
        public void The_council_marches_only_after_repeated_raids_and_on_the_camp_they_came_from()
        {
            Pose pose = NewWorld();
            (Faction band, Settlement camp) = Band(pose, SmallBand);
            (Faction quiet, _) = Band(pose, SmallBand, "Quiet", reachIndex: 4);

            Assert.Null(StrikeCouncil.Consider(pose.Home, Now));
            for (int raids = 1; raids < StrikeCouncil.RaidsToProvoke; raids++)
            {
                Ledger.Notify_Raid(pose.Home.tile, band, Now);
                Assert.Null(StrikeCouncil.Consider(pose.Home, Now));
            }
            Ledger.Notify_Raid(pose.Home.tile, band, Now);

            StrikeCounsel? counsel = StrikeCouncil.Consider(pose.Home, Now);
            Assert.NotNull(counsel);
            Assert.Same(camp, counsel!.Camp);
            Assert.NotSame(quiet, counsel.Camp.faction);
            Assert.Equal(StrikeCouncil.RaidsToProvoke, counsel.Raids);
            Assert.True(counsel.WinChance >= StrikeCouncil.RequiredWinChance, counsel.Why);
            Assert.Null(PunitiveStrike.Refusal(pose.Home, camp, pose.Player, counsel.Fighters));

            StrikeParty party = Launch(pose, counsel);
            Assert.Equal(counsel.Fighters, party.Sent);
            Assert.Same(band, party.Band);
        }

        [Fact]
        public void Poor_odds_hold_the_town_back_though_the_player_may_still_send_them()
        {
            Pose pose = NewWorld();
            (Faction band, Settlement camp) = Band(pose, GreatBand);
            Raided(pose, band, StrikeCouncil.RaidsToProvoke + 3);

            int able = PunitiveStrike.AbleFighters(pose.Home).Count;
            int fighters = able - StrikeCouncil.HomeGuard(able);
            float chance = PunitiveStrike.WinChance(
                PunitiveStrike.PartyStrength(PunitiveStrike.AbleFighters(pose.Home).Take(fighters).ToList(), 1f),
                PunitiveStrike.CampStrength(camp));
            Assert.True(chance < StrikeCouncil.RequiredWinChance, "odds " + chance);

            Assert.Null(StrikeCouncil.Consider(pose.Home, Now));
            // Unwise is not impossible: the command still takes it from the player.
            Assert.Null(PunitiveStrike.Refusal(pose.Home, camp, pose.Player, fighters));
        }

        [Fact]
        public void The_odds_are_reckoned_on_the_food_the_granary_can_send()
        {
            Pose pose = NewWorld();
            (Faction band, Settlement camp) = Band(pose, SmallBand);
            Raided(pose, band, StrikeCouncil.RaidsToProvoke);
            StrikeCounsel fed = StrikeCouncil.Consider(pose.Home, Now)!;
            Assert.Equal(1f, fed.Provisioned);

            foreach (KeyValuePair<ThingDef, int> stored in pose.Home.Stores.ToList()) pose.Home.SetStoreCount(stored.Key, 0);
            Assert.Equal(0f, StrikeCouncil.EstimatedProvisioned(pose.Home, fed.Fighters, fed.MarchDays));
            float hungry = PunitiveStrike.WinChance(
                PunitiveStrike.PartyStrength(PunitiveStrike.AbleFighters(pose.Home).Take(fed.Fighters).ToList(), 0f),
                PunitiveStrike.CampStrength(camp));
            Assert.True(hungry < fed.WinChance);
            StrikeCounsel? unfed = StrikeCouncil.Consider(pose.Home, Now);
            if (unfed != null) Assert.Equal(hungry, unfed.WinChance);
        }

        // ---- home guard ----

        [Fact]
        public void A_home_guard_stays_behind_and_a_town_too_small_to_spare_one_sends_nobody()
        {
            for (int able = 0; able <= 40; able++)
            {
                int guard = StrikeCouncil.HomeGuard(able);
                Assert.InRange(guard, 0, able);
                if (able > 0) Assert.True(guard >= System.Math.Min(able, StrikeCouncil.MinHomeGuard));
                Assert.True(guard >= able * StrikeCouncil.HomeGuardShare);
            }

            Pose pose = NewWorld();
            (Faction band, Settlement camp) = Band(pose, SmallBand);
            Raided(pose, band, StrikeCouncil.RaidsToProvoke);
            List<Pawn> able0 = PunitiveStrike.AbleFighters(pose.Home);
            StrikeCounsel counsel = StrikeCouncil.Consider(pose.Home, Now)!;
            Assert.Equal(able0.Count - StrikeCouncil.HomeGuard(able0.Count), counsel.Fighters);
            Assert.Equal(able0.Count, counsel.Able);

            Launch(pose, counsel);
            Assert.True(PunitiveStrike.AbleFighters(pose.Home).Count >= StrikeCouncil.HomeGuard(able0.Count));

            // A town of two fit to fight keeps both.
            Pose small = NewWorld();
            (Faction b2, _) = Band(small, SmallBand);
            Raided(small, b2, StrikeCouncil.RaidsToProvoke);
            List<Pawn> fit = PunitiveStrike.AbleFighters(small.Home);
            foreach (Pawn p in fit.Skip(StrikeCouncil.MinHomeGuard)) p.ageTracker.DebugSetAge(PunitiveStrike.MaxFightingAge + 5);
            Assert.Equal(StrikeCouncil.MinHomeGuard, PunitiveStrike.AbleFighters(small.Home).Count);
            Assert.Null(StrikeCouncil.Consider(small.Home, Now));
        }

        // ---- bound ----

        [Fact]
        public void A_truce_peace_or_pact_holds_the_town_back()
        {
            Pose pose = NewWorld();
            (Faction band, _) = Band(pose, SmallBand);
            Raided(pose, band, StrikeCouncil.RaidsToProvoke);
            Assert.NotNull(StrikeCouncil.Consider(pose.Home, Now));

            pose.Player.GetOrAddRelation(band).truceUntilTick = Now + GenDate.TicksPerYear;
            Assert.Null(StrikeCouncil.Consider(pose.Home, Now));
            pose.Player.GetOrAddRelation(band).truceUntilTick = -1;
            band.GetOrAddRelation(pose.Player).truceUntilTick = Now + GenDate.TicksPerYear;
            Assert.Null(StrikeCouncil.Consider(pose.Home, Now));
            band.GetOrAddRelation(pose.Player).truceUntilTick = -1;
            Assert.NotNull(StrikeCouncil.Consider(pose.Home, Now));

            pose.Player.SetRelationDirect(band, FactionRelationKind.Neutral, 0);
            Assert.Null(StrikeCouncil.Consider(pose.Home, Now));
        }

        [Fact]
        public void A_non_aggression_pact_holds_the_town_back()
        {
            Pose pose = NewWorld();
            var empire = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Empire", "F_Empire");
            Find.FactionManager.Add(empire);
            pose.World.factions.Add(empire);
            var seat = new Settlement(WorldObjectDefOf.Settlement, FreeTile(pose, 2), empire, "Empire outpost", 0);
            seat.AddStatisticalPeople(SmallBand);
            pose.World.worldObjects.Add(seat);
            pose.Player.SetRelationDirect(empire, FactionRelationKind.Hostile, -100);
            Raided(pose, empire, StrikeCouncil.RaidsToProvoke);
            Assert.NotNull(StrikeCouncil.Consider(pose.Home, Now));

            pose.Player.SetRelationDirect(empire, FactionRelationKind.Neutral, -20);
            TreatyDef pact = DefDatabase<TreatyDef>.AllDefsListForReading.First(d => d.nonAggression);
            Assert.True(pose.Player.SignTreaty(empire, pact));
            pose.Player.SetRelationDirect(empire, FactionRelationKind.Hostile, -100);
            Assert.Null(StrikeCouncil.Consider(pose.Home, Now));
        }

        [Fact]
        public void A_camp_beyond_our_march_is_not_marched_on()
        {
            Pose pose = NewWorld();
            (Faction band, Settlement camp) = Band(pose, SmallBand);
            Raided(pose, band, StrikeCouncil.RaidsToProvoke);
            float days = PunitiveStrike.MarchDays(pose.Home, camp, pose.Player);
            Assert.NotNull(StrikeCouncil.Consider(pose.Home, Now));

            float saved = pose.Player.def.maxRaidTravelDays;
            try
            {
                pose.Player.def.maxRaidTravelDays = days / 2f;
                Assert.Null(StrikeCouncil.Consider(pose.Home, Now));
            }
            finally
            {
                pose.Player.def.maxRaidTravelDays = saved;
            }
        }

        // ---- one campaign at a time ----

        [Fact]
        public void One_party_at_a_time_and_one_campaign_a_year()
        {
            Pose pose = NewWorld();
            (Faction first, _) = Band(pose, SmallBand, "First");
            (Faction second, Settlement secondCamp) = Band(pose, SmallBand, "Second", reachIndex: 5);
            Raided(pose, first, StrikeCouncil.RaidsToProvoke + 1);
            Raided(pose, second, StrikeCouncil.RaidsToProvoke);

            StrikeCounsel counsel = StrikeCouncil.Consider(pose.Home, Now)!;
            Assert.Same(first, counsel.Camp.faction); // the worse raider first
            StrikeParty party = Launch(pose, counsel);
            Assert.Equal(party.DepartTick, Ledger.LastStrikeTick(pose.Home.tile));
            Assert.Null(StrikeCouncil.Consider(pose.Home, Now)); // the party is away

            Find.TickManager.DebugSetTicksGame(party.ArriveTick);
            party.Tick(pose.World);
            Find.TickManager.DebugSetTicksGame(party.ReturnTick);
            party.Tick(pose.World);
            Assert.True(party.Finished);
            Raided(pose, second, StrikeCouncil.RaidsToProvoke);
            Assert.Null(StrikeCouncil.Consider(pose.Home, Now)); // home, but resting

            Find.TickManager.DebugSetTicksGame(party.DepartTick + StrikeCouncil.RestTicks);
            Raided(pose, second, StrikeCouncil.RaidsToProvoke);
            StrikeCounsel? next = StrikeCouncil.Consider(pose.Home, Now);
            Assert.NotNull(next);
            Assert.Same(secondCamp, next!.Camp);
        }

        // ---- nobody's hand but the player's ----

        [Fact]
        public void Nothing_in_the_simulation_sends_a_party_by_itself_however_provoked_the_town()
        {
            Pose pose = NewWorld();
            (Faction band, _) = Band(pose, SmallBand);
            Raided(pose, band, StrikeCouncil.RaidsToProvoke + 2);
            Assert.NotNull(StrikeCouncil.Consider(pose.Home, Now));

            for (int i = 0; i < GenDate.TicksPerDay; i++) pose.Game.TickManager.DoSingleTick();

            Assert.Empty(PunitiveStrike.Underway());
            Assert.DoesNotContain(pose.World.worldObjects, o => o is StrikeParty);
            Assert.Equal(-1, Ledger.LastStrikeTick(pose.Home.tile));
        }

        // ---- save and load ----

        [Fact]
        public void Scribe_round_trip_keeps_the_grievances_and_the_rest_and_the_same_counsel()
        {
            Pose pose = NewWorld();
            (Faction band, Settlement camp) = Band(pose, SmallBand);
            (Faction other, _) = Band(pose, 40, "Others", reachIndex: 4);
            Raided(pose, band, StrikeCouncil.RaidsToProvoke);
            Raided(pose, other, 1);
            Ledger.Notify_StrikeLaunched(pose.Home.tile + 100000, Now - 5);
            StrikeCounsel before = StrikeCouncil.Consider(pose.Home, Now)!;
            int now = Now;

            string xml = Scribe.SaveToString(pose.Game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            RaidGrievances again = loaded.Storyteller.raidGrievances;
            Faction band2 = Find.FactionManager.AllFactionsListForReading.Single(f => f.loadID == band.loadID);
            Faction other2 = Find.FactionManager.AllFactionsListForReading.Single(f => f.loadID == other.loadID);
            Assert.Equal(StrikeCouncil.RaidsToProvoke, again.RaidsBy(pose.Home.tile, band2, now));
            Assert.Equal(1, again.RaidsBy(pose.Home.tile, other2, now));
            Assert.Equal(now - 5, again.LastStrikeTick(pose.Home.tile + 100000));
            Assert.Equal(-1, again.LastStrikeTick(pose.Home.tile));

            Settlement home = loaded.World!.worldObjects.OfType<Settlement>().Single(s => s.tile == pose.Home.tile);
            StrikeCounsel after = StrikeCouncil.Consider(home, now)!;
            Assert.Equal(before.Camp.tile, after.Camp.tile);
            Assert.Equal(before.Fighters, after.Fighters);
            Assert.Equal(before.WinChance, after.WinChance);
            Assert.Equal(camp.tile, after.Camp.tile);
        }
    }
}
