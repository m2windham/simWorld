using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Pawns;

namespace SimWorld.Research
{
    /// <summary>
    /// What a finished project changes in the town's life when it opens nothing to build or make: the medicine it
    /// brings (<see cref="MedicalAdvanceDef"/>) and the children it saves (<see cref="ChildhoodRisk"/>), in plain
    /// words for the season's dispatch.
    ///
    /// <para/><b>Why.</b> Round 6 review, trader seed 101, day 405: "Vaccination opens nothing new to build or make".
    /// True of the workshop and false of the town: from that day fewer of its people catch smallpox and fewer of its
    /// children die young. A project with such an effect is told by it; one with none is still told it opens nothing.
    /// Read off the content, so a new advance needs no change here.
    /// </summary>
    public static class ResearchEffects
    {
        /// <summary>The effects of <paramref name="project"/>, each a phrase ("fewer small children dying young"), in
        /// a fixed order; empty when it has none.</summary>
        public static List<string> Of(ResearchProjectDef project)
        {
            var effects = new List<string>();
            if (project == null) return effects;

            foreach (MedicalAdvanceDef a in DefDatabase<MedicalAdvanceDef>.AllDefsListForReading)
            {
                if (a.research != project) continue;
                if (a.vaccinatedAgainst.Count > 0) Add(effects, "protection from " + Diseases(a.vaccinatedAgainst));
                if (a.outbreakChanceFactor < 1f && a.outbreakAgainst.Count > 0) Add(effects, "fewer outbreaks of " + Diseases(a.outbreakAgainst));
                if (a.tendedWoundInfectionFactor < 1f || a.tendedInfectionTreatmentFactor > 1f) Add(effects, "fewer wounds going bad");
                if (a.maternalDeathFactor < 1f || a.stillbirthFactor < 1f) Add(effects, "safer births");
                if (a.surgerySuccessFactor > 1f) Add(effects, "surer surgery");
                if (a.bonePermanentInjuryFactor < 1f) Add(effects, "broken bones that knit straight");
                if (a.tendQualityOffset > 0f || a.tendQualityMaxOffset > 0f || a.wardTendQualityOffset > 0f) Add(effects, "better care for the sick");
            }

            for (int i = 0; i < ChildhoodRisk.Advances.Count; i++)
            {
                if (ChildhoodRisk.Advances[i].Research == project.defName) Add(effects, "fewer small children dying young");
            }
            return effects;
        }

        private static void Add(List<string> effects, string phrase)
        {
            if (!effects.Contains(phrase)) effects.Add(phrase);
        }

        private static string Diseases(List<HediffDef> diseases)
        {
            var names = new List<string>(diseases.Count);
            foreach (HediffDef d in diseases) names.Add(d.label ?? d.defName);
            return Letters.SeasonDispatch.ListOf(names, 3);
        }
    }
}
