using SimWorld.Defs;
using SimWorld.Letters;

namespace SimWorld.Factions
{
    /// <summary>
    /// The defs <see cref="AllianceObligation"/> binds to. Its own class rather than lines in a shared DefOf
    /// (CLAUDE.md, "add a file rather than edit a shared one"): <c>DefOfHelper</c> binds every <c>[DefOf]</c> type.
    /// </summary>
    [DefOf]
    public static class AllianceDefOf
    {
        /// <summary>The treaty whose members owe each other help (<c>Treaties.xml</c>).</summary>
        public static TreatyDef Alliance = null!;

        /// <summary>The choice letter an ally's call to arms arrives as (<c>Letters_Alliance.xml</c>).</summary>
        public static LetterDef AllyCall = null!;
    }
}
