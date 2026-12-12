using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

// The production namespace SimWorld.Research shares its leaf segment with this test namespace (CLAUDE.md).
using EndlessResearch = global::SimWorld.Research.EndlessResearch;
using EraDef = global::SimWorld.Research.EraDef;
using EraPacing = global::SimWorld.Research.EraPacing;
using ResearchAgenda = global::SimWorld.Research.ResearchAgenda;
using ResearchManager = global::SimWorld.Research.ResearchManager;
using ResearchProjectDef = global::SimWorld.Research.ResearchProjectDef;
using ResearchTabDefOf = global::SimWorld.Research.ResearchTabDefOf;
using ScenarioDefOf = global::SimWorld.Scenario.ScenarioDefOf;
using WorksInitiativeTuning = global::SimWorld.Building.WorksInitiativeTuning;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// Era pacing (system: research). Played at RimWorld's prices the first four eras went by in 26 to 78
    /// days each, Medieval and Industrial took a year or more, and the cheapest-first agenda drifted into
    /// Exotic while Information was unfinished (<c>docs/research/era-arc.md</c> §2). These pin the translation:
    /// the era multiplier on cost, the nominal era lengths it produces, and an agenda that does not reach past
    /// the era it is working toward.
    /// </summary>
    public class EraPacingTests : ContentTestBase
    {
        /// <summary>The intended years a settlement spends in each era, learning it, from
        /// <c>docs/design/era-progression.md</c> §2 and <c>Eras.xml</c>. The first era is the starting kit: its
        /// research is a few days, and its conditions (a roof over half the band) take the rest.</summary>
        private static readonly float[] IntendedYears = { 0.25f, 1f, 1.5f, 2f, 2.5f, 3f, 3.5f, 4f };

        private const float DaysPerYear = 60f;

        /// <summary>The town the costs are derived for (<c>Eras.xml</c>), as the 600-day arcs on seeds 99 and 102
        /// measured it (2026-12-02): 20 founding, about 30 by day 150, 35 by day 300 and 40 by day 600.</summary>
        private static int MeasuredCitizens(int day) => (int)System.Math.Round(20 + 22 * (1 - System.Math.Exp(-day / 250.0)));

        /// <summary>Raw research points that town earns in a day with <paramref name="benches"/> benches, as measured
        /// (<c>tools/bench --suite arc</c>, the research line): about 300 in the first fortnight and 450 to day 45 while
        /// its scholars learn their craft, then 550 with one bench and 650 for each bench beyond. The town keeps two
        /// dedicated scholars to a bench (<c>ScholarInitiative</c>, backlog 43), so a second bench earns about what the
        /// first does; before that, spare hands took turns at the later benches and each earned about 240.</summary>
        private static float MeasuredPointsPerDay(int day, int benches) =>
            day < 15 ? 300f : day < 45 ? 450f : 550f + 650f * (benches - 1);

        private readonly ResearchManager manager;

        public EraPacingTests(CoreContentFixture content) : base(content)
        {
            manager = new ResearchManager();
            Find.ResearchManager = manager;
        }

        private static List<EraDef> OrderedEras() =>
            DefDatabase<EraDef>.AllDefsListForReading.OrderBy(e => e.order).ToList();

        private void FinishForSetup(System.Func<ResearchProjectDef, bool> which)
        {
            foreach (ResearchProjectDef project in DefDatabase<ResearchProjectDef>.AllDefsListForReading.ToList())
            {
                if (which(project) && !manager.IsFinished(project)) manager.SetProjectFinishedForSetup(project);
            }
        }

        /// <summary>Effective points to research every project in <paramref name="era"/>, by a civilization
        /// whose researchers work at <paramref name="researcherLevel"/>.</summary>
        private static float EffectiveCost(EraDef era, TechLevel researcherLevel) =>
            era.Projects.Sum(p => p.baseCost * p.CostFactor(researcherLevel));

        // ---- the cost multiplier ----

        [Fact]
        public void An_era_project_costs_its_eras_factor_times_RimWorlds_tech_factor()
        {
            EraDef bronze = DefDatabase<EraDef>.GetNamed("Bronze");
            ResearchProjectDef project = bronze.Projects[0];
            Assert.Equal(TechLevel.Medieval, project.techLevel);

            Assert.Equal(bronze.researchCostFactor, project.CostFactor(TechLevel.Medieval), 4);
            Assert.Equal(1.5f * bronze.researchCostFactor, project.CostFactor(TechLevel.Neolithic), 4);
        }

        [Fact]
        public void A_project_off_the_ladder_is_not_paced()
        {
            var loose = new ResearchProjectDef { defName = "LooseProject", baseCost = 100f, techLevel = TechLevel.Neolithic, tab = ResearchTabDefOf.Main };
            Assert.Equal(1f, EraPacing.CostFactorFor(loose));
            Assert.Equal(1f, loose.CostFactor(TechLevel.Neolithic));
        }

        /// <summary>What a tribal band starts knowing (<c>Scenarios.xml</c>, TribalStart): fire, foraging, language and
        /// stone tools, read from the scenario so the derivation follows the content.</summary>
        private static List<ResearchProjectDef> StartingKnowledge() =>
            ScenarioDefOf.TribalStart.scenario.AllParts.OfType<global::SimWorld.Scenario.ScenPart_StartingResearch>()
                .Select(p => p.project).ToList();

        /// <summary>Raw research points a founding band of 25 earned a day in its first fortnight, measured on seeds
        /// 101 and 102 (lane L7, 2026-12-11, <c>tools/bench</c>-style headless runs): 370 to 520, about 450. The replay
        /// below keeps its older, lower 300 for the spine; this is the pace the whole first age is paid at.</summary>
        private const float FoundingPointsPerDay = 450f;

        [Fact]
        public void The_first_era_is_priced_above_RimWorld_but_below_the_next()
        {
            // At RimWorld's price the band was through its first age by day 9 or 10 on most playtest seeds, before
            // its first raid or season had taught it anything. Priced up it lasts its season, but it stays far
            // cheaper than Agrarian: the first roof waits on this research (lane L7, pacing P5).
            List<EraDef> eras = OrderedEras();
            Assert.True(eras[0].researchCostFactor > 1f, $"The first era is at {eras[0].researchCostFactor}.");
            Assert.True(eras[0].researchCostFactor < eras[1].researchCostFactor);
            Assert.All(eras, e => Assert.True(e.researchCostFactor > 0f, e.defName));
        }

        [Fact]
        public void The_first_eras_research_from_the_starting_kit_runs_about_its_intended_fortnight()
        {
            // The age turns once half the band sleeps under a roof, and the roofs wait on the age's last projects
            // (WindbreakShelters and PitDwellings are leaves the cheapest-first agenda reaches late), so a founding
            // band studies all of it before the turn. Analogue: Plymouth's first winter, 1620-21, went on shelter and
            // the first scares, not the next age. The target is 13-17 days (docs: pacing P5).
            EraDef first = OrderedEras()[0];
            List<ResearchProjectDef> known = StartingKnowledge();
            Assert.Equal(4, known.Count);
            Assert.All(known, p => Assert.Same(first, p.era));

            float points = first.Projects.Where(p => !known.Contains(p)).Sum(p => p.baseCost * p.CostFactor(first.techLevel));
            float days = points / FoundingPointsPerDay;
            Assert.InRange(days, 13f, 17f);
        }

        [Fact]
        public void The_endless_tail_is_priced_at_the_last_eras_factor()
        {
            FinishForSetup(p => p.era != null);
            manager.EnsureSomethingToResearch();
            ResearchProjectDef generated = manager.AllProjects.First(EndlessResearch.IsGenerated);
            EraDef last = OrderedEras()[^1];

            Assert.Equal(last.researchCostFactor, EraPacing.CostFactorFor(generated));

            // So the tail still opens no cheaper than the dearest thing on the ladder, as paid for.
            float dearestLast = last.Projects.Max(p => p.baseCost * p.CostFactor(last.techLevel));
            float cheapestTail = manager.AllProjects.Where(EndlessResearch.IsGenerated)
                .Min(p => p.baseCost * p.CostFactor(last.techLevel));
            Assert.True(cheapestTail >= dearestLast, $"The tail opens at {cheapestTail}, under the last era's {dearestLast}.");
        }

        // ---- the shape it produces ----

        /// <summary>
        /// Plays the real agenda (<see cref="ResearchAgenda"/>) over the loaded content, in slices of an hour, with the
        /// research the measured town earns (<see cref="MeasuredCitizens"/>, <see cref="MeasuredPointsPerDay"/>, its
        /// benches from <see cref="WorksInitiativeTuning.ResearchBenchesWanted(int, EraDef)"/>), and returns the day each
        /// era was entered, then the day the authored ladder was all learned. Conditions count as met headless, so this
        /// is the research pace alone; a town's conditions can only hold an era longer.
        /// </summary>
        private List<int> ReplayLadder(int maxDay = 1600)
        {
            var replay = new ResearchManager();
            Find.ResearchManager = replay;
            foreach (ResearchProjectDef known in StartingKnowledge()) replay.SetProjectFinishedForSetup(known);
            var entered = new List<int> { 0 };
            int day = 0;
            replay.EraReached += (from, to) => entered.Add(day);
            List<ResearchProjectDef> authored = DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(p => p.era != null).ToList();
            const int Slices = 24;
            for (day = 1; day <= maxDay; day++)
            {
                int benches = WorksInitiativeTuning.ResearchBenchesWanted(MeasuredCitizens(day), replay.CurrentEra);
                float perSlice = MeasuredPointsPerDay(day, benches) / Slices;
                for (int s = 0; s < Slices; s++)
                {
                    ResearchAgenda.EnsureProject();
                    replay.ResearchPerformed(perSlice, null);
                }
                if (entered.Count == OrderedEras().Count && authored.All(replay.IsFinished)) break;
            }
            entered.Add(day);
            return entered;
        }

        /// <summary>
        /// The pacing, end to end: the measured town enters each era near its intended day and spends about its
        /// intended years in it (within 10%), and has learned the whole authored ladder about four years into Exotic.
        /// Until 2026-12-02 the factors were derived as if the town learned all of an era inside it, but the era turns
        /// on its spine and the agenda works the spine first, so the leaves were learned in the next era at their old
        /// era's price: replayed the same way, Agrarian lasted 38 days, Bronze 94, and Information and Exotic came
        /// on days 409 and 532 against 615 and 825 (backlog item 33). A project added to an era, a spine that moves or
        /// a ratio changed that moves an era off its length fails here rather than in a ten-hour arc run.
        /// </summary>
        [Fact]
        public void The_measured_town_spends_the_intended_years_in_each_era()
        {
            List<EraDef> eras = OrderedEras();
            Assert.Equal(IntendedYears.Length, eras.Count);
            List<int> entered = ReplayLadder();
            Assert.Equal(eras.Count + 1, entered.Count);

            // The starting kit fits well inside the first era, whose conditions need the rest.
            Assert.True(entered[1] <= IntendedYears[0] * DaysPerYear * 0.6f,
                $"The starting kit takes {entered[1]} days of the first era's {IntendedYears[0] * DaysPerYear}.");

            float intendedDay = IntendedYears[0] * DaysPerYear;
            for (int i = 1; i < eras.Count; i++)
            {
                // Each era from its intended entry, so the first era's slack (conditions, not research) is not
                // charged to the next.
                int days = entered[i + 1] - System.Math.Max(entered[i], (int)intendedDay);
                float intended = IntendedYears[i] * DaysPerYear;
                Assert.True(days >= intended * 0.9f && days <= intended * 1.1f,
                    $"{eras[i].defName} lasts {days} days for the measured town; the intent is {intended}. Entered: {string.Join(", ", entered)}.");
                Assert.Equal(IntendedYears[i], eras[i].intendedYears);
                intendedDay += intended;
            }

            Assert.InRange(entered[eras.Count] / DaysPerYear, 15f, 22f);
        }

        [Fact]
        public void What_is_left_of_a_mastered_era_costs_RimWorlds_price()
        {
            // An era turns on its spine, so its leaves are learned in the next one. Catching up on an age already
            // left is cheap; only the frontier carries the era's multiplier.
            EraDef agrarian = DefDatabase<EraDef>.GetNamed("Agrarian");
            ResearchProjectDef leaf = agrarian.Projects.First(p => !agrarian.SpineProjects.Contains(p));
            Assert.True(agrarian.researchCostFactor > 1f);
            Assert.Equal(agrarian.researchCostFactor, EraPacing.CostFactorFor(leaf));

            // Into Bronze: every spine up to Agrarian learned, the leaf still not.
            FinishForSetup(p => p.era != null && p.era.order <= agrarian.order && p.era.SpineProjects.Contains(p));
            FinishForSetup(p => p.era != null && p.era.order < agrarian.order);
            Assert.Equal("Bronze", manager.CurrentEra!.defName);
            Assert.False(manager.IsFinished(leaf));

            Assert.True(EraPacing.IsMastered(agrarian));
            Assert.Equal(1f, EraPacing.CostFactorFor(leaf));
            EraDef bronze = manager.CurrentEra;
            Assert.False(EraPacing.IsMastered(bronze));
            Assert.Equal(bronze.researchCostFactor, EraPacing.CostFactorFor(bronze.Projects[0]));
        }

        [Fact]
        public void A_leftover_from_a_mastered_era_is_learned_for_less()
        {
            // The same points buy more of a leftover once its era is behind the town: the work it took in its own
            // age shrinks by the era's multiplier.
            EraDef agrarian = DefDatabase<EraDef>.GetNamed("Agrarian");
            FinishForSetup(p => p.era != null && p.era.order < agrarian.order);
            Assert.Same(agrarian, manager.CurrentEra);
            ResearchProjectDef leaf = agrarian.Projects.First(p => !agrarian.SpineProjects.Contains(p) && p.CanStartNow);
            manager.CurrentProj = leaf;
            manager.ResearchPerformed(100f, null);
            float inItsOwnAge = manager.GetProgress(leaf);

            Find.ResearchManager = new ResearchManager();
            ResearchManager later = Find.ResearchManager;
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading.ToList())
            {
                if (p.era == null || p == leaf) continue;
                if (p.era.order < agrarian.order || (p.era == agrarian && agrarian.SpineProjects.Contains(p))) later.SetProjectFinishedForSetup(p);
            }
            Assert.True(EraPacing.IsMastered(agrarian));
            later.CurrentProj = leaf;
            later.ResearchPerformed(100f, null);
            float caughtUp = later.GetProgress(leaf);

            Assert.True(caughtUp > inItsOwnAge * 1.5f, $"A leftover gained {caughtUp} once its age was left, {inItsOwnAge} in it.");
        }

        // ---- the agenda ----

        [Fact]
        public void The_frontier_is_the_earliest_era_not_yet_complete()
        {
            List<EraDef> eras = OrderedEras();
            Assert.Same(eras[0], EraPacing.FrontierEra());

            FinishForSetup(p => p.era != null && p.era.order <= eras[2].order);
            Assert.Same(eras[3], EraPacing.FrontierEra());

            FinishForSetup(p => p.era != null);
            Assert.Null(EraPacing.FrontierEra());
        }

        [Fact]
        public void The_agenda_never_reaches_past_the_era_it_is_working_toward()
        {
            var seen = new HashSet<ResearchProjectDef>();
            int authored = DefDatabase<ResearchProjectDef>.AllDefsListForReading.Count(p => p.era != null);
            for (int step = 0; step < authored; step++)
            {
                EraDef? frontier = EraPacing.FrontierEra();
                ResearchProjectDef? chosen = ResearchAgenda.EnsureProject();
                Assert.NotNull(chosen);
                if (chosen!.era == null) break; // the ladder is done; the endless tail has opened
                Assert.True(seen.Add(chosen), chosen.defName + " was handed out twice.");
                // With no frontier the ladder is complete and its leftover leaves are fair game.
                Assert.True(frontier == null || chosen.era.order <= frontier.order,
                    $"Step {step}: chose {chosen.defName} ({chosen.era.defName}) while working toward {frontier?.defName}.");
                manager.SetProjectFinishedForSetup(chosen);
            }

            Assert.Null(EraPacing.FrontierEra());
        }

        [Fact]
        public void The_band_finishes_its_starting_kit_before_it_studies_the_next_era()
        {
            // The first era gates the first house and stove, and is priced at RimWorld's rate while the next
            // is priced up. Cheapest-first by base cost alone studied four Agrarian projects in the middle of the
            // first era and left the house research for after the first heat wave (era-arc.md §10).
            EraDef first = OrderedEras()[0];
            int firstCount = first.Projects.Count;
            for (int step = 0; step < firstCount; step++)
            {
                ResearchProjectDef? chosen = ResearchAgenda.EnsureProject();
                Assert.NotNull(chosen);
                Assert.True(chosen!.era == first,
                    $"Step {step}: chose {chosen.defName} ({chosen.era?.defName}) with the first era unfinished.");
                manager.SetProjectFinishedForSetup(chosen);
            }

            Assert.All(first.Projects, p => Assert.True(manager.IsFinished(p), p.defName));
        }

        [Fact]
        public void An_unfinished_era_holds_back_a_cheaper_project_from_the_era_after_it()
        {
            // The drift run B showed (era-arc.md §2.1): Information's spine unfinished, a cheaper Exotic project
            // on the shelf, and cheapest-first took the Exotic one. Found from content rather than named: an
            // Information spine project which, left as the only thing unfinished up to Information, still lets
            // an Exotic project cheaper than it be started.
            EraDef information = DefDatabase<EraDef>.GetNamed("Information");
            EraDef exotic = DefDatabase<EraDef>.GetNamed("Exotic");

            ResearchProjectDef? held = null;
            ResearchProjectDef? cheaperAhead = null;
            foreach (ResearchProjectDef spine in information.SpineProjects.OrderByDescending(p => p.baseCost))
            {
                Find.ResearchManager = new ResearchManager();
                foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
                {
                    if (p.era != null && p.era.order <= information.order && p != spine) Find.ResearchManager.SetProjectFinishedForSetup(p);
                }
                cheaperAhead = exotic.Projects.FirstOrDefault(p => p.CanStartNow && p.baseCost < spine.baseCost);
                if (cheaperAhead != null)
                {
                    held = spine;
                    break;
                }
            }

            Assert.NotNull(held);
            Assert.Same(information, EraPacing.FrontierEra());
            Assert.Same(held, ResearchAgenda.NextProject());
        }
    }
}
