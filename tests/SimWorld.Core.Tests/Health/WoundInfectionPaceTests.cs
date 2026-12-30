using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Health
{
    /// <summary>
    /// How long a festering wound takes (lane L4, Dec 30). RimWorld's rates let an untended infection kill about a
    /// day after it set in, so the first maddened pack's bite on day 4 killed a founder on day 5 or 6 before any
    /// healer had a fair chance. In life an untreated septic wound takes a week or more to kill, long enough to
    /// lance it. Pinned as spans (it takes days, not hours; it still kills untended; a healer has days in which
    /// cutting it out is called for), not as the rates. WoundInfectionCourseTests keeps the odds.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WoundInfectionPaceTests : ContentTestBase
    {
        public WoundInfectionPaceTests(CoreContentFixture content) : base(content)
        {
        }

        private static BodyPartRecord Part(Pawn p, string label) => p.RaceProps.body!.GetPartByLabel(label)!;

        /// <summary>Runs whole hours with food and rest kept full, so the infection alone decides; returns the hour
        /// the pawn died, or -1.</summary>
        private static int HoursToDeath(Pawn p, int maxHours, List<int>? hoursToExcise = null)
        {
            for (int h = 1; h <= maxHours; h++)
            {
                RunTicks(GenDate.TicksPerHour, p);
                if (p.Dead) return h;
                if (p.needs.food != null) p.needs.food.CurLevel = p.needs.food.MaxLevel;
                if (p.needs.rest != null) p.needs.rest.CurLevel = 1f;
                if (hoursToExcise != null && WorkGiver_ExciseInfection.InfectionToExcise(p) != null) hoursToExcise.Add(h);
            }
            return -1;
        }

        [Fact]
        public void An_untended_infection_kills_in_days_not_hours()
        {
            Pawn p = NewHuman();
            p.health.AddHediff(HediffDefOf.WoundInfection, Part(p, "left leg"));

            int died = HoursToDeath(p, GenDate.HoursPerDay * 20);

            Assert.True(died > 0, "untended, the infection must still win in the end");
            Assert.Same(HediffDefOf.WoundInfection, p.health.DeathCauseHediff);
            Assert.True(died >= GenDate.HoursPerDay * 5, "an untended infection killed in " + died + " hours; a septic wound takes the better part of a week or more");
        }

        [Fact]
        public void With_antibiotics_a_dressed_infection_is_beaten_in_days()
        {
            Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<SimWorld.Research.ResearchProjectDef>.GetNamed("Biochemistry"));
            Pawn p = NewHuman();
            Hediff infection = p.health.AddHediff(HediffDefOf.WoundInfection, Part(p, "left leg"));

            int immuneAt = -1;
            for (int h = 1; h <= GenDate.HoursPerDay * 10 && immuneAt < 0; h++)
            {
                if (p.health.hediffSet.hediffs.Contains(infection) && infection.TendableNow()) infection.Tended(1f, 0.5f);
                RunTicks(GenDate.TicksPerHour, p);
                Assert.False(p.Dead, "a dressed infection killed with antibiotics known");
                if (p.needs.food != null) p.needs.food.CurLevel = p.needs.food.MaxLevel;
                if (p.health.immunity.GetImmunity(HediffDefOf.WoundInfection) >= 1f) immuneAt = h;
            }

            Assert.True(immuneAt > 0 && immuneAt <= GenDate.HoursPerDay * 3, "with antibiotics the body took " + immuneAt + " hours to win; penicillin turned that into days");
        }

        [Fact]
        public void A_healer_has_days_in_which_cutting_it_out_is_called_for()
        {
            Pawn p = NewHuman();
            p.health.AddHediff(HediffDefOf.WoundInfection, Part(p, "left leg"));
            var callFor = new List<int>();

            HoursToDeath(p, GenDate.HoursPerDay * 20, callFor);

            Assert.NotEmpty(callFor);
            int span = callFor.Last() - callFor.First();
            Assert.True(span >= GenDate.HoursPerDay * 2, "the wound asked to be opened for only " + span + " hours before the end");
        }
    }
}
