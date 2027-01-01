using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Offices;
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
    /// The hall and faith families (buildings lane B7): a town raises a house of worship as it grows and a hall once
    /// somebody holds an office, and fits the one with a carved figure at each altar and the other with a table at
    /// each seat.
    /// </summary>
    [Collection("GlobalDefs")]
    public class CivicHallTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public CivicHallTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            NameUseChecker.Clear();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static BuildingPlanDef Plan(string name) => DefDatabase<BuildingPlanDef>.GetNamed(name);

        private static readonly (string Plan, string Family, string Era, string Research, int MinPopulation)[] Forms =
        {
            ("Plan_Shrine", "Faith", "Agrarian", "AnimisticReligion", 0),
            ("Plan_Temple", "Faith", "Bronze", "Priesthood", 20),
            ("Plan_GreatTemple", "Faith", "Medieval", "Cathedrals", 80),
            ("Plan_ChiefsHall", "Hall", "Bronze", "Kingship", 20),
            ("Plan_ForumHall", "Hall", "Classical", "CodifiedLaw", 20),
            ("Plan_Guildhall", "Hall", "Medieval", "GuildHalls", 40),
            ("Plan_TownHall", "Hall", "Industrial", "CivilService", 40),
            ("Plan_CivicCentre", "Hall", "Information", "WelfareState", 40),
        };

        // ---- content ----

        [Fact]
        public void Each_hall_and_faith_form_is_gated_by_its_research_in_its_own_age_and_climbs_its_family_in_order()
        {
            foreach ((string name, string family, string era, string research, int minPop) in Forms)
            {
                BuildingPlanDef p = Plan(name);
                Assert.Equal(family, p.family);
                Assert.Equal(30, p.priority);
                Assert.Equal(era, p.era!.defName);
                ResearchProjectDef gate = Assert.Single(p.researchPrerequisites);
                Assert.Equal(research, gate.defName);
                // The step the form waits on belongs to the age the form is drawn for, or an earlier one.
                Assert.True(gate.era == null || gate.era.order <= p.era.order, name + " waits on research from a later age");
                Assert.Equal(minPop, p.minPopulation);
                Assert.Empty(p.benches);
                Assert.Empty(p.ConfigErrors());
            }
            foreach (string family in new[] { "Faith", "Hall" })
            {
                List<BuildingPlanDef> climb = CivicWorksInitiative.Plans.Where(p => p.family == family).OrderBy(p => p.rung).ToList();
                Assert.Equal(Forms.Count(f => f.Family == family), climb.Count);
                for (int i = 1; i < climb.Count; i++)
                {
                    Assert.True(climb[i].rung > climb[i - 1].rung, family + ": two forms share a rung");
                    Assert.True(climb[i].era!.order >= climb[i - 1].era!.order, family + ": a later rung belongs to an earlier age");
                    Assert.True(climb[i].minPopulation >= climb[i - 1].minPopulation, family + ": a later rung needs fewer people");
                }
            }
        }

        [Fact]
        public void Temples_keep_altars_and_halls_keep_seats_each_with_room_to_stand_at_it_and_no_label_names_a_real_religion()
        {
            string[] creedWords = { "church", "cathedral", "chapel", "mosque", "synagogue", "minster", "abbey", "basilica", "pagoda", "christ", "islam", "buddh", "hindu", "jew" };
            foreach ((string name, string family, string _, string _, int _) in Forms)
            {
                BuildingPlanDef p = Plan(name);
                string words = (p.label + " " + p.description).ToLowerInvariant();
                Assert.DoesNotContain(creedWords, w => words.Contains(w));
                PlanPartKind spot = family == "Faith" ? PlanPartKind.Altar : PlanPartKind.Seat;
                Assert.True(p.Count(spot) > 0, name + " has no " + spot);
                Assert.Equal(typeof(PlanFitOutWorker_SeatsAndAltars), p.fitOutWorkerClass);
                Assert.Equal(family == "Faith" ? typeof(PlanWantWorker_TownSize) : typeof(PlanWantWorker_OfficeHeld), p.wantWorkerClass);

                // Every spot is inside the walls and has open floor beside it, so what stands there can be reached.
                var b = new PublicBuilding(p, new CellRect(0, 0, p.Size.x, p.Size.z), Rot4.North);
                foreach (IntVec3 c in b.Spots(PlanPartKind.Seat).Concat(b.Spots(PlanPartKind.Altar)))
                {
                    Assert.True(b.InteriorContains(c), name + ": a spot at " + c + " is outside the walls");
                    bool floorBeside = new[] { new IntVec3(0, 0, 1), new IntVec3(0, 0, -1), new IntVec3(1, 0, 0), new IntVec3(-1, 0, 0) }
                        .Any(d => p.PartAt((c + d).x, (c + d).z) == PlanPartKind.Floor);
                    Assert.True(floorBeside, name + ": the spot at " + c + " has no floor beside it");
                }
            }
        }

        // ---- wanting one ----

        private static Settlement Peopled(int citizens)
        {
            var s = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Hallford", 0);
            for (int i = 0; i < citizens; i++) s.AddCitizen(NewHuman("Citizen" + i));
            return s;
        }

        [Fact]
        public void A_hall_is_wanted_once_somebody_in_the_town_holds_an_office_and_not_before()
        {
            Settlement town = Peopled(5);
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            BuildingPlanDef hall = Plan("Plan_ChiefsHall");
            Assert.Null(PlanWantWorker_OfficeHeld.OfficeHolderIn(town));
            Assert.False(hall.WantWorker.Wants(town, map, hall));

            // A role that is no office does not make a government.
            Pawn steward = town.Citizens[2];
            steward.workSettings.SetRole(DefDatabase<global::SimWorld.Work.RoleDef>.AllDefsListForReading
                .First(r => DefDatabase<OfficeDef>.AllDefsListForReading.All(o => o.role != r)));
            Assert.False(hall.WantWorker.Wants(town, map, hall));

            steward.workSettings.SetRole(OfficeDefOf.Steward.role);
            Assert.Same(steward, PlanWantWorker_OfficeHeld.OfficeHolderIn(town));
            Assert.True(hall.WantWorker.Wants(town, map, hall));
            Assert.True(Plan("Plan_CivicCentre").WantWorker.Wants(town, map, Plan("Plan_CivicCentre")));

            // A dead steward holds nothing.
            steward.health.Kill(null, null);
            Assert.False(hall.WantWorker.Wants(town, map, hall));
        }

        [Fact]
        public void A_house_of_worship_is_wanted_once_the_town_is_as_big_as_the_form_asks()
        {
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            BuildingPlanDef shrine = Plan("Plan_Shrine");
            BuildingPlanDef temple = Plan("Plan_Temple");
            Assert.False(shrine.WantWorker.Wants(Peopled(0), map, shrine));
            Assert.True(shrine.WantWorker.Wants(Peopled(3), map, shrine));
            Assert.False(temple.WantWorker.Wants(Peopled(19), map, temple));
            Assert.True(temple.WantWorker.Wants(Peopled(20), map, temple));
        }

        // ---- fitting one out ----

        [Fact]
        public void A_hall_gets_a_table_at_every_seat_and_a_temple_a_figure_at_every_altar_all_inside_and_only_once()
        {
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Settlement town = Peopled(1);
            foreach ((string name, int turn) in new[] { ("Plan_ChiefsHall", 0), ("Plan_TownHall", 1), ("Plan_GreatTemple", 2), ("Plan_Shrine", 3) })
            {
                BuildingPlanDef p = Plan(name);
                var rot = new Rot4(turn);
                var b = new PublicBuilding(p, PublicBuilding.FootprintAt(new IntVec3(3 + 15 * turn, 0, 3), p.Size, rot), rot);
                int spots = p.Count(PlanPartKind.Seat) + p.Count(PlanPartKind.Altar);

                Assert.Equal(spots, p.FitOutWorker.FitOut(town, map, b));
                foreach ((PlanPartKind kind, ThingDef what) in new[] { (PlanPartKind.Seat, Def("DiningTable")), (PlanPartKind.Altar, Def("Sculpture")) })
                {
                    foreach (IntVec3 c in b.Spots(kind))
                    {
                        Blueprint bp = Assert.Single(map.thingGrid.ThingsListAt(c).OfType<Blueprint>());
                        Assert.Same(what, bp.def.entityToBuild);
                        Assert.True(b.InteriorContains(bp.Position));
                    }
                }
                // Planned once: a second day plans nothing new.
                Assert.Equal(0, p.FitOutWorker.FitOut(town, map, b));
            }
        }

        [Fact]
        public void A_built_table_in_the_hall_is_left_alone_and_a_citizen_carrying_a_meal_eats_at_it()
        {
            var map = new CoreMap(40, 40, TerrainDefOf.Soil);
            Settlement town = Peopled(1);
            BuildingPlanDef p = Plan("Plan_ChiefsHall");
            var b = new PublicBuilding(p, PublicBuilding.FootprintAt(new IntVec3(10, 0, 10), p.Size, Rot4.North), Rot4.North);
            IntVec3 high = b.Spots(PlanPartKind.Seat).First();
            var bp = (Blueprint)GenSpawn.Spawn(ThingMaker.MakeThing(Def("Blueprint_DiningTable")), high, map);
            bp.stuffToUse = Def("WoodLog");
            Thing table = bp.ReplaceWithFrame().CompleteConstruction(NewHuman("Builder"));

            Assert.Equal(p.Count(PlanPartKind.Seat) - 1, p.FitOutWorker.FitOut(town, map, b));
            Assert.Same(table, map.thingGrid.ThingsListAt(high).Single(t => t.def == Def("DiningTable")));

            Pawn diner = NewHuman("Diner");
            GenSpawn.Spawn(diner, new IntVec3(high.x, 0, high.z - 2), map);
            Assert.Same(table, IngestThoughtUtility.TableFor(diner, diner.Position));
        }

        // ---- a town raising one ----

        [Fact]
        public void A_classical_town_sites_every_hall_and_faith_form_and_raises_and_fits_out_its_temple()
        {
            CoreMap.ResetMapIdCounter();
            const string seed = "civic-halls";
            Game game = Game.NewGame(DefDatabase<ScenarioDef>.GetNamed("TribalStart").scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 24,
                startTile: WrittenOnSite.Of(seed));
            Settlement town = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(town.tile).Outcome);
            Faction faction = town.Citizens.First(x => x.Spawned).Faction!;
            CoreMap map = town.InteriorMap!;
            for (int i = 0; i < 2000 && map.settlementCompound == null; i++) game.TickManager.DoSingleTick();
            SettlementCompound compound = map.settlementCompound!;
            Assert.NotNull(compound);
            int classical = DefDatabase<EraDef>.GetNamed("Classical").order;
            foreach (EraDef e in DefDatabase<EraDef>.AllDefsListForReading.Where(e => e.order < classical))
            {
                foreach (ResearchProjectDef r in e.Projects) Find.ResearchManager.SetProjectFinishedForSetup(r);
            }
            town.AddStore(Def("MealSimple"), 2000);
            town.AddStore(Def("BlocksGranite"), 1000);
            foreach (Thing s in map.listerThings.ThingsOfDef(Def("Smithy")).ToList()) s.Destroy();
            int living = town.Citizens.Count(x => !x.Dead);
            output.WriteLine("living " + living);

            // The town's own pass: a temple for a town past twenty, faith before the hall at equal priority, one
            // building underway at a time.
            CivicWorksInitiative.Run(town, map);
            PublicBuilding temple = Assert.Single(CivicWorksInitiative.On(map));
            Assert.Equal(living >= 20 ? "Plan_Temple" : "Plan_Shrine", temple.def.defName);

            // Its walls stand (built here rather than waited for); the next pass fits the cult image inside.
            foreach ((PlanPartKind kind, IntVec3 cell, Rot4 rot) in temple.Shell)
            {
                (ThingDef def, ThingDef? stuff) = CivicWorksInitiative.PartDef(map, temple, kind);
                Thing part = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
                part.SetFaction(faction);
                GenSpawn.Spawn(part, cell, map, rot);
            }
            CivicWorksInitiative.Run(town, map, mayStart: false);
            Assert.True(temple.IsComplete);
            IntVec3 altar = temple.Spots(PlanPartKind.Altar).Single();
            Assert.Contains(map.thingGrid.ThingsListAt(altar), t => t is Blueprint bp && bp.def.entityToBuild == Def("Sculpture"));

            // Every form of both families finds ground in a real town, the largest included.
            foreach ((string name, string _, string _, string _, int _) in Forms)
            {
                PublicBuilding? sited = CivicWorksInitiative.TryPlan(map, compound, Plan(name));
                output.WriteLine(name + " " + (sited == null ? "no site" : sited.footprint + " facing " + sited.rot));
                Assert.NotNull(sited);
            }
        }
    }
}
