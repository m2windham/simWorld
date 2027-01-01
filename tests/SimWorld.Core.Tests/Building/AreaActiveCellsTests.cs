using System.Collections.Generic;
using SimWorld.Building;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// <see cref="Area.ActiveCells"/> reads a list of the area's cells kept until the area next changes, instead of
    /// walking the whole grid on every call (a late town's roofer walked all 40,000 cells on every job search for
    /// the few thousand its roofing area holds). These tests hold the list to the plain walk it replaced, written
    /// out here: the same cells in the same order after every kind of change, a change made while a caller is still
    /// walking, and a save and load.
    /// </summary>
    public class AreaActiveCellsTests : ContentTestBase
    {
        public AreaActiveCellsTests(CoreContentFixture content) : base(content)
        {
        }

        private static CoreMap NewMap(int size) => new CoreMap(size, size, SimWorld.Map.TerrainDefOf.Soil);

        /// <summary>The walk <see cref="Area.ActiveCells"/> did before the list: every grid cell in index order,
        /// read live.</summary>
        private static IEnumerable<IntVec3> PlainWalk(CoreMap map, Area area)
        {
            for (int i = 0; i < map.cellIndices.NumGridCells; i++)
            {
                IntVec3 c = map.cellIndices.IndexToCell(i);
                if (area[c]) yield return c;
            }
        }

        private static IntVec3 RandomCell(CoreMap map, RandomStream rand) =>
            map.cellIndices.IndexToCell(rand.Range(0, map.cellIndices.NumGridCells));

        [Fact]
        public void The_cells_are_the_plain_walks_after_every_paint_and_erase()
        {
            CoreMap map = NewMap(30);
            var area = new Area(map, "Roofing");
            var rand = new RandomStream(4242);
            Assert.Empty(area.ActiveCells);

            for (int round = 0; round < 60; round++)
            {
                // A few changes, then two reads: the first builds the list, the second reuses it.
                int changes = rand.Range(1, 40);
                for (int k = 0; k < changes; k++)
                {
                    area[RandomCell(map, rand)] = rand.Chance(0.7f);
                }
                if (round % 10 == 9)
                {
                    foreach (IntVec3 c in map.AllCells) area[c] = false; // erased whole, as a cleared area is
                }
                Assert.Equal(PlainWalk(map, area), area.ActiveCells);
                Assert.Equal(PlainWalk(map, area), area.ActiveCells);
                Assert.Equal(area.TrueCount, new List<IntVec3>(area.ActiveCells).Count);
            }
        }

        [Fact]
        public void A_cell_set_to_what_it_already_holds_changes_nothing()
        {
            CoreMap map = NewMap(12);
            var area = new Area(map, "Roofing");
            var cell = new IntVec3(3, 0, 4);
            area[cell] = true;
            Assert.Equal(new[] { cell }, area.ActiveCells);
            area[cell] = true;
            area[new IntVec3(5, 0, 5)] = false;
            Assert.Equal(new[] { cell }, area.ActiveCells);
        }

        [Fact]
        public void A_change_made_while_a_caller_walks_the_cells_goes_on_as_the_live_walk_would()
        {
            CoreMap map = NewMap(20);
            var rand = new RandomStream(777);
            for (int trial = 0; trial < 40; trial++)
            {
                var area = new Area(map, "Roofing");
                var twin = new Area(map, "Roofing twin");
                for (int k = 0; k < 80; k++)
                {
                    IntVec3 c = RandomCell(map, rand);
                    area[c] = true;
                    twin[c] = true;
                }
                _ = new List<IntVec3>(area.ActiveCells); // the list is built before the walk below
                int stopAt = rand.Range(0, 40);
                var flips = new List<(IntVec3 Cell, bool Value)>();
                for (int k = 0; k < 6; k++) flips.Add((RandomCell(map, rand), rand.Bool));

                List<IntVec3> got = WalkFlippingPartway(area, stopAt, flips);
                List<IntVec3> expected = WalkFlippingPartway(PlainWalk(map, twin), twin, stopAt, flips);
                Assert.Equal(expected, got);
                Assert.Equal(PlainWalk(map, area), area.ActiveCells);
            }
        }

        private static List<IntVec3> WalkFlippingPartway(Area area, int stopAt, List<(IntVec3 Cell, bool Value)> flips) =>
            WalkFlippingPartway(area.ActiveCells, area, stopAt, flips);

        private static List<IntVec3> WalkFlippingPartway(IEnumerable<IntVec3> walk, Area area, int stopAt,
            List<(IntVec3 Cell, bool Value)> flips)
        {
            var got = new List<IntVec3>();
            foreach (IntVec3 c in walk)
            {
                if (got.Count == stopAt)
                {
                    foreach ((IntVec3 cell, bool value) in flips) area[cell] = value;
                }
                got.Add(c);
            }
            return got;
        }

        /// <summary>The save holder: an area on a map the test names before it loads.</summary>
        private sealed class AreaRoot : IExposable
        {
            public static CoreMap? MapForLoad;

            /// <summary>When set, a new holder paints this cell and lists its area before anything is loaded into it,
            /// so a load has a stale list to drop.</summary>
            public static IntVec3? PaintFirst;

            public readonly Area area = new Area(MapForLoad!, "Roofing");

            public AreaRoot()
            {
                if (PaintFirst is IntVec3 c)
                {
                    area[c] = true;
                    _ = new List<IntVec3>(area.ActiveCells);
                }
            }

            public void ExposeData() => area.ExposeData();
        }

        [Fact]
        public void A_saved_and_loaded_area_gives_the_same_cells()
        {
            CoreMap map = NewMap(25);
            AreaRoot.MapForLoad = map;
            var root = new AreaRoot();
            var rand = new RandomStream(99);
            for (int k = 0; k < 150; k++) root.area[RandomCell(map, rand)] = true;
            List<IntVec3> before = new List<IntVec3>(root.area.ActiveCells);

            string xml = Scribe.SaveToString(root, "root");
            AreaRoot loaded = Scribe.Load<AreaRoot>(xml, "root", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Equal(before, loaded.area.ActiveCells);
            Assert.Equal(PlainWalk(map, loaded.area), loaded.area.ActiveCells);

            // A load into an area that had already listed other cells drops that list.
            IntVec3 stray = new IntVec3(24, 0, 24);
            Assert.DoesNotContain(stray, before);
            AreaRoot.PaintFirst = stray;
            try
            {
                AreaRoot reloaded = Scribe.Load<AreaRoot>(xml, "root", out errors);
                Assert.Empty(errors);
                Assert.Equal(before, reloaded.area.ActiveCells);
            }
            finally
            {
                AreaRoot.PaintFirst = null;
            }
        }
    }
}
