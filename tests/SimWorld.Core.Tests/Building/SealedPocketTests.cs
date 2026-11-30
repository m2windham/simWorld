using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// A wall never goes up across the only way out of a hollow somebody is standing in (<see cref="SealedPocket"/>).
    /// On the 2026-11-29 arcs (seed 2024, a band of 20) a house's back wall closed the mouth of a limestone hollow with a
    /// four-year-old inside; the child starved there in eleven days with three thousand meals in store.
    /// </summary>
    public class SealedPocketTests : ContentTestBase
    {
        public SealedPocketTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        /// <summary>The way out of the hollow: one cell in its east wall.</summary>
        private static readonly IntVec3 Mouth = new IntVec3(8, 0, 5);

        /// <summary>A 20x20 map with a hollow of 5x5 cells (x 3..7, z 3..7) walled all round but for <see cref="Mouth"/>.</summary>
        private static CoreMap HollowMap()
        {
            var map = new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil);
            ThingDef wall = Def("Wall");
            foreach (IntVec3 c in new CellRect(2, 2, 7, 7).EdgeCells)
            {
                if (c == Mouth) continue;
                Thing w = ThingMaker.MakeThing(wall, wall.MadeFromStuff ? SimWorld.Crafting.GenStuff.DefaultStuffFor(wall) : null);
                GenSpawn.Spawn(w, c, map);
            }
            return map;
        }

        private static Blueprint SpawnBlueprint(CoreMap map, IntVec3 cell, string defName)
        {
            var bp = (Blueprint)ThingMaker.MakeThing(Def("Blueprint_" + defName));
            GenSpawn.Spawn(bp, cell, map);
            return bp;
        }

        private static Pawn Spawn(CoreMap map, string name, IntVec3 cell)
        {
            Pawn p = NewHuman(name);
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        [Fact]
        public void A_wall_across_the_mouth_of_a_hollow_waits_for_whoever_is_inside()
        {
            CoreMap map = HollowMap();
            Blueprint plug = SpawnBlueprint(map, Mouth, "Wall");
            Assert.Null(GenConstruct.FirstBlockingPawn(plug, null));

            Pawn child = Spawn(map, "Inside", new IntVec3(5, 0, 5));
            Assert.Same(child, GenConstruct.FirstBlockingPawn(plug, null));
            // The one delivering is not exempt from being shut in: from inside it would wall itself in.
            Assert.Same(child, GenConstruct.FirstBlockingPawn(plug, child));

            // Once out, nothing is in the way.
            child.Position = new IntVec3(12, 0, 12);
            Assert.Null(GenConstruct.FirstBlockingPawn(plug, null));
        }

        [Fact]
        public void A_door_across_the_mouth_or_a_wall_that_leaves_a_way_out_does_not_wait()
        {
            CoreMap map = HollowMap();
            Spawn(map, "Inside", new IntVec3(5, 0, 5));

            // A door becomes the way out once it is finished.
            Blueprint door = SpawnBlueprint(map, Mouth, "Door");
            Assert.Null(GenConstruct.FirstBlockingPawn(door, null));
            door.Destroy();

            // A wall inside the hollow, beside its far side, shuts nobody off from the mouth.
            Blueprint inner = SpawnBlueprint(map, new IntVec3(3, 0, 3), "Wall");
            Assert.Null(GenConstruct.FirstBlockingPawn(inner, null));
        }

        [Fact]
        public void The_builders_raise_the_wall_only_once_the_hollow_is_empty()
        {
            CoreMap map = HollowMap();
            SpawnBlueprint(map, Mouth, "Wall");
            Pawn child = Spawn(map, "Inside", new IntVec3(5, 0, 5));
            child.health.ForceDowned = true; // stays where it is for the scene; a walking child would leave to eat

            Pawn builder = Spawn(map, "Builder", new IntVec3(14, 0, 5));
            builder.skills!.GetSkill(SkillDefOf.Construction)!.Level = 20;
            Thing wood = ThingMaker.MakeThing(Def("WoodLog"));
            wood.stackCount = 60;
            GenSpawn.Spawn(wood, new IntVec3(15, 0, 5), map);

            RunTicks(3000, builder);

            Assert.True(GenGrid.Walkable(Mouth, map), "The hollow's mouth was walled up with a child inside.");
            Assert.True(map.reachability.CanReachCells(child.Position, builder.Position), "The child was shut off from the town.");

            // Carried out: now the wall goes up.
            child.DeSpawn();
            RunTicks(4000, builder);

            Assert.False(GenGrid.Walkable(Mouth, map), "The wall never went up once the hollow was empty.");
        }
    }
}
