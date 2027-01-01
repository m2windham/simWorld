using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// The learning family (buildings lane B6): the scribes' school, the library, the grammar school, the schoolhouse
    /// and the school. Wanted once scholars are at work or the town has a class of children, each holds the town's
    /// research benches as its desks and takes the town's own bench inside, new before old.
    /// </summary>
    [Collection("GlobalDefs")]
    public class LearningBuildingTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public LearningBuildingTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            NameUseChecker.Clear();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static BuildingPlanDef Plan(string name) => DefDatabase<BuildingPlanDef>.GetNamed(name);

        private static readonly (string Plan, string Era, string Research, int MinPopulation, int Desks)[] Forms =
        {
            ("Plan_ScribesSchool", "Bronze", "Bureaucracy", 20, 1),
            ("Plan_Library", "Classical", "Libraries", 40, 2),
            ("Plan_GrammarSchool", "Medieval", "Scholasticism", 40, 2),
            ("Plan_Schoolhouse", "Industrial", "Printing", 40, 3),
            ("Plan_School", "Information", "MassEducation", 40, 4),
        };

        // ---- content ----

        [Fact]
        public void Each_learning_form_is_gated_by_its_research_in_its_own_age_and_climbs_the_family_in_order()
        {
            foreach ((string name, string era, string research, int minPop, int desks) in Forms)
            {
                BuildingPlanDef p = Plan(name);
                Assert.Equal("Learning", p.family);
                Assert.Equal(35, p.priority);
                Assert.Equal(era, p.era!.defName);
                ResearchProjectDef gate = Assert.Single(p.researchPrerequisites);
                Assert.Equal(research, gate.defName);
                Assert.True(gate.era == null || gate.era.order <= p.era.order, name + " waits on research from a later age");
                Assert.Equal(minPop, p.minPopulation);
                Assert.Equal(typeof(PlanWantWorker_Learning), p.wantWorkerClass);
                Assert.Empty(p.ConfigErrors());

                // Every desk is a research bench, one per spot.
                Assert.Equal(desks, p.benches.Count);
                Assert.All(p.benches, b => Assert.Same(ResearchWorkDefOf.ResearchBench, b));
                Assert.Equal(desks, p.Count(PlanPartKind.BenchSpot));
            }
            List<BuildingPlanDef> climb = CivicWorksInitiative.Plans.Where(p => p.family == "Learning").OrderBy(p => p.rung).ToList();
            Assert.Equal(Forms.Select(f => f.Plan), climb.Select(p => p.defName));
            for (int i = 1; i < climb.Count; i++)
            {
                Assert.True(climb[i].rung > climb[i - 1].rung, "two learning forms share a rung");
                Assert.True(climb[i].era!.order >= climb[i - 1].era!.order, "a later learning rung belongs to an earlier age");
                Assert.True(climb[i].minPopulation >= climb[i - 1].minPopulation, "a later learning rung needs fewer people");
                Assert.True(climb[i].benches.Count >= climb[i - 1].benches.Count, "a later learning rung holds fewer desks");
            }
        }

        [Fact]
        public void No_form_holds_more_desks_than_a_town_of_its_size_keeps_benches_in_its_age()
        {
            // A desk with no bench of the town's to take over is built new, and every bench seats more scholars: a
            // school bigger than its town would pull people out of the fields.
            foreach ((string name, string _, string _, int _, int _) in Forms)
            {
                BuildingPlanDef p = Plan(name);
                int kept = WorksInitiativeTuning.ResearchBenchesWanted(p.minPopulation, p.era);
                output.WriteLine(name + ": " + p.benches.Count + " desks, a town of " + p.minPopulation + " keeps " + kept);
                Assert.InRange(p.benches.Count, 1, kept);
            }
        }

        [Fact]
        public void Every_desk_and_pupils_place_is_inside_the_walls_with_floor_beside_it_and_no_label_names_a_real_religion()
        {
            string[] creedWords = { "church", "cathedral", "chapel", "mosque", "synagogue", "minster", "abbey", "monk", "christ", "islam", "buddh", "hindu", "jew" };
            foreach ((string name, string _, string _, int _, int _) in Forms)
            {
                BuildingPlanDef p = Plan(name);
                string words = (p.label + " " + p.description).ToLowerInvariant();
                Assert.DoesNotContain(creedWords, w => words.Contains(w));
                Assert.True(p.Count(PlanPartKind.Seat) > 0, name + " has no pupils' places");

                var b = new PublicBuilding(p, new CellRect(0, 0, p.Size.x, p.Size.z), Rot4.North);
                foreach (IntVec3 c in b.Spots(PlanPartKind.BenchSpot).Concat(b.Spots(PlanPartKind.Seat)))
                {
                    Assert.True(b.InteriorContains(c), name + ": a spot at " + c + " is outside the walls");
                    bool floorBeside = new[] { new IntVec3(0, 0, 1), new IntVec3(0, 0, -1), new IntVec3(1, 0, 0), new IntVec3(-1, 0, 0) }
                        .Any(d => p.PartAt((c + d).x, (c + d).z) == PlanPartKind.Floor);
                    Assert.True(floorBeside, name + ": the spot at " + c + " has no floor beside it");
                }
            }
        }

        [Fact]
        public void The_form_a_town_may_raise_climbs_with_its_research_and_its_size()
        {
            ResearchManager research = Find.ResearchManager;
            Assert.Null(CivicWorksInitiative.TargetForm("Learning", 100));
            research.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed("Bureaucracy"));
            Assert.Null(CivicWorksInitiative.TargetForm("Learning", 19));
            Assert.Equal("Plan_ScribesSchool", CivicWorksInitiative.TargetForm("Learning", 20)!.defName);
            research.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed("Libraries"));
            Assert.Equal("Plan_ScribesSchool", CivicWorksInitiative.TargetForm("Learning", 39)!.defName);
            Assert.Equal("Plan_Library", CivicWorksInitiative.TargetForm("Learning", 40)!.defName);
            foreach (string r in new[] { "Scholasticism", "Printing", "MassEducation" })
                research.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed(r));
            Assert.Equal("Plan_School", CivicWorksInitiative.TargetForm("Learning", 40)!.defName);
        }

        // ---- wanting one ----

        private static Settlement Peopled(int adults)
        {
            var s = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Slatebridge", 0);
            for (int i = 0; i < adults; i++) s.AddCitizen(NewHuman("Citizen" + i));
            return s;
        }

        private static Pawn ChildOf(Settlement town, CoreMap map, int years, int index)
        {
            Pawn child = NewHuman("Child" + index);
            child.ageTracker.ageBiologicalTicks = (long)years * GenDate.TicksPerYear;
            town.AddCitizen(child);
            GenSpawn.Spawn(child, new IntVec3(2 + index, 0, 2), map);
            return child;
        }

        [Fact]
        public void A_learning_building_is_wanted_once_a_research_bench_stands_and_a_project_is_being_studied()
        {
            Settlement town = Peopled(3);
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            BuildingPlanDef school = Plan("Plan_ScribesSchool");
            Assert.False(school.WantWorker.Wants(town, map, school));

            // A project with no bench is not scholars at work.
            ResearchProjectDef project = DefDatabase<ResearchProjectDef>.GetNamed("Bureaucracy");
            Find.ResearchManager.CurrentProj = project;
            Assert.False(school.WantWorker.Wants(town, map, school));

            // A bench with nothing being studied is not either.
            Find.ResearchManager.CurrentProj = null;
            Thing bench = GenSpawn.Spawn(ThingMaker.MakeThing(ResearchWorkDefOf.ResearchBench, Def("WoodLog")), new IntVec3(10, 0, 10), map);
            Assert.False(school.WantWorker.Wants(town, map, school));

            Find.ResearchManager.CurrentProj = project;
            Assert.True(PlanWantWorker_Learning.ScholarsAtWork(town, map));
            Assert.True(school.WantWorker.Wants(town, map, school));
            Assert.True(Plan("Plan_School").WantWorker.Wants(town, map, Plan("Plan_School")));

            // A planned bench is not a bench: only one that stands.
            bench.Destroy();
            GenSpawn.Spawn(ThingMaker.MakeThing(Def("Blueprint_ResearchBench")), new IntVec3(10, 0, 10), map);
            Assert.False(school.WantWorker.Wants(town, map, school));
        }

        [Fact]
        public void A_learning_building_is_wanted_for_a_class_of_six_school_age_children_and_toddlers_and_teenagers_do_not_count()
        {
            Settlement town = Peopled(4);
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            BuildingPlanDef school = Plan("Plan_Schoolhouse");

            // Too young and too old for school.
            Assert.False(LearningBuildings.IsSchoolAge(ChildOf(town, map, 3, 0)));
            Assert.False(LearningBuildings.IsSchoolAge(ChildOf(town, map, 15, 1)));
            int index = 2;
            var pupils = new List<Pawn>();
            for (int i = 0; i < 5; i++) pupils.Add(ChildOf(town, map, 6 + i, index++));
            Assert.Equal(5, LearningBuildings.SchoolAgeChildren(town, map));
            Assert.False(school.WantWorker.Wants(town, map, school));

            pupils.Add(ChildOf(town, map, 13, index++));
            Assert.Equal(6, LearningBuildings.SchoolAgeChildren(town, map));
            Assert.True(school.WantWorker.Wants(town, map, school));

            // A child who died is no pupil.
            pupils[0].health.Kill(null, null);
            Assert.False(school.WantWorker.Wants(town, map, school));
        }

        // ---- a town raising one ----

        [Fact]
        public void A_bronze_town_sites_every_learning_form_and_moves_its_research_bench_inside_the_scribes_school()
        {
            CoreMap.ResetMapIdCounter();
            const string seed = "learning-desks";
            Game game = Game.NewGame(DefDatabase<ScenarioDef>.GetNamed("TribalStart").scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 24,
                startTile: WrittenOnSite.Of(seed));
            Settlement town = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(town.tile).Outcome);
            Faction faction = town.Citizens.First(x => x.Spawned).Faction!;
            CoreMap map = town.InteriorMap!;
            for (int i = 0; i < 2000 && map.settlementCompound == null; i++) game.TickManager.DoSingleTick();
            SettlementCompound compound = map.settlementCompound!;
            Assert.NotNull(compound);
            int bronze = DefDatabase<EraDef>.GetNamed("Bronze").order;
            foreach (EraDef e in DefDatabase<EraDef>.AllDefsListForReading.Where(e => e.order < bronze))
            {
                foreach (ResearchProjectDef r in e.Projects) Find.ResearchManager.SetProjectFinishedForSetup(r);
            }
            Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed("Bureaucracy"));
            town.AddStore(Def("MealSimple"), 2000);
            town.AddStore(Def("BlocksGranite"), 1000);

            // The town's one research bench stands in the yard, a few steps from where the band gathers (a bench on
            // that very cell walls it off from the rest of the town), the only one it has.
            ThingDef benchDef = ResearchWorkDefOf.ResearchBench;
            foreach (Thing t in map.listerThings.ThingsOfDef(benchDef).ToList()) t.Destroy();
            IntVec3 band = SettlementReach.BandCell(map)!.Value;
            IntVec3 yardCell = map.AllCells.Where(c => c.x > 3 && c.z > 3 && c.x < map.Size.x - 4 && c.z < map.Size.z - 4)
                .Where(c => DwellingUtility.DwellingAt(map, c) == null && GenConstruct.CanPlaceBlueprintAt(benchDef, c, map, out _))
                .Where(c => SettlementReach.CanReach(map, band, c) && (c - band).LengthHorizontalSquared >= 9)
                .OrderBy(c => (c - band).LengthHorizontalSquared).ThenBy(c => c.x).ThenBy(c => c.z).First();
            Thing yard = ThingMaker.MakeThing(benchDef, Def("WoodLog"));
            yard.SetFaction(faction);
            GenSpawn.Spawn(yard, yardCell, map);

            // A bench keeps no bills, so nothing travels with it but the work (Plans_Learning.xml).
            Assert.Null((yard as ThingWithComps)?.GetComp<CompBillGiver>());

            PublicBuilding? school = CivicWorksInitiative.TryPlan(map, compound, Plan("Plan_ScribesSchool"));
            Assert.NotNull(school);
            Assert.False(school!.footprint.Contains(yardCell), "the school was laid over the bench it is for");

            // Its walls stand (built here rather than waited for); the next pass plans the desk inside.
            foreach ((PlanPartKind kind, IntVec3 cell, Rot4 rot) in school.Shell)
            {
                (ThingDef def, ThingDef? stuff) = CivicWorksInitiative.PartDef(map, school, kind);
                Thing part = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
                part.SetFaction(faction);
                GenSpawn.Spawn(part, cell, map, rot);
            }
            CivicWorksInitiative.Run(town, map, mayStart: false);
            Assert.True(school.IsComplete);
            IntVec3 desk = school.BenchSpots.Single().Cell;
            Blueprint planned = Assert.Single(map.thingGrid.ThingsListAt(desk).OfType<Blueprint>());
            Assert.Same(benchDef, planned.def.entityToBuild);
            // Nothing is pulled down before the new desk stands: new before old.
            Assert.Null(map.designationManager.DesignationOn(yard, global::SimWorld.Designations.PlayerDesignationDefOf.Deconstruct));

            // The desk is built; the next pass takes the yard's bench over and marks it to come down.
            Pawn builder = town.Citizens.First(x => x.Spawned && !x.Dead);
            if (planned.stuffToUse == null) planned.stuffToUse = Def("WoodLog");
            Thing inside = planned.ReplaceWithFrame().CompleteConstruction(builder);
            Assert.Same(benchDef, inside.def);
            Assert.True(town.IsOwnStructure(inside));
            CivicWorksInitiative.Run(town, map, mayStart: false);

            output.WriteLine("yard spawned " + yard.Spawned + " destroyed " + yard.Destroyed + " own " + town.IsOwnStructure(yard)
                + "; benches: " + string.Join("; ", map.listerThings.ThingsOfDef(benchDef).Select(x => x.thingIDNumber + "@" + x.Position
                + " own " + town.IsOwnStructure(x) + " marked " + (map.designationManager.DesignationOn(x, global::SimWorld.Designations.PlayerDesignationDefOf.Deconstruct) != null))));
            Assert.Contains(desk, school.adoptedSpots);
            Assert.True(school.InteriorContains(inside.Position));
            Assert.NotNull(map.designationManager.DesignationOn(yard, global::SimWorld.Designations.PlayerDesignationDefOf.Deconstruct));
            Assert.Null(map.designationManager.DesignationOn(inside, global::SimWorld.Designations.PlayerDesignationDefOf.Deconstruct));

            // And the pass after leaves the desk alone: no second bench, nothing else marked.
            CivicWorksInitiative.Run(town, map, mayStart: false);
            Assert.Single(map.thingGrid.ThingsListAt(desk), t => ReferenceEquals(t.def, benchDef));
            Assert.Null(map.designationManager.DesignationOn(inside, global::SimWorld.Designations.PlayerDesignationDefOf.Deconstruct));

            // Every form finds ground in a real town, the largest included.
            foreach ((string name, string _, string _, int _, int _) in Forms)
            {
                PublicBuilding? sited = CivicWorksInitiative.TryPlan(map, compound, Plan(name));
                output.WriteLine(name + " " + (sited == null ? "no site" : sited.footprint + " facing " + sited.rot));
                Assert.NotNull(sited);
            }
        }
    }
}
