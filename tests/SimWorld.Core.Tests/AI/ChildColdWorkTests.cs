using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// A small child is not sent to work where the air would harm it (<see cref="ChildColdWork"/>, backlog 122 and
    /// 128): in a frost the children stay in while the grown-ups go out, and in mild weather nothing changes. Driven
    /// through the real hauling giver and the real scan, not the utility alone.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ChildColdWorkTests : ContentTestBase
    {
        public ChildColdWorkTests(CoreContentFixture content) : base(content)
        {
        }

        private static readonly CellRect House = new CellRect(10, 10, 7, 7);
        private static readonly IntVec3 DoorCell = new IntVec3(13, 0, 10);

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static WorkGiverDef HaulGeneral => DefDatabase<WorkGiverDef>.GetNamed("HaulGeneral");

        private static Pawn Spawn(CoreMap map, IntVec3 cell, string name, float age)
        {
            Pawn p = NewHuman(name);
            p.ageTracker.DebugSetAge(age);
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static void Logs(CoreMap map, IntVec3 cell)
        {
            Thing logs = ThingMaker.MakeThing(Def("WoodLog"));
            logs.stackCount = 10;
            GenSpawn.Spawn(logs, cell, map);
        }

        private static void Stockpile(CoreMap map, IntVec3 cell)
        {
            var zone = new Zone_Stockpile();
            map.zoneManager.RegisterZone(zone);
            map.zoneManager.AddCell(zone, cell);
            zone.filter.SetAllow(Def("WoodLog"), true);
        }

        /// <summary>Loose logs lying in the open and a stockpile in the open: outdoor hauling.</summary>
        private static CoreMap OpenYard(float outdoor)
        {
            var map = new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);
            map.outdoorTemperature = outdoor;
            Logs(map, new IntVec3(8, 0, 8));
            Stockpile(map, new IntVec3(2, 0, 2));
            return map;
        }

        private static Job? HaulJob(Pawn pawn) =>
            WorkGiverScanUtility.TryGiveJobInGivers(pawn, new List<WorkGiverDef> { HaulGeneral });

        /// <summary>A frost well below a bare child's safe minimum, and a mild day well above it, both read off the
        /// pawn's own range rather than written as literals.</summary>
        private static float Frost(Pawn pawn) => TemperatureInjuryUtility.SafeTemperatureRange(pawn).min - 8f;

        private static float Mild(Pawn pawn) => TemperatureInjuryUtility.ComfortableTemperatureRange(pawn).min + 4f;

        [Fact]
        public void In_a_frost_a_child_is_not_sent_out_to_haul_but_an_adult_is()
        {
            Pawn probe = NewHuman("Probe");
            probe.ageTracker.DebugSetAge(6f);
            CoreMap map = OpenYard(Frost(probe));
            Pawn child = Spawn(map, new IntVec3(4, 0, 4), "Child", 6f);
            Pawn adult = Spawn(map, new IntVec3(5, 0, 4), "Adult", 30f);

            Assert.True(ChildColdWork.IsSmallChild(child));
            Assert.Null(HaulJob(child));
            Job? adultJob = HaulJob(adult);
            Assert.NotNull(adultJob);
            Assert.Equal(JobDefOf.HaulToCell, adultJob!.def);
            Assert.True(ChildColdWork.KeptInFromTheCold(child));
            Assert.False(ChildColdWork.KeptInFromTheCold(adult));
        }

        [Fact]
        public void In_mild_weather_the_child_and_the_adult_are_both_sent_to_haul()
        {
            Pawn probe = NewHuman("Probe");
            probe.ageTracker.DebugSetAge(6f);
            CoreMap map = OpenYard(Mild(probe));
            Pawn child = Spawn(map, new IntVec3(4, 0, 4), "Child", 6f);
            Pawn adult = Spawn(map, new IntVec3(5, 0, 4), "Adult", 30f);

            Assert.Equal(JobDefOf.HaulToCell, HaulJob(child)?.def);
            Assert.Equal(JobDefOf.HaulToCell, HaulJob(adult)?.def);
            Assert.False(ChildColdWork.KeptInFromTheCold(child));
        }

        [Fact]
        public void Just_above_the_safe_minimum_a_child_still_works_and_just_below_it_does_not()
        {
            Pawn probe = NewHuman("Probe");
            probe.ageTracker.DebugSetAge(6f);
            float safeMin = TemperatureInjuryUtility.SafeTemperatureRange(probe).min;

            CoreMap above = OpenYard(safeMin + 0.5f);
            Assert.NotNull(HaulJob(Spawn(above, new IntVec3(4, 0, 4), "Child", 6f)));

            CoreMap below = OpenYard(safeMin - 0.5f);
            Assert.Null(HaulJob(Spawn(below, new IntVec3(4, 0, 4), "Child", 6f)));
        }

        [Fact]
        public void A_teenager_is_sent_out_as_an_adult_is()
        {
            Pawn probe = NewHuman("Probe");
            probe.ageTracker.DebugSetAge(15f);
            CoreMap map = OpenYard(Frost(probe));
            Pawn teen = Spawn(map, new IntVec3(4, 0, 4), "Teen", 15f);

            Assert.False(ChildColdWork.IsSmallChild(teen));
            Assert.Equal(JobDefOf.HaulToCell, HaulJob(teen)?.def);
        }

        /// <summary>A walled, roofed house with a door on its south side.</summary>
        private static Room BuildHouse(CoreMap map)
        {
            foreach (IntVec3 c in House.EdgeCells)
            {
                GenSpawn.Spawn(ThingMaker.MakeThing(Def(c == DoorCell ? "Door" : "Wall")), c, map);
            }
            foreach (IntVec3 c in House.Cells) map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            map.roomTracker.Notify_Dirty();
            map.roomTracker.RoomTrackerTick();
            Room room = map.roomTracker.RoomAt(new IntVec3(13, 0, 13))!;
            Assert.False(room.TouchesOutside);
            return room;
        }

        [Fact]
        public void In_a_frost_a_child_still_does_the_work_in_a_warm_room_and_not_in_a_cold_one()
        {
            Pawn probe = NewHuman("Probe");
            probe.ageTracker.DebugSetAge(6f);
            var map = new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);
            map.outdoorTemperature = Frost(probe);
            Room room = BuildHouse(map);
            Logs(map, new IntVec3(12, 0, 14));
            Stockpile(map, new IntVec3(15, 0, 15));
            Pawn child = Spawn(map, new IntVec3(13, 0, 12), "Child", 6f);

            room.Group.temperature = Mild(probe);
            Assert.Equal(JobDefOf.HaulToCell, HaulJob(child)?.def);

            // An unheated house colder than the child can bear is no better than the yard.
            room.Group.temperature = Frost(probe);
            Assert.Null(HaulJob(child));
        }

        [Fact]
        public void A_wall_is_worked_from_its_warmest_side()
        {
            var map = new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);
            map.outdoorTemperature = -20f;
            Room room = BuildHouse(map);
            room.Group.temperature = 18f;
            IntVec3 wall = new IntVec3(10, 0, 13); // west wall: the warm house on one side, the frozen yard on the other

            Assert.Null(map.roomTracker.RoomAt(wall));
            Assert.Equal(18f, ChildColdWork.AirAtWorkPlace(map, wall));
            Assert.Equal(-20f, ChildColdWork.AirAtWorkPlace(map, new IntVec3(3, 0, 3)));
        }

        /// <summary>The idle line does not tell the player "nothing needs doing" about a child kept in for the cold.</summary>
        [Fact]
        public void An_idle_child_kept_in_from_the_frost_is_told_why()
        {
            Find.FactionManager = new FactionManager();
            Find.God = new global::SimWorld.God.GodManager();
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Find.FactionManager.Add(ours);
            Pawn probe = NewHuman("Probe");
            probe.ageTracker.DebugSetAge(6f);
            var map = new CoreMap(14, 14, SimWorld.Map.TerrainDefOf.Soil);
            Pawn child = Spawn(map, new IntVec3(1, 0, 1), "Child", 6f);
            child.faction = ours;

            map.outdoorTemperature = Frost(probe);
            string? frost = IdleReason.Of(child);
            Assert.NotNull(frost);
            Assert.Contains("too cold", frost);
            Assert.Contains(child.Label, frost);

            map.outdoorTemperature = Mild(probe);
            string? mild = IdleReason.Of(child);
            Assert.NotNull(mild);
            Assert.Contains("needs doing", mild);
        }

        private sealed class OneThingScanner : WorkGiver_Scanner
        {
            public Thing? Offered;

            public OneThingScanner(bool emergency) =>
                def = new WorkGiverDef { defName = "TestOneThing", emergency = emergency };

            public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
            {
                if (Offered != null) yield return Offered;
            }

            public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false) => true;

            public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false) => new Job(JobDefOf.HaulToCell, thing);
        }

        /// <summary>A fire or a bleeding neighbour is everybody's business: emergency work is not held back.</summary>
        [Fact]
        public void Emergency_work_is_not_held_back_by_the_cold()
        {
            Pawn probe = NewHuman("Probe");
            probe.ageTracker.DebugSetAge(6f);
            CoreMap map = OpenYard(Frost(probe));
            Pawn child = Spawn(map, new IntVec3(4, 0, 4), "Child", 6f);
            Thing logs = map.listerThings.ThingsOfDef(Def("WoodLog"))[0];

            var emergency = new OneThingScanner(emergency: true) { Offered = logs };
            var routine = new OneThingScanner(emergency: false) { Offered = logs };

            Assert.NotNull(WorkGiverScanUtility.TryFindJobOnScanner(child, emergency));
            Assert.Null(WorkGiverScanUtility.TryFindJobOnScanner(child, routine));
        }
    }
}
