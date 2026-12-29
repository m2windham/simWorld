using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using SimWorld.World.Gen;
using SimWorld.World.Siting;

using Xunit;

namespace SimWorld.Tests.World
{
    /// <summary>
    /// Who turns up on an open frontier, and where a raiding band camps (backlog 68).
    ///
    /// <para/><b>What this suite exists to stop happening again.</b> Newcomers were drawn by the weight that shares
    /// a world out at its start, and the reaver band's 0.6 made it the first close neighbour on three seeds in four.
    /// Real frontiers filled mostly with farmers, herders and traders, with a raiding band among them now and then;
    /// and a band that lived by raiding did not pitch its camp within half a day of the people it raided, where it
    /// could be struck back before it could move.
    /// </summary>
    [Collection("GlobalDefs")]
    public class NewcomerMixTests : ContentTestBase
    {
        public NewcomerMixTests(CoreContentFixture content) : base(content)
        {
        }

        private static readonly string[] Seeds = { "lone-a", "lone-b", "lone-c", "lone-d", "lone-e", "lone-f", "lone-g", "lone-h" };

        /// <summary>
        /// In every age, a raiding band is the exception among newcomers: more than none, at most one in five. The
        /// band, not the literal weight, is the contract. Every kind of people can arrive in any age (every people
        /// lives in the world's age), so the newcomers a lone town's frontier draws from are read off the real
        /// eligibility in the first age and the last.
        /// </summary>
        [Fact]
        public void Raiding_bands_are_a_minority_of_the_newcomers_in_every_age()
        {
            global::SimWorld.World.World world = WorldGenerator.GenerateWorld(
                "newcomer-mix", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal, OverallPopulation.Normal, "Test", 3,
                soloStart: true);
            for (int age = 0; age < 2; age++)
            {
                if (age == 1) Find.ResearchManager.DebugSetAllProjectsFinished();
                var eligible = EmergenceManager.EligibleFactionDefs(world).ToList();
                float raiders = eligible.Where(d => d.permanentEnemy).Sum(d => d.NewcomerWeight);
                Assert.True(raiders > 0f, "no raiding band can arrive in age " + age);
                float share = raiders / eligible.Sum(d => d.NewcomerWeight);
                Assert.InRange(share, 0.01f, 0.2f);
            }
        }

        [Fact]
        public void A_def_that_sets_no_newcomer_weight_arrives_by_its_world_generation_weight()
        {
            var plain = new FactionDef { defName = "TestPlain", settlementGenerationWeight = 0.7f };
            Assert.Equal(0.7f, plain.NewcomerWeight);
            var set = new FactionDef { defName = "TestSet", settlementGenerationWeight = 0.7f, newcomerWeight = 0.1f };
            Assert.Equal(0.1f, set.NewcomerWeight);
        }

        /// <summary>
        /// A raiding band camps at least <see cref="EmergenceTuning.RaiderCampMinDays"/> from the settlements already
        /// there where the land in reach allows it, and in the farther half of that land where it does not, yet always
        /// within reach of them. Run on the arc bench's small worlds (where nothing in reach lies two days off) and on
        /// larger ones (where much does).
        /// </summary>
        [Theory]
        [InlineData(3)]
        [InlineData(4)]
        public void A_raiding_band_camps_at_the_edge_of_reach_never_on_the_doorstep(int subdivision)
        {
            FactionDef reavers = DefDatabase<FactionDef>.AllDefsListForReading.First(d => d.permanentEnemy && d.canMakeRandomly);
            SiteWeightDef weights = SiteWeightDef.ForEra(Find.ResearchManager.CurrentEra)!;
            Assert.NotNull(weights);
            int within = 0, twoDays = 0, couldTwoDays = 0;
            foreach (string seed in Seeds)
            {
                Find.TickManager = new TickManager();
                global::SimWorld.World.World world = LoneTown(seed, subdivision);
                Settlement home = world.Settlements.Single();
                Assert.True(EmergenceManager.TryPickNewcomerSite(world, reavers, world.worldObjects, weights, out int camp));

                Dictionary<int, float> days = MigrationReach.TravelDaysWithin(
                    world.grid, new[] { home.tile },
                    SimWorld.Director.RaidReach.SeaReachOf(reavers.techLevel), EmergenceTuning.MigrationReachDays);
                if (!days.TryGetValue(camp, out float d)) continue;
                within++;
                var land = days.Where(kv => !world.grid.Tiles[kv.Key].WaterCovered && kv.Key != home.tile).Select(kv => kv.Value).OrderBy(x => x).ToList();
                // Never in the nearer part of the land in reach (the code's own cut is the median; this reads a
                // shade lower, because it counts land the code's candidate list may leave out).
                float floor = land[(int)(land.Count * 0.4f)];
                Assert.True(d >= floor, seed + ": camp " + d + " days from the town, the nearer part ends at " + floor);
                if (land.Count(x => x >= EmergenceTuning.RaiderCampMinDays) >= 20)
                {
                    couldTwoDays++;
                    if (d >= EmergenceTuning.RaiderCampMinDays) twoDays++;
                }
            }
            // Where there is room two days out, the band mostly camps there.
            Assert.True(twoDays * 2 >= couldTwoDays, twoDays + " of " + couldTwoDays + " camped two days out where they could");
            // An island with no room for a camp is the honest exception: then it camps where it can.
            Assert.True(within >= Seeds.Length - 1, "within reach on " + within + " of " + Seeds.Length);
        }

        /// <summary>Farmers are held to no such distance: across the same seeds, some settle nearer than any raiding
        /// band may, because the best land is often next door.</summary>
        [Fact]
        public void Farmers_settle_where_the_land_is_best_however_near()
        {
            FactionDef farmers = DefDatabase<FactionDef>.GetNamed("TribalCivilization");
            SiteWeightDef weights = SiteWeightDef.ForEra(Find.ResearchManager.CurrentEra)!;
            int nearer = 0;
            foreach (string seed in Seeds)
            {
                Find.TickManager = new TickManager();
                global::SimWorld.World.World world = LoneTown(seed, 3);
                Settlement home = world.Settlements.Single();
                Assert.True(EmergenceManager.TryPickNewcomerSite(world, farmers, world.worldObjects, weights, out int site));
                Dictionary<int, float> days = MigrationReach.TravelDaysWithin(
                    world.grid, new[] { home.tile },
                    SimWorld.Director.RaidReach.SeaReachOf(farmers.techLevel), EmergenceTuning.MigrationReachDays);
                var land = days.Values.OrderBy(x => x).ToList();
                if (days.TryGetValue(site, out float d) && d < land[land.Count / 2]) nearer++;
            }
            Assert.True(nearer > 0, "no farmer settled in the nearer half of the land on any seed");
        }

        private static global::SimWorld.World.World LoneTown(string seed, int subdivision)
        {
            global::SimWorld.World.World world = WorldGenerator.GenerateWorld(seed, 0.3f, OverallRainfall.Normal, OverallTemperature.Normal, OverallPopulation.Normal, "Test", subdivision, soloStart: true);
            Faction player = world.factions.First();
            var rand = new RandomStream(GenText.StableStringHash(seed + "-player-settlement"));
            int tile = world.grid.Tiles
                .Select((t, i) => (tile: t, index: i))
                .First(x => !x.tile.WaterCovered && x.tile.biome != null && x.tile.biome.canBuildBase).index;
            SettlementFounder.FoundColony(world, tile, player, SettlementTuning.EstablishedColonyPopulationRange.min, rand, recordChronicle: false);
            return world;
        }
    }
}
