using SimWorld.Defs;

namespace SimWorld.Quests
{
    /// <summary>The quest an offer to pay a close neighbour for the harm done is built from
    /// (<see cref="QuestPart_BorderCompensation"/>). Its own class, so no shared DefOf file is edited.</summary>
    [DefOf]
    public static class BorderQuestDefOf
    {
        public static QuestScriptDef Quest_BorderCompensation = null!;
    }
}
