using System.Collections.Generic;
using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Map;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// The settlement's own mining marks never mark a cell twice. On the release candidate soak (DougPC, 2026-12-31,
    /// seed 7, day 125) a second mark on a marked rock threw out of the tick, and the player saw "Something went
    /// wrong". A face already marked by the time its turn comes is passed over, and the marks still go to the faces
    /// that are free.
    /// </summary>
    public class MiningDoubleMarkTests : ContentTestBase
    {
        public MiningDoubleMarkTests(CoreContentFixture content) : base(content)
        {
        }

        private static Thing Rock(CoreMap map, int x, int z) =>
            GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Limestone")), new IntVec3(x, 0, z), map);

        [Fact]
        public void A_face_marked_meanwhile_is_passed_over_and_the_next_face_marked()
        {
            var map = new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil);
            Thing marked = Rock(map, 5, 5);
            Thing free = Rock(map, 9, 9);
            DesignationManager dm = map.designationManager;
            dm.AddDesignation(new Designation(new LocalTargetInfo(marked.Position), DesignationDefOf.Mine));
            var faces = new List<Thing> { marked, free };

            int room = MiningInitiative.Designate(map, faces, 12, _ => true, int.MaxValue);

            Assert.Equal(11, room);
            Assert.Equal(2, dm.SpawnedDesignationsOfDef(DesignationDefOf.Mine).Count);
            Assert.NotNull(dm.DesignationAt(free.Position, DesignationDefOf.Mine));
            Assert.Empty(faces);
        }

        [Fact]
        public void The_same_face_listed_twice_is_marked_once()
        {
            var map = new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil);
            Thing rock = Rock(map, 5, 5);
            var faces = new List<Thing> { rock, rock };

            int room = MiningInitiative.Designate(map, faces, 12, _ => true, int.MaxValue);

            Assert.Equal(11, room);
            Assert.Single(map.designationManager.SpawnedDesignationsOfDef(DesignationDefOf.Mine));
        }
    }
}
