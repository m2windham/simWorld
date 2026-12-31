using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Research;

namespace SimWorld.Health
{
    /// <summary>
    /// What one piece of medical research changes about how the settlement treats its sick and wounded
    /// (system: Health, item <c>health.medicalresearch</c>). Content, one def per research step, read through
    /// <see cref="MedicalPractice"/> by the few places care is decided: the tend, the wound's infection roll,
    /// the body's immunity race, a broken bone's mending and the surgeon's odds.
    ///
    /// <para/><b>Why this exists, and why it is this port's own.</b> RimWorld's research unlocks things — a
    /// hospital bed, a drug lab, a medicine recipe — and the knowledge itself changes nothing. A civilization
    /// that climbs from flint to radio needs the knowledge to matter, because historically it is what did:
    /// Lister's carbolic acid changed no doctor's hands and no bandage's weave, yet amputation deaths in his
    /// Glasgow wards fell from about 45% to about 15% in three years (Lister, <i>Lancet</i> 1870). Before this
    /// def, the eighteen <c>MedicineHealth</c> research projects gated no medicine, recipe, bed or stat, and an
    /// Information-age town tended a raid's wounded exactly as a Stone Age band did.
    ///
    /// <para/><b>Every field is neutral by default</b> (factor 1, offset 0), so a def says only what its step
    /// actually changes. Factors from several finished steps multiply; offsets add.
    /// </summary>
    public class MedicalAdvanceDef : Def
    {
        /// <summary>The research project whose completion brings this advance into the settlement's care.</summary>
        public ResearchProjectDef research = null!;

        /// <summary>Multiplies the infection chance of a wound <b>that has been tended</b> (the knowledge is
        /// applied when the wound is dressed; an untended wound is as dangerous as ever). Washing and wine,
        /// distilled spirits, carbolic acid, sterile technique.</summary>
        public float tendedWoundInfectionFactor = 1f;

        /// <summary>Added to a tend's base quality, before the medicine's ceiling clamps it — the same place and
        /// the same arithmetic as a bed's <c>MedicalTendQualityOffset</c>.</summary>
        public float tendQualityOffset;

        /// <summary>Added to the ceiling a tend may reach with the medicine (or none) in hand. Knowledge lets a
        /// healer do more with the same salve: suturing, debridement, splinting by a known anatomy. Never takes
        /// a ceiling past 1.</summary>
        public float tendQualityMaxOffset;

        /// <summary>Multiplies the immunity a patient gains against a <b>tended</b> wound infection: an antibiotic
        /// is part of the treatment, so an untended infection gets none of it.</summary>
        public float tendedInfectionImmunityFactor = 1f;

        /// <summary>Diseases besides the wound infection that <see cref="tendedInfectionImmunityFactor"/> also reaches
        /// when the disease is being tended: what the same antibiotics cure (streptomycin and the sulfonamides against
        /// plague, lane L8). Empty: the wound infection alone.</summary>
        public List<HediffDef> antibioticAgainst = new List<HediffDef>();

        /// <summary>Multiplies what dressing an <b>already infected</b> wound does to the infection
        /// (<see cref="MedicalPractice.InfectionTreatmentFactor"/>): spirits poured into it, carbolic irrigation.
        /// The product starts from <see cref="HealthTuning.PreModernInfectionTreatmentFactor"/> and is capped at
        /// RimWorld's own tend.</summary>
        public float tendedInfectionTreatmentFactor = 1f;

        /// <summary>Diseases a citizen of the settlement is vaccinated against.</summary>
        public List<HediffDef> vaccinatedAgainst = new List<HediffDef>();

        /// <summary>Multiplies a citizen's immunity gain against each disease in <see cref="vaccinatedAgainst"/>.
        /// A vaccinated body meets the disease already trained, so it wins the race far sooner.</summary>
        public float vaccineImmunityFactor = 1f;

        /// <summary>Multiplies the chance a wound to a bone leaves a permanent mark: a set, splinted bone knits
        /// straight instead of crippling.</summary>
        public float bonePermanentInjuryFactor = 1f;

        /// <summary>Multiplies a surgeon's chance of getting an operation right.</summary>
        public float surgerySuccessFactor = 1f;

