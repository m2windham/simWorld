using System.Collections.Generic;
using System.Linq;
using SimWorld.AI;
using SimWorld.Building;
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
    /// <see cref="SowableCellIndex"/> keeps each field's cells less those whose things refuse sowing to anyone, so the
    /// sowing scan stops asking about standing crop. These tests hold the kept list to the rule written out here over a
    /// field's live cells, after crops, weeds, trees, blueprints and walls come and go, cells join and leave the field
    /// and its crop changes; check that every dropped cell is one the scan's own test refuses; and hold the scan's
    /// answer to a plain walk of every field cell.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SowableCellIndexTests : ContentTestBase
    {
        public SowableCellIndexTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static WorkGiver_GrowerSow Sow => (WorkGiver_GrowerSow)DefDatabase<WorkGiverDef>.GetNamed("GrowerSow").Worker;

        /// <summary>The rule, written out: a blueprint or frame, a building, or plants that are all the crop.</summary>
        private static bool RefusedByItsThings(CoreMap map, IntVec3 cell, ThingDef crop)
        {
            IReadOnlyList<Thing> things = map.thingGrid.ThingsListAt(cell);
            if (things.Any(t => t.def.category == ThingCategory.Blueprint || t.def.category == ThingCategory.Frame)) return true;
            if (map.edificeGrid[cell] != null) return true;
            bool weed = things.Any(t => t is Plant p && p.Spawned && !ReferenceEquals(p.def, crop));
            return !weed && things.Any(t => t.def.category == ThingCategory.Plant);
        }

        private static void AssertMatches(CoreMap map, Zone_Growing zone, Pawn farmer)
        {
            ThingDef crop = zone.plantDefToGrow!;
            List<IntVec3> expected = zone.Cells.Where(c => !RefusedByItsThings(map, c, crop)).ToList();
            IReadOnlyList<IntVec3> open = SowableCellIndex.OpenCells(map, zone);
            Assert.Equal(expected, open);
            foreach (IntVec3 c in zone.Cells.Except(open)) Assert.False(Sow.HasJobOnCell(farmer, c), "dropped a cell the scan would sow: " + c);
        }

        private static readonly string[] Growth = { "Plant_Potato", "Plant_Rice", "Plant_TreePoplar", "Plant_Berry" };

        /// <summary>One random change to the field or what stands in it.</summary>
        private static void RandomChange(CoreMap map, Zone_Growing zone, RandomStream rand)
        {
            var cell = new IntVec3(rand.Range(0, map.Size.x), 0, rand.Range(0, map.Size.z));
            int roll = rand.Range(0, 100);
            List<Thing> here = map.thingGrid.ThingsListAt(cell).Where(t => !(t is Pawn)).ToList();
            bool bare = map.thingGrid.ThingsListAt(cell).Count == 0;
            if (roll < 30)
            {
                if (here.Count > 0) here[rand.Range(0, here.Count)].Destroy();
                else GenSpawn.Spawn(ThingMaker.MakeThing(Def(Growth[rand.Range(0, Growth.Length)])), cell, map);
            }
            else if (roll < 45)
            {
                if (bare) GenSpawn.Spawn(ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(Def("Wall"))!), cell, map);
            }
            else if (roll < 55)
            {
                if (bare) GenSpawn.Spawn(ThingMaker.MakeThing(Def("Wall"), Def("WoodLog")), cell, map);
            }
            else if (roll < 75)
            {
                map.zoneManager.AddCell(zone, cell);
            }
            else if (roll < 90)
            {
                map.zoneManager.RemoveCell(zone, cell);
            }
            else
            {
                zone.plantDefToGrow = Def(rand.Range(0, 2) == 0 ? "Plant_Potato" : "Plant_Rice");
            }
        }

        private static (CoreMap map, Zone_Growing zone, Pawn farmer) Field()
        {
            var map = new CoreMap(14, 14, SimWorld.Map.TerrainDefOf.Soil);
            Pawn farmer = NewHuman("Farmer");
            GenSpawn.Spawn(farmer, new IntVec3(13, 0, 13), map);
            var zone = new Zone_Growing { plantDefToGrow = Def("Plant_Potato"), allowSow = true };
            map.zoneManager.RegisterZone(zone);
            for (int x = 2; x < 10; x++)
            {
                for (int z = 2; z < 10; z++) map.zoneManager.AddCell(zone, new IntVec3(x, 0, z));
            }
            return (map, zone, farmer);
        }

        [Fact]
        public void The_kept_cells_follow_every_change_to_the_field_and_its_things()
        {
            (CoreMap map, Zone_Growing zone, Pawn farmer) = Field();
            var rand = new RandomStream(103);
            AssertMatches(map, zone, farmer);
            for (int step = 0; step < 600; step++)
            {
                RandomChange(map, zone, rand);
                AssertMatches(map, zone, farmer);
            }
        }

        /// <summary>The scan before the index: every field cell, nearest accepted, the first in field order on a tie.</summary>
        private static IntVec3 PlainScan(CoreMap map, Pawn pawn)
        {
            IntVec3 best = IntVec3.Invalid;
            int bestDistSq = int.MaxValue;
            foreach (Zone zone in map.zoneManager.AllZones)
            {
                if (!(zone is Zone_Growing growing) || !growing.allowSow || growing.plantDefToGrow == null) continue;
                foreach (IntVec3 c in growing.Cells)
                {
                    int distSq = (c - pawn.Position).LengthHorizontalSquared;
                    if (distSq >= bestDistSq || !Sow.HasJobOnCell(pawn, c)) continue;
                    best = c;
                    bestDistSq = distSq;
                }
            }
            return best;
        }

        [Fact]
        public void The_scan_takes_the_cell_a_walk_of_every_field_cell_takes()
        {
            (CoreMap map, Zone_Growing zone, Pawn farmer) = Field();
            var rand = new RandomStream(7);
            int sown = 0, none = 0;
            for (int step = 0; step < 400; step++)
            {
                RandomChange(map, zone, rand);
                if (step % 5 == 0) farmer.Position = new IntVec3(rand.Range(0, 14), 0, rand.Range(0, 14));
                IntVec3 expected = PlainScan(map, farmer);
                Job? job = WorkGiverScanUtility.TryFindJobOnScanner(farmer, Sow);
                if (!expected.IsValid)
                {
                    Assert.Null(job);
                    none++;
                    continue;
                }
                Assert.NotNull(job);
                IntVec3 got = job!.def == BuildingJobDefOf.Sow ? job.targetA.Cell : job.targetA.Thing!.Position;
                Assert.Equal(expected, got);
                sown++;
            }
            Assert.True(sown > 0 && none > 0, "sown " + sown + ", none " + none);
        }
    }
}
