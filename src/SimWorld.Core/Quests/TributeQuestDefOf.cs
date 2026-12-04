using SimWorld.Defs;

namespace SimWorld.Quests
{
    /// <summary>The tribute quest, for <see cref="BandTribute"/>, which offers it outside the storyteller's random
    /// quest draw. Its own class so <see cref="QuestScriptDefOf"/> is not a shared edit.</summary>
    [DefOf]
    public static class TributeQuestDefOf
    {
        public static QuestScriptDef Quest_Tribute = null!;
    }
}
