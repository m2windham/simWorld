using System.Linq;

using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Health
{
    /// <summary>
    /// Lane L8: what a case of plague comes to. Its description promised that a sickbed and a healer's care bring
    /// most through it; measured in real runs, about half of the tended died, which is the historical record for
    /// plague before antibiotics. These pin the shape the description now states, over a cohort of cases (each with
    /// its own spread): left alone it kills; tended each day by an ordinary healer it is a gamble that goes both ways;
    /// with antibiotics known the same care wins nearly every time. Bands, not literals (CLAUDE.md).
    /// </summary>
    public class PlagueCourseTests : ContentTestBase
    {
        private const int Cases = 24;

        /// <summary>An ordinary pre-modern healer's tend, a little above what the runs measured (about 0.45) because
        /// these patients lie in no bed and get none of its rest.</summary>
        private const float OrdinaryTend = 0.6f;

        public PlagueCourseTests(CoreContentFixture content) : base(content)
        {
        }

        private static HediffDef Plague => DefDatabase<HediffDef>.GetNamed("Plague");

        private static int Deaths(float? tendQuality)
        {
            Pawn[] sick = Enumerable.Range(0, Cases).Select(i => NewHuman("Sick" + i)).ToArray();
            foreach (Pawn p in sick) p.health.AddHediff(Plague);
            for (int hour = 0; hour < 4 * GenDate.HoursPerDay; hour++)
            {
                RunTicks(GenDate.TicksPerHour, sick);
                foreach (Pawn p in sick)
                {
                    if (p.Dead) continue;
                    if (p.needs.food != null) p.needs.food.CurLevel = p.needs.food.MaxLevel;
                    if (p.needs.rest != null) p.needs.rest.CurLevel = 1f;
                    if (tendQuality.HasValue && TendUtility.HasAnythingToTend(p)) TendUtility.DoTend(p, tendQuality.Value);
                }
            }
            Assert.All(sick, p => Assert.True(p.Dead || !p.health.hediffSet.HasHediff(Plague) || p.health.immunity.GetImmunity(Plague) >= 1f,
                p.Label + " is still fighting it after four days"));
            return sick.Count(p => p.Dead);
        }

        [Fact]
        public void Left_alone_it_kills()
        {
            Assert.True(Deaths(null) >= Cases * 9 / 10, "untended plague let some live");
        }

        [Fact]
        public void Tended_each_day_by_an_ordinary_healer_it_is_a_gamble_both_ways()
        {
            int died = Deaths(OrdinaryTend);
            // About half, as before antibiotics: neither "most come through" nor a death sentence.
            Assert.InRange(died, Cases / 4, Cases * 17 / 20);
        }

        [Fact]
        public void With_antibiotics_known_the_same_care_saves_nearly_everyone()
        {
            Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed("Biochemistry"));
            Assert.True(Deaths(OrdinaryTend) <= Cases / 10, "antibiotics did not turn tended plague");
        }
    }
}
