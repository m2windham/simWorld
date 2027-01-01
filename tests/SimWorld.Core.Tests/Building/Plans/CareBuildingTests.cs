using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Health;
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
    /// The care family (buildings lane B4): the healing house, the hospital and the general hospital, fitted with ward
    /// beds that are kept for the sick, where a casualty is carried first.
    /// </summary>
    [Collection("GlobalDefs")]
    public class CareBuildingTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public CareBuildingTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            NameUseChecker.Clear();
        }

        private static BuildingPlanDef Plan(string name) => DefDatabase<BuildingPlanDef>.GetNamed(name);

        private static void Learn(params string[] names)
        {
            foreach (string n in names) Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed(n));
        }

        /// <summary>Every ward bed of <paramref name="b"/>: its head cell and the foot cell behind it.</summary>
        private static List<(IntVec3 Head, IntVec3 Foot)> WardBeds(PublicBuilding b)
        {
            var list = new List<(IntVec3, IntVec3)>();
            for (int z = 0; z < b.def.Size.z; z++)
            {
                for (int x = 0; x < b.def.Size.x; x++)
                {
                    if (b.def.PartAt(x, z) == PlanPartKind.WardBed) list.Add((b.CellAt(x, z), b.CellAt(x, z + 1)));
                }
            }
            return list;
        }

        // ---- content ----

        [Fact]
        public void The_care_family_climbs_from_healing_house_to_general_hospital_with_more_beds_each_rung()
        {
            string[] names = { "Plan_HealingHouse", "Plan_Hospital", "Plan_GeneralHospital" };
            string[] research = { "Medicine", "Hospitals", "Antiseptics" };
            string[] eras = { "Classical", "Medieval", "Industrial" };
            int lastBeds = 0, lastPopulation = -1, lastEra = -1;
            for (int i = 0; i < names.Length; i++)
            {
                BuildingPlanDef p = Plan(names[i]);
                Assert.Empty(p.ConfigErrors());
                Assert.Equal("Care", p.family);
                Assert.Equal(i + 1, p.rung);
                Assert.Equal(eras[i], p.era!.defName);
                Assert.Equal(new[] { research[i] }, p.researchPrerequisites.Select(r => r.defName));
                Assert.Empty(p.benches);
                Assert.True(CareBuildings.IsCarePlan(p));
                Assert.IsType<PlanWantWorker_Care>(p.WantWorker);
                Assert.IsType<PlanFitOutWorker_Ward>(p.FitOutWorker);

                // Care comes before every other family the town could raise.
                Assert.All(CivicWorksInitiative.Plans.Where(o => o.family != "Care"), o => Assert.True(p.priority < o.priority, o.defName));

                // Each ward bed has its foot behind it, and the healer has a place.
                int beds = p.Count(PlanPartKind.WardBed);
                Assert.Equal(beds, p.Count(PlanPartKind.WardBedFoot));
                Assert.Equal(1, p.Count(PlanPartKind.Seat));
                Assert.True(beds > lastBeds, p.defName + " has no more beds than the rung below");
                Assert.True(p.minPopulation > lastPopulation);
                Assert.True(p.era.order > lastEra);

                // A metre a cell: at least six square metres of floor a bed, as crowded as a medieval ward and no more.
                int floor = p.Size.x * p.Size.z - p.Count(PlanPartKind.Wall) - p.Count(PlanPartKind.Door);
                Assert.True(floor >= 6 * beds, p.defName + ": " + floor + " m2 for " + beds + " beds");
                (lastBeds, lastPopulation, lastEra) = (beds, p.minPopulation, p.era.order);
            }
            Assert.Equal(2, Plan("Plan_HealingHouse").Count(PlanPartKind.WardBed));
            Assert.InRange(Plan("Plan_Hospital").Count(PlanPartKind.WardBed), 4, 6);
            Assert.Equal(8, Plan("Plan_GeneralHospital").Count(PlanPartKind.WardBed));
            Assert.False(CareBuildings.IsCarePlan(Plan("Plan_SmithsWorkshop")));
        }

        [Fact]
        public void A_care_building_keeps_its_plan_and_facing_through_a_save()
        {
            var written = new PublicBuilding(Plan("Plan_Hospital"), new CellRect(4, 7, 6, 13), Rot4.West) { id = 5, completedTick = 99 };
            PublicBuilding read = Scribe.Load<PublicBuilding>(Scribe.SaveToString(written, "building"), "building");
            Assert.Same(written.def, read.def);
            Assert.Equal(Rot4.West, read.rot);
            Assert.Equal(WardBeds(written), WardBeds(read));
        }

        // ---- the beds on the ground ----

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void A_ward_bed_turned_with_its_building_lies_head_on_the_W_and_foot_on_the_b_behind_it(int turn)
        {
            var rot = new Rot4(turn);
            BuildingPlanDef def = Plan("Plan_GeneralHospital");
            var b = new PublicBuilding(def, PublicBuilding.FootprintAt(new IntVec3(20, 0, 30), def.Size, rot), rot);
            IntVec2 size = ConstructionThingDefOf.Bed.size;
            foreach ((IntVec3 head, IntVec3 foot) in WardBeds(b))
            {
                CellRect bed = GenAdj.OccupiedRect(head, CareBuildings.WardBedRotation(b), size);
                Assert.Equal(new HashSet<IntVec3> { head, foot }, bed.Cells.ToHashSet());
                Assert.True(b.InteriorContains(head) && b.InteriorContains(foot));
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void A_finished_care_building_is_fitted_with_a_bed_on_every_ward_spot_and_only_once(int turn)
        {
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            var rot = new Rot4(turn);
            PublicBuilding b = AddCareBuilding(map, "Plan_Hospital", new IntVec3(25, 0, 25), rot);

            var worker = new PlanFitOutWorker_Ward();
            int placed = worker.FitOut(null!, map, b);
            List<Blueprint> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().ToList();
            Assert.Equal(b.def.Count(PlanPartKind.WardBed), placed);
            Assert.Equal(WardBeds(b).Select(w => w.Head).ToHashSet(), blueprints.Select(x => x.Position).ToHashSet());
            Assert.All(blueprints, x =>
            {
                Assert.Same(ConstructionThingDefOf.Bed, x.EntityToBuild);
                Assert.Equal(rot, x.Rotation);
                Assert.NotNull(x.stuffToUse);
                Assert.True(CareBuildings.IsCareBed(x), "a ward bed's blueprint reads as a care bed, so the dormitory does not count it");
            });

            // Planned once: a second pass adds nothing while the blueprints stand, nor once the beds do.
            Assert.Equal(0, worker.FitOut(null!, map, b));
            foreach (Blueprint x in blueprints)
            {
                IntVec3 head = x.Position;
                ThingDef? stuff = x.stuffToUse;
                x.Destroy(DestroyMode.Cancel);
                GenSpawn.Spawn(ThingMaker.MakeThing(ConstructionThingDefOf.Bed, stuff), head, map, rot);
            }
            Assert.Equal(0, worker.FitOut(null!, map, b));
            Assert.Equal(b.def.Count(PlanPartKind.WardBed), CareBuildings.CountCareBeds(map));
        }

        /// <summary>A care building recorded on <paramref name="map"/>'s compound at <paramref name="min"/>, its walls
        /// not raised (nothing here reads them).</summary>
        private static PublicBuilding AddCareBuilding(CoreMap map, string plan, IntVec3 min, Rot4 rot)
        {
            BuildingPlanDef def = Plan(plan);
            var b = new PublicBuilding(def, PublicBuilding.FootprintAt(min, def.Size, rot), rot) { completedTick = 0 };
            SettlementCompound compound = ShelterKit.Compound(map);
            compound.publicBuildings.Add(b);
            compound.EnsurePublicBuildingIds();
            return b;
        }

        private static List<Thing> FurnishBeds(CoreMap map, PublicBuilding b)
        {
            var beds = new List<Thing>();
            foreach ((IntVec3 head, IntVec3 _) in WardBeds(b))
            {
                beds.Add(GenSpawn.Spawn(ThingMaker.MakeThing(ConstructionThingDefOf.Bed), head, map, CareBuildings.WardBedRotation(b)));
            }
            return beds;
        }

        // ---- who lies in them ----

        [Fact]
        public void A_casualty_is_carried_to_the_healing_house_first_then_home_then_the_dormitory_ward()
        {
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Dwelling house = ShelterKit.Raise(map, ShelterKit.Rung("House_Paleo"), new IntVec3(8, 0, 8), householdId: 3);
            Thing homeBed = house.Beds(map)[0];
            PublicBuilding healing = AddCareBuilding(map, "Plan_HealingHouse", new IntVec3(30, 0, 30), Rot4.North);
            List<Thing> careBeds = FurnishBeds(map, healing);
            Thing dormitoryBed = GenSpawn.Spawn(ThingMaker.MakeThing(ConstructionThingDefOf.Bed), new IntVec3(50, 0, 50), map);

            Pawn patient = NewHuman("Patient");
            patient.relations.familyId = 3;
            GenSpawn.Spawn(patient, homeBed.Position + new IntVec3(0, 0, -3), map);
            Pawn rescuer = NewHuman("Rescuer");
            GenSpawn.Spawn(rescuer, patient.Position + new IntVec3(1, 0, 0), map);
            patient.health.ForceDowned = true;

            // A classical town: no hospitals known, so the dormitory keeps no ward; the healing house does.
            Assert.False(MedicalPractice.KeepsWards());
            Assert.Contains(RestUtility.FindBedFor(patient, rescuer), careBeds);
            Assert.Contains(WorkGiver_RescueDowned.BedFor(patient, rescuer), careBeds);

            // Lying in one already, the patient stays there and is not carried home.
            patient.Position = careBeds[0].GetSleepingSlotPos();
            Assert.Null(WorkGiver_RescueDowned.BedFor(patient, rescuer));

            // Both beds taken: home, as before the building stood.
            foreach (Thing bed in careBeds)
            {
                Pawn other = NewHuman("Other");
                GenSpawn.Spawn(other, bed.GetSleepingSlotPos(), map);
                other.health.ForceDowned = true;
            }
            patient.Position = homeBed.Position + new IntVec3(0, 0, -3);
            Assert.Same(homeBed, WorkGiver_RescueDowned.BedFor(patient, rescuer));
            Assert.Same(homeBed, RestUtility.FindBedFor(patient, rescuer));

            // And once hospitals are known, the dormitory's ward beds are still the fallback.
            Learn("Hospitals");
            Assert.Same(dormitoryBed, RestUtility.FindBedFor(patient, rescuer));
        }

        [Fact]
        public void Nobody_healthy_sleeps_in_a_care_bed_but_someone_resting_a_sickness_may()
        {
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            PublicBuilding healing = AddCareBuilding(map, "Plan_HealingHouse", new IntVec3(30, 0, 30), Rot4.East);
            List<Thing> careBeds = FurnishBeds(map, healing);

            Pawn sleeper = NewHuman("Sleeper");
            GenSpawn.Spawn(sleeper, careBeds[0].Position + new IntVec3(-3, 0, 0), map);
            Assert.False(CareBuildings.IsPatient(sleeper));
            Assert.Null(RestUtility.FindBedFor(sleeper));
            Assert.Null(RestUtility.FindRestBedFor(sleeper, sleeper));

            Thing dormitoryBed = GenSpawn.Spawn(ThingMaker.MakeThing(ConstructionThingDefOf.Bed), new IntVec3(50, 0, 50), map);
            Assert.False(CareBuildings.IsCareBed(dormitoryBed));
            Assert.Same(dormitoryBed, RestUtility.FindBedFor(sleeper));
            Assert.Same(dormitoryBed, RestUtility.FindRestBedFor(sleeper, sleeper));

            // Sick on their feet, resting an infection: the healing house's nearer bed is theirs to take.
            BodyPartRecord arm = sleeper.RaceProps.body!.GetPartByLabel("left arm")!;
            sleeper.health.AddHediff(HediffMaker.MakeHediff(HediffDefOf.WoundInfection, sleeper, arm), arm);
            Assert.True(CareBuildings.IsPatient(sleeper));
            Assert.Contains(RestUtility.FindBedFor(sleeper), careBeds);

            Assert.All(careBeds, c => Assert.True(CareBuildings.IsCareBed(c)));
            Assert.Equal(2, CareBuildings.CountCareBeds(map));
        }

        // ---- a town raising one ----

        [Fact]
        public void A_classical_town_of_twenty_with_a_healer_raises_a_healing_house_before_any_workshop_and_beds_it()
        {
            CoreMap.ResetMapIdCounter();
            const string seed = "plans-care";
            Game game = Game.NewGame(DefDatabase<ScenarioDef>.GetNamed("TribalStart").scenario, seed, subdivisionOverride: 3, soloStart: true,
                bandSize: 24, startTile: WrittenOnSite.Of(seed));
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
            CoreMap map = settlement.InteriorMap!;
            Faction faction = settlement.Citizens.First(p => p.Spawned).Faction!;
            for (int i = 0; i < 2000 && map.settlementCompound == null; i++) game.TickManager.DoSingleTick();
            Assert.NotNull(map.settlementCompound);
            int classical = DefDatabase<EraDef>.GetNamed("Classical").order;
            foreach (EraDef e in DefDatabase<EraDef>.AllDefsListForReading.Where(e => e.order < classical))
            {
                foreach (ResearchProjectDef p in e.Projects) Find.ResearchManager.SetProjectFinishedForSetup(p);
            }
            settlement.AddStore(DefDatabase<ThingDef>.GetNamed("MealSimple"), 2000);
            settlement.AddStore(DefDatabase<ThingDef>.GetNamed("BlocksGranite"), 1000);
            Assert.True(settlement.Citizens.Count(p => !p.Dead) >= 20);
            Assert.True(new PlanWantWorker_Care().Wants(settlement, map, Plan("Plan_HealingHouse")), "the band has nobody who can doctor");

            // Without medicine the town does not know how.
            Assert.Null(CivicWorksInitiative.TargetForm("Care", settlement.Citizens.Count(p => !p.Dead)));

            Learn("Medicine");
            CivicWorksInitiative.Run(settlement, map);
            PublicBuilding house = Assert.Single(CivicWorksInitiative.On(map), b => b.def.family == "Care");
            Assert.Equal("Plan_HealingHouse", house.def.defName);

            // The walls stand (raised here rather than waited for); the next pass notes it and plans the beds.
            foreach ((PlanPartKind kind, IntVec3 cell, Rot4 rot) in house.Shell)
            {
                foreach (Thing t in map.thingGrid.ThingsListAt(cell).Where(t => t is Blueprint || t is Frame).ToList()) t.Destroy(DestroyMode.Cancel);
                (ThingDef def, ThingDef? stuff) = CivicWorksInitiative.PartDef(map, house, kind);
                Thing part = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
                part.SetFaction(faction);
                GenSpawn.Spawn(part, cell, map, rot);
            }
            CivicWorksInitiative.Run(settlement, map);
            Assert.True(house.IsComplete);
            List<Blueprint> beds = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>()
                .Where(x => ReferenceEquals(x.EntityToBuild, ConstructionThingDefOf.Bed) && house.footprint.Contains(x.Position)).ToList();
            output.WriteLine("healing house at " + house.footprint + " facing " + house.rot + ", bed blueprints " + beds.Count);
            Assert.Equal(WardBeds(house).Select(w => w.Head).ToHashSet(), beds.Select(x => x.Position).ToHashSet());
            Assert.All(beds, x => Assert.Equal(house.rot, x.Rotation));
        }
    }
}
