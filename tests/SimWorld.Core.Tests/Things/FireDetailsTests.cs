using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Things
{
    /// <summary>
    /// Backlog 53, the ideas of main's #96, ported onto integration's fire: a lick of burning grass does not
    /// set someone alight, a fire burns one thing per pass, a fire's damage never pulls someone off the job of
    /// fighting it, nobody takes their own burning clothes as firefighting work, and water puts out a burning
    /// person. The sizes are RimWorld's (<see cref="Fire.MinSizeForIgniteMovables"/>); the tests pin what they
    /// do, with the pawn lying where they fell so they cannot step away mid-test.
    /// </summary>
    [Collection("GlobalDefs")]
    public class FireDetailsTests : ContentTestBase
    {
        public FireDetailsTests(CoreContentFixture content) : base(content)
        {
        }

        private static CoreMap NewMap() => new CoreMap(12, 12, TerrainDefOf.Soil);

        private static Thing Spawn(CoreMap map, IntVec3 cell, string defName)
        {
            Thing t = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(defName));
            GenSpawn.Spawn(t, cell, map);
            return t;
        }

        private static Fire Ignite(CoreMap map, IntVec3 cell, float size)
        {
            var fire = (Fire)ThingMaker.MakeThing(FireThingDefOf.Fire);
            fire.fireSize = size;
            GenSpawn.Spawn(fire, cell, map);
            return fire;
        }

        /// <summary>One growth/damage pass of the fire: one full interval of the game clock, in which every
        /// fire runs its pass exactly once.</summary>
        private static void OnePass(Fire fire)
        {
            for (int i = 0; i < Fire.ComplexCalcsInterval && !fire.Destroyed; i++) Find.TickManager.DoSingleTick();
        }

        /// <summary>A citizen lying where they fell, so the fire's pass and not their feet decides what happens.</summary>
        private Pawn Lying(CoreMap map, IntVec3 cell, string name)
        {
            Pawn p = NewHuman(name);
            GenSpawn.Spawn(p, cell, map);
            p.health.ForceDowned = true;
            return p;
        }

        private static int Burns(Pawn p) => p.health.hediffSet.hediffs.Count(h => h.def.defName == "Burn");

        // ---- a small fire ----

        [Fact]
        public void A_small_fire_neither_burns_nor_sets_alight_the_pawn_standing_in_it()
        {
            CoreMap map = NewMap();
            var cell = new IntVec3(5, 0, 5);
            Pawn p = Lying(map, cell, "Walker");
            Fire fire = Ignite(map, cell, 0.2f);

            OnePass(fire);

            Assert.False(fire.Destroyed, "a pawn is still fuel, so a small fire under them keeps going");
            Assert.Equal(0, Burns(p));
            Assert.False(p.IsBurning());
        }

        [Fact]
        public void A_grown_fire_burns_and_sets_alight_the_pawn_standing_in_it()
        {
            CoreMap map = NewMap();
            var cell = new IntVec3(5, 0, 5);
            Pawn p = Lying(map, cell, "Walker");
            Fire fire = Ignite(map, cell, 1f);

            OnePass(fire);

            Assert.True(p.IsBurning());
            Assert.True(Burns(p) > 0);
        }

        [Fact]
        public void A_fire_burns_one_of_the_things_in_its_cell_per_pass_and_over_time_all_of_them()
        {
            CoreMap map = NewMap();
            var cell = new IntVec3(5, 0, 5);
            Thing plant = Spawn(map, cell, "WildPlant");
            Thing logs = Spawn(map, cell, "WoodLog");
            int plantHp = plant.HitPoints;
            int logsHp = logs.HitPoints;
            Fire fire = Ignite(map, cell, 0.5f);

            OnePass(fire);
            int hurt = (plant.HitPoints < plantHp ? 1 : 0) + (logs.HitPoints < logsHp ? 1 : 0);
            Assert.Equal(1, hurt);

            for (int i = 0; i < 12 && !fire.Destroyed && !plant.Destroyed && !logs.Destroyed; i++) OnePass(fire);
            Assert.True(plant.Destroyed || plant.HitPoints < plantHp, "the plant is burned in its turn");
            Assert.True(logs.Destroyed || logs.HitPoints < logsHp, "the logs are burned in their turn");
        }

        // ---- water ----

        [Fact]
        public void A_burning_person_who_reaches_water_is_put_out()
        {
            CoreMap map = NewMap();
            var cell = new IntVec3(5, 0, 5);
            Pawn p = Lying(map, cell, "Swimmer");
            Assert.True(p.TryAttachFire(0.5f));
            Fire fire = p.GetAttachedFire()!;

            map.terrainGrid.SetTerrain(cell, TerrainDefOf.WaterShallow);
            OnePass(fire);

            Assert.True(fire.Destroyed);
            Assert.False(p.IsBurning());
        }

        // ---- the firefighter ----

        [Fact]
        public void Nobody_takes_their_own_burning_clothes_as_firefighting_work_but_a_neighbours_are()
        {
            CoreMap map = NewMap();
            foreach (IntVec3 c in new CellRect(0, 0, 12, 12).Cells) map.areaManager.Home[c] = true;
            Pawn alight = NewHuman("Alight");
            Pawn neighbour = NewHuman("Neighbour");
            GenSpawn.Spawn(alight, new IntVec3(5, 0, 5), map);
            GenSpawn.Spawn(neighbour, new IntVec3(6, 0, 5), map);
            alight.TryAttachFire(0.5f);
            Fire fire = alight.GetAttachedFire()!;

            Assert.False(WorkGiver_FightFires.IsFireToFight(alight, fire), "their own fire is the burning response's, not work");
            Assert.True(WorkGiver_FightFires.IsFireToFight(neighbour, fire));
        }

        [Fact]
        public void Flame_cannot_interrupt_a_job_and_a_cut_still_can()
        {
            Assert.False(FireDamageDefOf.Flame.canInterruptJobs);
            Assert.True(DefDatabase<DamageDef>.GetNamed("Cut").canInterruptJobs);
        }

        /// <summary>The gate itself: a firefighter beating one fire who is singed by another does not re-ask
        /// the think tree, where any other hurt from the same source does.</summary>
        [Fact]
        public void A_firefighter_singed_by_another_fire_keeps_beating_the_one_in_hand()
        {
            CoreMap map = NewMap();
            Spawn(map, new IntVec3(6, 0, 5), "WildPlant");
            Spawn(map, new IntVec3(4, 0, 5), "WildPlant");
            Fire beating = Ignite(map, new IntVec3(6, 0, 5), 0.5f);
            Fire beside = Ignite(map, new IntVec3(4, 0, 5), 0.5f);
            Pawn p = NewHuman("Beater");
            GenSpawn.Spawn(p, new IntVec3(5, 0, 5), map);
            RunTicks(1, p);
            p.jobs!.StartJob(new Job(FireJobDefOf.BeatFire, beating));
            Job job = p.jobs.curJob!;
            FieldInfo lastCheck = typeof(Pawn_JobTracker).GetField("lastDamageCheckTick", BindingFlags.NonPublic | BindingFlags.Instance)!;
            int before = (int)lastCheck.GetValue(p.jobs)!;

            p.jobs.Notify_DamageTaken(new DamageInfo(FireDamageDefOf.Flame, 2f, instigator: beside));

            Assert.Same(job, p.jobs.curJob);
            Assert.Equal(before, (int)lastCheck.GetValue(p.jobs)!);

            p.jobs.Notify_DamageTaken(new DamageInfo(DefDatabase<DamageDef>.GetNamed("Cut"), 2f, instigator: beside));
            Assert.NotEqual(before, (int)lastCheck.GetValue(p.jobs)!);
        }
    }
}
