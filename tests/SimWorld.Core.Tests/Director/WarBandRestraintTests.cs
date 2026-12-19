using System.Collections.Generic;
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
    /// A people too few to take the town keeps its men at home (round 4 engagement review: a tribe threw bands of
    /// three at a town of thirty every fortnight, and every one of those raids weighed nothing).
    /// </summary>
    [Collection("GlobalDefs")]
    public class WarBandRestraintTests : ContentTestBase
    {
        public WarBandRestraintTests(CoreContentFixture content) : base(content)
        {
        }

        private static FactionDef Reavers => DefDatabase<FactionDef>.GetNamed("RoughOutlanders");

        /// <summary>A hostile people that is not a raiding band, so it raids without sending a tribute demand first
        /// (Quests.BandTribute asks only of permanent enemies).</summary>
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
            Find.TickManager.DebugSetTicksGame((int)((System.Math.Max(Reavers.earliestRaidDays, Outlanders.earliestRaidDays) + 1f) * GenDate.TicksPerDay));
            var civ = new CivilizationTarget(Find.Storyteller);
            civ.SetSettlements(new[] { home });
            Find.LetterStack = new LetterStack();
            return (civ, band);
        }

        private static bool Draw(CivilizationTarget civ, float points) =>
            Worker.TryExecute(new IncidentParms { target = civ, points = points });

        private static int ToldLetters() =>
            Find.LetterStack.LettersListForReading.Count(l => l.label.StartsWith("Too few to come"));

        [Fact]
        public void Too_few_is_less_than_half_of_the_muster()
        {
            Assert.False(WarBandRestraint.TooFew(10, 10));
            Assert.False(WarBandRestraint.TooFew(10, 5));
            Assert.True(WarBandRestraint.TooFew(10, 4));
            Assert.True(WarBandRestraint.TooFew(12, 3));
            Assert.False(WarBandRestraint.TooFew(0, 0), "nothing mustered is not a people held back");
        }

        [Fact]
        public void A_band_too_small_for_the_town_stays_home_and_the_town_is_told_once()
        {
            (CivilizationTarget civ, Faction band) = Pose(10); // fields three
            Assert.False(Draw(civ, 20_000f));
            Assert.Same(band, Worker.LastKeptHome);
            Assert.Equal(1, ToldLetters());
            Assert.True(Find.Storyteller.raidAftermath.Restraint.Told(band));

            Assert.False(Draw(civ, 20_000f));
            Assert.Equal(1, ToldLetters());
        }

        [Fact]
        public void A_band_that_can_field_most_of_the_party_still_comes_and_can_be_told_again_later()
        {
            (CivilizationTarget civ, Faction band) = Pose(10);
            Assert.False(Draw(civ, 20_000f));
            Assert.True(Find.Storyteller.raidAftermath.Restraint.Told(band));

            Assert.True(Draw(civ, 60f), "a raid small enough for the band to field comes");
            Assert.Same(band, Worker.LastRaidFaction);
            Assert.False(Find.Storyteller.raidAftermath.Restraint.Told(band));
        }

        [Fact]
        public void A_raid_someone_aimed_still_comes_however_few_they_are()
        {
            (CivilizationTarget civ, Faction band) = Pose(10);
            Assert.True(Worker.TryExecute(new IncidentParms { target = civ, points = 20_000f, faction = band, forced = true }));
            Assert.InRange(Worker.LastRaidPawns!.Count, 1, WarBand.MaxFielded(band));
            Assert.Equal(0, ToldLetters());
        }

        [Fact]
        public void The_letter_promises_only_that_plunder_raids_stop()
        {
            (CivilizationTarget civ, Faction band) = Pose(10);
            Assert.False(Draw(civ, 20_000f));
            Letter told = Find.LetterStack.LettersListForReading.First(l => l.label.StartsWith("Too few to come"));
            // Round 6: "they keep to their own lands" was followed by a reprisal raid and a captive taken on the roads.
            Assert.DoesNotContain("keep to their own lands", told.text);
            Assert.Contains("revenge or a war can still bring them", told.text);
        }

        [Fact]
        public void Scribe_round_trip_keeps_who_has_been_told()
        {
            (CivilizationTarget civ, Faction band) = Pose(10);
            Assert.False(Draw(civ, 20_000f));
            RaidAftermath read = Scribe.Load<RaidAftermath>(
                Scribe.SaveToString(Find.Storyteller.raidAftermath, "raidAftermath"), "raidAftermath");
            Assert.True(read.Restraint.Told(band));
            Assert.False(read.Restraint.Notify_KeptHome(band, 3, 20));
        }
    }
}
