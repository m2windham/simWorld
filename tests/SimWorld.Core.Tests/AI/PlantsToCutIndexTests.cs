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

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// <see cref="PlantsToCutIndex"/> keeps the plants <see cref="WorkGiver_PlantsCut.ShouldBeCut"/> marks, in the plant
    /// list's order, so the cutting scan stops walking every field cell and every plant on the map. These tests hold the
    /// kept list to a filter of the live plant list, written out here, after plants, blueprints and frames come and go,
    /// cells join and leave two fields, a field's crop changes and its sowing is switched off and on, and a field is
    /// dropped; and hold the scan's answer to the plain walk.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PlantsToCutIndexTests : ContentTestBase
    {
        public PlantsToCutIndexTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static WorkGiver_PlantsCut Cut => (WorkGiver_PlantsCut)DefDatabase<WorkGiverDef>.GetNamed("PlantsCut").Worker;

        private static readonly string[] Growth = { "Plant_Potato", "Plant_Rice", "Plant_TreePoplar", "Plant_Berry" };

        /// <summary>The walk before the index: every plant in list order that is to be cut.</summary>
        private static List<Thing> Plain(CoreMap map) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.Plant).Where(t => t is Plant p && WorkGiver_PlantsCut.ShouldBeCut(p)).ToList();

        private static void RandomChange(CoreMap map, List<Zone_Growing> fields, RandomStream rand)
        {
            var cell = new IntVec3(rand.Range(0, map.Size.x), 0, rand.Range(0, map.Size.z));
            Zone_Growing field = fields[rand.Range(0, fields.Count)];
            List<Thing> here = map.thingGrid.ThingsListAt(cell).Where(t => !(t is Pawn)).ToList();
            int roll = rand.Range(0, 100);
            if (roll < 35)
            {
                if (here.Count > 0) here[rand.Range(0, here.Count)].Destroy();
                else GenSpawn.Spawn(ThingMaker.MakeThing(Def(Growth[rand.Range(0, Growth.Length)])), cell, map);
            }
            else if (roll < 50)
            {
                if (!here.Any(t => t.def.category == ThingCategory.Blueprint))
                {
                    GenSpawn.Spawn(ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(Def("PowerConduit"))!), cell, map);
                }
            }
            else if (roll < 65)
            {
                if (map.zoneManager.ZoneAt(cell) != null) map.zoneManager.RemoveCell(map.zoneManager.ZoneAt(cell)!, cell);
                else map.zoneManager.AddCell(field, cell);
            }
            else if (roll < 80)
            {
                field.plantDefToGrow = rand.Range(0, 3) switch { 0 => Def("Plant_Potato"), 1 => Def("Plant_Rice"), _ => null };
            }
            else if (roll < 95)
            {
                field.allowSow = !field.allowSow;
            }
            else if (fields.Count > 1)
            {
                foreach (IntVec3 c in field.Cells.ToList()) map.zoneManager.RemoveCell(field, c);
                map.zoneManager.DeregisterZone(field);
                fields.Remove(field);
            }
        }

        private static (CoreMap map, List<Zone_Growing> fields, Pawn cutter) Town()
        {
            var map = new CoreMap(16, 16, SimWorld.Map.TerrainDefOf.Soil);
            Pawn cutter = NewHuman("Cutter");
            GenSpawn.Spawn(cutter, new IntVec3(15, 0, 15), map);
            var fields = new List<Zone_Growing>();
            for (int f = 0; f < 3; f++)
            {
                var zone = new Zone_Growing { plantDefToGrow = Def(f == 0 ? "Plant_Potato" : "Plant_Rice"), allowSow = true };
                map.zoneManager.RegisterZone(zone);
                for (int x = 1 + 5 * f; x < 5 + 5 * f; x++)
                {
                    for (int z = 2; z < 12; z++) map.zoneManager.AddCell(zone, new IntVec3(x, 0, z));
                }
                fields.Add(zone);
            }
            return (map, fields, cutter);
        }

        [Fact]
        public void The_kept_plants_match_the_live_walk_after_every_change()
        {
            (CoreMap map, List<Zone_Growing> fields, Pawn _) = Town();
            var rand = new RandomStream(2026);
            int some = 0;
            for (int step = 0; step < 800; step++)
            {
                RandomChange(map, fields, rand);
                List<Thing> plain = Plain(map);
                Assert.Equal(plain, PlantsToCutIndex.On(map));
                if (plain.Count > 1) some++;
            }
            Assert.True(some > 0, "never more than one plant to cut");
        }

        [Fact]
        public void The_scan_takes_the_plant_the_plain_walk_takes()
        {
            (CoreMap map, List<Zone_Growing> fields, Pawn cutter) = Town();
            var rand = new RandomStream(31);
            int cut = 0;
            for (int step = 0; step < 400; step++)
            {
                RandomChange(map, fields, rand);
                if (step % 7 == 0) cutter.Position = new IntVec3(rand.Range(0, 16), 0, rand.Range(0, 16));
                // The plain walk's pick: nearest accepted, earliest in list order on a tie.
                Thing? expected = null;
                int best = int.MaxValue;
                foreach (Thing t in Plain(map))
                {
                    int d = (t.Position - cutter.Position).LengthHorizontalSquared;
                    if (d < best && Cut.HasJobOnThing(cutter, t))
                    {
                        best = d;
                        expected = t;
                    }
                }
                Job? job = WorkGiverScanUtility.TryFindJobOnScanner(cutter, Cut);
                Assert.Same(expected, job?.targetA.Thing);
                if (job != null) cut++;
            }
            Assert.True(cut > 0, "nothing was ever cut");
        }
    }
}
