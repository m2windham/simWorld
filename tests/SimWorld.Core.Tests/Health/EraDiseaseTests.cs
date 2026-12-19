using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using EraDef = global::SimWorld.Research.EraDef;

namespace SimWorld.Tests.Health
{
    /// <summary>
    /// Lane L7, boredom C4 and tension C5: each age meets its own disease, shaped to what it did, and a contagious
    /// one passes to the people around the sick. Shapes, not literals: the rates are this port's.
    /// </summary>
    public class EraDiseaseTests : ContentTestBase
    {
        public EraDiseaseTests(CoreContentFixture content) : base(content)
        {
        }

        private static HediffDef Disease(string defName) => DefDatabase<HediffDef>.GetNamed(defName);

        private static HediffCompProperties_Immunizable Race(HediffDef def) =>
            def.comps!.OfType<HediffCompProperties_Immunizable>().Single();

        private static float TendRate(HediffDef def) =>
            def.comps!.OfType<HediffCompProperties_TendDuration>().Single().severityPerDayTended;

        /// <summary>The worst severity the disease reaches at average immunity, tended at <paramref name="quality"/>.</summary>
        private static float Peak(HediffDef def, float quality)
        {
            HediffCompProperties_Immunizable race = Race(def);
            float days = 1f / race.immunityPerDaySick;
            return def.initialSeverity + (race.severityPerDayNotImmune + TendRate(def) * quality) * days;
        }

        private static int Order(string era) => DefDatabase<EraDef>.GetNamed(era).order;

        [Fact]
        public void Smallpox_belongs_to_the_ages_of_armies_and_cholera_to_the_industrial_city()
        {
            IncidentDef pox = DefDatabase<IncidentDef>.GetNamed("Disease_Smallpox");
            IncidentDef cholera = DefDatabase<IncidentDef>.GetNamed("Disease_Cholera");
            Assert.Equal(Order("Classical"), pox.minEra!.order);
            Assert.True(pox.maxEra!.order < Order("Industrial"), "Vaccination ends smallpox before the industrial age.");
            Assert.Equal(Order("Industrial"), cholera.minEra!.order);
            Assert.Equal(Order("Industrial"), cholera.maxEra!.order);
        }

        [Fact]
        public void Untended_smallpox_is_a_close_race_that_nursing_eases_only_a_little()
        {
            HediffDef pox = Disease("Smallpox");
            float untended = Peak(pox, 0f);
            float nursed = Peak(pox, 0.7f);
            Assert.InRange(untended, 0.85f, 1.25f);
            Assert.True(nursed < untended);
            Assert.True(untended - nursed < 0.35f, $"Nursing brought the peak from {untended} to {nursed}.");
        }

        [Fact]
        public void A_smallpox_survivor_is_still_immune_a_year_later()
        {
            float afterYear = 1f + Race(Disease("Smallpox")).immunityPerDayNotSick * GenDate.DaysPerYear;
            Assert.True(afterYear > 0.6f, $"Immunity a year on: {afterYear}.");
        }

        [Fact]
        public void Cholera_kills_the_untended_and_spares_the_cared_for()
        {
            HediffDef cholera = Disease("Cholera");
            Assert.True(Peak(cholera, 0f) > 1.2f);
            Assert.True(Peak(cholera, 0.6f) < 0.9f);
            Assert.Empty(cholera.comps!.OfType<HediffCompProperties_Contagious>());
        }

        [Fact]
        public void The_sick_pass_smallpox_to_the_person_beside_them_and_not_across_the_map()
        {
            HediffDef pox = Disease("Smallpox");
            HediffCompProperties_Contagious spread = pox.comps!.OfType<HediffCompProperties_Contagious>().Single();
            float shipped = spread.chancePerHour;
            spread.chancePerHour = 1f;
            try
            {
                var map = new CoreMap(30, 30, TerrainDefOf.Soil);
                Pawn sick = NewHuman("Sick");
                Pawn near = NewHuman("Near");
                Pawn far = NewHuman("Far");
                GenSpawn.Spawn(sick, new IntVec3(5, 0, 5), map);
                GenSpawn.Spawn(near, new IntVec3(6, 0, 5), map);
                GenSpawn.Spawn(far, new IntVec3(25, 0, 25), map);
                map.roomTracker.Notify_Dirty();
                map.roomTracker.RoomTrackerTick();
                Hediff case0 = sick.health.AddHediff(pox);
                case0.Severity = 0.5f;
                HediffComp contagious = case0.comps!.OfType<HediffComp_Contagious>().Single();

                for (int t = 0; t < GenDate.TicksPerHour; t++)
                {
                    Find.TickManager.DebugSetTicksGame(t);
                    float adjust = 0f;
                    contagious.CompPostTick(ref adjust);
                }

                Assert.True(near.HasHediff(pox));
                Assert.False(far.HasHediff(pox));
            }
            finally
            {
                spread.chancePerHour = shipped;
            }
        }

        [Fact]
        public void A_contagious_case_round_trips_through_a_save()
        {
            Pawn pawn = NewHuman("Saved");
            pawn.health.AddHediff(Disease("Smallpox")).Severity = 0.45f;
            Pawn read = Scribe.Load<Pawn>(Scribe.SaveToString(pawn, "pawn"), "pawn", out System.Collections.Generic.IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Hediff back = read.health.hediffSet.hediffs.Single(h => h.def == Disease("Smallpox"));
            Assert.Equal(0.45f, back.Severity, 3);
            Assert.Single(back.comps!.OfType<HediffComp_Contagious>());
        }
    }
}
