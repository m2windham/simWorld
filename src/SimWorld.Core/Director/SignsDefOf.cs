using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Thoughts;

namespace SimWorld.Director
{
    /// <summary>
    /// The defs the sky and the roads reach the town through (backlog 93 and 108): the eclipse's two memories,
    /// the omen's two readings, and the two research projects that change how a town reads either. Its own
    /// <c>[DefOf]</c> class per CLAUDE.md ("add a file rather than edit a shared one").
    /// </summary>
    [DefOf]
    public static class SignsDefOf
    {
        /// <summary>The sun went dark at midday and nobody knew why (<see cref="IncidentWorker_Eclipse"/>).</summary>
        public static ThoughtDef EclipseDread = null!;

        /// <summary>The scholars said the sun would go dark, and it did (<see cref="IncidentWorker_Eclipse"/>).</summary>
        public static ThoughtDef EclipseForetold = null!;

        /// <summary>An omen read as ill (<see cref="Quests.QuestPart_Omen"/>).</summary>
        public static ThoughtDef OmenIll = null!;

        /// <summary>An omen read as good (<see cref="Quests.QuestPart_Omen"/>).</summary>
        public static ThoughtDef OmenGood = null!;

        /// <summary>Once known, an eclipse is foretold rather than suffered, and a blood moon is no longer a sign.</summary>
        public static ResearchProjectDef Astronomy = null!;

        /// <summary>Once known, the chronicle stops recording omens at all (<see cref="Quests.QuestNode_Omen"/>).</summary>
        public static ResearchProjectDef ScientificMethod = null!;
    }
}
