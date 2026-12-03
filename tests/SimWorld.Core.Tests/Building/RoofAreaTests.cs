using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Backlog item 54, from main's #94: the player's no-roof area (RimWorld: <c>Area_NoRoof</c>), the builders who
    /// take a roof down there (<c>WorkGiver_RemoveRoof</c>), and the tree felled before a roof goes over it
    /// (<c>RoofUtility.FirstBlockingThing</c>). A courtyard, a smoke hole or a light well is an ordinary choice in
    /// every era, and nobody roofs over a standing tree.
    /// </summary>
    public class RoofAreaTests : ContentTestBase
    {
        public RoofAreaTests(CoreContentFixture content) : base(content)
        {
        }

        private static CoreMap NewMap() => new CoreMap(16, 16, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = 20f };

        private static Faction NewFaction(string name) =>
            new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), name, "F_" + name);

        private static Thing Spawn(CoreMap map, IntVec3 cell, string defName, Faction? faction = null)
        {
            Thing t = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(defName));
            if (faction != null) t.SetFaction(faction);
            return GenSpawn.Spawn(t, cell, map);
        }

        /// <summary>A 7x7 shell (5x5 inside) with a door in its east wall, built by <paramref name="owner"/>.</summary>
        private static CellRect BuildShell(CoreMap map, Faction owner)
        {
            var shell = new CellRect(2, 2, 7, 7);
            var door = new IntVec3(8, 0, 5);
            foreach (IntVec3 c in shell.EdgeCells) Spawn(map, c, c == door ? "Door" : "Wall", owner);
            return shell;
        }

        private static readonly IntVec3 Middle = new IntVec3(5, 0, 5);

        private static Pawn Builder(CoreMap map, Faction faction)
        {
            Pawn builder = NewHuman("Builder");
            builder.faction = faction;
            builder.skills!.GetSkill(SkillDefOf.Construction)!.Level = 10;
            builder.skills!.GetSkill(SkillDefOf.Plants)!.Level = 10;
            GenSpawn.Spawn(builder, new IntVec3(12, 0, 5), map);
            return builder;
        }

        private static void RunUntil(CoreMap map, Pawn pawn, System.Func<bool> done, int maxTicks = 8000)
        {
            for (int i = 0; i < maxTicks && !done(); i++)
            {
                RunTicks(1, pawn);
                map.MapTick();
            }
        }

        private static WorkGiver_BuildRoof BuildGiver =>
            (WorkGiver_BuildRoof)DefDatabase<WorkGiverDef>.GetNamed("BuildRoofs").Worker;

        private static WorkGiver_RemoveRoof RemoveGiver =>
            (WorkGiver_RemoveRoof)DefDatabase<WorkGiverDef>.GetNamed("RemoveRoofs").Worker;

        [Fact]
        public void A_cell_painted_open_is_not_marked_and_not_roofed_though_its_room_is()
        {
            CoreMap map = NewMap();
            Faction settlers = NewFaction("Settlers");
            map.areaManager.NoRoof[Middle] = true;
            CellRect shell = BuildShell(map, settlers);
            map.MapTick();

            Assert.False(map.areaManager.BuildRoof[Middle], "The settlement leaves the smoke hole unmarked.");
            Assert.True(map.areaManager.BuildRoof[Middle + new IntVec3(1, 0, 0)], "The rest of the room is marked.");

            Pawn builder = Builder(map, settlers);
            RunUntil(map, builder, () => shell.Cells.All(c => c == Middle || map.roofGrid.Roofed(c)));

            Assert.All(shell.Cells.Where(c => c != Middle), c => Assert.True(map.roofGrid.Roofed(c), c + " roofed"));
            Assert.False(map.roofGrid.Roofed(Middle));
        }

        [Fact]
        public void A_builder_takes_down_a_roof_painted_open_and_leaves_the_rest()
        {
            CoreMap map = NewMap();
            Faction settlers = NewFaction("Settlers");
            CellRect shell = BuildShell(map, settlers);
            foreach (IntVec3 c in shell.Cells) map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            map.MapTick();
            Assert.False(map.roomTracker.RoomAt(Middle)!.Group.UsesOutdoorTemperature, "Precondition: roofed, indoors.");

            map.areaManager.NoRoof[Middle] = true;
            Pawn builder = Builder(map, settlers);
            Assert.True(RemoveGiver.HasJobOnCell(builder, Middle));
            RunUntil(map, builder, () => !map.roofGrid.Roofed(Middle));

            Assert.False(map.roofGrid.Roofed(Middle));
            Assert.All(shell.Cells.Where(c => c != Middle), c => Assert.True(map.roofGrid.Roofed(c), c + " still roofed"));
            Assert.False(BuildGiver.HasJobOnCell(builder, Middle), "Still in the roofing area, but painted open: not put back.");
            map.MapTick();
            Assert.True(map.roomTracker.RoomAt(Middle)!.Group.UsesOutdoorTemperature, "Open to the sky, the room takes outdoor air.");
        }

        [Fact]
        public void A_thick_rock_roof_is_never_removal_work()
        {
            CoreMap map = NewMap();
            Faction settlers = NewFaction("Settlers");
            map.roofGrid.SetRoof(Middle, RoofDefOf.RoofRockThick);
            map.areaManager.NoRoof[Middle] = true;
            Pawn builder = Builder(map, settlers);

            Assert.False(RemoveGiver.HasJobOnCell(builder, Middle));
        }

        [Fact]
        public void A_tree_in_the_room_is_felled_before_the_roof_goes_over_it()
        {
            CoreMap map = NewMap();
            Faction settlers = NewFaction("Settlers");
            var tree = (Plant)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Plant_TreePoplar"));
            tree.Growth = 1f;
            // Beside the west wall: a roof is built inward from what holds it, so this cell is roofing work now.
            var cell = new IntVec3(3, 0, 5);
            GenSpawn.Spawn(tree, cell, map);
            CellRect shell = BuildShell(map, settlers);
            map.MapTick();
            Pawn builder = Builder(map, settlers);

            Assert.Same(tree, RoofUtility.FirstBlockingThing(cell, map));
            Assert.True(BuildGiver.HasJobOnCell(builder, cell));
            Assert.Same(SimWorld.AI.PlantCuttingJobDefOf.CutPlant, BuildGiver.JobOnCell(builder, cell)!.def);

            RunUntil(map, builder, () => shell.Cells.All(c => map.roofGrid.Roofed(c)));

            Assert.False(tree.Spawned, "The tree was felled.");
            Assert.All(shell.Cells, c => Assert.True(map.roofGrid.Roofed(c), c + " roofed"));
        }

        [Fact]
        public void A_roof_neighbour_of_a_tree_is_roofed_around_it()
        {
            // The 3x3 a roofer covers skips a cell with a tree still standing on it.
            CoreMap map = NewMap();
            Faction settlers = NewFaction("Settlers");
            CellRect shell = BuildShell(map, settlers);
            map.MapTick();
            var tree = (Plant)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Plant_TreePoplar"));
            GenSpawn.Spawn(tree, Middle + new IntVec3(0, 0, 1), map);
            Pawn builder = Builder(map, settlers);

            Assert.Same(SimWorld.Building.RoofJobDefOf.BuildRoof, BuildingJobOf(builder, Middle));
            builder.jobs!.StartJob(BuildGiver.JobOnCell(builder, Middle)!);
            RunUntil(map, builder, () => map.roofGrid.Roofed(Middle), 3000);

            Assert.True(map.roofGrid.Roofed(Middle));
            Assert.False(map.roofGrid.Roofed(Middle + new IntVec3(0, 0, 1)), "A roof does not go over a standing tree.");
        }

        private static SimWorld.AI.JobDef BuildingJobOf(Pawn pawn, IntVec3 cell) => BuildGiver.JobOnCell(pawn, cell)!.def;

        [Fact]
        public void Taking_down_the_one_roof_cell_that_held_a_strip_up_lifts_the_strip_off_without_crushing()
        {
            CoreMap map = NewMap();
            Spawn(map, new IntVec3(2, 0, 5), "Wall", NewFaction("Settlers"));
            for (int x = 3; x <= 6; x++) map.roofGrid.SetRoof(new IntVec3(x, 0, 5), RoofDefOf.RoofConstructed);
            Pawn under = NewHuman("Under");
            GenSpawn.Spawn(under, new IntVec3(5, 0, 5), map);

            map.roofGrid.SetRoof(new IntVec3(3, 0, 5), null);
            int taken = RoofCollapseCellsFinder.RemoveFlyingRoofsAround(new IntVec3(3, 0, 5), map);

            Assert.Equal(3, taken);
            for (int x = 3; x <= 6; x++) Assert.False(map.roofGrid.Roofed(new IntVec3(x, 0, 5)));
            Assert.False(under.Dead);
            Assert.Empty(under.health.hediffSet.hediffs);
        }

        [Fact]
        public void A_roof_still_held_up_stays_when_its_neighbour_is_taken_down()
        {
            CoreMap map = NewMap();
            Spawn(map, new IntVec3(2, 0, 5), "Wall", NewFaction("Settlers"));
            Spawn(map, new IntVec3(7, 0, 5), "Wall", NewFaction("Settlers"));
            for (int x = 3; x <= 6; x++) map.roofGrid.SetRoof(new IntVec3(x, 0, 5), RoofDefOf.RoofConstructed);

            map.roofGrid.SetRoof(new IntVec3(4, 0, 5), null);
            Assert.Equal(0, RoofCollapseCellsFinder.RemoveFlyingRoofsAround(new IntVec3(4, 0, 5), map));

            Assert.True(map.roofGrid.Roofed(new IntVec3(3, 0, 5)));
            Assert.True(map.roofGrid.Roofed(new IntVec3(5, 0, 5)));
            Assert.True(map.roofGrid.Roofed(new IntVec3(6, 0, 5)));
        }

        [Fact]
        public void The_open_to_the_sky_area_survives_a_save_round_trip()
        {
            CoreMap map = NewMap();
            map.areaManager.NoRoof[Middle] = true;
            map.areaManager.BuildRoof[Middle + new IntVec3(1, 0, 0)] = true;

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.True(loaded.areaManager.NoRoof[Middle]);
            Assert.Equal(1, loaded.areaManager.NoRoof.TrueCount);
            Assert.True(loaded.areaManager.BuildRoof[Middle + new IntVec3(1, 0, 0)]);
            Assert.False(loaded.areaManager.BuildRoof[Middle]);
        }
    }
}