        /// <summary>Added to tend quality for a patient lying in a ward bed — a bed in no household's house (the
        /// settlement's communal hall), which is what a town that knows hospitals keeps its sick in.</summary>
        public float wardTendQualityOffset;

        /// <summary>Multiplies immunity gain for a patient lying in a ward bed, on top of what any bed gives.</summary>
        public float wardImmunityFactor = 1f;

        /// <summary>Diseases whose outbreaks this knowledge makes rarer (backlog 21): the sick kept apart, refuse
        /// and rats cleared, the carrier known. Read by <see cref="MedicalPractice.OutbreakChanceFactor"/>.</summary>
        public List<HediffDef> outbreakAgainst = new List<HediffDef>();

        /// <summary>Multiplies how often an outbreak of each disease in <see cref="outbreakAgainst"/> strikes the
        /// civilization. Prevention, not cure: it changes how often someone falls ill, never how ill they get.</summary>
        public float outbreakChanceFactor = 1f;

        /// <summary>Multiplies the chance a mother dies giving birth (backlog 20; read by
        /// <see cref="MedicalPractice.MaternalDeathFactor"/>): a trained midwife who can turn a breech and
        /// knows a haemorrhage, then clean hands against childbed fever, then antibiotics and transfusion.</summary>
        public float maternalDeathFactor = 1f;

        /// <summary>Multiplies the chance a child is born dead (<see cref="MedicalPractice.StillbirthFactor"/>):
        /// an obstructed labour delivered in time.</summary>
        public float stillbirthFactor = 1f;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (research == null) yield return "research is null — an advance with no research behind it is never known.";
            if (tendedWoundInfectionFactor <= 0f) yield return "tendedWoundInfectionFactor must be above 0; medicine has never made a wound incapable of infection.";
            if (tendedInfectionImmunityFactor <= 0f) yield return "tendedInfectionImmunityFactor must be above 0.";
            if (tendedInfectionTreatmentFactor <= 0f) yield return "tendedInfectionTreatmentFactor must be above 0.";
            if (vaccineImmunityFactor <= 0f) yield return "vaccineImmunityFactor must be above 0.";
            if (bonePermanentInjuryFactor < 0f) yield return "bonePermanentInjuryFactor must not be negative.";
            if (surgerySuccessFactor <= 0f) yield return "surgerySuccessFactor must be above 0.";
            if (wardImmunityFactor <= 0f) yield return "wardImmunityFactor must be above 0.";
            if (outbreakChanceFactor <= 0f) yield return "outbreakChanceFactor must be above 0; no knowledge has ended a disease outright.";
            if (maternalDeathFactor <= 0f) yield return "maternalDeathFactor must be above 0; no medicine has made childbirth entirely safe.";
            if (stillbirthFactor <= 0f) yield return "stillbirthFactor must be above 0.";
            if (outbreakChanceFactor != 1f && outbreakAgainst.Count == 0)
            {
                yield return "outbreakChanceFactor is set but outbreakAgainst is empty.";
            }
            for (int i = 0; i < outbreakAgainst.Count; i++)
            {
                if (outbreakAgainst[i] == null) yield return "outbreakAgainst contains a null entry.";
            }
            if (antibioticAgainst.Count > 0 && tendedInfectionImmunityFactor == 1f)
            {
                yield return "antibioticAgainst is set but tendedInfectionImmunityFactor is 1.";
            }
            for (int i = 0; i < antibioticAgainst.Count; i++)
            {
                HediffDef d = antibioticAgainst[i];
                if (d == null) yield return "antibioticAgainst contains a null entry.";
                else if (d.CompProps<HediffCompProperties_Immunizable>() == null)
                {
                    yield return "antibioticAgainst names " + d.defName + ", which no body builds immunity to.";
                }
            }
            if (vaccineImmunityFactor != 1f && vaccinatedAgainst.Count == 0)
            {
                yield return "vaccineImmunityFactor is set but vaccinatedAgainst is empty.";
            }
            for (int i = 0; i < vaccinatedAgainst.Count; i++)
            {
                HediffDef d = vaccinatedAgainst[i];
                if (d == null) yield return "vaccinatedAgainst contains a null entry.";
                else if (d.CompProps<HediffCompProperties_Immunizable>() == null)
                {
                    yield return "vaccinatedAgainst names " + d.defName + ", which no body builds immunity to.";
                }
            }
        }
    }
}
