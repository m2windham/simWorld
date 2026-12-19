using SimWorld.Alerts;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A sighted war party stays in front of the player until it arrives (<see cref="Alert_WarPartyComing"/>): a town
    /// kept the beacon lit until the band came. The alert says what the watch told, never the true count or hour, and
    /// drops the band once it arrives or turns back.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WarPartyAlertTests : ContentTestBase
    {
        public WarPartyAlertTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
        }

        private static (Faction player, Faction band) Pair()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var band = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(band);
            player.SetRelationDirect(band, FactionRelationKind.Hostile, -100);
            return (player, band);
        }

        private static Settlement Town(int people)
        {
            var town = new Settlement(WorldObjectDefOf.Settlement, 7, null, "Ashford", 0);
            for (int i = 0; i < people; i++) town.AddCitizen(NewHuman("Ashford" + i));
            return town;
        }

        private static PendingWarParty Sight(Settlement town, Faction band, int size, int seed)
        {
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { town });
            RaidForewarning watch = Find.Storyteller.raidAftermath.Forewarning;
            Assert.True(watch.TryWarn(IncidentDefOf.RaidEnemy, new IncidentParms { target = target, points = 400f }, band, town,
                size, 0, "", true, new RandomStream(seed)));
            return watch.Pending[watch.Pending.Count - 1];
        }

        [Fact]
        public void A_sighted_band_is_listed_for_its_town_until_it_arrives()
        {
            (_, Faction band) = Pair();
            Settlement town = Town(4);
            PendingWarParty party = Sight(town, band, 6, 2);
            int now = Find.TickManager.TicksGame;

            Assert.Same(party, Assert.Single(Alert_WarPartyComing.Coming(town.tile, now)));
            Assert.Empty(Alert_WarPartyComing.Coming(town.tile + 1, now));
            Assert.Single(Alert_WarPartyComing.Coming(town.tile, party.arriveTick - 1));
            Assert.Empty(Alert_WarPartyComing.Coming(town.tile, party.arriveTick));
        }

        [Fact]
        public void A_band_that_turns_back_is_no_longer_coming()
        {
            (Faction player, Faction band) = Pair();
            Settlement town = Town(4);
            Sight(town, band, 6, 2);

            band.GrantTruce(player, GenDate.TicksPerYear);

            Assert.Empty(Alert_WarPartyComing.Coming(town.tile, Find.TickManager.TicksGame));
        }

        [Fact]
        public void The_line_gives_what_the_watch_told_and_not_the_truth()
        {
            (_, Faction band) = Pair();
            Settlement town = Town(4);
            for (int seed = 1; seed <= 20; seed++)
            {
                PendingWarParty p = Sight(town, band, 30, seed);
                int now = Find.TickManager.TicksGame;
                string line = Alert_WarPartyComing.Line(p, now);

                Assert.StartsWith("Rough (an army on campaign): " + RaidForewarning.RoughSize(p.toldSize) + ", from the west, expected ",
                    line);
                Assert.True(p.toldArriveTick > now, "seed " + seed);
                Assert.EndsWith(RaidForewarning.WhenText(p.ToldArriveTick - now) + ".", line);
                Assert.Equal("Rough (an army on campaign): " + RaidForewarning.RoughSize(p.toldSize)
                    + ", from the west, expected any hour now.", Alert_WarPartyComing.Line(p, p.ToldArriveTick));
            }
        }

        [Fact]
        public void An_old_save_without_the_told_hour_reads_the_true_one()
        {
            var p = new PendingWarParty { arriveTick = 5000 };
            Assert.Equal(5000, p.ToldArriveTick);
            p.toldArriveTick = 4000;
            Assert.Equal(4000, p.ToldArriveTick);
        }

        [Fact]
        public void The_alert_points_at_the_middle_of_each_edge_the_watch_named()
        {
            var map = new global::SimWorld.Map.Map(50, 40, global::SimWorld.Map.TerrainDefOf.Soil);
            var bands = new[]
            {
                new PendingWarParty { side = 0 },
                new PendingWarParty { side = 3 },
                new PendingWarParty { side = 0 },
                new PendingWarParty { side = -1 },
            };
            var cells = Alert_WarPartyComing.EdgeCells(bands, map);
            Assert.Equal(new[] { new global::SimWorld.Map.IntVec3(0, 0, 19), new global::SimWorld.Map.IntVec3(24, 0, 39) }, cells);
            Assert.Equal(new global::SimWorld.Map.IntVec3(49, 0, 19), RaidForewarning.EdgeMiddle(1, map));
            Assert.Equal(new global::SimWorld.Map.IntVec3(24, 0, 0), RaidForewarning.EdgeMiddle(2, map));
            Assert.Null(RaidForewarning.EdgeMiddle(-1, map));
            Assert.Null(RaidForewarning.EdgeMiddle(0, null));
        }

        [Fact]
        public void An_alert_about_places_is_up_only_with_a_place()
        {
            Assert.False(AlertReport.AtCells(null).Active);
            Assert.False(AlertReport.AtCells(new global::SimWorld.Map.IntVec3[0]).Active);
            AlertReport at = AlertReport.AtCells(new[] { new global::SimWorld.Map.IntVec3(0, 0, 5) });
            Assert.True(at.Active);
            Assert.Empty(at.Culprits);
            Assert.Single(at.Cells);
            Assert.Empty(AlertReport.ActiveWithoutCulprits.Cells);
        }
    }
}
