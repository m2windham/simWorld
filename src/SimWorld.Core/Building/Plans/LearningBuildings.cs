using System.Collections.Generic;

using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// The learning family's buildings (buildings lane B6, <c>simworld/backlog.md</c> items 138-147): the scribes'
    /// school, the library, the grammar school, the schoolhouse and the school (<c>Plans_Learning.xml</c>). Each
    /// holds the town's research benches as its desks, so <see cref="CivicWorksInitiative"/> carries the town's own
    /// benches inside, new before old.
    ///
    /// <para/><b>What it does not do yet: teach children.</b> The sim has no learning of its own for children. A
    /// child gains skill the way an adult does, by doing the work (<see cref="Work.SkillRecord.Learn"/>, scaled by
    /// <see cref="Pawn.GlobalLearningFactor"/>), and nothing a child does is schooling. So the building adds no
    /// bonus for them here: inventing one would put a number on a mechanic that does not exist. The children it
    /// counts are the reason a town wants one (<see cref="PlanWantWorker_Learning"/>), as a real town built its
    /// schoolroom because it had children to put in it. What a school gives them is the next step.
    /// </summary>
    public static class LearningBuildings
    {
        /// <summary>The youngest age, in years, counted as school age. Six: the age pupils started at the Sumerian
        /// tablet house and the medieval song and grammar schools, about where compulsory schooling began under the
        /// Elementary Education Acts of the 1870s (five) and in most countries since (six). Not a literal to tune;
        /// <c>LearningBuildingTests</c> pins the band (a toddler no, a ten-year-old yes).</summary>
        public const int SchoolAgeMinYears = 6;

        /// <summary>The first age, in years, past school age: fourteen. The school-leaving age of the Fisher Act
        /// (1918) and of most industrial countries into the mid-20th century, and about when an apprentice was bound
        /// or a scribe's pupil became a scribe. A teenager here works as an adult does.</summary>
        public const int SchoolAgeMaxYearsExclusive = 14;

        /// <summary>How many school-age children make a town want a school without scholars: six. A class, the
        /// smallest a village schoolmaster or a dame school was kept for; fewer were taught at home or by the
        /// priest. Pinned by <c>LearningBuildingTests</c> as "five no, six yes".</summary>
        public const int ChildrenForASchool = 6;

        /// <summary>Whether <paramref name="pawn"/> is of school age: a living person between
        /// <see cref="SchoolAgeMinYears"/> and <see cref="SchoolAgeMaxYearsExclusive"/>.</summary>
        public static bool IsSchoolAge(Pawn pawn)
        {
            if (pawn.Dead || !pawn.RaceProps.Humanlike || pawn.ageTracker == null) return false;
            int age = pawn.ageTracker.AgeBiologicalYears;
            return age >= SchoolAgeMinYears && age < SchoolAgeMaxYearsExclusive;
        }

        /// <summary>How many of <paramref name="settlement"/>'s citizens on <paramref name="map"/> are of school age.</summary>
        public static int SchoolAgeChildren(Settlement settlement, Map.Map map)
        {
            int n = 0;
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn p = citizens[i];
                if (p.Spawned && ReferenceEquals(p.Map, map) && IsSchoolAge(p)) n++;
            }
            return n;
        }
    }

    /// <summary>
    /// Whether the town wants a learning building (buildings lane B6): once its scholars are at work, a research
    /// bench of its own standing while a project is being studied (<see cref="ResearchManager.CurrentProj"/>), or
    /// once it has <see cref="LearningBuildings.ChildrenForASchool"/> children of school age. Reads state the sim
    /// already keeps; changes nothing.
    ///
    /// <para/><b>Real-world reason.</b> Learned houses were built round learning that already went on, or for
    /// children who already needed teaching. The tablet house grew where scribes were already keeping a temple's
    /// accounts and needed apprentices; Alexandria's library where scholars had gathered under a patron; a
    /// medieval town endowed its grammar school once it had pupils to send and a master to teach them; a Victorian
    /// parish raised a schoolhouse because it had a roomful of children and, after 1870, was obliged to. Nobody
    /// builds a schoolroom with no master and no pupils. The town size and the research are the initiative's gates,
    /// as for every form.
    /// </summary>
    public sealed class PlanWantWorker_Learning : PlanWantWorker
    {
        public override bool Wants(Settlement settlement, Map.Map map, BuildingPlanDef def) =>
            ScholarsAtWork(settlement, map) || LearningBuildings.SchoolAgeChildren(settlement, map) >= LearningBuildings.ChildrenForASchool;

        /// <summary>Whether a research bench of <paramref name="settlement"/>'s own stands on <paramref name="map"/>
        /// while the civilization is studying a project.</summary>
        public static bool ScholarsAtWork(Settlement settlement, Map.Map map) =>
            Find.ResearchManager.CurrentProj != null && Stands(settlement, map, ResearchWorkDefOf.ResearchBench);
    }
}
