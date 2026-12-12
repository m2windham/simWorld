using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Health
{
    /// <summary>
    /// A baby is wrapped and a sleeper is under covers (backlog 94): the Dec 11 runs lost 35 babies to
    /// hypothermia, five to eight at once in a cold snap, because a newborn wore nothing and took the cold of a
    /// room at 6 °C while the adults in robes beside it came through.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ColdReliefTests : ContentTestBase
    {
        public ColdReliefTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static CoreMap ColdMap(float air) =>
            new CoreMap(20, 20, TerrainDefOf.Soil) { outdoorTemperature = air };

        private static Pawn SpawnBaby(CoreMap map, IntVec3 cell)
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson);
            GenSpawn.Spawn(baby, cell, map);
            return baby;
        }

        private static float HypothermiaAfter(Pawn p, int intervals)
        {
            for (int i = 0; i < intervals && !p.Dead; i++) TemperatureInjuryUtility.TemperatureInterval(p);
            return p.Dead ? 1f : p.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Hypothermia)?.Severity ?? 0f;
        }

        [Fact]
        public void A_baby_is_wrapped_and_an_adult_is_not()
        {
            CoreMap map = ColdMap(10f);
            Pawn baby = SpawnBaby(map, new IntVec3(5, 0, 5));
            Pawn adult = NewHuman("Grown");
            GenSpawn.Spawn(adult, new IntVec3(8, 0, 5), map);

            Assert.True(ColdRelief.IsSwaddled(baby));
            Assert.False(ColdRelief.IsSwaddled(adult));
            Assert.True(ColdRelief.Degrees(baby) > ColdRelief.Degrees(adult));
        }

        [Fact]
        public void Bedding_adds_warmth_and_with_swaddling_more()
        {
            Assert.True(ColdRelief.Degrees(swaddled: false, inBed: true) > 0f);
            Assert.True(ColdRelief.Degrees(swaddled: true, inBed: true) > ColdRelief.Degrees(swaddled: true, inBed: false));
            Assert.Equal(0f, ColdRelief.Degrees(swaddled: false, inBed: false));
        }

        [Fact]
        public void A_wrapped_baby_comes_through_a_cold_room_that_a_bare_one_would_not()
        {
            // 2 °C: below a bare newborn's safe floor of 6, within a wrapped one's.
            float air = 2f;
            float bareFloor = TemperatureInjuryUtility.SafeTemperatureRange(NewHuman("Probe")).min;
            Assert.True(air < bareFloor);

            CoreMap map = ColdMap(air);
            Pawn baby = SpawnBaby(map, new IntVec3(5, 0, 5));
            Assert.Equal(0f, HypothermiaAfter(baby, 2000));
            Assert.False(baby.Dead);
        }

        [Fact]
        public void A_hard_frost_still_harms_a_wrapped_baby()
        {
            CoreMap map = ColdMap(-25f);
            Pawn baby = SpawnBaby(map, new IntVec3(5, 0, 5));
            Assert.True(HypothermiaAfter(baby, 300) > 0.04f);
        }
    }
}
