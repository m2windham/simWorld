using System.Linq;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Health
{
    /// <summary>
    /// A blow that only just finishes an arm or a leg usually leaves it, badly hurt; one that goes far past it
    /// takes it off (RimWorld: <c>DamageWorker_AddInjury.ReduceDamageToPreservePart</c> and
    /// <c>DamageDef.overkillPctToDestroyPart</c>, 0~0.7). Without the rule any wound past a leg's 30 health
    /// severed it, so a raid that wore a leg down took it off with the next scratch: on seed 2025 two people
    /// lost both legs (backlog item 45).
    /// </summary>
    public class LimbPreservationTests : ContentTestBase
    {
        public LimbPreservationTests(CoreContentFixture content) : base(content)
        {
        }

        private static BodyPartRecord Leg(Pawn pawn) =>
            pawn.RaceProps.body!.AllParts.First(p => p.def.defName == "Leg");

        private static bool LegMissing(Pawn pawn, BodyPartRecord leg) =>
            pawn.health.hediffSet.hediffs.Any(h => h is Hediff_MissingPart && h.Part == leg);

        /// <summary>Wears the leg down to <paramref name="left"/> health, then lands <paramref name="hit"/> on it.
        /// Returns how many of <paramref name="trials"/> legs came off.</summary>
        private int LegsLost(float left, float hit, int trials)
        {
            int lost = 0;
            for (int i = 0; i < trials; i++)
            {
                Pawn pawn = NewHuman("Leg" + i);
                BodyPartRecord leg = Leg(pawn);
                float max = leg.def.GetMaxHealth(pawn);
                DamageDefOf.Cut.Worker.Apply(new DamageInfo(DamageDefOf.Cut, max - left, hitPart: leg), pawn);
                Assert.False(LegMissing(pawn, leg), "wearing the leg down took it off before the test hit");
                DamageDefOf.Cut.Worker.Apply(new DamageInfo(DamageDefOf.Cut, hit, hitPart: leg), pawn);
                if (LegMissing(pawn, leg)) lost++;
            }
            return lost;
        }

        [Fact]
        public void A_hit_that_only_just_finishes_a_leg_usually_leaves_it()
        {
            int lost = LegsLost(left: 6f, hit: 8f, trials: 100);
            Assert.InRange(lost, 0, 25);
        }

        [Fact]
        public void A_hit_far_past_what_a_leg_has_left_takes_it_off()
        {
            int lost = LegsLost(left: 6f, hit: 40f, trials: 40);
            Assert.Equal(40, lost);
        }

        [Fact]
        public void A_preserved_leg_is_left_with_one_point_of_health()
        {
            Pawn pawn = NewHuman("Kept");
            BodyPartRecord leg = Leg(pawn);
            float max = leg.def.GetMaxHealth(pawn);
            DamageDefOf.Cut.Worker.Apply(new DamageInfo(DamageDefOf.Cut, max - 6f, hitPart: leg), pawn);
            var worker = new DamageWorker_AddInjury { def = DamageDefOf.Cut };
            Assert.Equal(5f, worker.ReduceDamageToPreserveOutsideParts(6.5f, leg, pawn), 3);
        }

        [Fact]
        public void A_core_part_is_never_spared_by_the_rule()
        {
            Pawn pawn = NewHuman("Core");
            BodyPartRecord torso = pawn.RaceProps.body!.AllParts.First(p => p.IsCorePart);
            var worker = new DamageWorker_AddInjury { def = DamageDefOf.Cut };
            float big = torso.def.GetMaxHealth(pawn) + 1f;
            Assert.Equal(big, worker.ReduceDamageToPreserveOutsideParts(big, torso, pawn));
        }
    }
}
