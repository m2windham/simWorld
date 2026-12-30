using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using WorksInitiativeTuning = global::SimWorld.Building.WorksInitiativeTuning;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// Backlog item 124: research ran out long before the ages did. A town held in the Bronze age on a treeless
    /// map (seed 99) learned the whole Classical age ahead of its own, most of it in one year once the world's clock
    /// had left the Classical age and ideas spread (backlog 42) priced what was left of it at RimWorld's rate, and
    /// then had nothing to study for the second half of the run. Ideas spread now helps a town with the age it lives
    /// in and the ones before it; the age ahead of its own is learned at the frontier's price however long the world
    /// has known it (<see cref="EraPacing.CostFactorFor"/>).
    /// </summary>
    [Collection("GlobalDefs")]
    public class AheadOfPracticeTests : ContentTestBase
    {
        public AheadOfPracticeTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static EraDef Era(string name) => DefDatabase<EraDef>.GetNamed(name);

        private static float Length(EraDef era) => era.intendedYears * GenDate.DaysPerYear;

        /// <summary>The day the world's clock leaves <paramref name="era"/> for the next.</summary>
        private static float WorldLeavesDay(EraDef era) =>
            global::SimWorld.Factions.FactionAdvancement.DayReached(era) + Length(era);

        private static void Day(float day) => Find.TickManager.DebugSetTicksGame((int)(day * GenDate.TicksPerDay));

        /// <summary>A headless town learning <paramref name="era"/>: every project of the eras before it learned.</summary>
        private static ResearchManager HeadlessTownIn(EraDef era)
        {
            var manager = new ResearchManager();
            Find.ResearchManager = manager;
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading.ToList())
            {
                if (p.era != null && p.era.order < era.order && !manager.IsFinished(p)) manager.SetProjectFinishedForSetup(p);
            }
            Assert.Same(era, manager.CurrentEra);
            return manager;
        }

        // ---- the price ----

        [Fact]
        public void The_age_ahead_of_the_towns_own_costs_the_frontier_price_however_long_the_world_has_known_it()
        {
            EraDef bronze = Era("Bronze");
            EraDef classical = Era("Classical");
            HeadlessTownIn(bronze);
            // The world left Classical a whole Classical length ago: the age is as known as it gets.
            Day(WorldLeavesDay(classical) + Length(classical) + 1f);
            Assert.Equal(1f, IdeasSpread.KnownShare(classical));

            Assert.Equal(classical.researchCostFactor, EraPacing.CostFactorFor(classical.Projects[0]), 4);
        }

        [Fact]
        public void The_age_the_town_lives_in_is_still_learned_for_less_once_the_world_has_left_it()
        {
            EraDef bronze = Era("Bronze");
            HeadlessTownIn(bronze);
            Day(WorldLeavesDay(bronze) + 0.5f * Length(bronze));

            float price = EraPacing.CostFactorFor(bronze.Projects[0]);
            Assert.True(price < bronze.researchCostFactor && price > 1f, $"Half an era after the world left Bronze: {price}.");
        }

        [Fact]
        public void Once_the_town_lives_the_age_the_world_has_left_it_learns_it_for_less()
        {
            EraDef classical = Era("Classical");
            HeadlessTownIn(classical);
            Day(WorldLeavesDay(classical) + Length(classical) + 1f);

            Assert.Equal(1f, EraPacing.CostFactorFor(classical.Projects[0]), 4);
        }

        [Fact]
        public void A_town_on_the_ladder_pays_what_it_paid_before()
        {
            // The world has not left the Classical age, so ideas spread never touched it: nothing changes for a
            // town keeping pace, which is every normal seed (backlog 33, 66).
            EraDef classical = Era("Classical");
            HeadlessTownIn(Era("Bronze"));
            Day(WorldLeavesDay(classical) - 1f);

            Assert.Equal(classical.researchCostFactor, EraPacing.CostFactorFor(classical.Projects[0]), 4);
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_price_of_the_age_ahead()
        {
            // Nothing of its own to save: the price is read off the saved era, the saved research and the clock.
            EraDef bronze = Era("Bronze");
            EraDef classical = Era("Classical");
            HeadlessTownIn(bronze);
            Day(WorldLeavesDay(classical) + 30f);
            float ahead = EraPacing.CostFactorFor(classical.Projects[0]);
            float own = EraPacing.CostFactorFor(bronze.Projects[0]);

            string research = Scribe.SaveToString(Find.ResearchManager, "research");
            string ticks = Scribe.SaveToString(Find.TickManager, "ticks");
            ResearchManager loadedResearch = Scribe.Load<ResearchManager>(research, "research", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            TickManager loadedTicks = Scribe.Load<TickManager>(ticks, "ticks", out errors);
            Assert.Empty(errors);

            Find.ResearchManager = loadedResearch;
            Find.TickManager = loadedTicks;
            Assert.Same(bronze, loadedResearch.CurrentEra);
            Assert.Equal(ahead, EraPacing.CostFactorFor(classical.Projects[0]), 4);
            Assert.Equal(own, EraPacing.CostFactorFor(bronze.Projects[0]), 4);
        }

        // ---- the arc: a town held in Bronze (seed 99) ----

        private sealed class Town : IDisposable
        {
            private readonly Dictionary<EraDef, List<EraCondition>> shipped = new Dictionary<EraDef, List<EraCondition>>();

            public Town(string seed)
            {
                Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
                Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
                Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
                Assert.True(EraConditionContext.Now().Measurable);
            }

            public void Ask(EraDef era, params EraCondition[] conditions)
            {
                if (!shipped.ContainsKey(era)) shipped[era] = era.conditions;
                era.conditions = conditions.ToList();
            }

            public void Dispose()
            {
                foreach (KeyValuePair<EraDef, List<EraCondition>> pair in shipped) pair.Key.conditions = pair.Value;
            }
        }

        private static void Learn(ResearchProjectDef project)
        {
            if (project.IsFinished) return;
            if (project.prerequisites != null) foreach (ResearchProjectDef p in project.prerequisites) Learn(p);
            if (project.hiddenPrerequisites != null) foreach (ResearchProjectDef p in project.hiddenPrerequisites) Learn(p);
            Find.ResearchManager.FinishProject(project);
        }

        /// <summary>
        /// Puts a town into the Bronze age on <paramref name="enteredDay"/>, its gate held shut by an ask it cannot
        /// meet (its own smithy, which never stood on seed 99, backlog 125), then plays the agenda day by day with the
        /// research the measured town earns (<c>EraPacingTests</c>: 550 points a day with one bench, 650 for each
        /// bench beyond, benches by <see cref="WorksInitiativeTuning.ResearchBenchesWanted(int, EraDef)"/> for a
        /// town of 35). Returns the first day the scholars had nothing to study, or <paramref name="lastDay"/>.
        /// </summary>
        private int DayTheScholarsRunOut(int enteredDay, int lastDay, int band = 0)
        {
            using var town = new Town("ahead-of-practice");
            if (band > 0) GrowTo(band);
            town.Ask(Era("SticksAndStones"));
            town.Ask(Era("Agrarian"));
            // Bronze keeps its shipped asks: a smithy standing and bronze cast, neither of which a fresh camp has.
            foreach (ResearchProjectDef p in Era("SticksAndStones").Projects) Learn(p);
            foreach (ResearchProjectDef p in Era("Agrarian").Projects) Learn(p);
            Day(enteredDay);
            Find.ResearchManager.TryAdvanceEra();
            Assert.Same(Era("Bronze"), Find.ResearchManager.CurrentEra);

            // The measured town of 35 by default; a big town keeps the benches its own people want.
            int citizens = band > 0 ? Find.World!.worldObjects.OfType<Settlement>().First(s => s.InteriorMap != null).Citizens.Count : 35;
            int benches = WorksInitiativeTuning.ResearchBenchesWanted(citizens, Era("Bronze"));
            float perDay = 550f + 650f * (benches - 1);
            const int Slices = 24;
            for (int day = enteredDay; day <= lastDay; day++)
            {
                Day(day);
                for (int s = 0; s < Slices; s++)
                {
                    if (ResearchAgenda.EnsureProject() == null) return day;
                    Find.ResearchManager.ResearchPerformed(perDay / Slices, null);
                }
            }
            Assert.Same(Era("Bronze"), Find.ResearchManager.CurrentEra);
            return lastDay;
        }

        /// <summary>
        /// The arc, end to end. Seed 99's towns entered Bronze about day 143 and had nothing left to study by day 450
        /// to 480 of a 900-day run spent in Bronze. Held the same way, with the measured town's one bench, this replay
        /// ran dry on day 469 before the change and on day 1,057 after it: the age ahead is learned at the pace a town
        /// at the frontier learns it, so the scholars of a stalled town still have work at the end of a 900-day run.
        /// The one-age cap (<see cref="EraPacing.AgendaFrontier"/>) still holds, so they do run out in the end rather
        /// than study the Medieval age from a Bronze-age camp.
        /// </summary>
        [Fact]
        public void A_town_held_in_Bronze_still_has_learning_in_hand_at_the_end_of_a_900_day_run()
        {
            const int RunLength = 900;
            const int LastDay = 2000;
            int ranOut = DayTheScholarsRunOut(143, LastDay);
            Assert.True(ranOut > RunLength,
                $"The scholars of a town held in Bronze from day 143 ran out of things to study on day {ranOut}.");
            Assert.True(ranOut < LastDay, "A town held in Bronze never ran out: the one-age cap no longer holds.");
            Assert.False(Era("Medieval").Projects.Any(p => p.IsFinished), "A Bronze-age town learned Medieval research.");
        }
        // ---- a big town learns the age ahead at the pace the price was set for (backlog 124, Dec 30) ----

        private static Settlement OpenTown() => Find.World!.worldObjects.OfType<Settlement>().First(s => s.InteriorMap != null);

        /// <summary>Newcomers join the open town until it counts <paramref name="citizens"/>: a band founds at 40 at most.</summary>
        private void GrowTo(int citizens)
        {
            Settlement settlement = OpenTown();
            for (int i = 0; settlement.Citizens.Count < citizens; i++) settlement.AddCitizen(NewHuman("Newcomer" + i));
        }

        private static void IntoBronze(Town town)
        {
            town.Ask(Era("SticksAndStones"));
            town.Ask(Era("Agrarian"));
            foreach (ResearchProjectDef p in Era("SticksAndStones").Projects) Learn(p);
            foreach (ResearchProjectDef p in Era("Agrarian").Projects) Learn(p);
            Day(143);
            Find.ResearchManager.TryAdvanceEra();
            Assert.Same(Era("Bronze"), Find.ResearchManager.CurrentEra);
        }

        [Fact]
        public void The_measured_town_pays_the_frontier_price_for_the_age_ahead()
        {
            using var town = new Town("desks-measured");
            GrowTo((int)System.Math.Round(EraPacing.PricedCitizens(Era("Bronze"))));
            IntoBronze(town);

            Assert.Equal(1f, EraPacing.DesksPastThePrice(), 4);
            Assert.Equal(Era("Classical").researchCostFactor, EraPacing.CostFactorFor(Era("Classical").Projects[0]), 4);
        }

        [Fact]
        public void The_price_ahead_rises_when_the_town_wants_another_bench_and_reads_the_living()
        {
            // One bench to 25 citizens in Bronze (Eras.xml), rounded: 37 people keep one, 38 want a second.
            using var town = new Town("desks-step");
            GrowTo(37);
            IntoBronze(town);
            Assert.Equal(1f, EraPacing.DesksPastThePrice(), 4);

            GrowTo(38);
            Day(144);
            Assert.Equal(2f, EraPacing.DesksPastThePrice(), 4);

            // One of them dies: the desk the town wanted for them goes with them.
            OpenTown().Citizens.Last().health.Kill(null, null);
            Day(145);
            Assert.Equal(1f, EraPacing.DesksPastThePrice(), 4);
        }

        [Fact]
        public void A_town_with_more_desks_than_the_price_assumed_pays_for_them_ahead_of_practice_but_not_in_its_own_age()
        {
            using var town = new Town("desks-big");
            GrowTo(80);
            IntoBronze(town);
            EraDef bronze = Era("Bronze");

            int citizens = OpenTown().Citizens.Count;
            int benches = WorksInitiativeTuning.ResearchBenchesWanted(citizens, bronze);
            int priced = WorksInitiativeTuning.ResearchBenchesWanted((int)System.Math.Round(EraPacing.PricedCitizens(bronze)), bronze);
            Assert.True(benches > priced, $"A band of {citizens} keeps {benches} benches against the {priced} priced for.");

            float desks = EraPacing.DesksPastThePrice();
            Assert.Equal((float)benches / priced, desks, 4);
            Assert.Equal(Era("Classical").researchCostFactor * desks, EraPacing.CostFactorFor(Era("Classical").Projects[0]), 3);
            // Its own age, and the ones behind it, are priced as for any town.
            Assert.Equal(IdeasSpread.CostFactor(bronze), EraPacing.CostFactorFor(bronze.Projects[0]), 4);
            Assert.Equal(1f, EraPacing.CostFactorFor(Era("Agrarian").Projects[0]), 4);
        }

        [Fact]
        public void The_priced_town_keeps_the_benches_the_ages_were_measured_with()
        {
            // Eras.xml: a town of 20 to 42 kept 1, 1, 1, 1.5-1.9, 2, 3-3.8 and 5 benches from Sticks and stones to Information.
            int[] measured = { 1, 1, 1, 2, 2, 3, 5 };
            List<EraDef> eras = DefDatabase<EraDef>.AllDefsListForReading.OrderBy(e => e.order).ToList();
            for (int i = 0; i < measured.Length; i++)
            {
                int benches = WorksInitiativeTuning.ResearchBenchesWanted((int)System.Math.Round(EraPacing.PricedCitizens(eras[i])), eras[i]);
                Assert.True(benches == measured[i], $"{eras[i].defName}: the priced town keeps {benches} benches, measured {measured[i]}.");
            }
        }

        /// <summary>
        /// The militarist town on seed 99 (Dec 19 build) sat in the Bronze age from day 39 to day 600 for want of tin and
        /// copper, grew past 77 people, kept three to five benches and had learned the whole Classical age by about day
        /// 330. Held the same way from day 143 with 80 people and the benches they want (three, against the one the price
        /// was set for), this replay ran dry on day 426 before the change and on day 905 after it: about the day the
        /// measured town of 35 runs dry (1,057, above), not two and a half times sooner.
        /// </summary>
        [Fact]
        public void A_big_town_held_in_Bronze_learns_the_age_ahead_at_the_pace_the_price_was_set_for()
        {
            const int MostOfARun = 800;
            const int LastDay = 2000;
            int ranOut = DayTheScholarsRunOut(143, LastDay, band: 80);
            Assert.True(ranOut > MostOfARun,
                $"The scholars of a town of 80 held in Bronze from day 143 ran out of things to study on day {ranOut}.");
            Assert.False(Era("Medieval").Projects.Any(p => p.IsFinished), "A Bronze-age town learned Medieval research.");
        }
    }
}
