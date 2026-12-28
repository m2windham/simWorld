using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Who can reach whom to raid them, and which town a raid falls on (<see cref="RaidReach"/>, backlog 15).
    ///
    /// <para/><b>What this suite exists to stop happening again.</b> The raid director picked its raider by
    /// hostility and commonality alone, so a Stone Age tribe on another continent raided a settlement it had no
    /// boat to reach, and the town hit was chosen by population alone, so the capital was raided as often as
    /// the frontier town facing the enemy. Tribute had the same blind spot, and said so in its own doc.
    ///
    /// <para/>The worlds here are real generated worlds (seeded, so the same every run), at the arc bench's
    /// size. Whole-world journeys on them are under a day by the caravan reckoning, so the distance limit is
    /// pinned with a def that sets its own short reach; the water rule is pinned on a real strait.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RaidReachTests : ContentTestBase
    {
        public RaidReachTests(CoreContentFixture content) : base(content)
        {
        }

        // ---- fixtures ----

        private sealed class Pose
        {
            public Game Game = null!;
            public CoreWorld World = null!;
            public Faction Player = null!;
            public Settlement Home = null!;
            public CivilizationTarget Civ = null!;
        }

        /// <summary>A generated world at the arc bench's size, with every faction it was born with retired so
        /// that only the ones a test adds can raid, and the player's civilization posed with its seat.</summary>
        private static Pose NewWorld(string seed)
        {
            Game game = Game.NewGame(SimWorld.Scenario.ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: false, bandSize: 20);
            Faction player = Find.FactionManager.OfPlayer!;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (!ReferenceEquals(f, player)) f.defeated = true;
            }
            Settlement home = game.CivilizationTarget.Seat!;
            var civ = new CivilizationTarget(Find.Storyteller);
            civ.SetSettlements(new[] { home });
            return new Pose { Game = game, World = game.World!, Player = player, Home = home, Civ = civ };
        }

        private static Faction Raider(Pose pose, FactionDef def, string name, int tile, int people = 30)
        {
            var faction = new Faction(def, name, "F_" + name);
            Find.FactionManager.Add(faction);
            pose.Player.SetRelationDirect(faction, FactionRelationKind.Hostile, -100);
            AddSettlement(pose, faction, tile, people, name + " seat");
            return faction;
        }

        private static Settlement AddSettlement(Pose pose, Faction faction, int tile, int people, string name)
        {
            var s = new Settlement(WorldObjectDefOf.Settlement, tile, faction, name, 0);
            s.AddStatisticalPeople(people);
            pose.World.worldObjects.Add(s);
            return s;
        }

        private static FactionDef Def(string defName) => DefDatabase<FactionDef>.GetNamed(defName);

        /// <summary>A land tile only an open-sea crossing reaches from <paramref name="from"/>: no coast to
        /// follow, but a route once ships can leave sight of land.</summary>
        private static int AcrossOpenSea(CoreWorld world, int from)
        {
            WorldGrid grid = world.grid;
            for (int b = 0; b < grid.TilesCount; b++)
            {
                if (grid.Tiles[b].WaterCovered) continue;
                if (!SeaLanes.TryRoute(grid, from, b, SeaReach.Coastal, out _) && SeaLanes.TryRoute(grid, from, b, SeaReach.Open, out _)) return b;
            }
            throw new InvalidOperationException("this seed's world has no open-sea strait from the home tile");
        }

        /// <summary>Land tiles a coast-hugging raider at <paramref name="from"/> can reach, by days, nearest first.</summary>
        private static List<(int Tile, float Days)> CoastalReachable(CoreWorld world, int from)
        {
            var list = new List<(int, float)>();
            WorldGrid grid = world.grid;
            for (int b = 0; b < grid.TilesCount; b++)
            {
                if (b == from || grid.Tiles[b].WaterCovered) continue;
                if (SeaLanes.TryRoute(grid, from, b, SeaReach.Coastal, out float cost)) list.Add((b, cost));
            }
            return list.OrderBy(x => x.Item2).ToList();
        }

        private static bool CanFire(CivilizationTarget civ) =>
            IncidentDefOf.RaidEnemy.Worker.CanFireNow(new IncidentParms { target = civ, points = 400f });

        // ---- the ages ----

        [Fact]
        public void Reach_widens_with_the_age_over_water_and_overland()
        {
            // Every people reckons its reach by the age it lives in (FactionAdvancement.TechLevelOf), not by its
            // def: the borderland people's def says Industrial, and in the stone age it still walks and paddles.
            var people = new Faction(Def("OutlanderCivilization"), "Steam", "F_Steam");
            Assert.Equal(TechLevel.Industrial, people.def.techLevel);

            // Before industry, along the coast (canoes and longships both); from it, across open sea.
            Assert.Equal(TechLevel.Neolithic, FactionAdvancement.TechLevelOf(people));
            Assert.Equal(SeaReach.Coastal, RaidReach.SeaReachOf(people));
            float stone = RaidReach.MaxTravelDays(people);

            global::SimWorld.Tests.Factions.WorldAge.In("Industrial"); // armed with the medieval age it has mastered
            Assert.Equal(TechLevel.Medieval, FactionAdvancement.TechLevelOf(people));
            Assert.Equal(SeaReach.Coastal, RaidReach.SeaReachOf(people));
            float middle = RaidReach.MaxTravelDays(people);

            global::SimWorld.Tests.Factions.WorldAge.In("Information"); // armed with the industrial age
            Assert.Equal(SeaReach.Open, RaidReach.SeaReachOf(people));

            // A war party on foot is out for days, a host for weeks, and rail and steam have no limit.
            Assert.True(stone < middle);
            Assert.True(float.IsPositiveInfinity(RaidReach.MaxTravelDays(people)));
        }

        // ---- over water ----

        [Fact]
        public void A_stone_age_people_across_open_sea_cannot_raid_and_an_industrial_one_there_can()
        {
            Pose pose = NewWorld("1");
            int strait = AcrossOpenSea(pose.World, pose.Home.tile);
            SetDay(Def("OutlanderCivilization").earliestRaidDays);

            Faction tribe = Raider(pose, Def("TribalCivilization"), "Tribe", strait);
            Assert.False(RaidReach.Reaches(tribe, pose.Home));
            // An empire large enough to keep sending war parties after the first ones are bled (WarBandRestraint:
            // a people of thirty, beaten back raid after raid, stops coming). In the stone age it has no ship for
            // open sea either, whatever its def says.
            Faction empire = Raider(pose, Def("OutlanderCivilization"), "Empire", strait, people: 300);
            Assert.False(RaidReach.Reaches(empire, pose.Home));
            Assert.False(CanFire(pose.Civ), "no enemy has a boat for the sea between, so no raid can fire");

            // Once the world (and the town with it) has mastered industry, steam crosses the strait.
            tribe.defeated = true;
            global::SimWorld.Tests.Factions.WorldAge.In("Information");
            Assert.True(RaidReach.Reaches(empire, pose.Home));
            Assert.True(CanFire(pose.Civ));

            // And the raid that fires is the one that can come.
            var worker = (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;
            for (int i = 0; i < 10; i++)
            {
                var parms = new IncidentParms { target = pose.Civ, points = 400f };
                Assert.True(worker.TryExecute(parms));
                Assert.Same(empire, worker.LastRaidFaction);
            }
        }

        // ---- how far ----

        [Fact]
        public void A_march_longer_than_its_war_parties_make_is_out_of_reach()
        {
            Pose pose = NewWorld("99");
            (int tile, _) = CoastalReachable(pose.World, pose.Home.tile).Last();
            Faction near = Raider(pose, Def("RoughOutlanders"), "Raiders", tile);
            Assert.True(RaidReach.TryTravelDays(near, pose.Home.tile, out float days));
            Assert.True(days > 0f && !float.IsPositiveInfinity(days));

            var shortDef = new FactionDef { defName = "TestShortReach", label = "short reach", techLevel = TechLevel.Medieval, maxRaidTravelDays = days / 2f };
            var longDef = new FactionDef { defName = "TestLongReach", label = "long reach", techLevel = TechLevel.Medieval, maxRaidTravelDays = days * 2f };
            Faction homebound = Raider(pose, shortDef, "Homebound", tile);
            Faction farRanging = Raider(pose, longDef, "FarRanging", tile);

            Assert.False(RaidReach.Reaches(homebound, pose.Home));
            Assert.True(RaidReach.Reaches(farRanging, pose.Home));
            Assert.Equal(days / 2f, RaidReach.MaxTravelDays(homebound));
        }

        // ---- which town ----

        [Fact]
        public void Raids_fall_on_the_frontier_more_often_than_on_the_far_town()
        {
            Pose pose = NewWorld("99");
            List<(int Tile, float Days)> reachable = CoastalReachable(pose.World, pose.Home.tile);
            int raiderTile = reachable[0].Tile;
            List<(int Tile, float Days)> fromRaider = CoastalReachable(pose.World, raiderTile)
                .Where(x => x.Tile != pose.Home.tile).ToList();
            Faction raider = Raider(pose, Def("RoughOutlanders"), "Raiders", raiderTile);

            // Two towns of ours the same size, one beside the raider and one across the world from it.
            Settlement frontier = AddSettlement(pose, pose.Player, fromRaider.First().Tile, 20, "Frontier");
            Settlement heartland = AddSettlement(pose, pose.Player, fromRaider.Last().Tile, 20, "Heartland");
            var civ = new CivilizationTarget(Find.Storyteller);
            civ.SetSettlements(new[] { frontier, heartland });

            Assert.True(RaidReach.TryTravelDays(raider, frontier.tile, out float nearDays));
            Assert.True(RaidReach.TryTravelDays(raider, heartland.tile, out float farDays));
            Assert.True(nearDays < farDays);

            var rand = new RandomStream(4242);
            int onFrontier = 0, onHeartland = 0;
            for (int i = 0; i < 600; i++)
            {
                Settlement? hit = RaidReach.ChooseTargetSettlement(civ, raider, rand);
                if (ReferenceEquals(hit, frontier)) onFrontier++;
                else if (ReferenceEquals(hit, heartland)) onHeartland++;
            }
            Assert.Equal(600, onFrontier + onHeartland);
            Assert.True(onFrontier > onHeartland, $"frontier {onFrontier}, heartland {onHeartland}");
            Assert.True(onHeartland > 0, "a far town is less likely to be raided, never safe");
        }

        [Fact]
        public void A_town_the_raider_cannot_reach_is_never_the_one_raided()
        {
            Pose pose = NewWorld("1");
            int strait = AcrossOpenSea(pose.World, pose.Home.tile);
            Faction tribe = Raider(pose, Def("TribalCivilization"), "Tribe", strait);

            // A colony of ours on the tribe's own shore, and the home town across the sea from it.
            Settlement colony = AddSettlement(pose, pose.Player, CoastalReachable(pose.World, strait)[0].Tile, 5, "Colony");
            var civ = new CivilizationTarget(Find.Storyteller);
            civ.SetSettlements(new[] { pose.Home, colony });

            Assert.True(RaidReach.CanRaid(tribe, civ), "the tribe reaches one town of ours, so it may raid us");
            var rand = new RandomStream(7);
            for (int i = 0; i < 200; i++) Assert.Same(colony, RaidReach.ChooseTargetSettlement(civ, tribe, rand));
        }

        [Fact]
        public void Nothing_to_measure_is_not_a_limit()
        {
            // A faction with no settlement, and a civilization posed with none: there is no journey, so the
            // raid director behaves as RimWorld's does.
            Pose pose = NewWorld("99");
            var homeless = new Faction(Def("TribalCivilization"), "Homeless", "F_Homeless");
            Assert.False(RaidReach.TryTravelDays(homeless, pose.Home.tile, out _));
            Assert.True(RaidReach.Reaches(homeless, pose.Home));
            Assert.True(RaidReach.CanRaid(homeless, new CivilizationTarget()));
        }

        // ---- tribute ----

        [Fact]
        public void A_power_that_cannot_raid_you_cannot_demand_tribute()
        {
            Pose pose = NewWorld("1");
            int strait = AcrossOpenSea(pose.World, pose.Home.tile);

            Faction tribe = Raider(pose, Def("TribalCivilization"), "Tribe", strait, people: 500);
            Faction empire = Raider(pose, Def("OutlanderCivilization"), "Empire", strait, people: 500);

            // In the stone age neither has a ship for open sea, whatever its def says.
            List<TributeDemanders.Candidate> candidates = TributeDemanders.Candidates();
            Assert.DoesNotContain(candidates, c => ReferenceEquals(c.Faction, tribe));
            Assert.DoesNotContain(candidates, c => ReferenceEquals(c.Faction, empire));

            // Once the world has mastered industry the strait is crossed, and the demand can come.
            global::SimWorld.Tests.Factions.WorldAge.In("Information");
            Assert.Contains(TributeDemanders.Candidates(), c => ReferenceEquals(c.Faction, empire));
        }

        private static void SetDay(int day) => Find.TickManager.DebugSetTicksGame(day * GenDate.TicksPerDay);
    }
}
