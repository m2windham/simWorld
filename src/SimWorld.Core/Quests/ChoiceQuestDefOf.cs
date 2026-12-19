using SimWorld.Defs;
using SimWorld.Thoughts;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>The defs the choice letters of backlog 85 (a search party, a ransom) are built from. Their own class,
    /// so no shared DefOf file is edited (CLAUDE.md, "add a file rather than edit a shared one").</summary>
    [DefOf]
    public static class ChoiceQuestDefOf
    {
        public static QuestScriptDef Quest_SearchParty = null!;

        public static QuestScriptDef Quest_Ransom = null!;

        public static WorldObjectDef CaptiveHold = null!;

        /// <summary>A close relative was carried off.</summary>
        public static ThoughtDef KinTakenCaptive = null!;

        /// <summary>The town would not pay to bring a close relative home.</summary>
        public static ThoughtDef KinLeftInCaptivity = null!;

        /// <summary>A close relative came home from captivity.</summary>
        public static ThoughtDef KinHomeFromCaptivity = null!;
    }
}
