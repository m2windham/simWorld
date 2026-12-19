using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreRecipeDef = SimWorld.Crafting.RecipeDef;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// Industry, not knowledge (docs/design/era-progression.md section 2): the later eras turn on what the town has
    /// made at its own benches and how long its grid has carried power (<see cref="IndustryRecord"/>), not only on
    /// people, food and research.
    /// </summary>
    [Collection("GlobalDefs")]
    public class IndustryGateTests : ContentTestBase
    {
        public IndustryGateTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static EraDef Era(string name) => DefDatabase<EraDef>.GetNamed(name);

        private static IndustryRecord Record => Find.ResearchManager.Industry;

        private static ThingWithComps Spawn(CoreMap map, IntVec3 cell, string defName)
        {
            var thing = (ThingWithComps)ThingMaker.MakeThing(Def(defName));
            GenSpawn.Spawn(thing, cell, map);
            return thing;
        }

        private static void Tick(CoreMap map, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                Find.TickManager.DoSingleTick();
                map.MapTick();
            }
        }

        // ---- the record ----

        [Fact]
        public void A_finished_smelting_bill_is_recorded_as_metal_made_at_home()
        {
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed("Iron"));
            var map = new CoreMap(12, 12, TerrainDefOf.Soil);
            ThingWithComps bloomery = Spawn(map, new IntVec3(6, 0, 6), "Bloomery");
            Thing ore = ThingMaker.MakeThing(Def("IronOre"));
            ore.stackCount = 20;
            GenSpawn.Spawn(ore, new IntVec3(4, 0, 4), map);
            Pawn smith = NewHuman("Smith");
            GenSpawn.Spawn(smith, new IntVec3(1, 0, 1), map);
            smith.workSettings.DisableAll();
            smith.workSettings.SetPriority(WorkTypeDefOf.Smithing, 3);
            bloomery.GetComp<CompBillGiver>()!.BillStack.AddBill(
                new Bill_Production(DefDatabase<CoreRecipeDef>.GetNamed("Smelt_Iron")) { repeatMode = BillRepeatMode.RepeatCount, repeatCount = 1 });

            Assert.Equal(0, Record.MadeCount(Def("Iron")));
            RunTicks(8000, smith);

            Assert.Equal(10, Record.MadeCount(Def("Iron")));
            Assert.Equal(0, Record.MadeCount(Def("Steel")));
        }

        [Fact]
        public void A_grid_is_in_service_when_a_plant_can_run_and_a_load_is_wired_to_it_asking_or_not()
        {
            var map = new CoreMap(8, 4, TerrainDefOf.Soil);
            ThingWithComps generator = Spawn(map, new IntVec3(0, 0, 0), "WoodFiredGenerator");
            generator.GetComp<CompRefuelable>()!.Refuel(75f);
            Tick(map, 10);
            Assert.False(IndustryRecord.GridWorking(map), "an engine in a shed, with nothing wired to it, is not a grid");

            ThingWithComps heater = Spawn(map, new IntVec3(1, 0, 0), "Heater");
            Tick(map, 10);
            Assert.True(IndustryRecord.GridWorking(map));

            // Summer: the heater is switched off and nothing asks for power, but the town still has its grid.
            heater.GetComp<CompFlickable>()!.SwitchIsOn = false;
            generator.GetComp<CompFlickable>()!.SwitchIsOn = false;
            Tick(map, 10);
            Assert.Equal(0f, map.powerNetManager.Nets.Sum(n => n.Demand()));
            Assert.True(IndustryRecord.GridWorking(map), "a grid idle on a warm day is still a grid");

            CompRefuelable tank = generator.GetComp<CompRefuelable>()!;
            tank.ConsumeFuel(tank.Fuel);
            Tick(map, 10);
            Assert.False(IndustryRecord.GridWorking(map), "a cold generator makes nothing for its heater");
        }

        [Fact]
        public void Powered_days_count_the_time_a_grid_works_and_nothing_else()
        {
            var lit = new CoreMap(8, 4, TerrainDefOf.Soil);
            Spawn(lit, new IntVec3(0, 0, 0), "WoodFiredGenerator").GetComp<CompRefuelable>()!.Refuel(75f);
            Spawn(lit, new IntVec3(1, 0, 0), "Heater");
            Tick(lit, 10);
            var dark = new CoreMap(8, 4, TerrainDefOf.Soil);

            var record = new IndustryRecord();
            int step = GodTuning.GodTickIntervalTicks;

            // The first sample starts the clock; a town with no grid earns nothing however long it waits.
            record.Sample(new[] { dark }, 0);
            record.Sample(new[] { dark }, GenDate.TicksPerDay);
            Assert.Equal(0f, record.PoweredDays);

            // One working net among the measured maps is enough, and is counted once.
            for (int t = GenDate.TicksPerDay + step; t <= 2 * GenDate.TicksPerDay; t += step) record.Sample(new[] { dark, lit, lit }, t);
            Assert.Equal(1f, record.PoweredDays, 3);

            // A gap far longer than a god tick (a reload, a skipped tick) is not credited whole: it was not watched.
            record.Sample(new[] { lit }, 10 * GenDate.TicksPerDay);
            Assert.Equal(1f + IndustryRecord.MaxSampleGapTicks / (float)GenDate.TicksPerDay, record.PoweredDays, 3);
        }

        [Fact]
        public void The_industry_record_round_trips_with_the_research_manager_and_an_old_save_starts_it_empty()
        {
            var manager = new ResearchManager();
            Find.ResearchManager = manager;
            manager.Industry.Notify_Made(Def("Steel"), 40);
            manager.Industry.SetPoweredDaysForSetup(12.5f);

            string xml = Scribe.SaveToString(manager, "research");
            ResearchManager loaded = Scribe.Load<ResearchManager>(xml, "research", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(40, loaded.Industry.MadeCount(Def("Steel")));
            Assert.Equal(12.5f, loaded.Industry.PoweredDays, 3);

            string legacy = System.Text.RegularExpressions.Regex.Replace(xml, @"\s*<industry>.*</industry>", "",
                System.Text.RegularExpressions.RegexOptions.Singleline);
            Assert.DoesNotContain("<industry>", legacy);
            ResearchManager old = Scribe.Load<ResearchManager>(legacy, "research", out IReadOnlyList<string> legacyErrors);
            Assert.Empty(legacyErrors);
            Assert.Equal(0, old.Industry.MadeCount(Def("Steel")));
            Assert.Equal(0f, old.Industry.PoweredDays);
        }

        // ---- the gate ----

        [Fact]
        public void A_learned_era_waits_for_its_industry_and_turns_on_the_god_tick_once_the_town_has_made_it()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "industry-gate", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);

            EraDef first = Era("SticksAndStones");
            List<EraCondition> shipped = first.conditions;
            var steel = new EraCondition_Made { things = new List<ThingDef> { Def("Steel") }, count = 50, verb = "smelted" };
            var power = new EraCondition_PoweredDays { days = 5f };
            first.conditions = new List<EraCondition> { steel, power };
            try
            {
                foreach (ResearchProjectDef p in first.Projects) Find.ResearchManager.FinishProject(p);
                Assert.Same(first, Find.ResearchManager.CurrentEra);

                // Steel bought is not steel made, and an unlit grid is no grid: the view says what is still owed.
                settlement.AddStore(Def("Steel"), 500);
                Find.ResearchManager.Industry.Notify_Made(Def("Steel"), 30);
                EraOutlook outlook = GodViewSnapshot.Capture().Era;
                EraConditionLine made = outlook.Conditions.Single(c => c.Unit == EraConditionUnit.Made);
                Assert.False(made.IsMet);
                Assert.Equal(30f, made.Reading);
                // Lane L2: an unmet line names what it waits on after the reading.
                Assert.StartsWith("50 steel smelted: 30 made so far; ", made.Text);
                Assert.NotNull(made.Blocker);
                EraConditionLine grid = outlook.Conditions.Single(c => c.Unit == EraConditionUnit.PoweredDays);
                Assert.False(grid.IsMet);
                Assert.StartsWith("A grid in service for 5 days: none yet; waits on ", grid.Text);

                Find.ResearchManager.Industry.Notify_Made(Def("Steel"), 20);
                for (int i = 0; i <= GodTuning.GodTickIntervalTicks; i++) Find.TickManager.DoSingleTick();
                Assert.Same(first, Find.ResearchManager.CurrentEra);

                Find.ResearchManager.Industry.SetPoweredDaysForSetup(5f);
                for (int i = 0; i <= GodTuning.GodTickIntervalTicks; i++) Find.TickManager.DoSingleTick();
                Assert.Same(Era("Agrarian"), Find.ResearchManager.CurrentEra);
            }
            finally
            {
                first.conditions = shipped;
            }
        }

        // ---- content: every milestone is one a town can reach ----

        [Fact]
        public void Every_material_milestone_is_made_by_a_recipe_the_town_knows_by_the_era_that_asks_it()
        {
            IReadOnlyList<CoreRecipeDef> recipes = DefDatabase<CoreRecipeDef>.AllDefsListForReading;
            int found = 0;
            foreach (EraDef era in DefDatabase<EraDef>.AllDefsListForReading)
            {
                foreach (EraCondition_Made made in era.conditions.OfType<EraCondition_Made>())
                {
                    found++;
                    Assert.All(made.things, thing => Assert.True(
                        recipes.Any(r => r.products != null && r.products.Any(p => p.thingDef == thing) && Learnable(r.researchPrerequisites, era)),
                        era.defName + " asks for " + thing.defName + " made, but no recipe the town knows by then makes it"));
                }
            }
            Assert.True(found >= 3, "the industry ladder asks for material milestones in at least three eras");
        }

        [Fact]
        public void Every_power_milestone_is_asked_only_once_the_town_can_build_a_generator()
        {
            int found = 0;
            foreach (EraDef era in DefDatabase<EraDef>.AllDefsListForReading)
            {
                if (!era.conditions.OfType<EraCondition_PoweredDays>().Any()) continue;
                found++;
                ThingDef generator = Def("WoodFiredGenerator");
                Assert.True(Learnable(generator.researchPrerequisites, era),
                    era.defName + " asks for power before the town can build its generator");
            }
            Assert.True(found >= 2, "the Industrial and Information ages each ask for power");
        }

        [Fact]
        public void The_power_asked_grows_up_the_ladder_and_so_does_the_steel()
        {
            List<EraDef> eras = DefDatabase<EraDef>.AllDefsListForReading.OrderBy(e => e.order).ToList();
            float lastDays = 0f;
            int lastSteel = 0;
            foreach (EraDef era in eras)
            {
                foreach (EraCondition_PoweredDays p in era.conditions.OfType<EraCondition_PoweredDays>())
                {
                    Assert.True(p.days > lastDays, era.defName + " asks no more power than the era before it");
                    lastDays = p.days;
                }
                foreach (EraCondition_Made m in era.conditions.OfType<EraCondition_Made>().Where(m => m.things.Contains(Def("Steel"))))
                {
                    Assert.True(m.count > lastSteel, era.defName + " asks no more steel than the era before it");
                    lastSteel = m.count;
                }
            }
        }

        /// <summary>Every prerequisite belongs to <paramref name="era"/> or one before it: learned by the time the
        /// town is ready to leave it.</summary>
        private static bool Learnable(List<ResearchProjectDef>? prerequisites, EraDef era) =>
            prerequisites == null || prerequisites.All(p => p.era == null || p.era.order <= era.order);
    }
}
