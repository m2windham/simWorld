using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

// The production namespace SimWorld.Research shares its leaf segment with this test namespace (CLAUDE.md).
using EraDef = global::SimWorld.Research.EraDef;
using EraPacing = global::SimWorld.Research.EraPacing;
using IdeasSpread = global::SimWorld.Research.IdeasSpread;
using ResearchManager = global::SimWorld.Research.ResearchManager;
using ResearchProjectDef = global::SimWorld.Research.ResearchProjectDef;
using TickManager = global::SimWorld.Sim.TickManager;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// Ideas spread (backlog item 42): a town the world has outrun learns what the world already knows for less,
    /// the longer the world has known it, and a town on the ladder or ahead of it pays the frontier price unchanged.
    /// </summary>
    public class IdeasSpreadTests : ContentTestBase
    {
        private readonly ResearchManager manager;

        public IdeasSpreadTests(CoreContentFixture content) : base(content)
        {
            manager = new ResearchManager();
            Find.ResearchManager = manager;
        }

        private static EraDef Era(string defName) => DefDatabase<EraDef>.GetNamed(defName);

        /// <summary>Puts the town in <paramref name="era"/>, learning it: every project of the eras before it learned.</summary>
        private void TownIn(EraDef era)
        {
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading.ToList())
            {
                if (p.era != null && p.era.order < era.order && !manager.IsFinished(p)) manager.SetProjectFinishedForSetup(p);
            }
            Assert.Same(era, manager.CurrentEra);
        }

        private static void Day(float day) => Find.TickManager.DebugSetTicksGame((int)(day * GenDate.TicksPerDay));

        private static float Length(EraDef era) => era.intendedYears * GenDate.DaysPerYear;

        /// <summary>The day the world's clock leaves <paramref name="era"/> for the next.</summary>
        private static float WorldLeavesDay(EraDef era) =>
            global::SimWorld.Factions.FactionAdvancement.DayReached(era) + Length(era);

        [Fact]
        public void A_town_on_the_ladder_pays_the_frontier_price()
        {
            EraDef medieval = Era("Medieval");
            TownIn(medieval);
            Day(WorldLeavesDay(medieval) - 5f);

            Assert.Equal(0f, IdeasSpread.KnownShare(medieval));
            Assert.Equal(medieval.researchCostFactor, EraPacing.CostFactorFor(medieval.Projects[0]), 4);
        }

        [Fact]
        public void A_town_the_world_has_outrun_pays_less_the_longer_the_world_has_known_it()
        {
            EraDef medieval = Era("Medieval");
            TownIn(medieval);
            ResearchProjectDef project = medieval.Projects[0];
            float left = WorldLeavesDay(medieval);

            var prices = new List<float>();
            foreach (float share in new[] { 0.1f, 0.4f, 0.8f })
            {
                Day(left + share * Length(medieval));
                prices.Add(EraPacing.CostFactorFor(project));
            }

            Assert.True(prices[0] < medieval.researchCostFactor, $"Just after the world left it: {prices[0]}.");
            Assert.True(prices[1] < prices[0] && prices[2] < prices[1], string.Join(", ", prices));
            Assert.True(prices[2] > 1f, $"Most of an era on: {prices[2]}.");

            // An era behind the world, what is left costs what a mastered era's leftovers do.
            Day(left + Length(medieval) + 1f);
            Assert.Equal(1f, EraPacing.CostFactorFor(project), 4);
        }

        [Fact]
        public void A_town_ahead_of_the_world_pays_the_frontier_price()
        {
            EraDef industrial = Era("Industrial");
            TownIn(industrial);
            Day(global::SimWorld.Factions.FactionAdvancement.DayReached(Era("Medieval")) + 10f);

            Assert.Equal(industrial.researchCostFactor, EraPacing.CostFactorFor(industrial.Projects[0]), 4);
        }

        [Fact]
        public void Nothing_the_world_is_still_learning_is_cheaper()
        {
            EraDef medieval = Era("Medieval");
            EraDef industrial = Era("Industrial");
            TownIn(medieval);
            Day(WorldLeavesDay(medieval) + 60f);

            Assert.True(EraPacing.CostFactorFor(medieval.Projects[0]) < medieval.researchCostFactor);
            Assert.Equal(industrial.researchCostFactor, EraPacing.CostFactorFor(industrial.Projects[0]), 4);
        }

        [Fact]
        public void The_same_work_goes_further_for_a_town_left_behind()
        {
            EraDef medieval = Era("Medieval");
            TownIn(medieval);
            ResearchProjectDef project = medieval.Projects.First(p => p.CanStartNow);
            float left = WorldLeavesDay(medieval);

            Day(left - 1f);
            manager.CurrentProj = project;
            manager.ResearchPerformed(100f, null);
            float onPace = manager.GetProgress(project);

            Day(left + 0.5f * Length(medieval));
            manager.ResearchPerformed(100f, null);
            float behind = manager.GetProgress(project) - onPace;

            Assert.True(behind > onPace * 1.2f, $"100 points bought {onPace} on the ladder and {behind} half an era behind it.");
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_price()
        {
            // Nothing of its own to save: the price is read off the saved clock and the saved research.
            EraDef medieval = Era("Medieval");
            TownIn(medieval);
            Day(WorldLeavesDay(medieval) + 50f);
            float before = EraPacing.CostFactorFor(medieval.Projects[0]);

            string research = Scribe.SaveToString(Find.ResearchManager, "research");
            string ticks = Scribe.SaveToString(Find.TickManager, "ticks");
            ResearchManager loadedResearch = Scribe.Load<ResearchManager>(research, "research", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            TickManager loadedTicks = Scribe.Load<TickManager>(ticks, "ticks", out errors);
            Assert.Empty(errors);

            Find.ResearchManager = new ResearchManager();
            Find.TickManager = new TickManager();
            Assert.NotEqual(before, EraPacing.CostFactorFor(medieval.Projects[0]));

            Find.ResearchManager = loadedResearch;
            Find.TickManager = loadedTicks;
            Assert.Equal(before, EraPacing.CostFactorFor(medieval.Projects[0]), 4);
        }
    }
}
