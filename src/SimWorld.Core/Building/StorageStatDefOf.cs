using SimWorld.Defs;
using SimWorld.Stats;

namespace SimWorld.Building
{
    /// <summary>What a store holds (<see cref="StorageHutNeed"/>), in its own <c>[DefOf]</c> class (CLAUDE.md).</summary>
    [DefOf]
    public static class StorageStatDefOf
    {
        /// <summary>Stacks a store keeps out of the weather; ships in <c>Stats_Storage.xml</c>.</summary>
        public static StatDef StorageStacks = null!;
    }
}
