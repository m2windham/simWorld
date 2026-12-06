using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Health
{
    /// <summary>
    /// Medical research changes care (health.medicalresearch): each step's <see cref="MedicalAdvanceDef"/> is read
    /// through <see cref="MedicalPractice"/> at the tend, the wound's infection roll, the immunity race, the bone's
    /// mending, the surgeon's odds and the rescuer's choice of bed. Pinned as behaviour (later knowledge does
    /// better, never perfectly), not as the content's literals.
    /// </summary>
    public class MedicalPracticeTests : ContentTestBase
    {
        public MedicalPracticeTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static ResearchProjectDef Project(string name) => DefDatabase<ResearchProjectDef>.GetNamed(name);

        private static void Learn(params string[] names)
        {
            foreach (string n in names) Find.ResearchManager.SetProjectFinishedForSetup(Project(n));
        }

        private static ThingDef MedicineHerbal => DefDatabase<ThingDef>.GetNamed("MedicineHerbal");
        private static ThingDef MedicineIndustrial => DefDatabase<ThingDef>.GetNamed("MedicineIndustrial");
        private static HediffDef Flu => DefDatabase<HediffDef>.GetNamed("Flu");

        private static Faction PlayerFaction()
        {
            Faction f = new Faction(DefDatabase<FactionDef>.AllDefs.First(d => d.isPlayer), "Colony", "F_Colony");
            Find.FactionManager.Add(f);
            return f;
        }

        private static BodyPartRecord Part(Pawn p, string label) => p.RaceProps.body!.GetPartByLabel(label)!;

        private static Hediff_Injury Cut(Pawn p)
        {
            DamageDef cut = DefDatabase<DamageDef>.GetNamed("Cut");
            cut.Worker.Apply(new DamageInfo(cut, 6f, hitPart: Part(p, "left arm")), p);
            return p.health.hediffSet.hediffs.OfType<Hediff_Injury>().First();
        }

        /// <summary>The steps an era-by-era town learns, in the tree's own order.</summary>
        private static readonly string[][] Eras =
        {
            new[] { "HerbalRemedies", "BoneSetting" },
            new[] { "WoundCare" },
            new[] { "Midwifery" },
            new[] { "Medicine", "Surgery", "PublicHygiene" },
            new[] { "Hospitals", "Anatomy", "Pharmacology" },
            new[] { "Antiseptics", "Anesthesia", "Microscope" },
            new[] { "GermTheory", "Vaccination", "Biochemistry" },
        };

        // ------------------------------------------------------------------------------------------------
        // Content
        // ------------------------------------------------------------------------------------------------

        [Fact]
        public void Every_medical_step_with_something_to_change_has_an_advance_and_names_a_medical_project()
        {
            Assert.Empty(Content.Result.Errors);
            IReadOnlyList<MedicalAdvanceDef> all = DefDatabase<MedicalAdvanceDef>.AllDefsListForReading;
            var covered = new HashSet<string>(all.Select(a => a.research.defName));
            foreach (string step in new[]
            {
                "HerbalRemedies", "BoneSetting", "WoundCare", "Midwifery", "Medicine", "Surgery", "PublicHygiene", "Hospitals",
                "Anatomy", "Pharmacology", "Antiseptics", "Anesthesia", "GermTheory", "Vaccination", "Biochemistry",
            })
            {
                Assert.Contains(step, covered);
            }
            foreach (MedicalAdvanceDef a in all)
            {
                // Sanitation is a works project, not a medical one, and that is the history: public health was dug
                // before it was prescribed. Its advance only keeps disease out; it changes nothing about care.
                if (a.research.defName == "Sanitation")
                {
                    Assert.Equal(1f, a.tendedWoundInfectionFactor);
                    Assert.Equal(0f, a.tendQualityOffset);
                    Assert.Equal(1f, a.wardImmunityFactor);
                    Assert.NotEmpty(a.outbreakAgainst);
                    continue;
                }
                Assert.Contains("MedicineHealth", a.research.tags ?? new List<string>());
            }
        }

        [Fact]
        public void Knowing_nothing_changes_nothing()
        {
            Assert.Equal(1f, MedicalPractice.TendedWoundInfectionFactor());
            Assert.Equal(0f, MedicalPractice.TendQualityOffset());
            Assert.Equal(0.7f, MedicalPractice.RaisedTendQualityMax(0.7f), 5);
            Assert.Equal(1f, MedicalPractice.SurgerySuccessFactor());
            Assert.Equal(1f, MedicalPractice.BonePermanentInjuryFactor());
            Assert.False(MedicalPractice.KeepsWards());
            Assert.Equal(1f, MedicalPractice.OutbreakChanceFactor(Plague));
            Assert.Equal(1f, MedicalPractice.OutbreakChanceFactor(Flu));
        }

        // ------------------------------------------------------------------------------------------------
        // Keeping disease out (backlog 21)
        // ------------------------------------------------------------------------------------------------

        private static HediffDef Plague => DefDatabase<HediffDef>.GetNamed("Plague");

        /// <summary>
        /// Plague grows rarer at each step that history credits with keeping it out (sewers, then quarantine,
        /// then the carrier known) and never reaches zero: plague is still caught in the world today. Asserted as
        /// an ordering and a floor, not as the factors themselves.
        /// </summary>
        [Fact]
        public void Plague_comes_less_often_with_sewers_then_quarantine_then_the_flea_known_but_never_never()
        {
            float none = MedicalPractice.OutbreakChanceFactor(Plague);
            Learn("Sanitation");
            float sewers = MedicalPractice.OutbreakChanceFactor(Plague);
            Learn("Hospitals");
            float quarantine = MedicalPractice.OutbreakChanceFactor(Plague);
            Learn("GermTheory");
            float carrier = MedicalPractice.OutbreakChanceFactor(Plague);

            Assert.Equal(1f, none);
            Assert.True(sewers < none, "sewers: " + sewers);
            Assert.True(quarantine < sewers, "quarantine: " + quarantine);
            Assert.True(carrier < quarantine, "carrier: " + carrier);
            Assert.True(carrier > 0f);
        }

        /// <summary>Flu is spread by breath: no sewer or lazaretto slowed it, so none of those steps touches it.
        /// Prevention also never reaches the sick themselves: a citizen who does catch plague recovers no faster.</summary>
        [Fact]
        public void Flu_is_not_kept_out_by_sewers_or_quarantine_and_prevention_does_not_cure()
        {
            Pawn citizen = NewHuman();
            float immunityBefore = MedicalPractice.ImmunityGainFactor(citizen, Plague);
            Learn("Sanitation", "Hospitals", "GermTheory");
            Assert.Equal(1f, MedicalPractice.OutbreakChanceFactor(Flu));
            Assert.Equal(immunityBefore, MedicalPractice.ImmunityGainFactor(citizen, Plague), 5);
        }

        // ------------------------------------------------------------------------------------------------
        // Infection
        // ------------------------------------------------------------------------------------------------

        [Fact]
        public void A_tended_wound_festers_less_with_every_era_and_antisepsis_cuts_it_sharply_but_never_to_nothing()
        {
            var factors = new List<float> { MedicalPractice.TendedWoundInfectionFactor() };
            foreach (string[] era in Eras)
            {
                Learn(era);
                factors.Add(MedicalPractice.TendedWoundInfectionFactor());
            }
            for (int i = 1; i < factors.Count; i++) Assert.True(factors[i] <= factors[i - 1], "era " + i + ": " + string.Join(", ", factors));

            float medieval = factors[5];
            float industrial = factors[6];
            float information = factors[7];
            Assert.True(medieval > 0.5f, "pre-antiseptic care should still leave most of the risk: " + medieval);
            Assert.True(industrial < medieval * 0.5f, "antisepsis should at least halve it: " + medieval + " -> " + industrial);
            Assert.True(information > 0.05f && information < industrial, "asepsis lowers it further, never to nothing: " + information);
        }

        private static int InfectionsIn(int wounds, bool tend)
        {
            FieldInfo timer = typeof(HediffComp_Infecter).GetField("ticksUntilInfect", BindingFlags.NonPublic | BindingFlags.Instance)!;
            int infected = 0;
            for (int i = 0; i < wounds; i++)
            {
                Pawn p = NewHuman("W" + i);
                Hediff_Injury wound = Cut(p);
                if (tend) wound.Tended(0.5f, 1f, 0);
                HediffComp_Infecter infecter = wound.TryGetComp<HediffComp_Infecter>()!;
                Assert.True(infecter.TicksUntilInfect > 0);
                timer.SetValue(infecter, 1);
                Assert.Equal(1, infecter.TicksUntilInfect);
                float adj = 0f;
                infecter.CompPostTick(ref adj);
                if (p.health.hediffSet.hediffs.Any(h => h.def == HediffDefOf.WoundInfection)) infected++;
            }
            return infected;
        }

        [Fact]
        public void The_roll_itself_reads_the_knowledge_for_tended_wounds_and_ignores_it_for_untended_ones()
        {
            int tendedBefore = InfectionsIn(400, tend: true);
            int untendedBefore = InfectionsIn(400, tend: false);

            Rand.Current = new RandomStream(12345);
            Learn("HerbalRemedies", "WoundCare", "PublicHygiene", "Pharmacology", "Antiseptics", "GermTheory");
            int tendedAfter = InfectionsIn(400, tend: true);
            int untendedAfter = InfectionsIn(400, tend: false);

            Assert.True(tendedBefore > 0, "baseline tended wounds never festered");
            Assert.True(tendedAfter * 2 < tendedBefore, $"tended: {tendedBefore} -> {tendedAfter}");
            // A severity-6 cut festers at about half RimWorld's 15% (its severity curve, backlog 60): about 31
            // of 400. An untended wound is as dangerous in every era, so both land in the same band.
            Assert.InRange(untendedBefore, 15, 50);
            Assert.InRange(untendedAfter, 15, 50);
        }

        // ------------------------------------------------------------------------------------------------
        // Tend quality
        // ------------------------------------------------------------------------------------------------

        [Fact]
        public void Knowledge_raises_what_a_healer_can_do_with_the_same_salve_but_never_past_one()
        {
            var map = new CoreMap(8, 8, TerrainDefOf.Soil);
            Pawn patient = NewHuman("Patient");
            GenSpawn.Spawn(patient, new IntVec3(3, 0, 3), map);

            float stone = TendUtility.CalculateBaseTendQuality(null, patient, MedicineHerbal);
            Assert.True(stone <= 0.7f + 1e-4f);

            Learn("HerbalRemedies", "WoundCare", "Medicine", "Anatomy", "Antiseptics");
            float industrial = TendUtility.CalculateBaseTendQuality(null, patient, MedicineHerbal);
            Assert.True(industrial > stone, $"herbal tend {stone} -> {industrial}");
            Assert.True(industrial <= 0.85f + 1e-4f, "three ceiling steps of 0.05 over the salve's 0.7: " + industrial);

            Assert.Equal(1f, MedicalPractice.RaisedTendQualityMax(1f), 5);
            Assert.True(TendUtility.CalculateBaseTendQuality(null, patient, MedicineIndustrial) <= 1f);
        }

        // ------------------------------------------------------------------------------------------------
        // Wards
        // ------------------------------------------------------------------------------------------------

        [Fact]
        public void Once_the_town_knows_hospitals_a_casualty_goes_to_the_ward_and_is_tended_better_there()
        {
            var map = new CoreMap(50, 50, TerrainDefOf.Soil);
            Dwelling house = SimWorld.Tests.Building.ShelterKit.Raise(map, SimWorld.Tests.Building.ShelterKit.Rung("House_Paleo"),
                new IntVec3(10, 0, 10), householdId: 3);
            Thing homeBed = house.Beds(map)[0];
            Thing wardBed = GenSpawn.Spawn(ThingMaker.MakeThing(ConstructionThingDefOf.Bed), new IntVec3(40, 0, 40), map);

            Pawn patient = NewHuman("Patient");
            patient.relations.familyId = 3;
            GenSpawn.Spawn(patient, homeBed.Position + new IntVec3(0, 0, -3), map);
            Pawn rescuer = NewHuman("Rescuer");
            GenSpawn.Spawn(rescuer, patient.Position + new IntVec3(1, 0, 0), map);
            patient.health.ForceDowned = true;
            Assert.True(patient.health.DownedOtherThanByAge);

            Assert.Same(homeBed, RestUtility.FindBedFor(patient, rescuer));

            Learn("Hospitals");
            Assert.True(MedicalPractice.KeepsWards());
            Assert.Same(wardBed, RestUtility.FindBedFor(patient, rescuer));

            // Not for a healthy sleeper: the ward is for the sick.
            patient.health.ForceDowned = false;
            Assert.Same(homeBed, RestUtility.FindBedFor(patient, rescuer));

            // In the ward bed, the same tend runs better than in the home bed.
            patient.Position = homeBed.Position;
            float home = TendUtility.CalculateBaseTendQuality(null, patient, MedicineIndustrial);
            patient.Position = wardBed.Position;
            float ward = TendUtility.CalculateBaseTendQuality(null, patient, MedicineIndustrial);
            Assert.True(ward > home, $"home {home}, ward {ward}");
        }

        // ------------------------------------------------------------------------------------------------
        // Immunity: antibiotics, vaccination
        // ------------------------------------------------------------------------------------------------

        [Fact]
        public void Antibiotics_help_only_an_infection_that_is_being_treated()
        {
            Pawn p = NewHuman("Sick");
            Hediff infection = HediffMaker.MakeHediff(HediffDefOf.WoundInfection, p, Part(p, "left arm"));
            p.health.AddHediff(infection, Part(p, "left arm"));

            Learn("Biochemistry");
            Assert.Equal(1f, MedicalPractice.ImmunityGainFactor(p, HediffDefOf.WoundInfection));

            p.health.hediffSet.hediffs.First(h => h.def == HediffDefOf.WoundInfection).Tended(0.5f, 1f, 0);
            float treated = MedicalPractice.ImmunityGainFactor(p, HediffDefOf.WoundInfection);
            Assert.True(treated > 1f, "treated infection: " + treated);

            // The race the antibiotic is there to win: a treated infection's immunity now outpaces its climb.
            var props = HediffDefOf.WoundInfection.CompProps<HediffCompProperties_Immunizable>()!;
            Assert.True(props.immunityPerDaySick * treated > props.severityPerDayNotImmune);
            Assert.True(props.immunityPerDaySick < props.severityPerDayNotImmune, "untreated, the infection still wins in the open");
        }

        [Fact]
        public void Vaccination_reaches_the_settlements_own_people_and_only_the_diseases_it_covers()
        {
            Faction colony = PlayerFaction();
            Pawn citizen = NewHuman("Citizen");
            citizen.faction = colony;
            Pawn stranger = NewHuman("Stranger");

            Learn("Vaccination");
            Assert.True(MedicalPractice.ImmunityGainFactor(citizen, Flu) > 1f);
            Assert.Equal(1f, MedicalPractice.ImmunityGainFactor(stranger, Flu));
            Assert.Equal(1f, MedicalPractice.ImmunityGainFactor(citizen, HediffDefOf.WoundInfection));
        }

        // ------------------------------------------------------------------------------------------------
        // Bones and surgery
        // ------------------------------------------------------------------------------------------------

        [Fact]
        public void Set_bones_mend_straight_more_often_and_surgeons_improve_without_ever_being_certain()
        {
            RecipeDef operation = DefDatabase<RecipeDef>.AllDefs.First(r => r.isSurgery && r.Worker is Recipe_Surgery);
            Pawn novice = NewHuman("Novice");
            float before = ((Recipe_Surgery)operation.Worker).SuccessChance(novice);

            Assert.Equal(1f, MedicalPractice.BonePermanentInjuryFactor());
            Learn("BoneSetting");
            Assert.True(MedicalPractice.BonePermanentInjuryFactor() < 1f);

            var factors = new List<float> { MedicalPractice.SurgerySuccessFactor() };
            foreach (string step in new[] { "Surgery", "Anatomy", "Antiseptics", "Anesthesia" })
            {
                Learn(step);
                factors.Add(MedicalPractice.SurgerySuccessFactor());
            }
            for (int i = 1; i < factors.Count; i++) Assert.True(factors[i] > factors[i - 1]);

            float after = ((Recipe_Surgery)operation.Worker).SuccessChance(novice);
            Assert.True(after > before, $"novice surgeon {before} -> {after}");
            Assert.True(after < 1f, "a novice is never certain: " + after);
        }

        // ------------------------------------------------------------------------------------------------
        // Save
        // ------------------------------------------------------------------------------------------------

        [Fact]
        public void Scribe_round_trip_keeps_what_the_settlement_knows()
        {
            // MedicalPractice holds nothing of its own; it is a pure reading of finished research, so what must
            // survive a save is the research, and the practice read back from it.
            Learn("WoundCare", "Antiseptics", "Hospitals");
            float infection = MedicalPractice.TendedWoundInfectionFactor();
            float ceiling = MedicalPractice.RaisedTendQualityMax(0.7f);

            string xml = Scribe.SaveToString(Find.ResearchManager, "research");
            ResearchManager loaded = Scribe.Load<ResearchManager>(xml, "research", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            Find.ResearchManager = new ResearchManager();
            Assert.Equal(1f, MedicalPractice.TendedWoundInfectionFactor());

            Find.ResearchManager = loaded;
            Assert.Equal(infection, MedicalPractice.TendedWoundInfectionFactor(), 5);
            Assert.Equal(ceiling, MedicalPractice.RaisedTendQualityMax(0.7f), 5);
            Assert.True(MedicalPractice.KeepsWards());
        }
    }
}
