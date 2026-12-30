using System.Collections.Generic;
using System.Linq;
using System.Reflection;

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
    /// Backlog 60 and 65: how a wound goes septic and how the infection runs.
    /// <list type="bullet">
    /// <item>60, RimWorld's own rules (the ideas of main's #105): the infection chance scales with the wound's
    /// severity; a pawn already infected on that part, or immune, is not handed a second infection; a timed
    /// tend covers its base hours plus the overlap; an infection the body has beaten is no longer tended.</item>
    /// <item>65, the history: before carbolic, dressing an infected wound slowed it but the body had to win, and
    /// it often lost. Each case is also fought at its own pace (RimWorld's per-instance immunity spread).</item>
    /// </list>
    /// Pinned as behaviour (bigger wounds fester more, the early ages lose more infections than the industrial
    /// one, antibiotics save nearly everyone), not as the tuned literals.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WoundInfectionCourseTests : ContentTestBase
    {
        public WoundInfectionCourseTests(CoreContentFixture content) : base(content)
        {
        }

        private static void Learn(params string[] names)
        {
            foreach (string n in names) Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed(n));
        }

        private static BodyPartRecord Part(Pawn p, string label) => p.RaceProps.body!.GetPartByLabel(label)!;

        private static Hediff Infect(Pawn p, string part = "left arm")
        {
            Hediff infection = HediffMaker.MakeHediff(HediffDefOf.WoundInfection, p, Part(p, part));
            p.health.AddHediff(infection, Part(p, part));
            return infection;
        }

        private static void SetSpread(Hediff infection, float spread)
        {
            HediffComp_Immunizable comp = infection.TryGetComp<HediffComp_Immunizable>()!;
            typeof(HediffComp_Immunizable).GetField("immunityGainSpread", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(comp, spread);
        }

        /// <summary>Exactly <paramref name="quality"/> (at most 0.75): the tend's ±0.25 roll is clamped by the ceiling.</summary>
        private static void TendAt(Hediff h, float quality) => h.Tended(1f, quality);

        /// <summary>Runs one infection to its end, re-dressed whenever it may be, and says whether it killed.</summary>
        private bool Course(float quality, float spread)
        {
            Pawn p = NewHuman("Patient");
            Hediff infection = Infect(p);
            SetSpread(infection, spread);
            // Eight of RimWorld's days, at the sixth of its pace the course runs here (Hediffs_Diseases_Infectious.xml).
            for (int hour = 0; hour < 24 * 8 * 6 && !p.Dead; hour++)
            {
                if (p.health.hediffSet.hediffs.Contains(infection) && infection.TendableNow()) TendAt(infection, quality);
                RunTicks(GenDate.TicksPerHour, p);
                if (!p.health.hediffSet.hediffs.Contains(infection)) return false;
                // Fed and rested, so the infection alone decides: a course of weeks would otherwise end in hunger.
                if (p.needs.food != null) p.needs.food.CurLevel = p.needs.food.MaxLevel;
                if (p.needs.rest != null) p.needs.rest.CurLevel = 1f;
            }
            if (p.Dead) Assert.Same(HediffDefOf.WoundInfection, p.health.DeathCauseHediff);
            return p.Dead;
        }

        // ---- 60: the chance a wound festers ----

        [Fact]
        public void The_infection_chance_follows_the_wound_severity_from_a_tenth_to_all()
        {
            Assert.Equal(0.1f, HediffComp_Infecter.SeverityFactor(0.5f), 3);
            Assert.Equal(0.1f, HediffComp_Infecter.SeverityFactor(1f), 3);
            Assert.Equal(1f, HediffComp_Infecter.SeverityFactor(12f), 3);
            Assert.Equal(1f, HediffComp_Infecter.SeverityFactor(30f), 3);
            float previous = 0f;
            for (float s = 1f; s <= 12f; s += 0.5f)
            {
                float f = HediffComp_Infecter.SeverityFactor(s);
                Assert.True(f >= previous, $"a severity {s} wound must not infect less than a smaller one");
                previous = f;
            }
        }

        /// <summary>The behaviour the curve is for, through the real infecter: a cohort of deep cuts goes septic
        /// more often than a cohort of grazes.</summary>
        [Fact]
        public void Deep_cuts_fester_more_often_than_grazes()
        {
            int Septic(float amount)
            {
                var cohort = new List<Pawn>();
                DamageDef cut = DefDatabase<DamageDef>.GetNamed("Cut");
                for (int i = 0; i < 40; i++)
                {
                    Pawn p = NewHuman("Cohort" + amount + "_" + i);
                    cut.Worker.Apply(new DamageInfo(cut, amount, hitPart: Part(p, "torso")), p);
                    cohort.Add(p);
                }
                RunTicks(HealthTuning.InfectionDelayRange.max + 10, cohort.ToArray());
                return cohort.Count(p => p.health.hediffSet.HasHediff(HediffDefOf.WoundInfection));
            }

            int grazes = Septic(1.5f);
            int deep = Septic(14f);
            Assert.True(deep > grazes, $"deep cuts {deep} of 40 must fester more than grazes {grazes} of 40");
        }

        [Fact]
        public void A_pawn_already_infected_on_a_part_or_immune_cannot_contract_another_infection_there()
        {
            Pawn p = NewHuman("Patient");
            Assert.Equal(1f, p.health.immunity.DiseaseContractChanceFactor(HediffDefOf.WoundInfection, Part(p, "left arm")));

            Infect(p, "left arm");
            Assert.Equal(0f, p.health.immunity.DiseaseContractChanceFactor(HediffDefOf.WoundInfection, Part(p, "left arm")));

            p.health.immunity.EnsureRecord(HediffDefOf.WoundInfection).immunity = 0.6f;
            Assert.True(p.health.immunity.DiseaseContractChanceFactor(HediffDefOf.WoundInfection, Part(p, "right arm")) <= 0.001f,
                "a pawn who has built up immunity fighting one infection is not handed a second on another wound");
        }

        /// <summary>Through the real infecter: a wound on a part already infected runs its check and adds no
        /// second infection, however large the wound.</summary>
        [Fact]
        public void A_wound_on_an_infected_part_never_adds_a_second_infection()
        {
            var cohort = new List<Pawn>();
            DamageDef cut = DefDatabase<DamageDef>.GetNamed("Cut");
            for (int i = 0; i < 20; i++)
            {
                Pawn p = NewHuman("Twice" + i);
                Infect(p, "torso").Severity = 0.001f;
                cut.Worker.Apply(new DamageInfo(cut, 14f, hitPart: Part(p, "torso")), p);
                cohort.Add(p);
            }
            RunTicks(HealthTuning.InfectionDelayRange.max + 10, cohort.ToArray());
            Assert.All(cohort, p => Assert.True(p.Dead || p.health.hediffSet.hediffs.Count(h => h.def == HediffDefOf.WoundInfection) <= 1));
        }

        // ---- 60: the tend ----

        [Fact]
        public void An_infection_tend_covers_its_base_hours_plus_the_overlap_and_is_renewable_only_in_the_overlap()
        {
            Pawn p = NewHuman("Patient");
            Hediff infection = Infect(p);
            HediffCompProperties_TendDuration props = infection.def.CompProps<HediffCompProperties_TendDuration>()!;
            HediffComp_TendDuration tend = infection.TryGetComp<HediffComp_TendDuration>()!;

            TendAt(infection, 0.5f);

            Assert.Equal(props.TendTicksFull, tend.tendTicksLeft);
            Assert.Equal((int)((props.baseTendDurationHours + props.tendOverlapHours) * GenDate.TicksPerHour), props.TendTicksFull);
            Assert.False(infection.TendableNow(), "a fresh tend is not due again");

            RunTicks(props.TendTicksFull - props.TendTicksOverlap - 1, p);
            Assert.False(infection.TendableNow(), "not due before the overlap window opens");
            RunTicks(2, p);
            Assert.True(infection.TendableNow(), "due once the overlap window is open");
        }

        [Fact]
        public void An_infection_the_body_has_beaten_is_no_longer_tended()
        {
            Pawn p = NewHuman("Patient");
            Hediff infection = Infect(p);
            infection.Severity = 0.4f;
            Assert.True(infection.TendableNow());

            p.health.immunity.EnsureRecord(HediffDefOf.WoundInfection).immunity = 1f;

            Assert.False(infection.TendableNow());
        }

        // ---- 65: the race ----

        [Fact]
        public void Each_case_draws_its_own_spread_within_RimWorlds_range_and_keeps_it_through_a_save()
        {
            var spreads = new List<float>();
            for (int i = 0; i < 30; i++)
            {
                Pawn p = NewHuman("Spread" + i);
                spreads.Add(Infect(p).TryGetComp<HediffComp_Immunizable>()!.ImmunityGainSpread);
            }
            FloatRange r = HealthTuning.ImmunityGainSpreadRange;
            Assert.All(spreads, s => Assert.InRange(s, r.min, r.max));
            Assert.True(spreads.Distinct().Count() > 10, "cases must differ");

            Pawn patient = NewHuman("Saved");
            Hediff infection = Infect(patient);
            TendAt(infection, 0.4f);
            float spread = infection.TryGetComp<HediffComp_Immunizable>()!.ImmunityGainSpread;
            float treatment = infection.TryGetComp<HediffComp_TendDuration>()!.treatmentFactor;

            string xml = Scribe.SaveToString(patient, "pawn");
            Pawn loaded = Scribe.Load<Pawn>(xml, "pawn", out IReadOnlyList<string> errors, Content.Database);

            Assert.Empty(errors);
            Hediff back = loaded.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.WoundInfection)!;
            Assert.Equal(spread, back.TryGetComp<HediffComp_Immunizable>()!.ImmunityGainSpread);
            Assert.Equal(treatment, back.TryGetComp<HediffComp_TendDuration>()!.treatmentFactor);
        }

        [Fact]
        public void A_hard_case_fights_its_infection_more_slowly()
        {
            Pawn easy = NewHuman("Easy");
            Pawn hard = NewHuman("Hard");
            SetSpread(Infect(easy), 1.2f);
            SetSpread(Infect(hard), 0.8f);

            RunTicks(GenDate.TicksPerDay / 2, easy, hard);

            Assert.True(easy.health.immunity.GetImmunity(HediffDefOf.WoundInfection) > hard.health.immunity.GetImmunity(HediffDefOf.WoundInfection));
        }

        [Fact]
        public void Knowledge_raises_what_a_tend_does_to_an_infection_and_never_past_RimWorlds_own()
        {
            float bare = MedicalPractice.InfectionTreatmentFactor();
            Assert.Equal(HealthTuning.PreModernInfectionTreatmentFactor, bare);
            Assert.True(bare < 1f);
            Assert.Equal(1f, MedicalPractice.TendedSeverityFactor(DefDatabase<HediffDef>.GetNamed("Flu")));

            Learn("HerbalRemedies", "WoundCare", "Medicine", "PublicHygiene", "Hospitals", "Anatomy", "Pharmacology");
            float medieval = MedicalPractice.InfectionTreatmentFactor();
            Assert.True(medieval > bare && medieval < 1f, $"spirits help a little: {medieval}");

            Learn("Antiseptics");
            Assert.Equal(1f, MedicalPractice.InfectionTreatmentFactor());
            Learn("GermTheory", "Biochemistry");
            Assert.Equal(1f, MedicalPractice.InfectionTreatmentFactor());
        }

        /// <summary>
        /// The point of 65. A town that dresses its infections well but knows nothing better loses the hard cases
        /// that a town with carbolic saves; the easy cases live either way, and antibiotics save the hard ones too.
        /// The doctor here is a skilled one (0.7), re-dressing every time the tend may be renewed; the patient is
        /// not in a bed, so neither side gets the bed's help.
        /// </summary>
        [Fact]
        public void Before_antiseptics_a_hard_case_dies_that_carbolic_would_have_saved()
        {
            Assert.False(Course(quality: 0.7f, spread: 1.2f), "an easy case is beaten even before antiseptics");
            Assert.True(Course(quality: 0.7f, spread: 0.8f), "a hard case is lost before antiseptics");

            Learn("Antiseptics");
            Assert.False(Course(quality: 0.7f, spread: 0.8f), "carbolic saves the same hard case");
        }

        [Fact]
        public void Antibiotics_save_a_hard_case_even_poorly_dressed()
        {
            Learn("Antiseptics");
            Assert.True(Course(quality: 0.2f, spread: 0.8f), "a poorly dressed hard case still dies without antibiotics");
            Learn("Biochemistry");
            Assert.False(Course(quality: 0.2f, spread: 0.8f));
        }
    }
}
