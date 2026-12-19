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

        // ---- play: the same rule for recreation and the idle wander (ChildColdPlay) ----

        private static JoyGiver Giver(string defName) => DefDatabase<JoyGiverDef>.GetNamed(defName).Worker;

        /// <summary>Inside the house, or in its doorway: a door has no air of its own and is read, as a wall is,
        /// from the warm room beside it (<see cref="ChildColdWork.AirAtWorkPlace"/>).</summary>
        private static bool Indoors(IntVec3 cell) => House.ContractedBy(1).Contains(cell) || cell == DoorCell;

        /// <summary>A 40 by 40 map in a frost, with a warm house on it.</summary>
        private static CoreMap WarmHouseInFrost(Pawn probe, out Room room)
        {
            var map = new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);
            map.outdoorTemperature = Frost(probe);
            room = BuildHouse(map);
            room.Group.temperature = Mild(probe);
            return map;
        }

        private static Pawn SixYearOld()
        {
            Pawn probe = NewHuman("Probe");
            probe.ageTracker.DebugSetAge(6f);
            return probe;
        }

        /// <summary>
        /// Before: a child kept off outdoor work still went for its walks across the frozen yard, as the adult
        /// beside it does (the walk picks any cell within twenty, and a small house is a sliver of that). After:
        /// every walk the child takes in a frost ends indoors, and the adult's do not change.
        /// </summary>
        [Fact]
        public void In_a_frost_a_child_walks_about_indoors_and_an_adult_still_walks_out()
        {
            Pawn probe = SixYearOld();
            CoreMap map = WarmHouseInFrost(probe, out _);
            Pawn child = Spawn(map, new IntVec3(12, 0, 12), "Child", 6f);
            Pawn adult = Spawn(map, new IntVec3(14, 0, 14), "Adult", 30f);
            JoyGiver walk = Giver("GoForWalk");

            int childOut = 0, adultOut = 0, childWalks = 0;
            for (int i = 0; i < 40; i++)
            {
                Job? c = walk.TryGiveJob(child);
                if (c != null)
                {
                    childWalks++;
                    if (!Indoors(c.targetA.Cell)) childOut++;
                }
                Job? a = walk.TryGiveJob(adult);
                if (a != null && !Indoors(a.targetA.Cell)) adultOut++;
            }
            Assert.Equal(40, childWalks);
            Assert.Equal(0, childOut);
            Assert.True(adultOut > 20, "the adult walked out only " + adultOut + " times of 40");
        }

        [Fact]
        public void In_a_frost_a_child_does_not_lie_out_under_the_sky_but_an_adult_does()
        {
            Pawn probe = SixYearOld();
            CoreMap map = WarmHouseInFrost(probe, out _);
            Pawn child = Spawn(map, new IntVec3(12, 0, 12), "Child", 6f);
            Pawn adult = Spawn(map, new IntVec3(14, 0, 14), "Adult", 30f);
            JoyGiver sky = Giver("Skygaze");

            for (int i = 0; i < 10; i++) Assert.Null(sky.TryGiveJob(child));
            int adultJobs = 0;
            for (int i = 0; i < 10; i++) if (sky.TryGiveJob(adult) != null) adultJobs++;
            Assert.True(adultJobs > 0);
        }

        /// <summary>The nearest grown-up is out in the yard beyond the wall; the child sits with the one by the fire.</summary>
        [Fact]
        public void In_a_frost_a_child_sits_with_somebody_indoors_not_with_whoever_is_nearest_outside()
        {
            Pawn probe = SixYearOld();
            CoreMap map = WarmHouseInFrost(probe, out _);
            Pawn child = Spawn(map, new IntVec3(11, 0, 11), "Child", 6f);
            Pawn yard = Spawn(map, new IntVec3(11, 0, 8), "Yard", 30f);
            Pawn hearth = Spawn(map, new IntVec3(15, 0, 15), "Hearth", 30f);
            JoyGiver social = Giver("SocialRelax");

            // Mild: the nearest grown-up, the one in the yard, as before.
            map.outdoorTemperature = Mild(probe);
            Assert.Same(yard, social.TryGiveJob(child)?.targetA.Thing);

            map.outdoorTemperature = Frost(probe);
            int sat = 0;
            for (int i = 0; i < 10; i++)
            {
                Job? job = social.TryGiveJob(child);
                if (job == null) continue;
                sat++;
                Assert.Same(hearth, job.targetA.Thing);
                Assert.True(Indoors(job.targetB.Cell));
            }
            Assert.True(sat > 0);
        }

        [Fact]
        public void In_a_frost_an_idle_child_wanders_indoors()
        {
            Pawn probe = SixYearOld();
            CoreMap map = WarmHouseInFrost(probe, out _);
            Pawn child = Spawn(map, new IntVec3(12, 0, 12), "Child", 6f);
            var wander = new JobGiver_WanderAnywhere();

            int wanders = 0;
            for (int i = 0; i < 40; i++)
            {
                ThinkResult r = wander.TryIssueJobPackage(child);
                if (!r.IsValid) continue;
                wanders++;
                Assert.True(Indoors(r.Job!.targetA.Cell), "wandered out to " + r.Job.targetA.Cell);
            }
            Assert.True(wanders > 30, "an indoor child found somewhere to wander only " + wanders + " times of 40");
        }

        /// <summary>A child caught outside when the frost comes is called in: its play and its wander head for the
        /// warm house, not further into the cold.</summary>
        [Fact]
        public void A_child_out_in_the_frost_is_called_in_to_play()
        {
            Pawn probe = SixYearOld();
            CoreMap map = WarmHouseInFrost(probe, out _);
            Pawn child = Spawn(map, new IntVec3(3, 0, 3), "Child", 6f);

            Job? walk = Giver("GoForWalk").TryGiveJob(child);
            Assert.NotNull(walk);
            Assert.True(Indoors(walk!.targetA.Cell));
            ThinkResult wander = new JobGiver_WanderAnywhere().TryIssueJobPackage(child);
            Assert.True(wander.IsValid);
            Assert.True(Indoors(wander.Job!.targetA.Cell));
        }

        /// <summary>The recreation tier itself, with nobody else about: a child kept in still gets its break, so
        /// the need does not run down for the length of the cold spell.</summary>
        [Fact]
        public void A_child_kept_in_alone_still_gets_its_recreation_indoors()
        {
            Pawn probe = SixYearOld();
            CoreMap map = WarmHouseInFrost(probe, out _);
            Pawn child = Spawn(map, new IntVec3(12, 0, 12), "Child", 6f);
            Assert.NotNull(child.needs.joy);
            child.needs.joy!.CurLevel = 0f;
            var getJoy = new JobGiver_GetJoy();

            for (int i = 0; i < 10; i++)
            {
                ThinkResult r = getJoy.TryIssueJobPackage(child);
                Assert.True(r.IsValid);
                Assert.True(Indoors(r.Job!.targetA.Cell));
            }
        }

        /// <summary>With nowhere warm to be called in to, keeping the child from the cold would keep it from
        /// everything and spare it nothing: it plays as before.</summary>
        [Fact]
        public void With_no_warm_shelter_a_child_still_plays()
        {
            Pawn probe = SixYearOld();
            CoreMap map = OpenYard(Frost(probe));
            Pawn child = Spawn(map, new IntVec3(12, 0, 12), "Child", 6f);

            Assert.True(ChildColdWork.KeptInFromTheCold(child));
            Assert.Equal(ChildColdWork.NoLimit, ChildColdPlay.ColdestPlayAir(child));
            Assert.NotNull(Giver("GoForWalk").TryGiveJob(child));
        }

        /// <summary>A child dressed for the weather plays out: the safe minimum counts what it wears.</summary>
        [Fact]
        public void A_child_in_a_parka_plays_out_in_a_frost_that_keeps_a_bare_child_in()
        {
            Pawn probe = SixYearOld();
            CoreMap map = WarmHouseInFrost(probe, out _);
            Pawn bare = Spawn(map, new IntVec3(12, 0, 12), "Bare", 6f);
            Pawn dressed = Spawn(map, new IntVec3(14, 0, 14), "Dressed", 6f);
            dressed.apparel.Wear((ThingWithComps)ThingMaker.MakeThing(Def("Apparel_Parka"), Def("Cloth")));

            Assert.True(ChildColdPlay.ColdestPlayAir(dressed) < map.outdoorTemperature);
            Assert.True(ChildColdPlay.ColdestPlayAir(bare) > map.outdoorTemperature);
            int dressedOut = 0;
            JoyGiver walk = Giver("GoForWalk");
            for (int i = 0; i < 20; i++)
            {
                Job? j = walk.TryGiveJob(dressed);
                if (j != null && !Indoors(j.targetA.Cell)) dressedOut++;
            }
            Assert.True(dressedOut > 10, "the dressed child walked out only " + dressedOut + " times of 20");
        }

        [Fact]
        public void A_teenager_still_walks_out_in_the_frost()
        {
            Pawn probe = SixYearOld();
            CoreMap map = WarmHouseInFrost(probe, out _);
            Pawn teen = Spawn(map, new IntVec3(12, 0, 12), "Teen", 15f);
            Assert.Equal(ChildColdWork.NoLimit, ChildColdPlay.ColdestPlayAir(teen));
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
