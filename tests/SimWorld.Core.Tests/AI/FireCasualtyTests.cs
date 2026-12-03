using System.Collections.Generic;
using System.Linq;
using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using Xunit.Abstractions;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// What fighting a house fire costs the people who fight it (backlog item 45). On seed 2025 about twenty
    /// citizens beat out one fire and came away with 7 to 25 burns each, one burn for every fire pass they
    /// stood in or carried; 59 infections followed and 17 died. People beating a fire get singed, and step back
    /// and put themselves out when their clothes catch.
    /// </summary>
    public class FireCasualtyTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public FireCasualtyTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            Find.FactionManager = new FactionManager();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static int Burns(Pawn p) =>
            p.health.hediffSet.hediffs.Count(h => h is Hediff_Injury && h.def.defName == "Burn");

        /// <summary>A wooden house in a grass field, its walls alight, and six citizens to fight it.</summary>
        private List<Pawn> FightAHouseFire(int seed, out CoreMap map)
        {
            Find.TickManager = new TickManager();
            Rand.Current = new RandomStream(seed);
            map = new CoreMap(40, 40, TerrainDefOf.Soil);
            var faction = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Settlers", "F_Settlers_" + seed);
            Find.FactionManager.Add(faction);

            for (int x = 8; x < 32; x++)
            {
                for (int z = 8; z < 32; z++)
                {
                    bool wall = x >= 17 && x <= 23 && z >= 17 && z <= 23 && (x == 17 || x == 23 || z == 17 || z == 23);
                    Thing t = ThingMaker.MakeThing(Def(wall ? "Wall" : "WildPlant"), wall ? Def("WoodLog") : null);
                    GenSpawn.Spawn(t, new IntVec3(x, 0, z), map);
                }
            }
            foreach (IntVec3 c in new[] { new IntVec3(17, 0, 20), new IntVec3(23, 0, 20), new IntVec3(20, 0, 17), new IntVec3(20, 0, 23) })
            {
                FireUtility.TryStartFireIn(c, map, Fire.MaxFireSize);
            }

            var fighters = new List<Pawn>();
            for (int i = 0; i < 6; i++)
            {
                Pawn p = NewHuman("Fighter" + i);
                p.faction = faction;
                GenSpawn.Spawn(p, new IntVec3(2 + i, 0, 2), map);
                fighters.Add(p);
            }
            for (int tick = 0; tick < 30000 && FireUtility.AllFires(map).Count > 0; tick += 250)
            {
                RunTicks(250, fighters.Where(f => !f.Dead).ToArray());
            }
            return fighters;
        }

        /// <summary>Six citizens beating out a house fire in a grass field. Before item 45 the same four
        /// fires left a mean of 1.5 burns per fighter and up to 9 on one person, from sparks lighting the cells
        /// they stood on and from carrying the fire about for an hour.</summary>
        [Fact]
        public void Fighting_a_house_fire_leaves_the_fighters_with_few_burns()
        {
            var all = new List<int>();
            for (int seed = 1; seed <= 4; seed++)
            {
                List<Pawn> fighters = FightAHouseFire(seed, out CoreMap map);
                List<int> burns = fighters.Select(Burns).ToList();
                all.AddRange(burns);
                output.WriteLine("seed " + seed + ": fires left " + FireUtility.AllFires(map).Count + ", burns " + string.Join(",", burns)
                    + ", downed " + fighters.Count(f => f.Downed) + ", dead " + fighters.Count(f => f.Dead));
                Assert.Empty(FireUtility.AllFires(map));
                Assert.DoesNotContain(fighters, f => f.Dead || f.Downed);
            }
            output.WriteLine("mean " + all.Average() + ", max " + all.Max());
            Assert.True(all.Average() <= 0.5, "mean burns per fighter " + all.Average());
            Assert.True(all.Max() <= 4, "one fighter took " + all.Max() + " burns");
        }

        [Fact]
        public void A_spark_does_not_light_the_bare_ground_a_person_stands_on()
        {
            Find.TickManager = new TickManager();
            var map = new CoreMap(10, 10, TerrainDefOf.Soil);
            Pawn p = NewHuman("Standing");
            GenSpawn.Spawn(p, new IntVec3(5, 0, 5), map);

            Assert.Equal(0f, FireUtility.ChanceToStartFireIn(p.Position, map));
            Assert.False(FireUtility.TryStartFireIn(p.Position, map, Fire.MinFireSize));
        }

        [Fact]
        public void A_person_in_their_right_mind_puts_themselves_out_at_once_and_an_animal_still_panics()
        {
            Assert.Equal(1f, JobGiver_ExtinguishSelf.ActivateChanceFor(NewHuman("Sane")));
            Assert.Equal(JobGiver_ExtinguishSelf.ActivateChance, JobGiver_ExtinguishSelf.ActivateChanceFor(new Pawn(Husky, "Husky")));
        }

        [Fact]
        public void Someone_alight_in_burning_grass_steps_out_of_it_before_putting_themselves_out()
        {
            Find.TickManager = new TickManager();
            var map = new CoreMap(12, 12, TerrainDefOf.Soil);
            var cell = new IntVec3(6, 0, 6);
            GenSpawn.Spawn(ThingMaker.MakeThing(Def("WildPlant")), cell, map);
            Assert.True(FireUtility.TryStartFireIn(cell, map, Fire.MinFireSize));
            Pawn p = NewHuman("Alight");
            GenSpawn.Spawn(p, cell, map);
            Assert.True(p.TryAttachFire(0.5f));

            Assert.NotNull(JobDriver_ExtinguishSelf.ClearCellBeside(p));
            p.jobs.StartJob(new Job(BurningJobDefOf.ExtinguishSelf, p.GetAttachedFire()!));
            RunTicks(JobDriver_ExtinguishSelf.ExtinguishTicks + 120, p);

            Assert.NotEqual(cell, p.Position);
            Assert.Null(FireUtility.StaticFireIn(p.Position, map));
            Assert.Null(p.GetAttachedFire());
        }
    }
}
