using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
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
    /// Backlog 120: a builder asks whether there is anything to bring to a blueprint before it asks whether anybody is
    /// in the way. The second question floods the ground either side of a wall (<see cref="SealedPocket"/>), and asking
    /// it first, of every blueprint on every job search, made a town whose blueprints waited on materials it did not
    /// have slower every day they waited. These pin both halves: the answer is the one the old order gave in all four
    /// cases, and the flood is not run for a blueprint nothing can be brought to.
    /// </summary>
    public class DeliverCheckOrderTests : ContentTestBase
    {
        public DeliverCheckOrderTests(CoreContentFixture content) : base(content)
        {
        }

        private static readonly IntVec3 Mouth = new IntVec3(8, 0, 5);
        private static readonly IntVec3 InsideCell = new IntVec3(5, 0, 5);

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        /// <summary>A 20x20 map with a 5x5 hollow walled all round but for <see cref="Mouth"/>, as in SealedPocketTests.</summary>
        private static CoreMap HollowMap()
        {
            var map = new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil);
            ThingDef wall = Def("Wall");
            foreach (IntVec3 c in new CellRect(2, 2, 7, 7).EdgeCells)
            {
                if (c == Mouth) continue;
                GenSpawn.Spawn(ThingMaker.MakeThing(wall, wall.MadeFromStuff ? SimWorld.Crafting.GenStuff.DefaultStuffFor(wall) : null), c, map);
            }
            return map;
        }

        private static WorkGiver_ConstructDeliverResourcesToBlueprints Giver() =>
            (WorkGiver_ConstructDeliverResourcesToBlueprints)DefDatabase<WorkGiverDef>.GetNamed("ConstructDeliverResourcesToBlueprints").Worker;

        private (CoreMap Map, Blueprint Plug, Pawn Builder) Scene(bool someoneInside, bool materialOnHand)
        {
            CoreMap map = HollowMap();
            var plug = (Blueprint)ThingMaker.MakeThing(Def("Blueprint_Wall"));
            GenSpawn.Spawn(plug, Mouth, map);
            if (someoneInside) GenSpawn.Spawn(NewHuman("Inside"), InsideCell, map);
            Pawn builder = NewHuman("Builder");
            GenSpawn.Spawn(builder, new IntVec3(14, 0, 5), map);
            if (materialOnHand)
            {
                List<ThingDefCountClass> cost = plug.TotalMaterialCost();
                Assert.NotEmpty(cost);
                Thing stock = ThingMaker.MakeThing(cost[0].thingDef);
                stock.stackCount = cost[0].count;
                GenSpawn.Spawn(stock, new IntVec3(15, 0, 5), map);
            }
            return (map, plug, builder);
        }

        [Theory]
        [InlineData(false, false, false)]
        [InlineData(false, true, true)]
        [InlineData(true, false, false)]
        [InlineData(true, true, false)]
        public void A_delivery_is_offered_only_with_material_on_hand_and_nobody_shut_in(bool inside, bool onHand, bool expected)
        {
            (CoreMap _, Blueprint plug, Pawn builder) = Scene(inside, onHand);
            Assert.Equal(expected, Giver().HasJobOnThing(builder, plug));
        }

        [Fact]
        public void Nobody_floods_for_who_is_in_the_way_of_a_blueprint_nothing_can_be_brought_to()
        {
            (CoreMap _, Blueprint plug, Pawn builder) = Scene(someoneInside: true, materialOnHand: false);
            Assert.Equal(2, Sides(plug)); // the mouth has ground on both sides, so the old order flooded here
            bool was = TickProfiler.Enabled;
            TickProfiler.Enabled = true;
            TickProfiler.Reset();
            try
            {
                Assert.False(Giver().HasJobOnThing(builder, plug));
                List<string> keys = TickProfiler.Snapshot().Select(r => r.Key).ToList();
                Assert.Contains("deliver/resource", keys);
                Assert.DoesNotContain("deliver/blocking", keys);
            }
            finally
            {
                TickProfiler.Reset();
                TickProfiler.Enabled = was;
            }
        }

        [Fact]
        public void With_material_on_hand_the_way_is_still_checked()
        {
            (CoreMap _, Blueprint plug, Pawn builder) = Scene(someoneInside: true, materialOnHand: true);
            bool was = TickProfiler.Enabled;
            TickProfiler.Enabled = true;
            TickProfiler.Reset();
            try
            {
                Assert.False(Giver().HasJobOnThing(builder, plug));
                Assert.Contains("deliver/blocking", TickProfiler.Snapshot().Select(r => r.Key));
            }
            finally
            {
                TickProfiler.Reset();
                TickProfiler.Enabled = was;
            }
        }

        [Fact]
        public void The_profiler_is_off_by_default_and_records_nothing_while_off()
        {
            Assert.False(TickProfiler.Enabled);
            TickProfiler.Reset();
            long start = TickProfiler.Begin();
            Assert.Equal(0L, start);
            TickProfiler.End("anything", start);
            Assert.Empty(TickProfiler.Snapshot());
        }

        /// <summary>Walkable cells beside the plug's footprint on its two open sides (east and west of the mouth).</summary>
        private static int Sides(Blueprint plug)
        {
            CoreMap map = plug.Map!;
            int open = 0;
            foreach (IntVec3 d in new[] { new IntVec3(1, 0, 0), new IntVec3(-1, 0, 0) })
            {
                if (GenGrid.Walkable(plug.Position + d, map)) open++;
            }
            return open;
        }
    }
}
