using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Health
{
    /// <summary>
    /// Famine lane: a body on too little food wastes, and wins it back slowly and only on full meals
    /// (<see cref="Pawn.WastingRecovery"/>); the youngest starve fastest (<see cref="Pawn.StarvingFrailty"/>). Round 5
    /// playtests had 118 people "starving" for weeks with no one dying of it, because malnutrition healed at the rate it
    /// grew the moment anyone ate a mouthful.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WastingTests : ContentTestBase
    {
        public WastingTests(CoreContentFixture content) : base(content)
        {
        }

        private static int SlicesPerDay => GenDate.TicksPerDay / Need.IntervalTicks;

        private static float Severity(Pawn p) => p.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.Malnutrition)?.Severity ?? 0f;

        private static void SetFood(Pawn p, float share) => p.needs.food!.CurLevel = p.needs.food.MaxLevel * share;

        [Fact]
        public void An_urgently_hungry_body_does_not_heal_and_a_fed_one_does()
        {
            Pawn p = NewHuman();
            SetFood(p, 0f);
            p.Notify_StarvationInterval(true, 3f * SlicesPerDay);
            float starved = Severity(p);
            Assert.True(starved > 0.2f, "three days with nothing should show: " + starved);

            SetFood(p, p.needs.food!.PercentageThreshUrgentlyHungry * 0.5f);
            Assert.Equal(HungerCategory.UrgentlyHungry, p.needs.food.CurCategory);
            Assert.Equal(0f, p.WastingRecovery());
            p.Notify_StarvationInterval(false, 3f * SlicesPerDay);
            Assert.Equal(starved, Severity(p), 4);

            SetFood(p, 1f);
            Assert.True(p.WastingRecovery() > 0f);
            p.Notify_StarvationInterval(false, 3f * SlicesPerDay);
            Assert.True(Severity(p) < starved, "full meals heal");
        }

        /// <summary>Half rations, a person at nothing for part of each day and scraping by the rest, kill within a
        /// couple of months instead of holding level for ever.</summary>
        [Fact]
        public void Half_rations_kill_where_they_used_to_hold_level()
        {
            Pawn p = NewHuman();
            p.ageTracker.DebugSetAge(30f);
            int days = 0;
            while (!p.Dead && days < 120)
            {
                SetFood(p, 0f);
                p.Notify_StarvationInterval(true, SlicesPerDay / 2f);
                SetFood(p, p.needs.food!.PercentageThreshUrgentlyHungry * 0.8f);
                p.Notify_StarvationInterval(false, SlicesPerDay / 2f);
                days++;
            }
            Assert.True(p.Dead, "half a day at nothing every day for four months, severity " + Severity(p));
            Assert.InRange(days, 10, 60);
        }

        [Fact]
        public void The_youngest_starve_fastest_and_grown_people_at_the_old_rate()
        {
            Pawn adult = NewHuman();
            adult.ageTracker.DebugSetAge(30f);
            Pawn child = NewHuman();
            child.ageTracker.DebugSetAge(6f);
            Pawn baby = NewHuman();
            baby.ageTracker.DebugSetAge(0.5f);

            Assert.Equal(1f, adult.StarvingFrailty());
            Assert.True(child.StarvingFrailty() > 1f);
            Assert.True(baby.StarvingFrailty() > child.StarvingFrailty());
            Assert.True(baby.StarvingFrailty() <= HealthTuning.StarvingFrailtyMax);

            SetFood(adult, 0f);
            adult.Notify_StarvationInterval(true, SlicesPerDay);
            Assert.Equal(HealthTuning.MalnutritionSeverityPerInterval * SlicesPerDay, Severity(adult), 4);
        }
    }
}
