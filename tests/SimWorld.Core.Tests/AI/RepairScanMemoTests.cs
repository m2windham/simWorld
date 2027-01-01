using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// The repair scan reads each (def, stuff) pair's most hit points once per scan rather than once per building.
    /// That gives the plain test's answer only while a building's most hit points depend on its def and stuff alone,
    /// so these tests pin the three things that make it so, and hold the scan to the plain
    /// <see cref="WorkGiver_Repair.IsRepairable"/> filter over walls of several stuffs at every degree of damage,
    /// scanned again after more damage, and after a save and load.
    /// </summary>
    public class RepairScanMemoTests : ContentTestBase
    {
        public RepairScanMemoTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        [Fact]
        public void Most_hit_points_depend_on_def_and_stuff_alone()
        {
            foreach (System.Type type in typeof(Thing).Assembly.GetTypes().Where(t => typeof(Thing).IsAssignableFrom(t)))
            {
                PropertyInfo max = type.GetProperty(nameof(Thing.MaxHitPoints), BindingFlags.Public | BindingFlags.Instance)!;
                Assert.True(max.GetMethod!.GetBaseDefinition().DeclaringType == typeof(Thing) && max.DeclaringType == typeof(Thing),
                    type.Name + " overrides MaxHitPoints");
            }
            StatDef stat = DefDatabase<StatDef>.GetNamed("MaxHitPoints");
            Assert.True(stat.parts == null || stat.parts.Count == 0);
            Assert.Null(stat.postProcessCurve);
            Assert.Equal(typeof(StatWorker), stat.Worker.GetType());
        }

        private static List<Thing> Plain(CoreMap map) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial).Where(WorkGiver_Repair.IsRepairable).ToList();

        private static List<Thing> Scanned(WorkGiver_Scanner giver, global::SimWorld.Pawns.Pawn pawn) => giver.PotentialWorkThingsGlobal(pawn).ToList();

        [Fact]
        public void The_scan_offers_what_the_plain_test_keeps_after_damage_and_after_a_load()
        {
            var map = new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil);
            global::SimWorld.Pawns.Pawn pawn = NewHuman("Mender");
            GenSpawn.Spawn(pawn, new IntVec3(0, 0, 0), map);
            var giver = (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.GetNamed("Repair").Worker;
            ThingDef wall = Def("Wall");
            List<ThingDef> stuffs = DefDatabase<ThingDef>.AllDefs.Where(s => s.stuffProps != null && GenStuff.CanMake(s, wall))
                .OrderBy(s => s.defName).Take(4).ToList();
            Assert.True(stuffs.Count >= 2);

            var rand = new RandomStream(606);
            var walls = new List<Thing>();
            for (int x = 2; x < 18; x++)
            {
                for (int z = 2; z < 18; z += 3)
                {
                    Thing w = ThingMaker.MakeThing(wall, stuffs[rand.Range(0, stuffs.Count)]);
                    GenSpawn.Spawn(w, new IntVec3(x, 0, z), map);
                    walls.Add(w);
                }
            }
            Assert.True(walls.Select(w => w.MaxHitPoints).Distinct().Count() >= 2, "the stuffs give different most hit points");

            for (int round = 0; round < 6; round++)
            {
                foreach (Thing w in walls)
                {
                    if (!rand.Chance(0.2f)) continue;
                    // every degree: one short of whole, whole again, half, and a hit from the real damage path
                    switch (rand.Range(0, 4))
                    {
                        case 0: w.HitPoints = w.MaxHitPoints - 1; break;
                        case 1: w.HitPoints = w.MaxHitPoints; break;
                        case 2: w.HitPoints = w.MaxHitPoints / 2; break;
                        default: w.TakeDamage(new DamageInfo(DamageDefOf.Blunt, rand.Range(1, 30))); break;
                    }
                }
                List<Thing> plain = Plain(map);
                Assert.Equal(plain, Scanned(giver, pawn));
                Assert.Equal(plain, Scanned(giver, pawn)); // a second scan, on a reused memo
            }
            Assert.NotEmpty(Plain(map));

            string xml = Scribe.SaveToString(map, "map");
            global::SimWorld.Pawns.Pawn.ResetThingIdCounter();
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            global::SimWorld.Pawns.Pawn loadedPawn = loaded.mapPawns.AllPawns[0];
            Assert.Equal(Plain(map).Count, Plain(loaded).Count);
            Assert.Equal(Plain(loaded), Scanned(giver, loadedPawn));
        }
    }
}
