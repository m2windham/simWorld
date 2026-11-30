using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// A child goes indoors while raiders are on the map (<see cref="JobGiver_ChildTakeCover"/>). Measured on the
    /// metal lane's arc runs: seed 40/202 lost 11 children aged 3 to 7 to raids in 600 days, cleaning and hauling in
    /// the yards while the raid went on.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ChildTakeCoverTests : ContentTestBase
    {
        public ChildTakeCoverTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static readonly CellRect House = new CellRect(24, 24, 7, 7);
        private static readonly IntVec3 DoorCell = new IntVec3(27, 0, 24);

        private static (Faction Ours, Faction Theirs) HostilePair()
        {
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var theirs = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(theirs);
            ours.SetRelationDirect(theirs, FactionRelationKind.Hostile, -100);
            return (ours, theirs);
        }

        private static Pawn Spawn(CoreMap map, IntVec3 cell, Faction faction, string name, float age)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            p.ageTracker.DebugSetAge(age);
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        /// <summary>A walled, roofed house over <see cref="House"/> with a door on its south side.</summary>
        private static void BuildHouse(CoreMap map)
        {
            foreach (IntVec3 c in House.EdgeCells)
            {
                string def = c == DoorCell ? "Door" : "Wall";
                GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(def)), c, map);
            }
            foreach (IntVec3 c in House.Cells) map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            map.roomTracker.Notify_Dirty();
            map.roomTracker.RoomTrackerTick();
            Assert.True(JobGiver_ChildTakeCover.IsCover(map.roomTracker.RoomAt(new IntVec3(27, 0, 27))), "the house is an enclosed room");
        }

        private static (CoreMap Map, Pawn Child, Pawn Raider) Raided(float childAge = 6f, bool house = true)
        {
            (Faction ours, Faction theirs) = HostilePair();
            var map = new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);
            if (house) BuildHouse(map);
            Pawn child = Spawn(map, new IntVec3(6, 0, 6), ours, "Child", childAge);
            Pawn raider = Spawn(map, new IntVec3(6, 0, 36), theirs, "Raider", 30f);
            return (map, child, raider);
        }

        private static Job? CoverJob(Pawn pawn) => new JobGiver_ChildTakeCover().TryIssueJobPackage(pawn).Job;

        private static bool InHouse(IntVec3 c) => c.x > House.minX && c.x < House.maxX && c.z > House.minZ && c.z < House.maxZ;

        [Fact]
        public void A_child_outdoors_with_a_raider_on_the_map_heads_into_the_house()
        {
            (CoreMap map, Pawn child, Pawn _) = Raided();

            Assert.True(JobGiver_ChildTakeCover.ShouldTakeCover(child));
            Job? job = CoverJob(child);
            Assert.NotNull(job);
            Assert.Same(TakeCoverJobDefOf.GotoTakeCover, job!.def);
            Assert.True(InHouse(job.targetA.Cell), "cover is the enclosed room, at " + job.targetA.Cell);
        }

        [Fact]
        public void The_whole_tree_puts_cover_ahead_of_work_and_gets_the_child_inside()
        {
            (CoreMap map, Pawn child, Pawn _) = Raided();

            Assert.Same(TakeCoverJobDefOf.GotoTakeCover, ThinkTreeDefOf.Humanlike.thinkRoot.TryIssueJobPackage(child).Job?.def);
            RunTicks(1500, child);
            Assert.True(InHouse(child.Position), "the child is still outside, at " + child.Position);
            Assert.Same(TakeCoverJobDefOf.Wait_TakeCover, CoverJob(child)?.def);
        }

        [Fact]
        public void Nobody_hides_with_no_raider_or_no_house_and_adults_and_teenagers_do_not_hide()
        {
            (CoreMap map, Pawn child, Pawn raider) = Raided();
            Pawn adult = Spawn(map, new IntVec3(8, 0, 6), child.faction!, "Adult", 30f);
            Pawn teen = Spawn(map, new IntVec3(10, 0, 6), child.faction!, "Teen", 15f);
            Assert.Null(CoverJob(adult));
            Assert.Null(CoverJob(teen));

            raider.health.ForceDowned = true;
            Assert.False(JobGiver_ChildTakeCover.ShouldTakeCover(child));
            Assert.Null(CoverJob(child));

            (CoreMap open, Pawn exposed, Pawn _) = Raided(house: false);
            Assert.True(JobGiver_ChildTakeCover.ShouldTakeCover(exposed));
            Assert.Null(CoverJob(exposed));
        }

        [Fact]
        public void A_cornered_child_still_fights()
        {
            (CoreMap map, Pawn child, Pawn raider) = Raided();
            raider.DeSpawn();
            GenSpawn.Spawn(raider, child.Position + new IntVec3(1, 0, 0), map);

            Job? job = ThinkTreeDefOf.Humanlike.thinkRoot.TryIssueJobPackage(child).Job;
            Assert.NotNull(job);
            Assert.NotSame(TakeCoverJobDefOf.GotoTakeCover, job!.def);
            Assert.True(job.def == CombatAIDefOf.AttackMelee || job.def == CombatAIDefOf.AttackStatic, "got " + job.def.defName);
        }

        private sealed class SaveRoot : IExposable
        {
            public CoreMap? map;
            public List<Faction> factions = new List<Faction>();

            public void ExposeData()
            {
                CoreMap? m = map;
                Scribe_Deep.Look(ref m, "map");
                map = m;
                List<Faction>? f = factions;
                Scribe_Collections.Look(ref f, "factions", LookMode.Deep);
                factions = f ?? new List<Faction>();
            }
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_child_hiding()
        {
            (CoreMap map, Pawn child, Pawn raider) = Raided();
            RunTicks(1500, child);
            Assert.True(InHouse(child.Position));

            string xml = Scribe.SaveToString(new SaveRoot { map = map, factions = new List<Faction> { child.faction!, raider.faction! } }, "root");
            Pawn.ResetThingIdCounter();
            SaveRoot back = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            // Rooms are not saved; the loaded map floods them on its first tick.
            back.map!.roomTracker.RoomTrackerTick();
            Pawn loaded = back.map!.mapPawns.AllPawnsSpawned.Single(p => p.name == "Child");
            Assert.True(JobGiver_ChildTakeCover.ShouldTakeCover(loaded));
            Assert.Same(TakeCoverJobDefOf.Wait_TakeCover, CoverJob(loaded)?.def);
        }
    }
}
