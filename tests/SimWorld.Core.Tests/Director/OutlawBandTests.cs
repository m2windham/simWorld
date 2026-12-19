using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A town at peace with every people still meets outlaws (backlog 127).
    ///
    /// <para/><b>What this suite exists to stop happening again.</b> The third blind playtest's builder, trader and
    /// rusher each signed a pact with their one hostile neighbour by day 50 and were never raided again: a
    /// civilization with a treaty in its pocket had no danger left in the world. Real peace never worked that way.
    /// Rome kept its legions busy with <i>latrones</i> inside a peaceful empire, England's forests held outlaws in
    /// every reign, and the highwayman outlived the musket. So when no people can raid the town, an outlaw band may
    /// come in its place (<see cref="OutlawBand"/>): smaller than a war party, bound by no treaty, and never one
    /// that can be paid off. A town with an enemy in reach is untouched, down to the draws it makes.
    ///
    /// <para/>Expectations read the constants the code uses, never a tuned literal.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawBandTests : ContentTestBase
    {
        public OutlawBandTests(CoreContentFixture content) : base(content)
        {
        }

        private sealed class Pose
        {
            public CoreWorld World = null!;
            public Faction Player = null!;
            public Settlement Home = null!;
            public CivilizationTarget Civ = null!;
            public List<int> Reachable = null!;
        }

        /// <summary>A generated world with every born people retired: nobody can raid the player's seat.</summary>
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
            var civ = new CivilizationTarget(Find.Storyteller);
            civ.SetSettlements(new[] { home });
            var reachable = new List<(int Tile, float Cost)>();
            WorldGrid grid = world.grid;
            for (int b = 0; b < grid.TilesCount; b++)
            {
                if (b == home.tile || grid.Tiles[b].WaterCovered) continue;
                if (SeaLanes.TryRoute(grid, home.tile, b, SeaReach.Coastal, out float cost)) reachable.Add((b, cost));
            }
            return new Pose
            {
                World = world, Player = player, Home = home, Civ = civ,
                Reachable = reachable.OrderBy(x => x.Cost).Select(x => x.Tile).ToList(),
            };
        }

        private static FactionDef Reavers => DefDatabase<FactionDef>.GetNamed("RoughOutlanders");

        private static Faction Band(Pose pose, int people)
        {
            var band = new Faction(Reavers, "Reavers", "F_Reavers");
            Find.FactionManager.Add(band);
            pose.Player.SetRelationDirect(band, FactionRelationKind.Hostile, -100);
            var camp = new Settlement(WorldObjectDefOf.Settlement, pose.Reachable[2], band, "Reavers camp", 0);
            camp.AddStatisticalPeople(people);
            pose.World.worldObjects.Add(camp);
            return band;
        }

        private static void ToDay(float day) =>
            Find.TickManager.DebugSetTicksGame((int)(day * GenDate.TicksPerDay));

        /// <summary>The first day past every earliest-raid day that no raid lull holds (raiders sit out the winter
        /// before industry, <see cref="RaidingSeason"/>, and outlaws with them).</summary>
        private static void ToOpenDay(Pose pose)
        {
            for (float day = PastEarliest; day < PastEarliest + GenDate.DaysPerYear; day++)
            {
                ToDay(day);
                if (!IncidentWorker_RaidEnemy.InLull(pose.Civ)) return;
            }
            throw new InvalidOperationException("no day in a year free of a raid lull");
        }

        private static float PastEarliest => Math.Max(OutlawBand.EarliestDay, Reavers.earliestRaidDays) + 1f;

        private static IncidentWorker_RaidEnemy Worker => (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

        private static bool CanFire(Pose pose) =>
            IncidentDefOf.RaidEnemy.Worker.CanFireNow(new IncidentParms { target = pose.Civ, points = 400f });

        /// <summary>Fires <paramref name="tries"/> unforced raids and tallies who came.</summary>
        private static (int outlaws, int other, int keptHome) Fire(Pose pose, int tries, float points = 300f)
        {
            int outlaws = 0, other = 0, keptHome = 0;
            for (int i = 0; i < tries; i++)
            {
                bool fired = Worker.TryExecute(new IncidentParms { target = pose.Civ, points = points });
                Assert.Null(Worker.LastDemanded);
                if (fired && OutlawBand.Is(Worker.LastRaidFaction)) outlaws++;
                else if (fired) other++;
                else keptHome++;
            }
            return (outlaws, other, keptHome);
        }

        // ---- the content ----

        [Fact]
        public void The_outlaws_are_a_hidden_permanent_enemy_that_no_world_generates()
        {
            FactionDef? def = OutlawBand.Def;
            Assert.NotNull(def);
            Assert.True(def!.hidden, "outlaws are nobody's people: they must never be listed or met");
            Assert.True(def.permanentEnemy);
            Assert.False(def.canMakeRandomly);
            Assert.Contains(def.pawnGroupMakers!, m => m.kindDef == PawnGroupKindDefOf.Combat);
        }

        // ---- a town at peace ----

        [Fact]
        public void A_town_no_people_can_raid_still_meets_outlaws()
        {
            Pose pose = NewWorld("1");
            ToOpenDay(pose);
            Assert.True(CanFire(pose), "a town at peace with everyone still has something to fear");

            (int outlaws, int other, int keptHome) = Fire(pose, 40);
            Assert.Equal(0, other);
            Assert.True(outlaws > 0, "no outlaws came in 40 tries");
            Assert.True(keptHome > 0, "outlaws came every time: they should be rarer than a war party");

            Faction band = Find.FactionManager.AllFactionsListForReading.Single(f => OutlawBand.Is(f));
            Assert.True(band.HostileTo(pose.Player));
            Assert.Same(band, OutlawBand.GetOrMake());
        }

        [Fact]
        public void Outlaws_do_not_come_to_a_town_in_its_first_days()
        {
            Pose pose = NewWorld("1");
            ToDay(OutlawBand.EarliestDay - 1f);
            Assert.False(OutlawBand.CanCome(pose.Civ));
            Assert.False(CanFire(pose));
        }

        [Fact]
        public void An_outlaw_band_is_held_to_a_share_of_the_town_however_rich_it_is()
        {
            Pose pose = NewWorld("1");
            ToOpenDay(pose);
            int people = pose.Civ.PlayerPawnsForStoryteller.Count(p => !p.Dead);
            int cap = OutlawBand.BandCap(people);
            Assert.InRange(cap, OutlawBand.MinBand, OutlawBand.MaxBand);

            int seen = 0;
            for (int i = 0; i < 40 && seen == 0; i++)
            {
                if (Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 20_000f }) && Worker.LastOutlaws)
                {
                    // A band too small for the town keeps to the roads and robs its carts instead (OutlawRoads).
                    int band = Worker.LastRaidPawns?.Count ?? Worker.LastRoadRobbery!.Value.Band;
                    Assert.InRange(band, 1, cap);
                    seen++;
                }
            }
            Assert.True(seen > 0, "no outlaw band came in 40 tries");
        }

        [Fact]
        public void The_band_cap_grows_with_the_town_and_stops_at_its_ceiling()
        {
            Assert.Equal(OutlawBand.MinBand, OutlawBand.BandCap(0));
            Assert.True(OutlawBand.BandCap(40) > OutlawBand.BandCap(10));
            Assert.Equal(OutlawBand.MaxBand, OutlawBand.BandCap(10_000));

            var squad = Enumerable.Range(0, OutlawBand.MaxBand + 5).Select(_ => NewHuman()).ToList();
            Assert.Equal(OutlawBand.MaxBand + 5 - OutlawBand.MinBand, OutlawBand.HoldToBand(squad, null));
            Assert.Equal(OutlawBand.MinBand, squad.Count);
        }

        [Fact]
        public void The_letter_says_why_outlaws_came_and_names_no_people()
        {
            Pose pose = NewWorld("1");
            ToOpenDay(pose);
            Faction outlaws = OutlawBand.GetOrMake();
            Assert.Equal(OutlawBand.Why, RaidCause.Describe(outlaws, null));
        }

        // ---- a town with an enemy, or with a treaty ----

        [Fact]
        public void A_town_with_an_enemy_in_reach_never_meets_outlaws()
        {
            Pose pose = NewWorld("1");
            Faction band = Band(pose, 400);
            ToOpenDay(pose);

            (int outlaws, int other, _) = Fire(pose, 30);
            Assert.Equal(0, outlaws);
            Assert.True(other > 0, "the hostile band never raided");
            Assert.DoesNotContain(Find.FactionManager.AllFactionsListForReading, f => OutlawBand.Is(f));
        }

        [Fact]
        public void A_town_whose_only_enemy_is_sworn_meets_outlaws_and_never_that_enemy()
        {
            Pose pose = NewWorld("1");
            Faction band = Band(pose, 400);
            ToOpenDay(pose);
            band.GrantTruce(pose.Player, GenDate.TicksPerYear);
            Assert.True(IncidentWorker_RaidEnemy.Sworn(band));

            int byBand = 0, byOutlaws = 0;
            for (int i = 0; i < 40; i++)
            {
                if (!Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 300f })) continue;
                if (ReferenceEquals(Worker.LastRaidFaction, band)) byBand++;
                else if (OutlawBand.Is(Worker.LastRaidFaction)) byOutlaws++;
            }
            Assert.Equal(0, byBand);
            Assert.True(byOutlaws > 0, "the truce left the town with no danger at all");
        }

        [Fact]
        public void A_treaty_binds_peoples_and_never_the_outlaws()
        {
            Pose pose = NewWorld("1");
            ToOpenDay(pose);
            Faction outlaws = OutlawBand.GetOrMake();
            Assert.True(outlaws.HostileTo(pose.Player));
            Assert.True(outlaws.def.permanentEnemy, "outlaws have no chief to sign for them");
        }

        // ---- saving ----

        [Fact]
        public void Scribe_round_trip_keeps_one_outlaw_band()
        {
            Pose pose = NewWorld("1");
            ToOpenDay(pose);
            Faction outlaws = OutlawBand.GetOrMake();
            Assert.Contains(outlaws, pose.World.factions);

            string xml = Scribe.SaveToString(pose.World, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Faction back = Assert.Single(loaded.factions, f => OutlawBand.Is(f));
            Assert.Equal(outlaws.name, back.name);
            Assert.True(back.def.hidden);
        }
    }
}
