using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// A grown-up cooling a baby that lies out in killing sun first carries it into the shade, and the heat break does
    /// not pull them off it (<see cref="JobDriver_CoolChild"/>, <see cref="JobGiver_HeatBreak"/>). The heat break used to
    /// send the keeper to the shade alone, the work giver sent them straight back, and the baby stayed in the sun.
    /// </summary>
    [Collection("GlobalDefs")]
    public class CoolChildShadeTests : ContentTestBase
    {
        private const float KillingAir = 47f;

        public CoolChildShadeTests(CoreContentFixture content) : base(content)
        {
        }

        /// <summary>Open ground under the sun, with a roofed strip along one edge.</summary>
        private static CoreMap OpenMapWithShade(float air)
        {
            var map = new CoreMap(16, 16, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = air };
            for (int z = 0; z < 16; z++) map.roofGrid.SetRoof(new IntVec3(14, 0, z), RoofDefOf.RoofConstructed);
            map.MapTick();
            return map;
        }

        private static Faction NewFaction()
        {
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Band", "F_Band");
            Find.FactionManager.Add(f);
            return f;
        }

        private static Pawn Mother(CoreMap map, Faction f, IntVec3 cell)
        {
            Pawn p = NewHuman("Mother");
            p.faction = f;
            p.needs.food!.CurLevel = p.needs.food.MaxLevel;
            p.needs.rest!.CurLevel = 1f;
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static Pawn Baby(CoreMap map, Faction f, IntVec3 cell, Pawn parent)
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: f);
            baby.faction = f;
            baby.relations.SetParents(parent.thingIDNumber, Pawn_RelationsTracker.None);
            GenSpawn.Spawn(baby, cell, map);
            Find.TickManager.DoSingleTick();
            Assert.True(KeptCloseUtility.IsWard(baby));
            return baby;
        }

        private static WorkGiver_CoolChild Giver() => (WorkGiver_CoolChild)DefDatabase<WorkGiverDef>.GetNamed("CoolChild").Worker;

        private static bool Cooling(Pawn keeper) => keeper.jobs.curDriver is JobDriver_CoolChild d && d.Cooling;

        [Fact]
        public void The_heat_break_leaves_a_grown_up_cooling_a_child()
        {
            Assert.False(JobGiver_HeatBreak.MayBreakOff(ChildCoolingDefOf.CoolChild));
        }

        [Fact]
        public void A_baby_in_the_sun_is_carried_into_the_shade_and_cooled_there()
        {
            CoreMap map = OpenMapWithShade(KillingAir);
            Faction f = NewFaction();
            Pawn mother = Mother(map, f, new IntVec3(2, 0, 8));
            Pawn baby = Baby(map, f, new IntVec3(4, 0, 8), mother);
            Assert.False(map.roofGrid.Roofed(baby.Position));
            Assert.True(ChildCooling.IsInHarmfulHeat(baby));
            Assert.True(Giver().HasJobOnThing(mother, baby));

            mother.jobs.StartJob(Giver().JobOnThing(mother, baby)!);
            for (int i = 0; i < 1200 && !Cooling(mother); i++) RunTicks(1, mother, baby);
            Assert.True(Cooling(mother), "the mother never sat down with the baby");
            Assert.True(map.roofGrid.Roofed(baby.Position), "the baby was left in the sun at " + baby.Position);
            Assert.True(ChildCooling.IsBeingCooled(baby));
            Assert.False(JobGiver_HeatBreak.ShouldBreak(mother));
        }

        [Fact]
        public void With_no_shade_in_reach_the_keeper_stays_with_the_child_in_the_open()
        {
            var map = new CoreMap(16, 16, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = KillingAir };
            map.MapTick();
            Faction f = NewFaction();
            Pawn mother = Mother(map, f, new IntVec3(2, 0, 8));
            Pawn baby = Baby(map, f, new IntVec3(4, 0, 8), mother);
            IntVec3 lay = baby.Position;
            mother.jobs.StartJob(Giver().JobOnThing(mother, baby)!);
            for (int i = 0; i < 400 && !Cooling(mother); i++) RunTicks(1, mother, baby);
            Assert.True(Cooling(mother));
            Assert.Equal(lay, baby.Position);
            RunTicks(600, mother, baby);
            Assert.True(Cooling(mother), "the heat break pulled the mother off the baby");
        }
    }
}
