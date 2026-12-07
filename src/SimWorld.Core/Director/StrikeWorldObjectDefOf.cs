using SimWorld.Defs;
using SimWorld.World;

namespace SimWorld.Director
{
    /// <summary>
    /// The <see cref="WorldObjectDef"/> a war party on the march is placed as (<see cref="StrikeParty"/>). Its own
    /// class rather than a line in <c>World/WorldDefOf.cs</c>: <c>DefOfHelper</c> binds every <c>[DefOf]</c> type it
    /// finds, so a new binding is a new file (CLAUDE.md, "add a file rather than edit a shared one").
    /// </summary>
    [DefOf]
    public static class StrikeWorldObjectDefOf
    {
        public static WorldObjectDef StrikeParty = null!;
    }
}
