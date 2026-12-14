using SimWorld.Defs;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>The <see cref="WorldObjectDef"/> a load of bought grain travels as (<see cref="GrainShipment"/>). Its
    /// own class, per CLAUDE.md's "add a file rather than edit a shared one".</summary>
    [DefOf]
    public static class GrainWorldObjectDefOf
    {
        /// <summary>See <see cref="GrainShipment"/>.</summary>
        public static WorldObjectDef GrainShipment = null!;
    }
}
