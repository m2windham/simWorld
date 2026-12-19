using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// When the only people in reach has told the town it is too few to come, the roads it no longer holds are open
    /// to outlaws (round 5 blind review, hands-off seed 99: once both neighbours stayed home, nothing came for the
    /// last 125 days of a 600-day run). The people is still asked on the other draws, so it comes again once its
    /// numbers have grown.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawsFillTheRoadsTests : ContentTestBase
    {
        public OutlawsFillTheRoadsTests(CoreContentFixture content) : base(content)
        {
        }

        private static FactionDef Outlanders => DefDatabase<FactionDef>.GetNamed("OutlanderCivilization");

        private static IncidentWorker_RaidEnemy Worker => (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

        private static (CivilizationTarget civ, Faction band) Pose(int people)
        {
            Game game = Game.NewGame(SimWorld.Scenario.ScenarioDefOf.TribalStart.scenario, "1", subdivisionOverride: 3, soloStart: false,
                startTile: global::SimWorld.Tests.Content.WrittenOnSite.OfPopulated("1"), bandSize: 20);
            Faction player = Find.FactionManager.OfPlayer!;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (!ReferenceEquals(f, player)) f.defeated = true;
            }
            CoreWorld world = game.World!;
            Settlement home = game.CivilizationTarget.Seat!;
            int near = Enumerable.Range(0, world.grid.TilesCount)
                .Where(t => t != home.tile && !world.grid.Tiles[t].WaterCovered
                    && SeaLanes.TryRoute(world.grid, home.tile, t, SeaReach.Coastal, out _))
                .OrderBy(t => { SeaLanes.TryRoute(world.grid, home.tile, t, SeaReach.Coastal, out float c); return c; })
                .Skip(2).First();
            var band = new Faction(Outlanders, "Hillfolk", "F_Hillfolk");
            Find.FactionManager.Add(band);
            player.SetRelationDirect(band, FactionRelationKind.Hostile, -100);
            var camp = new Settlement(WorldObjectDefOf.Settlement, near, band, "Hillfolk seat", 0);
            camp.AddStatisticalPeople(people);
            world.worldObjects.Add(camp);
            float earliest = System.Math.Max(System.Math.Max(Outlanders.earliestRaidDays, OutlawBand.EarliestDay), 30f);
            Find.TickManager.DebugSetTicksGame((int)((earliest + 1f) * GenDate.TicksPerDay));
            var civ = new CivilizationTarget(Find.Storyteller);
            civ.SetSettlements(new[] { home });
            Find.LetterStack = new LetterStack();
            return (civ, band);
        }

        private static void ClearLulls()
        {
            // Each draw is judged on its own: no respite after a robbery, no posse clearing the roads.
            Find.Storyteller.raidAftermath = new RaidAftermath();
        }

        [Fact]
        public void Once_the_people_in_reach_stays_home_outlaws_sometimes_take_its_turn()
        {
            (CivilizationTarget civ, Faction band) = Pose(10); // fields three
            Assert.False(Worker.TryExecute(new IncidentParms { target = civ, points = 20_000f }));
            Assert.True(Find.Storyteller.raidAftermath.Restraint.Told(band));

            int outlaws = 0, keptHome = 0;
            for (int i = 0; i < 40; i++)
            {
                // Every draw starts from "Hillfolk told the town" with no lull from the draw before.
                ClearLulls();
                Find.Storyteller.raidAftermath.Restraint.Notify_KeptHome(band, 3, 20);
                Worker.TryExecute(new IncidentParms { target = civ, points = 20_000f });
                if (Worker.LastOutlaws) outlaws++;
                else if (ReferenceEquals(Worker.LastKeptHome, band)) keptHome++;
            }
            Assert.InRange(outlaws, 5, 30);
            Assert.True(keptHome > 0, "on the other draws the people is asked again");
        }

        [Fact]
        public void A_people_that_has_not_told_the_town_keeps_the_draw_to_itself()
        {
            (CivilizationTarget civ, Faction band) = Pose(400); // fields a whole party
            for (int i = 0; i < 20; i++)
            {
                ClearLulls();
                Worker.TryExecute(new IncidentParms { target = civ, points = 300f });
                Assert.False(Worker.LastOutlaws);
            }
            Assert.False(Find.Storyteller.raidAftermath.Restraint.Told(band));
        }
    }
}
